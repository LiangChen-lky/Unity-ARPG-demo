# 受击系统重构设计

**日期**：2026-11-23
**范围**：`Assets/Scrips/Characters/Enemy/`、`Assets/Scrips/Weapons/Firearms/`、`Assets/Scrips/Hit/`
**不范围**：`Assets/Scrips/Characters/Player/` 整棵子树（旧栈，确定不再开发）
**状态**：待实现

## 目标

1. 命中点特效由弹药决定，在 `hit.point` 沿 `hit.normal` 播放，打敌人与打环境一致。
2. 受击方不配置任何命中特效。
3. 删掉为「玩家和敌人都受击」这个从未发生过的需求所做的通用化。
4. 命中不再强制敌人转身。

## 非目标

- 不实现玩家受击（机娘无血量）。
- 不实现敌人受击动画、硬直、击退、部位破坏。
- 不实现跳弹、装甲值、抗性。
- **不改旧栈任何文件。** `CombatExecutor.cs`、`ComboConfig.cs`、`Player/` 整棵子树一个字符都不动。
- 不清理 `AttackForce` 及其在旧栈的填写点。

## 现状与证据

| 事实 | 位置 |
|---|---|
| `HitReceiverBase` 唯一子类是 `EnemyHitReceiver`，场景与预制体零裸实例 | 其 guid `71723d17…` 除自身 `.meta` 外无任何引用 |
| 注释声明的「玩家和 Enemy 都继承」从未成立 | `Player.cs` 无受击逻辑；机娘栈 grep `IHitReceiver\|Health\|Damage` 为 0 |
| 三份敌人受击资产放在玩家目录 | `Assets/ScriptableObjects/Characters/Player/CombatSO/` |
| 每档只装 1 个 prefab，随机是死的 | `VFX_PickupStar` / `VFX_Jump` / `VFX_PickupHeart`，`Random.Range` 恒为定值 |
| 4 处 `HitFXList` 引用完全相同资产、零差异化 | MechaSandbox 3 个敌人 + SampleScene 1 个 |
| Hard 档从未被任何攻击产生 | 近战 1/2/3 是 Easy、4/5 无命中、`Projectile_Blue.Force=Medium` |
| 每次命中泄漏 3 个常驻对象 | `CombatEffectSpawner` 只 `Instantiate` 不 `Destroy`；`VFX_PickupStar` 4 个粒子系统 3 个 `stopAction:0` |
| `CombatExecutor` 的攻击特效通道从未有过数据 | 5 个近战资产 `FXConfig` 全为 `[]` |

### 一个关键发现：`SourcePosition` 已经是命中点

`HitContext` 的现有签名是：

```csharp
public HitContext(Vector3 sourcePosition, Vector3 sourceForward, AttackForce force, float damage)
```

两栈对第一个参数的用法**根本不同**：

| 调用方 | 传的值 | 语义 |
|---|---|---|
| `Projectile.cs:115` | `hit.point` | **命中点** |
| `CombatExecutor.cs:128` | `owner.position` | **攻击者位置** |

同一个字段被两栈用成了两个意思——这是「假共享」的又一例证。但也意味着：**机娘栈不需要改契约就能拿到命中点**，它一直在传。

## 分层判定

| 层 | 内容 | 归属 | 位置基准 |
|---|---|---|---|
| 命中点特效 | 火花、弹着闪光 | 攻击方（弹药） | `hit.point` + `hit.normal` |
| 受击反应 | 受击动作、硬直、击退 | 受击方 | 敌人自身 |
| 打击感 | 顿帧、震屏、命中音效 | 攻击方 | 屏幕 |

选型键是**弹药类型 × 被击中表面**，不是敌人身份。当前敌人是单材质，因此「同子弹同特效」是正确行为。

## 为什么特效不由敌人播

**规则**：世界空间特效由攻击方在 `hit.point` 播；骨骼挂载特效（持续燃烧、电击附着）才由受击方播。命中弹着属于前者。

理由一，位置精度。敌人胶囊 radius 0.2 / height 1.8 / center (0, 0.9, 0)，可打区间 y 属于 [0, 1.8]；唯一锚点 `HitPoint` 在 y = 1.154。若由敌人播，全区间命中都出在 1.154：打脚偏 1.05 m、打头偏 0.55 m，而胶囊直径只有 0.4 m。由子弹在 `hit.point` 播偏差为 0。

理由二，打墙路径无论如何要子弹自己播。无 `IHitReceiver` 的命中不存在「传给谁」。若敌人也自己播，同一次判定就有两条播放代码且位置来源不同。

理由三，契约会从「纯事实」变质为「事实 + 资产」。`HitContext` 携带 prefab 引用后，`CombatExecutor` 也被迫传一个 effect——那要改旧栈。

## 最终结构

```text
Assets/Scrips/
├── Hit/                                # 新建：顶层域，与 Targeting / Weapons 同级
│   └── HitContract.cs                  # 从 Characters/Combat/ 搬来，内容不变
├── Characters/
│   ├── Combat/                         # 整条删除
│   ├── Enemy/
│   │   ├── EnemyHitReceiver.cs         # 改：去继承，删特效字段与 base 调用
│   │   ├── EnemyStats.cs               # 不动
│   │   ├── Enemy.cs                    # 不动
│   │   └── Data/ScriptableObject/EnemySO.cs   # 不动
│   └── Player/                         # 整棵子树不动
│       └── AttackSystem/
│           ├── CombatExecutor.cs       # 不动
│           └── CombatEffectSpawner.cs  # 从 Characters/Combat/ 移回
└── Weapons/Firearms/Projectile.cs      # 改：无条件播 ImpactEffect

Assets/ScriptableObjects/Characters/Player/CombatSO/
├── EasyHitFXConfig.asset               # 删除
├── MidHitFXConfig.asset                # 删除
└── HardHitFXConfig.asset               # 删除
```

### 为什么 `HitContract` 移到顶层 `Hit/`

**`Characters/Combat/` 从来不是共享目录，它是玩家攻击系统的旧地址。** git 历史可证：

```text
89f32f6 整理攻击受击架构边界
  R071  Player/AttackSystem/CombatControllerBase.cs      -> Characters/Combat/HitReceiverBase.cs
  R057  Player/AttackSystem/HitContext.cs               -> Characters/Combat/HitContract.cs
  R098  Player/AttackSystem/Effect/HitFXConfig.cs       -> Characters/Combat/HitFXConfig.cs
  R100  Player/AttackSystem/Effect/CombatEffectSpawner.cs -> Characters/Combat/CombatEffectSpawner.cs
```

四个文件全部从 `Player/AttackSystem/` 搬出。搬出去的理由是「不该被玩家独占」，但搬完后消费者只有三处：`CombatExecutor`（玩家）、`EnemyHitReceiver`（敌人）、`Projectile`（武器）——都只是实现或调用接口，没有一处把它当自己的家。

项目 `Scrips/` 顶层七个目录 `Camera` / `Data` / `StateMachine` / `Targeting` / `UI` / `Utilities` / `Weapons` 全部是「一个能力的域」，与 `Characters/` 这个实体目录平级。命中契约属于能力，不属于实体，因此放 `Hit/`。

`Hit/` 与 `Targeting/` 同级还有结构对称：两者都是「攻击方与解算方之间的契约」。

### 为什么 `CombatEffectSpawner` 移回 `Player/AttackSystem/`

删掉 `HitReceiverBase` 后它只剩 `CombatExecutor` 一个消费者，而 git 历史显示它本来就是从 `Player/AttackSystem/Effect/` 搬出来的（R100）。移回去是**归位**，不是改动。

全工程 0 个命名空间声明，移动不需要改任何 `using`，`CombatExecutor.cs` 一行不动。

### 为什么保留 `EnemyHitReceiver` 而不并入 `EnemyStats`

| 组件 | 职责 | 依赖 |
|---|---|---|
| `EnemyHitReceiver` | 敌人被命中的唯一入口；将来受击表现的落点 | `IHitReceiver` + `EnemyStats` |
| `EnemyStats` | 生命值的唯一写入者 | 无 |

不合并的理由是**变化原因不同**：扣血规则（抗性、减伤、护盾）与受击表现（闪白、硬直、击退）会各自演化。合进一个类后，加受击动画就要动属性组件。

代价是 `ReceiveHit` 目前只有一次转发，这是**已知并接受的空转**——它不是重复代码，是一个尚未长出内容的扩展点，且存在成本为零（场景已有 4 处组件，guid `d8bcb803…` 不变，就地改类即可）。

## 契约（冻结）

`HitContext` **签名与字段全部不变**，只是文件位置从 `Characters/Combat/HitContract.cs` 移到 `Hit/HitContract.cs`：

```csharp
public readonly struct HitContext
{
    public HitContext(Vector3 sourcePosition, Vector3 sourceForward, AttackForce force, float damage)

    public Vector3 SourcePosition { get; }
    public Vector3 SourceForward { get; }
    public AttackForce Force { get; }
    public float Damage { get; }
}

public interface IHitReceiver
{
    void ReceiveHit(HitContext context);
}
```

**冻结的理由**：`HitContext` 的构造有旧栈一处调用（`CombatExecutor.cs:127`）。改签名就要改旧栈，而旧栈确定不再开发。

## 各文件改动

| 文件 | 改动 |
|---|---|
| `Characters/Combat/HitContract.cs` → `Hit/HitContract.cs` | `git mv`，内容不变 |
| `Characters/Combat/CombatEffectSpawner.cs` → `Player/AttackSystem/CombatEffectSpawner.cs` | `git mv`，内容不变 |
| `Characters/Combat/HitReceiverBase.cs` | 删除 |
| `Characters/Combat/HitFXConfig.cs` | 删除 |
| `Characters/Combat/` 目录 | 删除（含 `.meta`） |
| `Characters/Enemy/EnemyHitReceiver.cs` | 改为 `: MonoBehaviour, IHitReceiver`；删 `HitFXList` / `HitFXPosition` 字段；删 `base.ReceiveHit` 调用 |
| `Characters/Enemy/EnemyStats.cs` | 不变 |
| `Characters/Enemy/Enemy.cs` | 不变 |
| `Characters/Enemy/Data/ScriptableObject/EnemySO.cs` | 不变 |
| `Weapons/Firearms/Projectile.cs` | `ResolveHit` 改为无条件播 `ImpactEffect` |
| 3 份 `*HitFXConfig.asset` | 删除（含 `.meta`） |
| `AGENTS.md` | 三处：模块边界（L44-45）、命名先例（L451）、目录树（L476） |

### `EnemyHitReceiver` 目标形态

```csharp
using UnityEngine;

// 敌人被命中的唯一入口：把命中事实转换成属性变化。
// 将来的受击动画、硬直、击退都落在这里，不进 EnemyStats。
public class EnemyHitReceiver : MonoBehaviour, IHitReceiver
{
    private EnemyStats stats;

    public void Initialize(EnemyStats enemyStats)
    {
        // 依赖由 Enemy 组合根注入，受击组件不依赖 EnemySO 或攻击执行器。
        stats = enemyStats;
    }

    public void ReceiveHit(HitContext context)
    {
        if (stats.IsDead)
        {
            return;
        }

        stats.TakeDamage(context.Damage);
    }
}
```

相对原版删掉三样：`HitFXList` / `HitFXPosition` 字段、`base.ReceiveHit` 调用、以及由此消失的**命中转身**。`Enemy.cs:18` 的 `HitReceiver.Initialize(Stats)` 不用改。

### `Projectile.ResolveHit` 目标形态

```csharp
    private void ResolveHit(RaycastHit hit)
    {
        // 命中点特效归弹药：打敌人和打环境都播，位置与朝向都取命中事实。
        if (ImpactEffect != null)
        {
            GameObject instance = Instantiate(ImpactEffect, hit.point, Quaternion.LookRotation(hit.normal));
            Destroy(instance, ImpactLifetime);
        }

        IHitReceiver receiver = hit.collider.GetComponentInParent<IHitReceiver>();
        if (receiver != null)
        {
            receiver.ReceiveHit(new HitContext(hit.point, direction, Force, Damage));
        }

        Destroy(gameObject);
    }
```

`HitContext` 的四个参数照原顺序传：`hit.point` 落到 `SourcePosition`（它本来就是这个意思），`direction` 落到 `SourceForward`，`Force` 与 `Damage` 不变。

## 场景与资产

- **场景零手改。** `EnemyHitReceiver.cs` 就地修改，guid `d8bcb803…` 不变，MechaSandbox 3 处与 SampleScene 1 处引用全部存活。
- 删掉 `HitFXList` / `HitFXPosition` 字段后，那 4 段序列化由 Unity 下次保存时自动丢弃。
- `HitPoint` / `HitPoints` 子节点本轮保留不删，将来做部位受击时复用。
- 3 份 `*HitFXConfig.asset` 与 `Characters/Combat/` 目录连同 `.meta` 一并删除。

## 遗留（明确不处理）

| 遗留 | 位置 | 说明 |
|---|---|---|
| `HitContext.Force` | `Hit/HitContract.cs` | 机娘栈传 `Medium`、旧栈传招式档位，**双方都不读** |
| `HitContext.SourcePosition` / `SourceForward` | 同上 | 唯一消费者 `HitReceiverBase` 已删 |
| `Projectile.Force` 字段 | `Projectile.cs:19` | 传进 `HitContext` 后无人读 |
| `ComboInteractionConfig.AttackForce` | `ComboConfig.cs:233` | 同上 |
| `AttackForce` enum | `Hit/HitContract.cs` | 三档定义，无消费者 |

这些尾巴不影响任何行为，旧栈整个推倒时会一并消失。留着比现在单独施术安全。

## 验证

1. `dotnet build Assembly-CSharp.csproj --no-restore` 与 `Assembly-CSharp-Editor.csproj` 各 0 error。
2. `CombatArchitectureTests`、`ProjectileTests`、`MechaArchitectureTests` 全绿。
3. 进 Play 打一发敌人：Console 出伤害日志，命中点出现弹着特效，**不出现**星星 / 跳跃 / 爱心占位特效，敌人**不转身**。
4. 打墙：同样出弹着特效，无伤害日志。
5. 连打 20 发后 Hierarchy 中无残留 `Hit blue projectile(Clone)`。
6. 同一次运行内 stop 并回读 `is_playing == false`。

## 需要同步更新的测试

| 测试 | 改动 |
|---|---|
| `HitContextContainsOnlyAttackerOwnedSignalData` | **不动**（契约冻结） |
| `HitReceiverBaseUsesHitContextContract` | 改名 `EnemyHitReceiverUsesHitContextContract`；目标类型换 `EnemyHitReceiver`；删两条 `HitFXPosition` 断言 |
| `SharedCombatTypesStayOutsidePlayerAttackSystem` | `HitContract.cs` 路径改 `Hit/`；三个已删文件移到「必须不存在」表 |
| `EnemyHitReceiverConvertsHitContextDamageToStats` | 删 `HitReceiverBase.IsAssignableFrom` 断言，保留伤害转发断言 |
| `SampleSceneUsesEnemyComposition` | 删 `HitReceiverBase.cs.meta` 的读取与断言 |
| `UndefinedAttackForceFailsValidation` | **不动**（`AttackForce` 保留） |
| `BuildValidInteraction` | **不动** |
