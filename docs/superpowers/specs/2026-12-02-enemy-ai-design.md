# 设计：敌人 AI 与机娘状态机复用

日期：2026-12-02（2026-12-04 复审定稿）
状态：已批准
范围：`Assets/Scrips/Characters/Enemy/`、`Assets/Scrips/Characters/MechaPlayer/`（宿主契约、输入上移、武器/导弹挂载去角色化、玩家受击）、`Assets/Scrips/Targeting/`、`Assets/Scrips/Weapons/`、`Assets/Tests/Editor/`
不范围：`Assets/Scrips/Characters/Player/`、遗留 `SampleScene.unity`（旧 `Enemy.cs` 原样保留）、NavMesh 寻路、复杂行为树/GOAP

## 1. 目标

机娘栈敌人 `MechaEnemy` 复用机娘的运动与射击状态机，以及同一套枪械与导弹挂载组件，不建第二套状态类或第二套挂载。敌人与机娘是同构战斗单位，区别只在意图来源与镜头表现。

## 2. 决策

| # | 结论 |
|---|---|
| A | 敌人使用 Animancer，通过复制 `Mecha.asset` 建立 `Enemy_Mecha.asset`（继承全部动画剪辑、烘焙停步曲线与 `UpperBodyMask`）后独立调参 |
| B | 保留轻量 `Enemy.cs` 给 `SampleScene` 遗留受击靶不动；新建 `MechaEnemy : MonoBehaviour, IMechaAgent` 作为机娘敌人组合根 |
| C | 敌人复用射击状态树；`MechaFiringAim` 留在 `MechaFiringStateMachine` 并改依赖 `IMechaAgent`（读 `AttackTargetPosition` 与 `Rigidbody.transform`），同时与相机和 `MechaPlayer` 解耦，敌我双方在 `Start()` 均调用 `FiringStateMachine.BuildAim()` |
| D | `Intent` 采集上移到宿主，`MechaReusableData` 改名 `MechaRuntimeData`；`WasFireHeld` 与 `FireEdge` 放在基类 `MechaFireState.HandleInput()` 统一维护 |
| E | 导弹不是第三棵状态树：请求电平进 `MechaIntent.Missile`，挂载由宿主 `Update` 显式调用 `Tick()` 消费边沿，消除脚本 `Update` 竞态 |
| F | `MechaWeaponMount` 与 `MechaMissileMount` 去掉 `MechaPlayer` 硬绑（依赖 `IMechaAgent`，导弹支持单/双巢可空配置），敌我共用，不建 `EnemyWeaponMount` / `EnemyMissileMount` |
| G | 敌我归属并入 `Targetable.Faction`（`HitFaction { None, Player, Hostile }`），同阵营不挡弹也不结算；玩家补 `Targetable`（`Chest` 推导锁点）与最小受击（`MechaStats` + `MechaHitReceiver`，`MaxHealth = 300`） |
| H | 机娘不做 prefab；`MechaEnemy` 做成 prefab，`MechaSandbox` 三个内联靶子替换为 prefab 实例 |
| I | `MechaEnemy.OnDied()` 执行 `Targetable.SetAvailable(false)` + `gameObject.SetActive(false)`，当帧停机失锁并消失，不影响场景根下在飞弹丸与导弹 |

## 3. 结构

```text
MechaPlayer / MechaEnemy（各自组合根，均实现 IMechaAgent）
 ├─ RuntimeData : MechaRuntimeData
 ├─ Thruster / CurveSampler
 ├─ MovementStateMachine ─┐
 ├─ FiringStateMachine  ─┼─ 都只依赖 IMechaAgent
 ├─ Animancer            ─┤
 ├─ MechaWeaponMount     ─┤
 └─ MechaMissileMount    ─┘（可选，由宿主 Update 显式调用 Tick）
```

### 3.1 `IMechaAgent`（最终 10 成员）

```csharp
public interface IMechaAgent
{
    MechaSO Data { get; }
    Rigidbody Rigidbody { get; }
    AnimancerComponent Animancer { get; }
    MechaThruster Thruster { get; }
    MechaCurveSampler CurveSampler { get; }
    MechaMovementStateMachine MovementStateMachine { get; }
    MechaRuntimeData RuntimeData { get; }
    Targetable AttackTarget { get; }
    IFirearm Weapon { get; }
    Vector3 AttackTargetPosition { get; }
}
```

### 3.2 `MechaRuntimeData`

```csharp
public class MechaRuntimeData
{
    public MechaIntent Intent { get; set; }
    public float HorizontalSpeed { get; set; }
    public MechaVerticalPolicy VerticalPolicy { get; set; } = MechaVerticalPolicy.GroundFloat;
    public float TargetRotationAngle { get; set; }
    public float DampedTargetRotationPassedTime { get; set; }
    public ref float DampedTargetRotationVelocity { get; }
    public bool WasThrottleHeld { get; set; }
    public bool WasFireHeld { get; set; }
    public MissileRequest WasMissile { get; set; }
    public Vector3 AttackTargetPosition { get; set; }
}
```

### 3.3 宿主单点时序

```csharp
// MechaPlayer.Update（MechaEnemy.Update 同构，仅把 intentReader 换成 brain，且无相机取值）
RuntimeData.Intent = IsDown ? default : intentReader.Read();
Targetable lockTarget = AttackTarget;
RuntimeData.AttackTargetPosition = lockTarget != null
    ? lockTarget.LockPoint.position
    : MainCameraTransform.position + MainCameraTransform.forward * Data.FiringData.AimDistance;

MovementStateMachine.HandleInput();
MovementStateMachine.Update();
FiringStateMachine.HandleInput();
FiringStateMachine.Update();
MissileMount?.Tick();
```

`MechaMovementStateMachine.IntentReader` 与 `MechaMovementState.ReadIntent()` 删除；`MechaFiringStateMachine` 保留 `MechaFiringAim` 并在 `MechaFireState.Update()` 中统一驱动（`StateMachine.FiringAim?.Update()`）。

### 3.4 射击树消费电平（基类更新边沿，待命态消费边沿）

```csharp
// MechaFireState
public virtual void HandleInput()
{
    bool fireHeld = Intent.FireHeld;
    FireEdge = fireHeld && !RuntimeData.WasFireHeld;
    RuntimeData.WasFireHeld = fireHeld;
}

// MechaFireIdlingState
public override void HandleInput()
{
    base.HandleInput();

    if (!FireEdge) return;
    if (StateMachine.Agent.MovementStateMachine.CurrentState is MechaDashState or MechaStoppingState) return;

    StateMachine.ChangeState(StateMachine.ShootingState);
}
```

所有射击子状态每帧都跑 `base.HandleInput()` 更新 `WasFireHeld`（避免射击期间松手再按吞输入），`using UnityEngine.InputSystem` 从射击树彻底消失。

## 4. 敌人（`MechaEnemy`）

### 4.1 目录

```text
Assets/Scrips/Characters/Enemy/
├── Enemy.cs                          # [保留不动] SampleScene 遗留受击靶
├── MechaEnemy.cs                     # [新建] 机娘敌人组合根，实现 IMechaAgent
├── EnemyStats.cs                     # 生命值与死亡广播（共用）
├── EnemyHitReceiver.cs               # 受击扣血与硬直计时 IsStaggered
├── Data/
│   └── ScriptableObject/EnemySO.cs   # 追击、感知与开火参数
├── Editor/
│   ├── EnemyPrefabGenerator.cs
│   └── EnemyPrefabGeneratorWindow.cs
└── Utilities/
    ├── Brain/
    │   ├── EnemyBrain.cs
    │   └── EnemyIntentSource.cs
    └── Perception/
        └── EnemyPerception.cs
```

### 4.2 决策层与执行层分离

```text
EnemyPerception ─┐
EnemyIntentSource┴─▶ EnemyBrain.Tick ──▶ RuntimeData.Intent ─┬─▶ MovementStateMachine
                                                              ├─▶ FiringStateMachine
                                                              └─▶ MechaMissileMount.Tick
```

约束：
- 决策层只写 `RuntimeData.Intent`，不碰 `Rigidbody` / `MoveRotation`；执行层不认识感知或 AI。
- `EnemyPerception.CanSee` 与 `MechaEnemy.AttackTargetPosition` 均优先瞄向 `AttackTarget.LockPoint.position`（玩家胸口），避免朝脚底 `y=0` 射击或微坡地面误挡视线。
- `EnemyBrain.Tick` 接收当前是否允许枪械开火（`canFire`）：当敌人刚跑进射程切入 `MechaStoppingState` 时，不提前触发并吞掉首枪冷却；导弹请求按 `MechaMissileMount.ReadySides` 产出（支持单侧、连发或双侧同时齐射，冷却归属 `MissileLauncher` 自身，不与玩家能力割裂）。

## 5. 敌人 Prefab 与生成工具

```text
Enemy_YBot.prefab
 ├─ Transform                    Layer 8 (Enemy)
 ├─ Rigidbody                    useGravity = false
 ├─ CapsuleCollider              由 MechaCapsuleSizing 派生
 ├─ AnimancerComponent
 ├─ MechaEnemy / EnemyStats / EnemyHitReceiver / Targetable (Hostile)
 ├─ MechaWeaponMount / MechaMissileMount（可选）
 ├─ MissileSocket_L / MissileSocket_R（挂在敌人根下，与机娘一致）
 └─ Y Bot                        模型 prefab 实例（禁止展开拍平骨骼）
     └─ RightHand/.../WeaponSocket（由 CharacterModelSwitcherSocketWriter 保证存在且对齐骨长）
```

- 武器挂点直接调用 `CharacterModelSwitcherSocketWriter.EnsureSocket(modelPrefab, socketName)`，遵守 `RightHand + hand.up` 口径且幂等（`Y Bot.prefab` 已有挂点时零改动）。
- `Targetable.lockPoint` 留空时由 `MechaEnemy.Awake` 按 `HumanBodyBones.Chest` 自动推导，与 `MechaPlayer` 同构。
- 生成器对临时根对象包 `try/finally DestroyImmediate`，并支持可选绑定 `MechaMissileMount`，重跑不丢失导弹配置。

## 6. 风险与约束

| 风险 | 处置 |
|---|---|
| 从空白新建 `Enemy_Mecha` 会缺剪辑、烘焙停步曲线与遮罩抛异常 | 强制通过复制 `Mecha.asset` 生成 `Enemy_Mecha.asset`，再覆盖速度与血量 |
| 改旧 `Enemy.cs` 会炸毁 `SampleScene` 遗留靶子与迁移测试 | 旧 `Enemy.cs` 零改动，机娘敌人独立为 `MechaEnemy.cs` |
| 敌人互射误伤（导弹 35 伤害清掉 3 血同伴） | Task 4 先于敌人开火落地：`Targetable.Faction` 过滤，同阵营不挡弹也不结算 |
| `MechaMissileMount` 独立 `Update` 与宿主抢帧序 | 改为 `public void Tick()`，由宿主 `Update` 在更新完 `Intent` 后显式调用 |
| 场景出现多个 `MechaMissileMount` 影响既有资产测试 | Task 11 同步将 `MissileAssetTests` 定位玩家双巢的查询限定到 `MechaPlayer` |
| prefab 生成使用 `Instantiate` 拍平 65 根骨骼 | 强制使用 `PrefabUtility.InstantiatePrefab` 并检查场景 diff 行数 |

## 7. 实施步骤（12 个 Task）

1. **Task 1（已完成 `7ff296c`）**：`MechaRuntimeData` 改名 + `MechaIntent` 扩充 `FireHeld` / `MissileRequest`。
2. **Task 2（已完成 `ea4e4dd`）**：新增 `IMechaAgent`，两棵状态机与状态类改经 `Agent` 访问宿主。
3. **Task 3**：输入采集上移、`IMechaAgent` 一步收敛为最终 10 成员、`MechaFiringAim` 改依赖 `IMechaAgent` 与相机解耦（留归射击状态机）、射击树电平化（`WasFireHeld` 归基类）、`MechaWeaponMount` 去角色化。
4. **Task 4**：`Targetable` 并入 `HitFaction`，弹丸与导弹跳过同阵营。
5. **Task 5**：新建 `MechaEnemy` 与 `EnemyIntentSource`，复制生成 `Enemy_Mecha.asset`，手工搭 `Enemy_YBot.prefab` 接入运动树与死亡消失。
6. **Task 6**：`EnemyPerception`、`EnemyBrain`、受击硬直、共用 `MechaWeaponMount` 接入开火。
7. **Task 7**：玩家接入 `Targetable`（`Player` 阵营、`Chest` 锁点）与 `MechaStats` / `MechaHitReceiver` 受击倒地，HUD 显示生命值。
8. **Task 8**：抽出 `MissileSocket`，`MechaMissileMount` 改依赖 `IMechaAgent`、支持单/双巢可空配置并改走显式 `Tick()`，同步更新 `MissileLauncherTests`。
9. **Task 9**：架构护栏扩展至 `Enemy` 目录与阵营契约，更新 `AGENTS.md`。
10. **Task 10**：实现 `EnemyPrefabGenerator`（含武器/导弹挂点与可选导弹挂载），将 `MechaSandbox` 三个内联靶子替换为 prefab 实例。
11. **Task 11**：`IMissileLauncher` / `MechaMissileMount` 暴露 `ReadySides`，`EnemyBrain` 按就绪侧产出导弹请求，`Enemy_YBot.prefab` 挂载单巢导弹，同步 `MissileAssetTests`。
12. **Task 12**：独立整理机娘栈注释风格并补注释护栏，验证零逻辑变更。

## 8. 验收标准

1. `MechaEnemy` 与 `MechaPlayer` 共用同一套运动/射击状态机与武器/导弹挂载，无第二套状态或挂载类。
2. `StateMachine/` 下 `grep MechaPlayer` 与 `StateMachine/Movement/` 下 `grep Camera` 均为空。
3. `StateMachine/Firing/` 与 `MechaMissileMount.cs` 下 `grep MechaActions|InputSystem` 为空。
4. `SampleScene` 与 `CombatArchitectureTests` 零回归。
5. 机娘移动、冲刺、飞行、开火、锁定与双巢导弹手感不变，可受伤倒地且倒地后导弹失锁。
6. 敌人能感知、追击、停下瞄准胸口开枪、按间隔齐射导弹、受击硬直、死亡消失，且敌群之间弹丸与导弹互不误伤。
7. `MechaSandbox` 敌人全部为 prefab 实例，无骨骼展开，换模型重跑生成器即可生效。

## 9. 不做的事

- 机娘 prefab 化（场景只有一个 Player，由 `CharacterModelSwitcher` 换模型）
- 敌人 NavMesh 寻路（开放平地直线追击足够）
- 复杂行为树 / utility / GOAP（决策层留在 `EnemyBrain`，第一版用优先级与双冷却）
- `MechaFiringAim` 手掌朝向骨骼推导（敌我共用 `MechaFiringAim` 现有的腰部 + 左臂 IK，手掌朝向推导留作独立后续任务）
- 修改 `Assets/Scrips/Characters/Player/`、`Enemy.cs` 或 `StateMachine.cs` 基类
