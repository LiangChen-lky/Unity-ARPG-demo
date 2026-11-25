# 机娘子弹系统实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 让机娘开火时真的射出一颗会飞的子弹：角色在动画的指定进度上扣扳机，武器（独立预制体）从自己的枪口把弹丸打向瞄准点，弹丸沿自己的轨迹飞行、命中第一个不是自己的东西、结算 `IHitReceiver` 并销毁；打中场景则只播命中特效后销毁。

**Architecture:** 三层单向依赖，没有环。**装备层** `Weapons/Firearms/` 提供 `IFirearm` 契约与 `Firearm` 实现；武器是独立预制体，运行时由 `MechaWeaponMount` 实例化并 `SetParent` 到角色骨骼上的空挂点；角色组合根只持有 `MechaWeaponMount`，不认识具体武器。**弹药层** 同一个 `Weapons/Firearms/` 里的 `Projectile` 自带全部弹道与伤害数据，命中后直接构造 `HitContext` 调 `IHitReceiver`。**触发**是角色到武器的一次直调：`MechaFireShootingState` 在 `NormalizedTime >= ShootTime` 时调 `Weapon.Fire(aimPoint)`，不开事件、不要总线。

**Tech Stack:** Unity 6000.5.3f1、C#、Animancer 8.2.2、Unity Physics（`Physics.SphereCastAll`）、NUnit EditMode、MCP for Unity

**前置状态：** `MechaFiringStateMachine`（Idling / Shooting，Animancer layer 1 + 上半身遮罩）、`MechaFiringAim`（Spine MultiAim + 左臂 TwoBoneIK）、锁定与软锁、准星全部就绪并已提交（`1114924` 为最后一笔）。**工程里没有任何射击判定、没有弹丸、没有武器系统**：`MechaFireShootingState.Enter` 只 `Layer.Play` 一个剪辑（`MechaFireShootingState.cs:11`），播完回 Idling（`:27`）。武器目录 `Assets/Scrips/Weapons/Swords/` 只有近战 `Sword` / `IWeaponController`。

---

## 关键决策

| 决策 | 取值 | 理由 |
|---|---|---|
| 武器形态 | **独立预制体 + 运行时实例化**，实例 `SetParent` 到骨骼挂点 | 场景里手工摆枪在多敌人 / 多队友规模下不可管理；父子化后跟随开销为 0，也不存在枪落后于手 |
| 角色与武器的契约 | `IFirearm { void Fire(Vector3 aimPoint); }`，角色**直调** | 否决事件总线：单发射者到单接收者的控制路径走事件，会把编译期依赖换成运行期隐式依赖，出错表现是静默不开枪。否决「枪订阅角色状态机事件」：枪的代码里会出现角色类型，换枪换角色互相牵制 |
| 开火节奏 | **调用方驱动**，武器不管间隔 | 武器内部计时会与动画剪辑形成两个时钟，两者不同步时子弹在动画没到位时出膛。谁扣扳机谁管节奏 |
| 武器数据载体 | 全部序列化在 `Firearm` 组件上，不建 `FirearmData` SO | 同一把枪被多个单位使用时共享的就是同一个预制体，SO 是重复层 |
| 挂点 | 模型里**同名空节点**，按字符串匹配 | `WeaponAttacking` 是旧栈（`Sword`）的名字、语义不同，改名 `WeaponSocket`。`Sword` 用 `fileID` 序列化引用，改名不影响它。否决组件方案：挂点只有一处，组件是空壳 |
| 弹丸数据 | **全部在弹丸预制体**，角色 SO 只加 `ShootTime` | 换一颗弹丸等于换一套弹道与伤害，角色侧零配置 |
| 命中过滤 | `SphereCastAll` 取最近，命中点 `transform.root == owner` 就跳过 | 否决 LayerMask：不给子弹配层，任何东西都挡子弹，敌人自己决定怎么反应、场景直接销毁，加新场景类型零改动 |
| 发射方向 | 起点是枪口，方向是 `(aimPoint - muzzle.position).normalized` | 唯一「打中你瞄的那个点」的方案。腰部被 `TwistLimits` 钳到界时枪口朝向与准星必然分叉，只有这条能保证命中 |
| 推进时钟 | `Update` + `Time.deltaTime`，每帧一次扫掠 | `FixedUpdate`（0.02 s）下 200 m/s 每步 4 m，50 Hz 跳动肉眼可见 |
| 判定实现 | `SphereCastAll` + 自排序，不挂 Collider | 挂 Collider 靠 `OnTriggerEnter` 必然穿模（单帧位移 3.33 m） |
| 对象池 | **不建**，`Instantiate` 收在 `Firearm` 与 `Projectile` 里 | 当前只有玩家能开枪（`Enemy.cs` 无任何武器或 AI 攻击逻辑），池服务的对象还不存在 |
| 本次范围 | 不做顿帧 / 音效 / 弹壳 / 后坐 / 连发 / 散射 / 蓄力 / 穿透 / 追踪 / 弹道下坠 | 五个环节（触发、方向、判定、销毁、结算）先串通；反馈介入会把「没掉血」和「掉血看不出」两类问题混在一起 |
| 配置错误怎么处理 | **只拦「自己不会暴露」的错**：`Muzzle` / `ProjectilePrefab` 为空、`WeaponPrefab` 为空、挂点找不到、有多个同名挂点。**不拦** `ShootTime` 越界（`[Range]` 已封口 + 越界必然表现为「打不出子弹」，一按扳机就暴露） | 本工程口径是「能自己暴露的错误不做防御」。空引用会在 `Instantiate` 处抛 `NullReferenceException`，但报错文本不指向配置项；而 `ShootTime` 越界时状态机会安静地一枪不发，直接可见 |

**与 grilling 结论的偏差（两处，均因写计划时发现新事实）：**

1. **编辑器工具不再需要「换模型后重挂武器」。** grilling Q6 定的是工具里补一次重挂，理由是「枪是骨骼子物体，换模型后旧骨骼销毁枪会跟着没」。写计划时确认：**武器只在运行时实例化，从来不是场景对象**，所以换模型时场景里根本没有枪可丢，下次 Play 由 `MechaPlayer.Start` 重新生成。因此 `CharacterModelSwitcher` 一行不改，`MechaWeaponMount.Remount` 保留为公开方法（Play 内手动重挂仍有价值），但不接进工具。

2. **命中特效不用 `MechaEffectConfig`，改成一个裸 `GameObject` + 生存期。** grilling Q14 表里写的是复用 `MechaEffectConfig`，但它 6 个字段里 `FollowAnchor` / `PositionOffset` / `EulerOffset` 对「打在命中点的瞬时特效」没有意义，复用等于一半字段被忽略。用户已明确特效后续自己加，那就给 `GameObject ImpactEffect` + `float ImpactLifetime` 两个字段。

**不做的事：** 不改近战 `Sword` / `IWeaponController`、不建 `WeaponSO` 的枪版本、不做敌人开枪、不给 `MechaPlayer` 加血量与 `IHitReceiver`（敌人打玩家是另一条待做链）、不改 `MechaArchitectureTests` 已有的五条护栏、不动遗留 `Player` 栈。

---

## 文件结构

```text
Assets/Scrips/
├── Characters/
│   ├── Combat/                              # 只留命中契约，不动
│   │   ├── HitContract.cs
│   │   ├── HitReceiverBase.cs
│   │   ├── CombatEffectSpawner.cs
│   │   └── HitFXConfig.cs
│   └── MechaPlayer/
│       ├── MechaPlayer.cs                     # 改：+WeaponMount 属性、解析、Start 调 Remount
│       ├── Data/States/Firing/MechaFiringData.cs               # 改：+ShootTime
│       ├── StateMachine/Firing/MechaFiringStateMachine.cs      # 改：+ShootTime 校验
│       ├── StateMachine/Firing/State/MechaFireShootingState.cs # 改：到点开火
│       ├── Utilities/Firing/MechaFiringAim.cs                 # 改：+public AimPoint
│       └── Utilities/Weapons/                 # 新建目录
│           └── MechaWeaponMount.cs            # 新建：找挂点、实例化、暴露 IFirearm
└── Weapons/
    ├── Data/ScriptableObject/                 # 不动（近战参数）
    ├── Swords/                                # 不动（近战）
    └── Firearms/                              # 新建：整个射击系统一个文件夹
        ├── IFirearm.cs                        # 新建：角色到武器的唯一契约
        ├── Firearm.cs                         # 新建：枪口、弹丸配置、Fire 实现
        └── Projectile.cs                      # 新建：弹道数据 + 推进 + 判定 + 结算

Assets/Tests/Editor/
    ProjectileTests.cs                         # 新建：判定三例
    MechaArchitectureTests.cs                  # 改：+两条护栏

Assets/Prefabs/Weapons/
    Firearm_Test.prefab                        # 新建（手工）
    Projectile_Test.prefab                     # 新建（手工）
```

> 预制体按源码目录镜像：`Weapons/` 平铺。出现第二把枪或多颗弹时一次性切成 `Weapons/Firearms/<武器族>/`（枪与自己的弹同目录），共用弹放 `Weapons/Firearms/Projectiles/`；不要边加边挪。

**职责边界：** `MechaWeaponMount` 只回答「枪挂在哪、从哪个预制体来」；`Firearm` 只回答「从哪打、打什么」；`Projectile` 只回答「怎么飞、打中谁、打完怎么结算」。三者互不引用对方的内部状态。

**为什么弹丸和枪同目录：** 它们是一个系统。`Projectile` 用 `HitContract` 只说明它「依赖」那份契约，不代表它「属于」`Characters/Combat`。`Weapons/Swords/` 与 `Weapons/Firearms/` 是兄弟分支——换一整套射击系统就是换 `Weapons/Firearms/` 一个目录。依赖方向是 `MechaPlayer → Weapons/Firearms → Characters/Combat`，单向无环。把 `HitContract` 提到顶层 `Combat/` 能让箭头更顺，但那要改 4 个源文件路径、6 处测试硬编码与多处 `AGENTS.md`，与本次能否打出子弹无关，单独开一笔治理。

---

## Task 1: `Projectile` 的判定纯函数（先写测试）

**Files:**
- Create: `Assets/Scrips/Weapons/Firearms/Projectile.cs`
- Test: `Assets/Tests/Editor/ProjectileTests.cs`

`TryFindHit` 是 static，测试可以直接调它，不需要实例化预制体、不需要进 Play。

- [x] **Step 1: 写失败测试**

新建 `Assets/Tests/Editor/ProjectileTests.cs`：

```csharp
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class ProjectileTests
{
    private readonly List<GameObject> spawned = new List<GameObject>();

    [TearDown]
    public void TearDown()
    {
        // EditMode 下必须 DestroyImmediate，Destroy 要等到下一帧，测试之间会互相污染。
        foreach (GameObject go in spawned)
        {
            Object.DestroyImmediate(go);
        }

        spawned.Clear();
    }

    [Test]
    public void ThinWallIsNotTunneledThrough()
    {
        // 墙放在 2.5 m：位于这一帧的位移区间（0 → 3.33 m）内，且只有 0.1 m 厚。
        GameObject wall = CreateBox(new Vector3(0f, 0f, 2.5f), new Vector3(5f, 5f, 0.1f));

        // 一帧位移 3.33 m（200 m/s × 1/60）远大于墙厚：碰撞体式判定必然穿过去。
        bool found = Projectile.TryFindHit(
            new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 3.33f), 0.02f, null, out RaycastHit hit);

        Assert.That(found, Is.True, "扫掠判定必须能抓到薄墙。");
        Assert.That(hit.collider.gameObject, Is.SameAs(wall));
    }

    [Test]
    public void ColliderUnderOwnerIsSkipped()
    {
        // owner 是一个 1 m 立方体，占 z ∈ [-0.5, 0.5]。
        GameObject owner = new GameObject("Owner");
        owner.transform.position = Vector3.zero;
        BoxCollider ownerCollider = owner.AddComponent<BoxCollider>();
        ownerCollider.size = new Vector3(1f, 1f, 1f);
        spawned.Add(owner);

        GameObject wall = CreateBox(new Vector3(0f, 0f, 5f), new Vector3(5f, 5f, 0.1f));

        // 起点在 owner 身后 3 m：先穿过 owner 自己，再撞墙。
        bool found = Projectile.TryFindHit(
            new Vector3(0f, 0f, -3f), new Vector3(0f, 0f, 10f), 0.02f, owner.transform, out RaycastHit hit);

        Assert.That(found, Is.True, "跳过 owner 后仍必须命中后面的墙。");
        Assert.That(hit.collider.gameObject, Is.SameAs(wall), "命中点必须落在 owner 之后的墙上。");
    }

    [Test]
    public void NearestHitWins()
    {
        GameObject near = CreateBox(new Vector3(0f, 0f, 3f), new Vector3(2f, 2f, 0.1f));
        CreateBox(new Vector3(0f, 0f, 7f), new Vector3(2f, 2f, 0.1f));

        // SphereCastAll 的返回顺序不保证，这条守的是自己排序而不是靠引擎顺序。
        bool found = Projectile.TryFindHit(
            new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 10f), 0.02f, null, out RaycastHit hit);

        Assert.That(found, Is.True);
        Assert.That(hit.collider.gameObject, Is.SameAs(near), "必须返回最近的命中。");
    }

    private GameObject CreateBox(Vector3 center, Vector3 size)
    {
        GameObject box = new GameObject("Box");
        box.transform.position = center;
        BoxCollider collider = box.AddComponent<BoxCollider>();
        collider.size = size;
        spawned.Add(box);

        // EditMode 里新建的 collider 要显式同步才会进物理查询。
        Physics.SyncTransforms();
        return box;
    }
}
```

- [x] **Step 2: 跑测试确认失败**

```powershell
dotnet build Assembly-CSharp-Editor.csproj --no-restore
```

期望：`CS0103: 名称"Projectile"在当前上下文中不存在`。

> 若 Unity 开着并已刷新工程，也可直接用 `run_tests`（`mode="EditMode"`、`test_names: ["ProjectileTests"]`），期望全部 FAIL（类不存在）。

- [x] **Step 3: 写最小实现**

新建 `Assets/Scrips/Weapons/Firearms/Projectile.cs`：

```csharp
using UnityEngine;

public class Projectile : MonoBehaviour
{
    // 沿线段找最近的、不属于 owner 的命中，供弹丸推进与测试共用。
    public static bool TryFindHit(
        Vector3 from, Vector3 to, float radius, Transform owner, out RaycastHit hit)
    {
        hit = default;

        Vector3 delta = to - from;
        float distance = delta.magnitude;

        // 零长线段没有方向，SphereCast 会报错。
        if (distance <= 0f)
        {
            return false;
        }

        RaycastHit[] candidates = Physics.SphereCastAll(
            from,
            radius,
            delta / distance,
            distance,
            Physics.AllLayers,
            QueryTriggerInteraction.Collide);

        float nearest = float.PositiveInfinity;

        foreach (RaycastHit candidate in candidates)
        {
            // 自己的胶囊、模型、HitPoints 都在同一个场景根下，一条规则全排掉。
            if (owner != null && (candidate.transform == owner || candidate.transform.IsChildOf(owner)))
            {
                continue;
            }

            if (candidate.distance >= nearest)
            {
                continue;
            }

            nearest = candidate.distance;
            hit = candidate;
        }

        return nearest < float.PositiveInfinity;
    }
}
```

- [x] **Step 4: 跑测试确认通过**

```powershell
dotnet build Assembly-CSharp-Editor.csproj --no-restore
```

两个程序集 0 error；`ProjectileTests` 3/3。

> 新增文件不在 `.csproj` 里会报假 `CS0246`，处理办法是回 Unity 触发刷新（`refresh_unity` 或焦点回到编辑器），不要手动改 `.csproj`（它不进提交）。

---

## Task 2: `Projectile` 的飞行与结算

**Files:**
- Modify: `Assets/Scrips/Weapons/Firearms/Projectile.cs`

- [x] **Step 1: 补字段**

在 `Projectile.cs` 的 `public class Projectile : MonoBehaviour` 之后、`TryFindHit` 之前插入：

```csharp
    [field: Tooltip("米/秒。")]
    [field: SerializeField] public float Speed { get; private set; } = 200f;

    [field: Tooltip("扫掠半径（米）：给浮点误差留的容错厚度，太小会偶发打空。")]
    [field: SerializeField] public float HitRadius { get; private set; } = 0.08f;

    [field: Tooltip("最大飞行距离（米），超出即销毁。")]
    [field: SerializeField] public float MaxDistance { get; private set; } = 60f;

    [field: Tooltip("兜底生存期（秒）：打不到任何东西的子弹必须自己消失。")]
    [field: SerializeField] public float Lifetime { get; private set; } = 2f;

    [field: SerializeField] public float Damage { get; private set; } = 10f;

    [field: SerializeField] public AttackForce Force { get; private set; } = AttackForce.Medium;

    [field: Tooltip("命中点瞬时特效；留空表示不打特效。")]
    [field: SerializeField] public GameObject ImpactEffect { get; private set; }

    [field: SerializeField] public float ImpactLifetime { get; private set; } = 2f;

    private Transform owner;
    private Vector3 direction;
    private Vector3 origin;

```

- [x] **Step 2: 补 `Initialize` 与 `Update`**

在 `TryFindHit` 方法之后（类内）追加：

```csharp
    // 由 Firearm 在实例化后立刻调用：方向与发射者由枪决定，弹道数据由本组件自己决定。
    public void Initialize(Vector3 fireDirection, Transform fireOwner)
    {
        if (fireDirection.sqrMagnitude < 1e-8f)
        {
            throw new System.ArgumentException("弹丸发射方向是零向量，无法确定弹道。", nameof(fireDirection));
        }

        direction = fireDirection.normalized;
        owner = fireOwner;
        origin = transform.position;
        transform.rotation = Quaternion.LookRotation(direction);

        Destroy(gameObject, Lifetime);
    }

    private void Update()
    {
        Vector3 next = transform.position + direction * (Speed * Time.deltaTime);

        if (TryFindHit(transform.position, next, HitRadius, owner, out RaycastHit hit))
        {
            ResolveHit(hit);
            return;
        }

        transform.position = next;

        if ((transform.position - origin).sqrMagnitude >= MaxDistance * MaxDistance)
        {
            Destroy(gameObject);
        }
    }

    private void ResolveHit(RaycastHit hit)
    {
        if (ImpactEffect != null)
        {
            GameObject instance = Instantiate(ImpactEffect, hit.point, Quaternion.LookRotation(hit.normal));
            Destroy(instance, ImpactLifetime);
        }

        // 打敌人：敌人自己决定扣血与受击表现；打场景：没有接收者，什么都不做。
        IHitReceiver receiver = hit.collider.GetComponentInParent<IHitReceiver>();
        if (receiver != null)
        {
            receiver.ReceiveHit(new HitContext(hit.point, direction, Force, Damage));
        }

        Destroy(gameObject);
    }
```

- [x] **Step 3: 编译并回归**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
dotnet build Assembly-CSharp-Editor.csproj --no-restore
```

期望两个程序集 0 error；`ProjectileTests` 仍 3/3。

- [x] **Step 4: 建弹丸预制体（手工，约 2 分钟）**

在 Unity 里：

1. `Assets/Prefabs/` 下新建目录 `Weapons`。
2. 新建空 GameObject，命名 `Projectile_Test`，加 `Projectile` 组件。
3. 字段保留默认（Speed 200 / HitRadius 0.08 / MaxDistance 60 / Lifetime 2 / Damage 10 / Force Medium）。
4. **不要**加 Collider、不要加 Rigidbody。
5. 底下挂一个球体子物体当占位外观（Scale 0.15，材质随意），或先留空。
6. 拖进 `Assets/Prefabs/Weapons/` 存成预制体，从场景里删掉临时对象。

- [x] **Step 5: 提交**

```bash
git add Assets/Scrips/Weapons/Firearms Assets/Tests/Editor/ProjectileTests.cs Assets/Prefabs/Weapons
git commit -m "子弹：弹丸本体与扫掠判定，命中跳过发射者"
```

---

## Task 3: `IFirearm` 与 `Firearm`

**Files:**
- Create: `Assets/Scrips/Weapons/Firearms/IFirearm.cs`
- Create: `Assets/Scrips/Weapons/Firearms/Firearm.cs`

- [x] **Step 1: 写契约**

新建 `Assets/Scrips/Weapons/Firearms/IFirearm.cs`：

```csharp
using UnityEngine;

// 角色与武器之间的唯一契约：角色决定什么时候开火，武器决定从哪打、打什么。
public interface IFirearm
{
    void Fire(Vector3 aimPoint);
}
```

- [x] **Step 2: 写实现**

新建 `Assets/Scrips/Weapons/Firearms/Firearm.cs`：

```csharp
using System;
using UnityEngine;

public class Firearm : MonoBehaviour, IFirearm
{
    [field: Tooltip("要挂到角色模型里同名的空节点上。")]
    [field: SerializeField] public string SocketName { get; private set; } = "WeaponSocket";

    [field: Tooltip("枪口：弹丸从这里出发。留空会直接抛异常。")]
    [field: SerializeField] public Transform Muzzle { get; private set; }

    [field: Tooltip("弹丸预制体：弹道与伤害都在它身上。")]
    [field: SerializeField] public Projectile ProjectilePrefab { get; private set; }

    // 瞄准点是要打的世界坐标，方向由枪口到它现算：腰部被限幅钳到界时，只有这样才能保证打中瞄的那个点。
    public void Fire(Vector3 aimPoint)
    {
        if (Muzzle == null)
        {
            throw new InvalidOperationException(nameof(Firearm) + " 没有指定 " + nameof(Muzzle) + "，子弹没有出发点。");
        }

        if (ProjectilePrefab == null)
        {
            throw new InvalidOperationException(nameof(Firearm) + " 没有指定 " + nameof(ProjectilePrefab) + "，开火打不出东西。");
        }

        Vector3 direction = aimPoint - Muzzle.position;

        if (direction.sqrMagnitude < 1e-6f)
        {
            throw new InvalidOperationException(
                "瞄准点与枪口重合（距离 < 1 mm），无法确定弹道：检查瞄准点是否落进了枪口里。");
        }

        Projectile projectile = Instantiate(ProjectilePrefab, Muzzle.position, Quaternion.LookRotation(direction));
        projectile.Initialize(direction, transform.root);
    }
}
```

`transform.root` 就是场景里的 `Player` 根（武器被父子化到模型骨骼上），弹丸据此跳过自己的胶囊、模型与 `HitPoints`。

> **为什么 `Muzzle` / `ProjectilePrefab` 的空检查要留：** 不检查也会在 `Instantiate` 处抛 `NullReferenceException`，但那段报错不告诉你缺的是哪个字段。这与 `ShootTime` 越界不同——后者一按扳机就表现为「打不出子弹」，直接可见，所以不做防御；前者表现为一堆引擎栈，需要人翻代码找原因。

- [x] **Step 3: 编译**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
```

期望 0 error。

- [x] **Step 4: 建武器预制体（手工，约 3 分钟）**

在 Unity 里：

1. `Assets/Prefabs/` 下新建目录 `Weapons`。
2. 新建空 GameObject，命名 `Firearm_Test`，加 `Firearm` 组件。
3. `SocketName` 保持 `WeaponSocket`。
4. 底下新建子物体 `Muzzle`（空节点，位置 `(0, 0, 0.3)`），把它拖进 `Muzzle` 字段。
5. `ProjectilePrefab` 拖 Task 2 建的 `Projectile_Test`。
6. 拖进 `Assets/Prefabs/Weapons/` 存成预制体，从场景里删掉临时对象。

---

## Task 4: `MechaWeaponMount`：找挂点、实例化、暴露武器

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaWeaponMount.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs`

> **为什么它在角色侧而不是 `Weapons/`：** 这个类在 `Awake` 里写 `GetComponent<MechaPlayer>()`，并用 `mecha.name` 拼报错文本——它认识的类型是机娘。而 `Weapons/` 当前的边界是「不认识任何角色」：`Sword` 与 `Firearm` 里出现的角色词全在注释里。把它放进 `Weapons/Firearms/`，`Weapons/` 就从「可被任何角色使用」退化成「只服务机娘」。同理，它与 `MechaEffectController`、`MechaLockOnDriver` 是同一类东西：都 `[RequireComponent(typeof(MechaPlayer))]`、都直接读 `mecha.XXX`，而这两个都在 `MechaPlayer/Utilities/` 下。

- [x] **Step 1: 写挂载组件**

新建 `Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaWeaponMount.cs`：

```csharp
using System;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(MechaPlayer))]
public class MechaWeaponMount : MonoBehaviour
{
    [field: Tooltip("角色要用的武器预制体；换它等于换枪。")]
    [field: SerializeField] public Firearm WeaponPrefab { get; private set; }

    private readonly Dictionary<string, Transform> sockets = new Dictionary<string, Transform>();

    private MechaPlayer mecha;
    private Firearm weapon;

    // 角色唯一的武器出口；未挂上时为 null。
    public IFirearm Weapon => weapon;

    private void Awake()
    {
        mecha = GetComponent<MechaPlayer>();
    }

    // 找挂点、实例化武器并父子化。换模型后可以再调一次重建。
    public void Remount()
    {
        if (WeaponPrefab == null)
        {
            throw new InvalidOperationException(
                nameof(MechaWeaponMount) + " 没有指定 " + nameof(WeaponPrefab) + "，角色不会有武器。");
        }

        CollectSockets();

        if (!sockets.TryGetValue(WeaponPrefab.SocketName, out Transform socket))
        {
            throw new InvalidOperationException(
                "武器要挂的节点 " + WeaponPrefab.SocketName + " 在 " + mecha.name + " 的模型里不存在。"
                + "请在角色预制体的右手腕下新建同名空节点。");
        }

        // Play 内可以再调一次重建，先把旧的清掉，避免枪叠成两把。
        if (weapon != null)
        {
            Destroy(weapon.gameObject);
        }

        weapon = Instantiate(WeaponPrefab, socket, false);
        weapon.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }

    private void CollectSockets()
    {
        sockets.Clear();

        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            // 只记录被武器声明过的名字：模型里成千上万个骨骼不该全进字典。
            if (child.name != WeaponPrefab.SocketName)
            {
                continue;
            }

            if (!sockets.TryAdd(child.name, child))
            {
                throw new InvalidOperationException(
                    "模型里有多个名为 " + child.name + " 的节点，无法判断枪该挂哪个。");
            }
        }
    }
}
```

- [x] **Step 2: 接进组合根**

`MechaPlayer.cs` 在 `LockOnDriver` 属性（`:35`）下方加：

```csharp
    public MechaWeaponMount WeaponMount { get; private set; }
```

`ResolveDependencies`（`:105` 的 `LockOnDriver` 检查之后）加：

```csharp
        WeaponMount = GetComponent<MechaWeaponMount>();
        if (WeaponMount == null)
        {
            throw new InvalidOperationException(
                nameof(MechaPlayer) + " 所在物体缺少 " + nameof(MechaWeaponMount) + "，武器不会生成。");
        }
```

`Start`（`:73` 的 `FiringStateMachine.BuildAim()` 之前）加：

```csharp
        WeaponMount.Remount();
```

- [x] **Step 3: 编译**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
```

期望 0 error。此步之后**进 Play 会抛异常**（`WeaponPrefab` 未绑定），属预期，Task 5 绑上恢复。

---

## Task 5: 场景接线（手工）

**Files:**
- Modify: `Assets/Scenes/MechaSandbox.unity`（通过 Inspector）
- Modify: `Assets/Prefabs/Characters/Players/*.prefab`（节点改名）

- [x] **Step 1: 给 `Player` 加挂载组件**

1. 打开 `Assets/Scenes/MechaSandbox.unity`。
2. 选 `Player` 根物体，`Add Component` 加 `MechaWeaponMount`。
3. `WeaponPrefab` 拖 `Assets/Prefabs/Weapons/Firearm_Test.prefab`。

- [x] **Step 2: 模型挂点改名**

在场景里展开 `Player` 下的洁塔薇模型实例，找到 `Right wrist/WeaponAttacking`（父链 `Right wrist ← Right elbow ← Right arm ← Right shoulder ← Chest ← Spine`，相对手腕位置 `(0, 0.202, 0)`），**改名为 `WeaponSocket`**。

改名必须落到预制体本体，否则下次换模型又变回去：

1. 对改名的节点点 Inspector 里的 `Apply`（或右键预制体实例 → `Prefab` → `Apply All`）。
2. 打开 `Assets/Prefabs/Characters/Players/洁塔薇_泛用式_破晓.prefab` 确认节点名已是 `WeaponSocket`。

同理给 `七实_无装甲.prefab`、`Y Bot.prefab` 改名（本次只用洁塔薇，另两个是为换模型准备）。

> `SampleScene` 里 `Sword.WeaponAttackingPosition` 是对这个 Transform 的 `fileID` 序列化引用，**改名不影响它**，不需要重绑。

- [x] **Step 3: 进 Play 验挂载**

进 Play，展开 `Player/洁塔薇_泛用式_破晓/.../Right wrist/WeaponSocket`，应出现 `Firearm_Test(Clone)` 且位置与 `WeaponSocket` 重合。Console 无异常。退出 Play。

---

## Task 6: `MechaFiringData.ShootTime`

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/States/Firing/MechaFiringData.cs:29`

- [x] **Step 1: 加字段**

`MechaFiringData.cs` 在 `HandTargetDistance`（`:29`）之后、类内收尾处加：

```csharp
    [field: Tooltip("开火剪辑的归一化进度：到这里才真正射出子弹，用来对齐抬枪动作。")]
    [field: Range(0f, 0.99f)]
    [field: SerializeField]
    public float ShootTime { get; private set; } = 0.35f;
```

`[Range]` 已经封住 Inspector 的输入区间，属性本身是 `private set`、外人改不到，所以**不加运行期校验**。真被写坏时的表现是「子弹永远不出膛」（`NormalizedTime < ShootTime` 恒成立）或「进状态当帧就出膛」，一按扳机就能发现——属于会自己暴露的错误，不做防御。

- [x] **Step 2: 编译**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
```

期望 0 error。

---

## Task 7: 瞄准点出口

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs:79`

- [x] **Step 1: 加只读属性**

`MechaFiringAim.cs` 在 `Update()` 收尾（`:79` 的 `}`）之后加：

```csharp
    // 开火与瞄准必须共用同一个瞄准点，否则腰部被限幅钳到界时枪口方向会与准星分叉。
    public Vector3 AimPoint => GetAimPoint(mecha.MainCameraTransform);
```

`GetAimPoint` 保持 `private`，签名不动。

- [x] **Step 2: 编译**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
```

期望 0 error。

---

## Task 8: 到点开火

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireShootingState.cs`

- [x] **Step 1: 加 `fired` 标记与 `Update`**

`MechaFireShootingState.cs` 改为：

```csharp
using Animancer;

public class MechaFireShootingState : MechaFireState
{
    private AnimancerState shootingState;
    private bool fired;

    public MechaFireShootingState(MechaFiringStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        fired = false;
        shootingState = Layer.Play(FiringData.Animation, FiringData.Animation.FadeDuration, FadeMode.FromStart);
        shootingState.Events(this).OnEnd = OnShootingEnded;
    }

    public override void Exit()
    {
        if (shootingState != null)
        {
            shootingState.Events(this).OnEnd = null;
            shootingState = null;
        }

        // 淡出层，避免上半身卡在剪辑末帧。
        Layer.StartFade(0f, FiringData.Animation.FadeDuration);
    }

    public override void Update()
    {
        base.Update();

        if (fired || shootingState == null)
        {
            return;
        }

        // 剪辑还没走到抬枪帧就不出膛，否则子弹早于动作。
        if (shootingState.NormalizedTime < FiringData.ShootTime)
        {
            return;
        }

        fired = true;
        StateMachine.MechaPlayer.WeaponMount.Weapon.Fire(StateMachine.FiringAim.AimPoint);
    }

    private void OnShootingEnded()
    {
        StateMachine.ChangeState(StateMachine.IdlingState);
    }
}
```

`base.Update()` 保持 `MechaFiringAim` 每帧更新，这是锁定目标时枪口跟手的前提。

- [x] **Step 2: 编译**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
dotnet build Assembly-CSharp-Editor.csproj --no-restore
```

期望两个程序集 0 error。

- [x] **Step 3: 回归已有护栏**

```powershell
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter MechaArchitectureTests -logFile -
```

期望机娘护栏全通过（`Projectile` 在 `Weapons/Firearms/` 下，不进机娘子树的 token 扫描）。

---

## Task 9: 架构护栏

**Files:**
- Modify: `Assets/Tests/Editor/MechaArchitectureTests.cs`

两条护栏，守的是「武器与弹丸的实现不许长回机娘子树」。

- [x] **Step 1: 加两条测试**

在 `CurveSamplerBeginAndStopArePaired` 之后、`FilesContaining` 之前插入：

```csharp
    [Test]
    public void MechaStackDoesNotSweepForHits()
    {
        // 判定属于弹丸（Weapons/Firearms）；机娘侧的命中只能通过 IHitReceiver 接收。
        Assert.That(FilesContaining("SphereCastAll"), Is.Empty);
    }

    [Test]
    public void MechaStackDoesNotConstructHitContext()
    {
        // 命中事实由攻击方（弹丸）构造，机娘状态机不许自己造一个假命中。
        Assert.That(FilesContaining("new HitContext"), Is.Empty);
    }
```

- [x] **Step 2: 跑测试**

```powershell
dotnet build Assembly-CSharp-Editor.csproj --no-restore
```

`MechaArchitectureTests` 全绿（原有 5 条 + 新增 2 条 = 7 条）。

---

## Task 10: 文档

**Files:**
- Modify: `AGENTS.md`

- [x] **Step 1: 补模块边界**

在 `AGENTS.md` 的 `## File Organization` 段之前插入一节：

```markdown
### Weapons and Projectiles

Weapons are **prefab assets, instantiated at runtime** — never scene objects. A
weapon prefab roots on a component implementing `IFirearm`; `MechaWeaponMount`
(required by `MechaPlayer`) finds the model's socket by name, instantiates the
prefab under it, and exposes `IFirearm` to the firing state. The mount is the
only bridge: nothing else in the mecha stack knows what a weapon is.

- **Character to weapon is a direct call, not an event.** `MechaFireShootingState`
  fires at `MechaFiringData.ShootTime` by calling
  `WeaponMount.Weapon.Fire(FiringAim.AimPoint)`. A single producer to single
  consumer control path stays a compile-time reference; an event bus here would
  turn "gun not wired" into "nothing happens, silently".
- **Socket convention:** every character prefab carries an empty node named
  `WeaponSocket` (under `Right wrist` for the mecha). `Firearm.SocketName`
  matches it by string; renames must be applied to the prefab, not just the scene
  instance.
- **Projectile data lives on the projectile prefab** (speed, sweep radius, range,
  damage, force, impact effect). A character's `MechaFiringData` carries only
  `ShootTime`; swapping ammunition is swapping a prefab reference.
- **Hit filtering is geometry, not layers.** `Projectile.TryFindHit` sweeps with
  `Physics.SphereCastAll`, takes the nearest hit, and skips anything whose
  transform is the shooter's scene root or a child of it. Any collider stops a
  bullet: enemies decide the reaction through `IHitReceiver`, props just die.
  Do not add a bullet layer mask.
```

- [x] **Step 2: 更新目录树**

把 `AGENTS.md` 目录树里的 `Weapons/` 一行展开成（`Projectile` 与枪同层，见「为什么弹丸和枪同目录」）：

```text
|   |-- Weapons/
|   |   |-- Data/                       # legacy melee parameters
|   |   |-- Swords/                     # legacy melee (untouched)
|   |   `-- Firearms/                   # IFirearm + Firearm + Projectile
```

- [x] **Step 3: 删掉过时表述**

`AGENTS.md` 的 `### Combat` 段现在写着 "Combat is wired to the legacy stack only" 与 "The mecha has no weapon, hit receiver, or lock-on integration yet"。锁定的前半句已经过期，把这两句改成：

```markdown
Combat's hit contract (`HitContract`) is shared infrastructure: the mecha's
projectiles resolve hits through `IHitReceiver` exactly like `CombatExecutor`
does. `CombatExecutor` itself is still constructed by the legacy
`PlayerMovementStateMachine` only. The mecha has no hit receiver or health of its
own yet, so bullets aimed at the player do nothing.
```

---

## Task 11: Play 验收

**Files:** 无（仅验证）

- [x] **Step 1: 打一发**

打开 `MechaSandbox` 进 Play，站在开阔地对着场景里的 `Enemy` 按左键。

期望：抬枪动作走到约 35% 时，一颗弹丸从右手枪口射出，沿准星方向飞行，命中敌人后消失，Console 出现 `Enemy 受到 10 点伤害，当前生命：…`（`EnemyStats.TakeDamage` 的日志）。

- [x] **Step 2: 打墙不报错**

对着地面或 `Cube` 开火。期望：弹丸命中后立刻消失，Console 无异常、无伤害日志。

- [x] **Step 3: 不打自己**

贴着墙、各种朝向各打一枪。期望**不会**出现「子弹刚出生就消失且没有命中任何东西」。若出现，检查 `Firearm.transform.root` 是否真的是 `Player`。

- [x] **Step 4: 锁定目标命中**

中键锁定 `Enemy`，转身到腰部限幅边缘（约 ±90°）再开火。期望弹丸仍飞向 `Enemy`，不是飞向准星之外。

- [x] **Step 5: 退出 Play 并回读**

必须 stop 并在同一次运行里确认 `is_playing=false`，否则结论无效。

---

## 遗留（本计划不解决，登记备查）

1. **玩家没有受击能力**：`MechaPlayer` 无 `IHitReceiver`、无血量，敌人未来开枪时打中玩家不会有任何效果。
2. **`TwistLimits (-90, 90)` 只覆盖左半圈**：`wantedTwist = aimYaw + 90` 的偏移下，腰部实际可转范围是 `[-180, 0]`，朝右侧目标时腰部会顶到界、全靠手臂 IK。属既有问题。
3. **`HandTargetDistance = 1` 超过臂长 0.411**：肘角恒 177.2°（近似直臂）。属既有问题。
4. **无对象池**：子弹量级到每秒几十发时再考虑，换池只改 `Firearm.Fire`。
5. **武器预制体只有 `Firearm_Test` 一个**，没有枪模型；`Muzzle` 是空节点。

---

## 自检

**Spec coverage（grilling Q1–Q14 全部落实）**

| 决策 | 落在 |
|---|---|
| Q1 实体弹丸 + 扫掠 | Task 1/2 `Projectile.TryFindHit` |
| Q2 `ShootTime` 发射时机（只加字段，不加运行期校验） | Task 6/8 |
| Q3 弹丸归 `Weapons/`（被 :80 的目录定稿推翻，预制体跟随源码） | Task 1/2 路径 |
| Q4 不建池、实例化收在一处 | `Firearm.Fire` 是唯一弹丸实例化点 |
| Q5 复用 `HitContext` | Task 2 `ResolveHit` |
| Q6 枪口在武器预制体 | Task 3 `Firearm.Muzzle` |
| Q7/Q22 `IFirearm` 契约、角色直调 | Task 3/4/8 |
| Q8 直线弹道 | Task 2 `direction` 由 `Initialize` 锁定 |
| Q9 `Update` 推进 | Task 2 `Update` |
| Q10 不配层、跳过 owner | Task 1 `TryFindHit` |
| Q11 射程 60 m + 首命中即销毁 + 命中特效 | Task 2 字段与 `ResolveHit` |
| Q12 起点枪口、方向指向瞄准点 | Task 3 `Fire` |
| Q13 `transform.root` 排除自己 | Task 3 `Initialize(direction, transform.root)` |
| Q14 `TryFindHit` 纯函数 + 三例测试 | Task 1 |
| 挂点字符串匹配 | Task 4 `CollectSockets` |
| 角色 SO 只加 `ShootTime` | Task 6 |
| 配置错误只拦「自己不会暴露」的错 | Task 3（`Firearm` 空引用）、Task 4（`WeaponPrefab` 空、挂点缺失、同名重复）；`ShootTime` 不校验 |

**Type consistency：** `Projectile.TryFindHit(Vector3, Vector3, float, Transform, out RaycastHit)` 在 Task 1 定义、Task 1 测试与 Task 2 `Update` 两处调用一致；`Projectile.Initialize(Vector3, Transform)` 在 Task 2 定义、Task 3 调用一致；`IFirearm.Fire(Vector3)` 在 Task 3 定义、Task 8 调用一致；`MechaWeaponMount.Weapon` 返回 `IFirearm`，Task 8 直接调 `.Fire` 成立；`Firearm.SocketName` 在 Task 3 定义、Task 4 的 `CollectSockets` / `Remount` 使用一致。

**Placeholder scan：** 无 TBD / TODO / 「类似 Task N」；每个代码步骤都给了完整代码；每个命令都给了期望输出。

