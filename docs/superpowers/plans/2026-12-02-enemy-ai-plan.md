# 敌人 AI 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 让机娘栈敌人 `MechaEnemy` 复用机娘的运动与射击状态机及同一套武器/导弹挂载，不建第二套状态或第二套挂载；保留旧 `Enemy.cs` 给 `SampleScene` 遗留受击靶不动，并补上多单位共存所需的敌我归属与玩家受击。

**Architecture:** 两棵状态机的宿主类型由具体类 `MechaPlayer` 改为接口 `IMechaAgent`（Task 3 一步收敛为最终 10 个成员）；运行时状态容器 `MechaReusableData` 改名 `MechaRuntimeData` 并归宿主持有；输入采集与目标点解析收归宿主，`MechaFiringAim` 改依赖 `IMechaAgent` 与相机解耦并留归射击状态机。`MechaEnemy` 实现同一接口，意图由 `EnemyBrain` 产出。

导弹**不是第三棵状态树**：发射器自持节拍，`MechaMissileMount` 依赖 `IMechaAgent`、支持单/双巢可空配置，由宿主 `Update` 显式调用 `Tick()` 消费边沿（消除脚本 `Update` 竞态）。敌我归属并入 `Targetable.Faction`（不新增组件），弹丸与导弹同阵营不挡弹也不结算，玩家与敌人共用同一条命中链与同一套枪械/导弹挂载。

**Tech Stack:** Unity 6000.5.3f1、C#、Animancer、Unity Input System、NUnit（EditMode）

**设计文档：** `docs/superpowers/specs/2026-12-02-enemy-ai-design.md`

---

## 文件结构

| 文件 | 职责 |
|---|---|
| `MechaPlayer/IMechaAgent.cs`（已建，Task 3 收口） | 状态机与武器/导弹挂载对宿主的全部要求（最终 10 成员） |
| `MechaPlayer/Data/MechaRuntimeData.cs`（由 MechaReusableData 改名） | 运动、射击与导弹共享的运行时状态 |
| `MechaPlayer/Utilities/Input/MechaIntent.cs`（已改） | 加 `FireHeld` 与 `Missile`（导弹请求电平） |
| `MechaPlayer/Utilities/Input/MechaInputReader.cs`（已改） | 读 `Fire` 与左右导弹电平 |
| `MechaPlayer/StateMachine/Movement/MechaMovementStateMachine.cs`（改） | 宿主改接口，删 `IntentReader` |
| `MechaPlayer/StateMachine/Firing/MechaFiringStateMachine.cs`（改） | 宿主改接口，消除 `BuildAim()` 强转 |
| `MechaPlayer/StateMachine/Firing/State/MechaFireState.cs`（改） | 基类统一维护 `WasFireHeld` 与 `FireEdge` |
| `MechaPlayer/StateMachine/Firing/State/MechaFireIdlingState.cs`（改） | 事件订阅改消费基类 `FireEdge` |
| `MechaPlayer/Utilities/Firing/MechaFiringAim.cs`（改） | 改依赖 `IMechaAgent`，消费 `AttackTargetPosition` 与相机解耦 |
| `MechaPlayer/MechaPlayer.cs`（改） | 实现接口、解析 `AttackTargetPosition`、显式调 `MissileMount?.Tick()` |
| `MechaPlayer/Utilities/Weapons/MechaWeaponMount.cs`（改） | 去掉 `MechaPlayer` 硬绑，玩家与敌人共用 |
| `MechaPlayer/Utilities/Weapons/MechaMissileMount.cs`（改） | 依赖 `IMechaAgent`、支持单/双巢可空、改走显式 `Tick()`，玩家与敌人共用 |
| `MechaPlayer/Combat/MechaStats.cs`（新建） | 玩家生命值与死亡广播 |
| `MechaPlayer/Combat/MechaHitReceiver.cs`（新建） | 玩家受击入口 |
| `Enemy/Enemy.cs`（保留不动） | `SampleScene` 遗留轻量受击靶，零改动 |
| `Enemy/MechaEnemy.cs`（新建） | 机娘栈敌人组合根，实现 `IMechaAgent` |
| `Enemy/EnemyHitReceiver.cs`（改） | 增加受击硬直计时 `IsStaggered` |
| `Enemy/Data/ScriptableObject/EnemySO.cs`（改） | 追击、感知、开火与导弹间隔参数 |
| `Enemy/Utilities/Brain/EnemyIntentSource.cs`（新建） | 水平追击方向与停止距离判定 |
| `Enemy/Utilities/Perception/EnemyPerception.cs`（新建） | 距离 + 视锥 + 瞄向胸口锁点的视线遮挡 |
| `Enemy/Utilities/Brain/EnemyBrain.cs`（新建） | 优先级决策与开火/导弹双冷却 |
| `Enemy/Editor/EnemyPrefabGenerator.cs`（新建） | 敌人 prefab 生成工具（复用右手挂点写入器，含导弹挂点与可选导弹挂载） |
| `Enemy/Editor/EnemyPrefabGeneratorWindow.cs`（新建） | 生成工具菜单窗口 |
| `Targeting/Targetable.cs`（改） | 加 `HitFaction` 枚举与 `faction` 字段，敌我归属唯一出处 |
| `Weapons/Firearms/Projectile.cs`（改） | `TryFindHit` 加阵营重载；同阵营不挡弹也不结算 |
| `Weapons/Missiles/Missile.cs`（改） | 缓存发射方阵营，调用新重载 |
| `Weapons/Missiles/MissileSocket.cs`（新建） | 导弹挂点查找唯一出处，玩家与敌人共用 |

所有代码示例都遵守全局注释规则：在方法内用一句话说明接下来的代码块做什么，保留正常的阅读分块；文件顶说明、字段与属性复述、方法前的大段描述都不写。设计依据留在 Markdown 中，不放进 C# 注释。

---
## Task 1: `MechaRuntimeData` 改名 + `FireHeld` + `Missile`

**Files:**
- Rename: `Assets/Scrips/Characters/MechaPlayer/Data/States/Movement/MechaReusableData.cs` → `Assets/Scrips/Characters/MechaPlayer/Data/MechaRuntimeData.cs`（连同 `.meta`）
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Input/MechaIntent.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Input/MechaInputReader.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/MechaMovementStateMachine.cs:9,34`
- Test: `Assets/Tests/Editor/MechaIntentTests.cs`

- [x] **Step 1: 写失败的测试**

在 `Assets/Tests/Editor/MechaIntentTests.cs` 末尾（`Resolve` 方法之前）加入：

```csharp
    [Test]
    public void Intent_CarriesFireHeldIndependentlyOfMove()
    {
        // 构造独立的移动与开火意图。
        MechaIntent intent = new MechaIntent(Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, true, MissileRequest.None);

        Assert.That(intent.FireHeld, Is.True);
        Assert.That(intent.Move, Is.EqualTo(Vector3.zero));
    }

    [Test]
    public void Intent_CarriesMissileRequestIndependentlyOfFire()
    {
        // 构造独立的导弹与开火意图。
        MechaIntent intent = new MechaIntent(
            Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.Right);

        Assert.That(intent.Missile, Is.EqualTo(MissileRequest.Right));
        Assert.That(intent.FireHeld, Is.False);
    }

    [Test]
    public void MissileRequest_ExpressesBothSides()
    {
        // 组合两侧的导弹请求。
        MechaIntent intent = new MechaIntent(
            Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false,
            MissileRequest.Left | MissileRequest.Right);

        Assert.That(intent.Missile.HasFlag(MissileRequest.Left), Is.True);
        Assert.That(intent.Missile.HasFlag(MissileRequest.Right), Is.True);
    }
```

- [x] **Step 2: 跑测试确认失败**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: FAIL，`CS1729 'MechaIntent' 不包含采用 6 个参数的构造函数`

- [x] **Step 3: `MechaIntent` 加 `FireHeld`**

`Assets/Scrips/Characters/MechaPlayer/Utilities/Input/MechaIntent.cs` 全文替换为：

```csharp
using System;
using UnityEngine;

public enum MoveGear
{
    Idle = 0,
    Walk = 1,
    Run = 2,
}

public enum VerticalIntent
{
    None = 0,
    Ascend = 1,
    Descend = 2,
}

[Flags]
public enum MissileRequest
{
    None = 0,
    Left = 1,
    Right = 2,
}

public readonly struct MechaIntent
{
    public Vector3 Move { get; }

    public MoveGear Gear { get; }

    public bool ThrottleHeld { get; }

    public VerticalIntent Vertical { get; }

    public bool FireHeld { get; }

    public MissileRequest Missile { get; }

    public MechaIntent(
        Vector3 move,
        MoveGear gear,
        bool throttleHeld,
        VerticalIntent vertical,
        bool fireHeld,
        MissileRequest missile)
    {
        Move = move;
        Gear = gear;
        ThrottleHeld = throttleHeld;
        Vertical = vertical;
        FireHeld = fireHeld;
        Missile = missile;
    }
}
```

- [x] **Step 4: `MechaInputReader` 读开火电平**

`MechaInputReader.Read()` 的 `return` 段改为：

```csharp
        // 组合本帧的移动与战斗意图。
        return new MechaIntent(
            ResolveWorldDirection(move),
            ResolveGear(move),
            mechaActions.Throttle.IsPressed(),
            ResolveVertical(),
            mechaActions.Fire.IsPressed(),
            ResolveMissile());
```

`MechaInputReader` 同时新增：

```csharp
    private MissileRequest ResolveMissile()
    {
        // 组合左右两侧的导弹请求。
        MissileRequest request = MissileRequest.None;

        if (mechaActions.MissileLeft.IsPressed())
        {
            request |= MissileRequest.Left;
        }

        if (mechaActions.MissileRight.IsPressed())
        {
            request |= MissileRequest.Right;
        }

        return request;
    }
```

- [x] **Step 5: 改名 `MechaReusableData` → `MechaRuntimeData`**

```bash
cd D:/data/code/Unity/Project/ARPG-mecha
git mv Assets/Scrips/Characters/MechaPlayer/Data/States/Movement/MechaReusableData.cs Assets/Scrips/Characters/MechaPlayer/Data/MechaRuntimeData.cs
git mv Assets/Scrips/Characters/MechaPlayer/Data/States/Movement/MechaReusableData.cs.meta Assets/Scrips/Characters/MechaPlayer/Data/MechaRuntimeData.cs.meta
```

文件内容替换为：

```csharp
public class MechaRuntimeData
{
    public MechaIntent Intent { get; set; }

    public float HorizontalSpeed { get; set; }

    public MechaVerticalPolicy VerticalPolicy { get; set; } = MechaVerticalPolicy.GroundFloat;

    public float TargetRotationAngle { get; set; }

    public float DampedTargetRotationPassedTime { get; set; }

    private float dampedTargetRotationVelocity;

    public ref float DampedTargetRotationVelocity => ref dampedTargetRotationVelocity;

    public bool WasThrottleHeld { get; set; }

    public bool WasFireHeld { get; set; }

    public MissileRequest WasMissile { get; set; }
}
```

- [x] **Step 6: 同步两处类型引用**

`MechaMovementStateMachine.cs`：
- 第 9 行 `public MechaReusableData ReusableData { get; }` → `public MechaRuntimeData ReusableData { get; }`
- 第 34 行 `ReusableData = new MechaReusableData();` → `ReusableData = new MechaRuntimeData();`

- [x] **Step 7: 跑测试确认通过**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: 0 error

Run Unity Test Runner（EditMode）：`MechaIntentTests`
Expected: 5 个用例全绿

- [x] **Step 8: 提交（`7ff296c`）**

```bash
git add -A
git commit -m "重构：MechaReusableData 改名 MechaRuntimeData 并加开火电平"
```

---
## Task 2: `IMechaAgent` + 状态机解耦

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/IMechaAgent.cs`
- Modify: `MechaMovementStateMachine.cs`（构造参数与属性）
- Modify: `MechaFiringStateMachine.cs`（构造参数与属性）
- Modify: `MechaPlayer.cs`（实现接口、持有 RuntimeData）
- Modify: 运动树与射击树的 `stateMachine.MechaPlayer.X` 访问路径
- Test: `Assets/Tests/Editor/MechaArchitectureTests.cs`

- [x] **Step 1: 写失败的测试**

在 `MechaArchitectureTests.cs` 末尾加入：

```csharp
    [Test]
    public void StateMachinesDependOnTheAgentContract()
    {
        // 扫描状态机中的具体宿主引用。
        Assert.That(
            FilesContainingUnder(MechaScriptRoot + "/StateMachine", "MechaPlayer MechaPlayer"),
            Is.Empty,
            "状态机不得以 MechaPlayer 作为属性或参数类型。");
    }
```

- [x] **Step 2: 跑测试确认失败**

Run Unity Test Runner（EditMode）：`MechaArchitectureTests.StateMachinesDependOnTheAgentContract`
Expected: FAIL，两个状态机文件命中

- [x] **Step 3: 建接口**

`Assets/Scrips/Characters/MechaPlayer/IMechaAgent.cs`：

```csharp
using Animancer;
using UnityEngine;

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
}
```

- [x] **Step 4: 运动状态机改接口**

`MechaMovementStateMachine.cs` 全文替换为：

```csharp
using System;

public class MechaMovementStateMachine : StateMachine
{
    public IMechaAgent Agent { get; }

    public MechaRuntimeData ReusableData => Agent.RuntimeData;

    public MechaIdlingState IdlingState { get; }
    public MechaWalkingState WalkingState { get; }
    public MechaRunningState RunningState { get; }
    public MechaWalkStoppingState WalkStoppingState { get; }
    public MechaRunStoppingState RunStoppingState { get; }
    public MechaFlightState FlightState { get; }
    public MechaFallingState FallingState { get; }
    public MechaLightLandingState LightLandingState { get; }
    public MechaHardLandingState HardLandingState { get; }
    public MechaDashState DashState { get; }
    public MechaSprintState SprintState { get; }
    public MechaManeuverStoppingState ManeuverStoppingState { get; }

    public IState CurrentState => currentState;

    public string CurrentStateName => currentState == null ? "-" : currentState.GetType().Name;

    public event Action<IState> StateEntered;

    public MechaMovementStateMachine(IMechaAgent agent)
    {
        Agent = agent;

        // 创建运动状态实例。
        IdlingState = new MechaIdlingState(this);
        WalkingState = new MechaWalkingState(this);
        RunningState = new MechaRunningState(this);
        WalkStoppingState = new MechaWalkStoppingState(this);
        RunStoppingState = new MechaRunStoppingState(this);
        FlightState = new MechaFlightState(this);
        FallingState = new MechaFallingState(this);
        LightLandingState = new MechaLightLandingState(this);
        HardLandingState = new MechaHardLandingState(this);
        DashState = new MechaDashState(this);
        SprintState = new MechaSprintState(this);
        ManeuverStoppingState = new MechaManeuverStoppingState(this);
    }

    public override void ChangeState(IState newState)
    {
        base.ChangeState(newState);

        // 广播本次进入的状态。
        if (newState != null)
        {
            StateEntered?.Invoke(newState);
        }
    }
}
```

> `IntentReader` 在 Task 3 删除；本步先保留它在 `MechaPlayer` 侧不动。

- [x] **Step 5: 射击状态机改接口**

`MechaFiringStateMachine.cs`：
- `public MechaPlayer MechaPlayer { get; }` → `public IMechaAgent Agent { get; }`
- `public MechaFiringStateMachine(MechaPlayer mecha)` → `public MechaFiringStateMachine(IMechaAgent agent)`
- 构造函数体内 `MechaPlayer = mecha;` → `Agent = agent;`
- 其余 `MechaPlayer.Animancer` → `Agent.Animancer`，`MechaPlayer.Data` → `Agent.Data`

- [x] **Step 6: 批量替换宿主引用**

```bash
cd D:/data/code/Unity/Project/ARPG-mecha
grep -rl 'stateMachine\.MechaPlayer\.' Assets/Scrips/Characters/MechaPlayer/StateMachine/ | xargs sed -i 's/stateMachine\.MechaPlayer\./stateMachine.Agent./g'
grep -rl 'StateMachine\.MechaPlayer\.' Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/ | xargs sed -i 's/StateMachine\.MechaPlayer\./StateMachine.Agent./g'
```

替换后核对：

```bash
grep -rn 'MechaPlayer\.' Assets/Scrips/Characters/MechaPlayer/StateMachine/ | grep -v 'MovementStateMachine'
```

Expected: 无输出（`MovementStateMachine` 是接口成员名，允许保留）

- [x] **Step 7: `MechaPlayer` 实现接口**

在 `MechaPlayer.cs`：
- 类声明 `public class MechaPlayer : MonoBehaviour` → `public class MechaPlayer : MonoBehaviour, IMechaAgent`
- 属性区加：

```csharp
    public MechaRuntimeData RuntimeData { get; private set; }

    public Targetable AttackTarget => LockOnDriver.LockOnController.CurrentTarget;
```

- `Awake()` 中 `CurveSampler = new MechaCurveSampler();` 之后加：

```csharp
        RuntimeData = new MechaRuntimeData();
```

- 其余成员（`Data` / `Rigidbody` / `Animancer` / `Thruster` / `CurveSampler` / `MovementStateMachine`）已满足接口。

- [x] **Step 8: 跑测试确认通过**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: 0 error

Run Unity Test Runner（EditMode）：`MechaArchitectureTests`
Expected: 全绿

- [ ] **Step 9: Play 验证机娘手感未变（启动与静止冒烟通过，手感待人工验证）**

进 Play 验证：走/跑/停/冲刺/飞行/落地手感一致；锁定后准星跟随正常。
退出 Play 并回读 `is_playing == false`。

- [x] **Step 10: 提交（`ea4e4dd`）**

> 历史记录注记：本 Task 落地提交 `ea4e4dd` 时，为保住 Task 3 之前的编译，接口暂留了 `Input`、`WeaponMount`、`IntentReader` 三个过渡属性及 `MechaFiringStateMachine.BuildAim()` 强转；全部过渡项由紧接的 Task 3 一步清理收口。

```bash
git commit -m "重构：两棵状态机改依赖 IMechaAgent，宿主持有运行时状态"
```

---
## Task 3: 输入上移 + 射击树与武器挂载彻底解耦

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/IMechaAgent.cs`（移除 3 个过渡属性，加入 `Weapon` 与 `AttackTargetPosition`，一步收敛为最终 10 成员）
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/MechaRuntimeData.cs`（加 `AttackTargetPosition`）
- Modify: `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs`（持有私有 `intentReader`，实现 `Weapon`/`AttackTargetPosition`，在 `Update` 解析瞄准点）
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/MechaMovementState.cs`（删 `ReadIntent`）
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/MechaMovementStateMachine.cs`（删 `IntentReader` 转发属性）
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/MechaFiringStateMachine.cs`（消除 `BuildAim()` 中的 `MechaPlayer` 强转）
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs`（改依赖 `IMechaAgent`，消费 `agent.AttackTargetPosition` 并与相机解耦）
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireState.cs`（基类计算 `FireEdge` 并维护 `WasFireHeld`，`Update` 改调 `FiringAim?.Update()`）
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireIdlingState.cs`（订阅改消费 `FireEdge`）
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireShootingState.cs`（改调 `Agent.Weapon?.Fire(Agent.AttackTargetPosition)`）
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaWeaponMount.cs`（去掉 `MechaPlayer` 硬绑，供玩家与敌人共用）
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Debug/MechaDebugHud.cs`（改读 `player.RuntimeData`）
- Modify: `Assets/Tests/Editor/MechaIntentTests.cs`（顺手修正第 84 行实参内错位注释）
- Test: `Assets/Tests/Editor/MechaArchitectureTests.cs`

- [x] **Step 1: 写失败的测试并强化宿主契约护栏**

在 `MechaArchitectureTests.cs` 中把 `StateMachinesDependOnTheAgentContract` 强化为禁止任何 `"MechaPlayer"` 出现，并在末尾追加两条护栏：

```csharp
    [Test]
    public void StateMachinesDependOnTheAgentContract()
    {
        // 扫描状态机子树中的具体玩家宿主引用。
        Assert.That(
            FilesContainingUnder(MechaScriptRoot + "/StateMachine", "MechaPlayer"),
            Is.Empty,
            "状态机子树不得引用具体宿主 MechaPlayer。");
    }

    [Test]
    public void FiringTreeDoesNotTouchInputActions()
    {
        // 扫描射击树中的输入动作依赖。
        Assert.That(
            FilesContainingUnder(MechaScriptRoot + "/StateMachine/Firing", "MechaActions"),
            Is.Empty);
        Assert.That(
            FilesContainingUnder(MechaScriptRoot + "/StateMachine/Firing", "InputSystem"),
            Is.Empty);
    }

    [Test]
    public void InputIsCollectedByTheCompositionRoot()
    {
        // 扫描状态机中的意图读取器引用。
        Assert.That(
            FilesContainingUnder(MechaScriptRoot + "/StateMachine", "IntentReader"),
            Is.Empty);
    }
```

- [x] **Step 2: 跑测试确认失败**

Run Unity Test Runner（EditMode）：上述三个用例
Expected: FAIL（`MechaFiringStateMachine` 命中 `MechaPlayer`，`MechaFireIdlingState` 命中 `MechaActions`/`InputSystem`，`MechaMovementStateMachine`/`MechaMovementState` 命中 `IntentReader`）

- [x] **Step 3: 收敛 `IMechaAgent` 与 `MechaRuntimeData`**

`Assets/Scrips/Characters/MechaPlayer/IMechaAgent.cs` 全文替换为最终 10 成员：

```csharp
using Animancer;
using UnityEngine;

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

`Assets/Scrips/Characters/MechaPlayer/Data/MechaRuntimeData.cs` 末尾新增属性：

```csharp
    public Vector3 AttackTargetPosition { get; set; }
```

- [x] **Step 4: 删运动树的意图生产**

`MechaMovementStateMachine.cs` 删除第 9 行的 `public MechaInputReader IntentReader => Agent.IntentReader;`。

`MechaMovementState.cs` 删除 `ReadIntent()` 方法（第 56-59 行），并将 `HandleInput()` 改为：

```csharp
    public virtual void HandleInput()
    {
        // 比较并记录油门电平。
        ThrottleEdge = stateMachine.ReusableData.Intent.ThrottleHeld
            && !stateMachine.ReusableData.WasThrottleHeld;
        stateMachine.ReusableData.WasThrottleHeld = stateMachine.ReusableData.Intent.ThrottleHeld;
    }
```

- [x] **Step 5: `MechaFiringAim` 改依赖 `IMechaAgent`、消除 `BuildAim()` 强转并改走基类电平边沿**

`MechaFiringStateMachine.cs` 将 `BuildAim()`（第 42-51 行）中的 `if (Agent is not MechaPlayer player)` 强转删除，直接构造：

```csharp
    public void BuildAim()
    {
        // 构建当前宿主的上半身瞄准约束。
        FiringAim = new MechaFiringAim(Agent, Agent.Animancer.Layers[LayerIndex]);
    }
```

`Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs`：
- 将 `private readonly MechaPlayer mecha;` 与构造函数参数 `MechaPlayer mecha` 改为 `IMechaAgent agent`；
- `CreateTarget` 改为 `targetObject.transform.SetParent(agent.Rigidbody.transform, false);`；
- `BuildRig` 传入 `agent.Animancer.Animator`，`CreateSpineConstraint` 读 `agent.Data.FiringData.AimAxis`；
- 删除 `AimPoint` 属性与 `GetAimPoint(Transform cameraTransform)` 方法；
- `Update()` 开头改为从 `agent.Rigidbody.transform` 与 `agent.AttackTargetPosition` 计算瞄准方向：

```csharp
        // 计算瞄准点相对角色朝向的偏角并钳制腰部扭角。
        Transform root = agent.Rigidbody.transform;
        Vector3 aimPoint = agent.AttackTargetPosition;
        Vector3 aimDirection = (aimPoint - root.position).normalized;
        Vector3 characterForward = root.forward;
        float aimYaw = Vector3.SignedAngle(characterForward, aimDirection, Vector3.up);

        unwrappedAimYaw += Mathf.DeltaAngle(unwrappedAimYaw, aimYaw);

        float wantedTwist = unwrappedAimYaw + 90f;
        appliedTwist = Mathf.Clamp(
            wantedTwist,
            agent.Data.FiringData.TwistLimits.x,
            agent.Data.FiringData.TwistLimits.y);

        Vector3 waistDirection = Quaternion.Euler(0f, appliedTwist - 90f, 0f) * characterForward;
        aimTarget.position = spine.position + waistDirection * agent.Data.FiringData.AimDistance;

        // 计算左臂 IK 目标与肘部提示位置。
        Vector3 handDirection = (aimPoint - leftUpperArm.position).normalized;
        handTarget.position = leftUpperArm.position + handDirection * agent.Data.FiringData.HandTargetDistance;
```

`MechaFireState.cs` 全文替换为：

```csharp
using Animancer;

public abstract class MechaFireState : IState
{
    protected readonly MechaFiringStateMachine StateMachine;

    protected MechaFireState(MechaFiringStateMachine stateMachine)
    {
        StateMachine = stateMachine;
    }

    protected MechaFiringData FiringData => StateMachine.Agent.Data.FiringData;

    protected AnimancerLayer Layer => StateMachine.Agent.Animancer.Layers[MechaFiringStateMachine.LayerIndex];

    protected MechaRuntimeData RuntimeData => StateMachine.Agent.RuntimeData;

    protected MechaIntent Intent => RuntimeData.Intent;

    protected bool FireEdge { get; private set; }

    public virtual void Enter() { }

    public virtual void Exit() { }

    public virtual void HandleInput()
    {
        // 比较并记录开火电平。
        bool fireHeld = Intent.FireHeld;
        FireEdge = fireHeld && !RuntimeData.WasFireHeld;
        RuntimeData.WasFireHeld = fireHeld;
    }

    public virtual void Update()
    {
        // 驱动上半身瞄准约束跟随开火层权重。
        StateMachine.FiringAim?.Update();
    }

    public virtual void PhysicsUpdate() { }
}
```

`MechaFireIdlingState.cs` 全文替换为：

```csharp
public class MechaFireIdlingState : MechaFireState
{
    public MechaFireIdlingState(MechaFiringStateMachine stateMachine) : base(stateMachine) { }

    public override void HandleInput()
    {
        base.HandleInput();

        if (!FireEdge)
        {
            return;
        }

        if (StateMachine.Agent.MovementStateMachine.CurrentState is MechaDashState or MechaStoppingState)
        {
            return;
        }

        // 切换到射击状态。
        StateMachine.ChangeState(StateMachine.ShootingState);
    }
}
```

`MechaFireShootingState.cs` 第 44-45 行改为：

```csharp
        // 在射击时机发射弹丸。
        fired = true;
        StateMachine.Agent.Weapon?.Fire(StateMachine.Agent.AttackTargetPosition);
```

- [x] **Step 6: `MechaWeaponMount` 去角色化与 `MechaPlayer` 组合根收口**

`MechaWeaponMount.cs`：
- 删除 `[RequireComponent(typeof(MechaPlayer))]`、`private MechaPlayer mecha;` 字段与 `Awake()` 方法；
- 第 38 行异常信息中的 `mecha.name` 改为 `name`（`MonoBehaviour.name` 即同一根对象名）。

`MechaPlayer.cs`：
- 将公开属性 `public MechaInputReader IntentReader { get; private set; }` 替换为私有字段，并加入两个新接口属性：

```csharp
    public IFirearm Weapon => WeaponMount.Weapon;

    public Vector3 AttackTargetPosition => RuntimeData.AttackTargetPosition;

    private MechaInputReader intentReader;
```

- `Awake()` 中 `IntentReader = new MechaInputReader(...)` 改为 `intentReader = new MechaInputReader(...)`。
- `Start()` 保持 `FiringStateMachine.BuildAim();` 不变。
- `Update()` 与 `FixedUpdate()` 改为：

```csharp
    private void Update()
    {
        // 采集本帧输入与瞄准点并推进两棵状态机。
        RuntimeData.Intent = intentReader.Read();
        Targetable lockTarget = AttackTarget;
        RuntimeData.AttackTargetPosition = lockTarget != null
            ? lockTarget.LockPoint.position
            : MainCameraTransform.position + MainCameraTransform.forward * Data.FiringData.AimDistance;

        MovementStateMachine.HandleInput();
        MovementStateMachine.Update();
        FiringStateMachine.HandleInput();
        FiringStateMachine.Update();
    }

    private void FixedUpdate()
    {
        // 状态机先提交本步候选，推力器最后统一落笔。
        MovementStateMachine.PhysicsUpdate();
        Thruster.PhysicsUpdate(RuntimeData.VerticalPolicy, RuntimeData.Intent.Vertical);
    }
```

- [x] **Step 7: HUD 改读路径并顺手归位 `MechaIntentTests` 注释**

`MechaDebugHud.cs` 三处：
- `player.MovementStateMachine.ReusableData.Intent` → `player.RuntimeData.Intent`
- `player.MovementStateMachine.ReusableData.HorizontalSpeed` → `player.RuntimeData.HorizontalSpeed`
- `player.MovementStateMachine.ReusableData.VerticalPolicy` → `player.RuntimeData.VerticalPolicy`

`MechaIntentTests.cs` 第 82-86 行将 `// 组合两侧的导弹请求。` 移到 `MechaIntent intent = new MechaIntent(` 上方。

- [x] **Step 8: 跑测试确认通过**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none`
Expected: 0 error

Run Unity Test Runner（EditMode）：`MechaArchitectureTests`、`MechaIntentTests`
Expected: 全绿

- [ ] **Step 9: Play 验证开火与瞄准节奏**

进 Play 验证：
1. 左键点一次 → 打一发，腰部与左臂 IK 正常跟随准星
2. 按住左键不放 → 只打一发（不连发）
3. 射击动作未完时松开再重新按下并按住 → 回待命后正常打出下一发（不吞输入）
4. Dash 中按左键 → 不开火；走/跑/飞中开火 → 正常

退出 Play 并回读 `is_playing == false`。

- [x] **Step 10: 提交（`b40f9f5`）**

```bash
git add Assets/Scrips/Characters/MechaPlayer/IMechaAgent.cs Assets/Scrips/Characters/MechaPlayer/Data/MechaRuntimeData.cs Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/MechaMovementStateMachine.cs Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/MechaMovementState.cs Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/MechaFiringStateMachine.cs Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireState.cs Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireIdlingState.cs Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireShootingState.cs Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaWeaponMount.cs Assets/Scrips/Characters/MechaPlayer/Utilities/Debug/MechaDebugHud.cs Assets/Tests/Editor/MechaArchitectureTests.cs Assets/Tests/Editor/MechaIntentTests.cs docs/superpowers/plans/2026-12-02-enemy-ai-plan.md
git diff --cached --check
git commit -m "重构：输入采集收归宿主，射击树、瞄准表现与武器挂载彻底解耦"
```

---
## Task 4: 命中阵营：同阵营不挡弹也不结算

**Files:**
- Modify: `Assets/Scrips/Targeting/Targetable.cs`
- Modify: `Assets/Scrips/Weapons/Firearms/Projectile.cs`
- Modify: `Assets/Scrips/Weapons/Missiles/Missile.cs`
- Test: `Assets/Tests/Editor/ProjectileTests.cs`
- Test: `Assets/Tests/Editor/MissileTests.cs`

> **为什么现在做**：敌人的枪与导弹都朝玩家飞，弹道会穿过另一个敌人。没有阵营时一发 `Missile.Damage = 35` 的导弹就能清掉身边的同伴（`EnemySO.MaxHealth = 3`），三个敌人会互相清场。
>
> **为什么不新增组件**：`Missile` 早已把 `Targetable` 当作制导锚点（`Initialize(Targetable target, …)`），它的实际语义是「可被瞄准与打击的战斗单位登记」，敌我归属属于同一抽象。阵营做成 `Targetable` 的字段，玩家与敌人本来就要挂它，接线成本为零。
>
> **为什么不改签名**：`Missile.Initialize` 在 `MissileTests.cs` 被调用约 45 次，改签名等于连带改 45 处。阵营可以从已有的 `owner` 参数推导——`Firearm` 与 `MissileLauncher` 传的都是 `transform.root`。

- [x] **Step 1: 写失败的测试**

在 `ProjectileTests.cs` 末尾（`CreateBox` 之前）加入：

```csharp
    [Test]
    public void SameFactionIsNeitherHitNorBlocking()
    {
        // 放置同阵营目标和后方障碍。
        GameObject friend = CreateBox(new Vector3(0f, 0f, 3f), new Vector3(2f, 2f, 0.1f));
        friend.AddComponent<Targetable>();
        GameObject wall = CreateBox(new Vector3(0f, 0f, 6f), new Vector3(5f, 5f, 0.1f));

        bool found = Projectile.TryFindHit(
            Vector3.zero, new Vector3(0f, 0f, 10f), 0.02f, null,
            HitFaction.Hostile, out RaycastHit hit);

        Assert.That(found, Is.True);
        Assert.That(hit.collider.gameObject, Is.SameAs(wall), "同阵营不阻挡，命中落在友军之后的墙上。");
    }

    [Test]
    public void DifferentFactionIsStillHit()
    {
        // 放置不同阵营目标。
        GameObject enemy = CreateBox(new Vector3(0f, 0f, 3f), new Vector3(2f, 2f, 0.1f));
        enemy.AddComponent<Targetable>();

        bool found = Projectile.TryFindHit(
            Vector3.zero, new Vector3(0f, 0f, 10f), 0.02f, null,
            HitFaction.Player, out RaycastHit hit);

        Assert.That(found, Is.True);
        Assert.That(hit.collider.gameObject, Is.SameAs(enemy));
    }

    [Test]
    public void UnmarkedObjectBlocksEveryFaction()
    {
        // 放置没有阵营的障碍物。
        GameObject wall = CreateBox(new Vector3(0f, 0f, 3f), new Vector3(2f, 2f, 0.1f));

        bool found = Projectile.TryFindHit(
            Vector3.zero, new Vector3(0f, 0f, 10f), 0.02f, null,
            HitFaction.Hostile, out RaycastHit hit);

        Assert.That(found, Is.True);
        Assert.That(hit.collider.gameObject, Is.SameAs(wall));
    }
```

在 `MissileTests.cs` 末尾（`#endregion` 与 `#region Helpers` 之间）加入：

```csharp
    [Test]
    public void SameFactionMissilePassesThroughFriendlyUnit()
    {
        // 创建同阵营发射者与目标。
        GameObject owner = new GameObject("Owner");
        owner.transform.position = new Vector3(0f, IsolationHeight, -1f);
        owner.AddComponent<Targetable>();
        spawned.Add(owner);

        CreateHitTarget(new Vector3(0f, IsolationHeight, 2f), out HitCounter friendHits);

        Missile missile = CreateMissile();
        missile.Initialize(null, owner.transform, Vector3.zero, Vector3.forward);

        // 推进导弹穿过同阵营目标。
        for (float elapsed = 0f; elapsed < 0.3f && missile != null; elapsed += 0.01f)
        {
            Advance(missile, 0.01f);
        }

        Assert.That(friendHits.HitCount, Is.EqualTo(0), "同阵营不该被结算伤害。");
        Assert.That(missile == null, Is.False, "友军也不该把导弹拦下来。");
    }
```

- [x] **Step 2: 跑测试确认失败**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: FAIL，`CS1501`（`TryFindHit` 没有 6 个参数的重载）+ `CS0246`（`HitFaction` 不存在）

- [x] **Step 3: 给 `Targetable` 加阵营**

`Assets/Scrips/Targeting/Targetable.cs` 全文替换为：

```csharp
using UnityEngine;

public enum HitFaction
{
    None = 0,
    Player = 1,
    Hostile = 2,
}

public class Targetable : MonoBehaviour
{
    [SerializeField] private HitFaction faction = HitFaction.Hostile;

    [SerializeField] private Transform lockPoint;

    private bool isAvailable = true;

    public HitFaction Faction => faction;

    public Transform LockPoint => lockPoint != null ? lockPoint : transform;

    public bool HasLockPoint => lockPoint != null;

    public void SetLockPoint(Transform point)
    {
        lockPoint = point;
    }

    public bool IsAvailable => isAvailable && isActiveAndEnabled;

    public void SetAvailable(bool available)
    {
        isAvailable = available;
    }
}
```

> `HitFaction` 与 `Targetable` 同文件：两者是同一个概念（一个可被打击单位的归属），拆两个文件只为对齐类名反而多一次跳转。

- [x] **Step 4: `Projectile` 在扫掠里跳过同阵营**

`Assets/Scrips/Weapons/Firearms/Projectile.cs`：

- 字段区加：

```csharp
    private HitFaction ownerFaction;
```

- `Initialize` 里 `owner = fireOwner;` 之后加：

```csharp
        ownerFaction = ResolveFaction(fireOwner);
```

- `Update` 的扫掠调用改为：

```csharp
        if (TryFindHit(transform.position, next, HitRadius, owner, ownerFaction, out RaycastHit hit))
```

- `TryFindHit` 全文替换为下面两个重载（旧签名保留并转发，测试与既有调用零改动）：

```csharp
    public static bool TryFindHit(
        Vector3 from, Vector3 to, float radius, Transform owner, out RaycastHit hit)
    {
        return TryFindHit(from, to, radius, owner, ResolveFaction(owner), out hit);
    }

    public static bool TryFindHit(
        Vector3 from, Vector3 to, float radius, Transform owner, HitFaction ownerFaction, out RaycastHit hit)
    {
        hit = default;

        // 计算扫掠方向与距离。
        Vector3 delta = to - from;
        float distance = delta.magnitude;

        if (distance <= 0f)
        {
            return false;
        }

        // 执行球形扫掠。
        RaycastHit[] candidates = Physics.SphereCastAll(
            from,
            radius,
            delta / distance,
            distance,
            Physics.AllLayers,
            QueryTriggerInteraction.Collide);

        float nearest = float.PositiveInfinity;

        // 筛选发射者与同阵营目标。
        foreach (RaycastHit candidate in candidates)
        {
            if (owner != null && (candidate.transform == owner || candidate.transform.IsChildOf(owner)))
            {
                continue;
            }

            // 跳过同阵营目标。
            if (ownerFaction != HitFaction.None && ResolveFaction(candidate.transform) == ownerFaction)
            {
                continue;
            }

            // 保留最近的有效命中。
            if (candidate.distance >= nearest)
            {
                continue;
            }

            nearest = candidate.distance;
            hit = candidate;
        }

        return nearest < float.PositiveInfinity;
    }

    public static HitFaction ResolveFaction(Transform target)
    {
        // 从目标层级读取阵营。
        if (target == null)
        {
            return HitFaction.None;
        }

        Targetable targetable = target.GetComponentInParent<Targetable>();
        return targetable != null ? targetable.Faction : HitFaction.None;
    }
```

> `ResolveFaction` 是 public：`Missile` 也要解析发射方阵营，重复写一遍等于把「阵营怎么读」变成两份。

- [x] **Step 5: `Missile` 用解析好的阵营**

`Assets/Scrips/Weapons/Missiles/Missile.cs`：

- 字段区（`private Transform fireOwner;` 之后）加：

```csharp
    private HitFaction fireFaction;
```

- `Initialize` 里 `this.fireOwner = fireOwner;` 之后加：

```csharp
        fireFaction = Projectile.ResolveFaction(fireOwner);
```

- `Advance` 的扫掠调用改为：

```csharp
        if (Projectile.TryFindHit(transform.position, next, HitRadius, fireOwner, fireFaction, out RaycastHit hit))
```

- [x] **Step 6: 接线确认（场景不改）**

三个内联敌人的 `Targetable` 缺省即 `Hostile`，**不需要任何操作**；玩家的 `Targetable` 在 Task 7 加，届时设为 `Player`。

此时敌人互炸已被修好：即使玩家还没有 `Targetable`，敌人打敌人也是同阵营跳过。

- [x] **Step 7: 跑测试确认通过**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: 0 error

Run Unity Test Runner（EditMode）：`ProjectileTests`、`MissileTests`
Expected: 新增 4 例全绿，既有用例（含 3 处 5 参 `TryFindHit` 直调）全部不变

- [x] **Step 8: 提交（`9e415bb`）**

```bash
git add Assets/Scrips/Targeting/Targetable.cs Assets/Scrips/Weapons/Firearms/Projectile.cs Assets/Scrips/Weapons/Missiles/Missile.cs Assets/Tests/Editor/ProjectileTests.cs Assets/Tests/Editor/MissileTests.cs docs/superpowers/plans/2026-12-02-enemy-ai-plan.md
git diff --cached --check
git commit -m "战斗：命中阵营并入 Targetable，同阵营不挡弹也不结算"
```

---
## Task 5: `MechaEnemy` 接入运动树与死亡停机

**Files:**
- Keep untouched: `Assets/Scrips/Characters/Enemy/Enemy.cs`（`SampleScene` 遗留受击靶保持零改动）
- Create: `Assets/Scrips/Characters/Enemy/MechaEnemy.cs`
- Modify: `Assets/Scrips/Characters/Enemy/Data/ScriptableObject/EnemySO.cs`
- Create: `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyIntentSource.cs`
- Create: `Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset`（由 `Mecha.asset` 复制生成）
- Create: `Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab`

> **为什么新建 `MechaEnemy` 而不改 `Enemy.cs`**：`SampleScene.unity` 与当前 `MechaSandbox.unity` 里的内联 `Enemy` 都没有 `Rigidbody`/`AnimancerComponent`，且 `<Data>k__BackingField` 绑的是 `EnemySO`。保留 `Enemy.cs` 不动，既保住 `SampleScene` 遗留栈与 `CombatArchitectureTests.SampleSceneUsesEnemyComposition` 零回归，也允许 `MechaSandbox` 在 Task 10 批量替换前新旧敌人安全并存。

- [x] **Step 1: 建追击意图源**

`Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyIntentSource.cs`：

```csharp
using UnityEngine;

public class EnemyIntentSource
{
    private readonly Transform self;
    private readonly float stopDistance;

    public EnemyIntentSource(Transform self, float stopDistance)
    {
        this.self = self;
        this.stopDistance = stopDistance;
    }

    public MechaIntent Read(Transform target)
    {
        if (target == null)
        {
            return new MechaIntent(Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
        }

        // 计算水平追击方向。
        Vector3 toTarget = target.position - self.position;
        toTarget.y = 0f;

        // 在停止距离内保持待机。
        if (toTarget.magnitude <= stopDistance)
        {
            return new MechaIntent(Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
        }

        return new MechaIntent(
            toTarget.normalized, MoveGear.Run, false, VerticalIntent.None, false, MissileRequest.None);
    }
}
```

- [x] **Step 2: `EnemySO` 加追击参数**

`Assets/Scrips/Characters/Enemy/Data/ScriptableObject/EnemySO.cs` 全文替换为：

```csharp
using UnityEngine;

[CreateAssetMenu(fileName = "Enemy", menuName = "Custom/Character/Enemy")]
public class EnemySO : ScriptableObject
{
    [field: SerializeField, Min(0.01f)] public float MaxHealth { get; private set; } = 3f;

    [field: Tooltip("进入该距离内停止追击。")]
    [field: SerializeField, Min(0f)] public float StopDistance { get; private set; } = 6f;
}
```

- [x] **Step 3: 新建 `MechaEnemy` 实现 `IMechaAgent`**

`Assets/Scrips/Characters/Enemy/MechaEnemy.cs`：

```csharp
using System;
using Animancer;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
[RequireComponent(typeof(AnimancerComponent))]
public class MechaEnemy : MonoBehaviour, IMechaAgent
{
    [field: Header("Data")]
    [field: SerializeField] public MechaSO Data { get; private set; }
    [field: SerializeField] public EnemySO EnemyData { get; private set; }

    [field: Header("Collision")]
    [field: SerializeField] public MechaGroundingData GroundingData { get; private set; } = new MechaGroundingData();

    [field: Header("Runtime Components")]
    [field: SerializeField] public EnemyStats Stats { get; private set; }
    [field: SerializeField] public EnemyHitReceiver HitReceiver { get; private set; }
    [field: SerializeField] public Targetable Targetable { get; private set; }

    [field: Tooltip("追击目标；留空则在 Awake 时按 Player tag 查找。")]
    [field: SerializeField] public Transform ChaseTarget { get; private set; }

    public Rigidbody Rigidbody { get; private set; }
    public AnimancerComponent Animancer { get; private set; }
    public MechaThruster Thruster { get; private set; }
    public MechaCurveSampler CurveSampler { get; private set; }
    public MechaMovementStateMachine MovementStateMachine { get; private set; }
    public MechaRuntimeData RuntimeData { get; private set; }
    public MechaWeaponMount WeaponMount { get; private set; }

    public Targetable AttackTarget { get; private set; }

    public IFirearm Weapon => WeaponMount != null ? WeaponMount.Weapon : null;

    public Vector3 AttackTargetPosition => RuntimeData.AttackTargetPosition;

    private EnemyIntentSource intentSource;

    private void Awake()
    {
        if (Data == null)
        {
            throw new InvalidOperationException(name + " 未指定 " + nameof(Data) + "，无法装配运动参数。");
        }

        if (EnemyData == null)
        {
            throw new InvalidOperationException(name + " 未指定 " + nameof(EnemyData) + "，无法读取敌人配置。");
        }

        Rigidbody = GetComponent<Rigidbody>();
        Animancer = GetComponent<AnimancerComponent>();
        WeaponMount = GetComponent<MechaWeaponMount>();

        // 按配置更新胶囊尺寸。
        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        MechaCapsuleSizing.Apply(capsule, GroundingData);

        Rigidbody.useGravity = false;

        // 创建运动组件与状态机。
        Thruster = new MechaThruster(
            Rigidbody,
            new MechaGrounding(capsule, Rigidbody, GroundingData),
            Data.VerticalData);
        CurveSampler = new MechaCurveSampler();
        RuntimeData = new MechaRuntimeData();
        MovementStateMachine = new MechaMovementStateMachine(this);

        intentSource = new EnemyIntentSource(transform, EnemyData.StopDistance);

        // 推导胸部锁定点并初始化受击组件。
        if (!Targetable.HasLockPoint && Animancer.Animator != null)
        {
            Targetable.SetLockPoint(Animancer.Animator.GetBoneTransform(HumanBodyBones.Chest));
        }

        Stats.Initialize(EnemyData.MaxHealth);
        HitReceiver.Initialize(Stats);
        Stats.Died += OnDied;

        // 解析追击目标与可锁定引用。
        if (ChaseTarget == null)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            ChaseTarget = player != null ? player.transform : null;
        }

        AttackTarget = ChaseTarget != null ? ChaseTarget.GetComponent<Targetable>() : null;
    }

    private void Start()
    {
        // 启动待机状态。
        MovementStateMachine.ChangeState(MovementStateMachine.IdlingState);
    }

    private void Update()
    {
        // 采样追击意图并推进运动状态机。
        RuntimeData.Intent = intentSource.Read(ChaseTarget);

        MovementStateMachine.HandleInput();
        MovementStateMachine.Update();
    }

    private void FixedUpdate()
    {
        // 先推进状态机再由推力器统一落笔速度。
        MovementStateMachine.PhysicsUpdate();
        Thruster.PhysicsUpdate(RuntimeData.VerticalPolicy, RuntimeData.Intent.Vertical);
    }

    private void OnDestroy()
    {
        // 退订死亡事件。
        if (Stats != null)
        {
            Stats.Died -= OnDied;
        }
    }

    private void OnDied()
    {
        // 关闭被锁定资格并停用敌人对象。
        Targetable.SetAvailable(false);
        gameObject.SetActive(false);
    }
}
```

- [x] **Step 4: 复制生成敌人的 `Enemy_Mecha.asset`**

**禁止从右键菜单新建空白 `MechaSO`**（空白资产缺少全部动画剪辑、离线烘焙的 `StopData` 曲线与 `FiringData.UpperBodyMask`，启动与停步都会直接抛 `InvalidOperationException`）。

复制 `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset` 到 `Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset`（`AssetDatabase.CopyAsset` 或编辑器 Ctrl+D 复制），在此基础上只改以下数值（保留所有 Clip、烘焙停步数据与 `UpperBodyMask`）：
- `RotationData.TargetRotationReachTime`：`0.15`
- `GroundedData.WalkData.Speed`：`2`
- `GroundedData.RunData.Speed`：`5`
- `AirborneData.AirSpeed`：`5`

- [x] **Step 5: 搭 `Enemy_YBot.prefab`**

在 `Assets/Prefabs/Characters/Enemies/` 下构建 `Enemy_YBot.prefab`：

1. 根对象 `Enemy_YBot`，Layer 设为 `Enemy`（8）
2. 加 `Rigidbody`，取消勾选 `useGravity`，勾选冻结 X/Z 旋转（`FreezeRotationX | FreezeRotationZ`，与机娘物理一致）
3. 加 `CapsuleCollider`、`AnimancerComponent`
4. 加 `EnemyStats`、`EnemyHitReceiver`、`Targetable`（`Faction` 保持默认 `Hostile`，`lockPoint` 留空由 `Awake` 按 `Chest` 自动推导）
5. 加 `MechaEnemy`，绑定 `Data = Enemy_Mecha`、`EnemyData = Enemy.asset`、`Stats` / `HitReceiver` / `Targetable` 指向本物体对应组件
6. 用 `PrefabUtility.InstantiatePrefab` 将 `Assets/Prefabs/Characters/Players/Y Bot.prefab` 作为子物体挂入（**禁止复制粘贴展开骨骼**；注：`Y Bot.prefab` 右手已自带 `WeaponSocket`，**不要**再在 `RightLowerArm` 下重复新建同名节点）
7. `AnimancerComponent._Animator` 指向 `Y Bot` 内的 `Animator`
8. `MechaEnemy.GroundingData`：`groundLayer = Environment (1<<6)`，`groundRayDistance = 2`，`defaultHeight = 1.8`，`defaultYCenter = 0.9`，`defaultRadius = 0.2`，`stepHeightPercentage = 0.25`，`groundReachForce = 25`
9. 在**根对象 `Enemy_YBot` 下**（而非 `Y Bot` 模型内，保持与机娘挂点层级一致）新建空节点 `MissileSocket_L` `(-0.35, 1.62, 0)` 与 `MissileSocket_R` `(0.35, 1.62, 0)`
10. 保存为 `Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab`

- [x] **Step 6: 场景放一个测试实例验证**

把 `Enemy_YBot.prefab` 拖进 `MechaSandbox`，位置 `(0, 0, 12)`（原有三个内联 `Enemy` 仍挂旧脚本，互不干扰）。

- [x] **Step 7: Play 验证**

进 Play 验证：
1. `Enemy_YBot` 朝机娘跑动，原有三个内联靶子零报错
2. 距离 ≤ 6 米时走 `RunStoppingState` 平滑停下并切回 `IdlingState`
3. 转向平滑无抖动，胶囊贴合模型
4. 将 `Enemy_YBot` 打死（3 血）→ 立即失锁并消失（`SetActive(false)`）

退出 Play，删除临时验证实例（或在 Task 10 统一替换），并回读 `is_playing == false`。

- [x] **Step 8: 提交（仅经明确授权后按文件点名暂存）**

```bash
git add Assets/Scrips/Characters/Enemy/MechaEnemy.cs Assets/Scrips/Characters/Enemy/MechaEnemy.cs.meta Assets/Scrips/Characters/Enemy/Data/ScriptableObject/EnemySO.cs Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyIntentSource.cs Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyIntentSource.cs.meta Assets/Scrips/Characters/Enemy/Utilities.meta Assets/Scrips/Characters/Enemy/Utilities/Brain.meta Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset.meta Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab.meta Assets/Prefabs/Characters/Enemies.meta docs/superpowers/plans/2026-12-02-enemy-ai-plan.md
git diff --cached --check
git commit -m "敌人：新增 MechaEnemy 组合根并接入机娘运动状态机"
```

---
## Task 6: 感知 + 决策 + 共用武器开火

**Files:**
- Create: `Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerception.cs`
- Create: `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs`
- Modify: `Assets/Scrips/Characters/Enemy/MechaEnemy.cs`（接 `EnemyPerception`、`EnemyBrain`、`FiringStateMachine` 与共用的 `MechaWeaponMount`）
- Modify: `Assets/Scrips/Characters/Enemy/EnemyHitReceiver.cs`（受击硬直）
- Modify: `Assets/Scrips/Characters/Enemy/Data/ScriptableObject/EnemySO.cs`（感知与开火参数）
- Modify: `Assets/ScriptableObjects/Characters/Enemy/Enemy.asset`（`ObstructionMask` 设为 `Environment`）
- Modify: `Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab`（挂 `MechaWeaponMount` 并指定 `Firearm_Test.prefab`）

> **不新建 `EnemyWeaponMount`**：Task 3 已将 `MechaWeaponMount` 去掉 `MechaPlayer` 硬绑，保留了空预制体抛错与重名挂点抛错，敌人直接挂载同一个组件。

- [x] **Step 1: 感知（视线瞄向胸口锁点，避免打向脚底地板）**

`Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerception.cs`：

```csharp
using UnityEngine;

public class EnemyPerception
{
    private readonly Transform self;
    private readonly LayerMask obstructionMask;
    private readonly float sightRange;
    private readonly float fieldOfView;

    public EnemyPerception(Transform self, LayerMask obstructionMask, float sightRange, float fieldOfView)
    {
        this.self = self;
        this.obstructionMask = obstructionMask;
        this.sightRange = sightRange;
        this.fieldOfView = fieldOfView;
    }

    public bool CanSee(Transform target, Vector3 targetAimPoint)
    {
        if (target == null)
        {
            return false;
        }

        // 计算观察点到目标瞄准点的距离。
        Vector3 eye = self.position + Vector3.up * 1.2f;
        Vector3 toTarget = targetAimPoint - eye;
        float distance = toTarget.magnitude;

        if (distance > sightRange)
        {
            return false;
        }

        // 检查水平视锥角。
        Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
        if (flatToTarget.sqrMagnitude > 0.25f)
        {
            float angle = Vector3.Angle(self.forward, flatToTarget);
            if (angle > fieldOfView * 0.5f)
            {
                return false;
            }
        }

        // 检查视线路径上的环境遮挡。
        return !Physics.Raycast(eye, toTarget / distance, distance, obstructionMask, QueryTriggerInteraction.Ignore);
    }
}
```

- [x] **Step 2: 决策层（门控未就绪时不提前吞开火冷却）**

`Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs`：

```csharp
using UnityEngine;

public class EnemyBrain
{
    private readonly EnemyPerception perception;
    private readonly EnemyIntentSource intentSource;
    private readonly float fireInterval;

    private float fireCooldown;

    public EnemyBrain(EnemyPerception perception, EnemyIntentSource intentSource, float fireInterval)
    {
        this.perception = perception;
        this.intentSource = intentSource;
        this.fireInterval = fireInterval;
    }

    public void Tick(
        Transform target,
        Vector3 targetAimPoint,
        MechaRuntimeData runtimeData,
        float deltaTime,
        bool canFire = true)
    {
        // 推进开火冷却。
        fireCooldown = Mathf.Max(fireCooldown - deltaTime, 0f);

        // 在不可见时清空意图。
        if (!perception.CanSee(target, targetAimPoint))
        {
            runtimeData.Intent = new MechaIntent(
                Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
            return;
        }

        MechaIntent move = intentSource.Read(target);
        bool inRange = move.Gear == MoveGear.Idle;
        bool shouldFire = inRange && canFire && fireCooldown <= 0f;

        // 组合移动与开火意图。
        runtimeData.Intent = new MechaIntent(
            inRange ? Vector3.zero : move.Move,
            inRange ? MoveGear.Idle : move.Gear,
            false,
            VerticalIntent.None,
            shouldFire,
            MissileRequest.None);

        // 记录本次开火冷却。
        if (shouldFire)
        {
            fireCooldown = fireInterval;
        }
    }
}
```

> 为什么传 `canFire`：敌人以 `Run` 追进 `StopDistance` 当帧，`RunningState` 会切入 `RunStoppingState`，而射击树在 `MechaStoppingState` 期间门控拒收开火边沿；`MechaEnemy` 传入 `MovementStateMachine.CurrentState is MechaIdlingState`（停稳后才允许触发枪械），保证首枪绝不被停步门控白吞。

- [x] **Step 3: 受击硬直**

`Assets/Scrips/Characters/Enemy/EnemyHitReceiver.cs` 全文替换为：

```csharp
using UnityEngine;

public class EnemyHitReceiver : MonoBehaviour, IHitReceiver
{
    [field: Tooltip("命中后禁止行动的秒数。")]
    [field: SerializeField, Min(0f)] public float StaggerDuration { get; private set; } = 0.2f;

    private EnemyStats stats;
    private float staggerRemaining;

    public bool IsStaggered => staggerRemaining > 0f;

    public void Initialize(EnemyStats enemyStats)
    {
        stats = enemyStats;
    }

    public void ReceiveHit(HitContext context)
    {
        if (stats.IsDead)
        {
            return;
        }

        // 结算伤害并刷新硬直计时。
        stats.TakeDamage(context.Damage);
        staggerRemaining = StaggerDuration;
    }

    private void Update()
    {
        // 推进硬直剩余时间。
        if (staggerRemaining > 0f)
        {
            staggerRemaining = Mathf.Max(staggerRemaining - Time.deltaTime, 0f);
        }
    }
}
```

- [x] **Step 4: `EnemySO` 与 `Enemy.asset` 配置感知及开火参数**

`EnemySO.cs` 在 `StopDistance` 之后追加：

```csharp
    [field: Header("Perception")]
    [field: SerializeField] public LayerMask ObstructionMask { get; private set; } = 1 << 6;
    [field: SerializeField, Min(0f)] public float SightRange { get; private set; } = 30f;
    [field: SerializeField, Range(0f, 360f)] public float FieldOfView { get; private set; } = 120f;

    [field: Header("Attack")]
    [field: SerializeField, Min(0.01f)] public float FireInterval { get; private set; } = 1.5f;
```

同步在 `Assets/ScriptableObjects/Characters/Enemy/Enemy.asset` 中确认 `ObstructionMask = 64`（Layer 6 `Environment`）。

- [x] **Step 5: `MechaEnemy` 接入感知、决策与射击树**

`MechaEnemy.cs`：
- 属性区补 `public MechaFiringStateMachine FiringStateMachine { get; private set; }`，字段区加 `private EnemyPerception perception;` 与 `private EnemyBrain brain;`。
- `Awake()` 中 `intentSource = ...` 之后加：

```csharp
        perception = new EnemyPerception(
            transform, EnemyData.ObstructionMask, EnemyData.SightRange, EnemyData.FieldOfView);
        brain = new EnemyBrain(perception, intentSource, EnemyData.FireInterval);
        FiringStateMachine = new MechaFiringStateMachine(this);
```

- `Start()` 改为：

```csharp
    private void Start()
    {
        // 挂载武器、构建上半身瞄准约束并启动两棵状态机。
        WeaponMount?.Remount();
        FiringStateMachine.BuildAim();
        MovementStateMachine.ChangeState(MovementStateMachine.IdlingState);
        FiringStateMachine.ChangeState(FiringStateMachine.IdlingState);
    }
```

- `Update()` 改为（优先瞄准 `AttackTarget.LockPoint.position`，无 `Targetable` 时退回目标胸口高度 `position + Vector3.up`）：

```csharp
    private void Update()
    {
        // 解析本帧对目标胸口的瞄准点。
        if (AttackTarget == null && ChaseTarget != null)
        {
            AttackTarget = ChaseTarget.GetComponent<Targetable>();
        }

        Vector3 aimPoint = AttackTarget != null
            ? AttackTarget.LockPoint.position
            : ChaseTarget != null
                ? ChaseTarget.position + Vector3.up
                : transform.position + transform.forward;
        RuntimeData.AttackTargetPosition = aimPoint;

        // 在硬直期间清空意图，否则运行决策。
        if (HitReceiver.IsStaggered)
        {
            RuntimeData.Intent = new MechaIntent(
                Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
        }
        else
        {
            bool canFire = MovementStateMachine.CurrentState is MechaIdlingState;
            brain.Tick(ChaseTarget, aimPoint, RuntimeData, Time.deltaTime, canFire);
        }

        // 按顺序推进运动与射击状态机。
        MovementStateMachine.HandleInput();
        MovementStateMachine.Update();
        FiringStateMachine.HandleInput();
        FiringStateMachine.Update();
    }
```

- [x] **Step 6: `Enemy_YBot.prefab` 挂载 `MechaWeaponMount`**

在 `Enemy_YBot.prefab` 根上添加 `MechaWeaponMount`，`WeaponPrefab` 指向 `Assets/Prefabs/Weapons/Firearm/Firearm_Test.prefab`（若工作树尚未提交该迁移路径则按实际存在的 `Firearm_Test.prefab` 路径绑定）。

- [x] **Step 7: Play 验证**

进 Play 验证：
1. 敌人进入 30 米且视锥内才开始追击
2. 跑到 ≤ 6 米停稳进入 `IdlingState` 后立即打出第一发（不吞首枪），之后每 1.5s 开火，弹道水平飞向机娘胸口而非脚底地板
3. 敌人被机娘子弹打中时有 0.2 秒硬直，打满 3 血消失

退出 Play 并回读 `is_playing == false`。

- [x] **Step 8: 提交（仅经明确授权后按文件点名暂存）**

```bash
git add Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerception.cs Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerception.cs.meta Assets/Scrips/Characters/Enemy/Utilities/Perception.meta Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs.meta Assets/Scrips/Characters/Enemy/MechaEnemy.cs Assets/Scrips/Characters/Enemy/EnemyHitReceiver.cs Assets/Scrips/Characters/Enemy/Data/ScriptableObject/EnemySO.cs Assets/ScriptableObjects/Characters/Enemy/Enemy.asset Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab docs/superpowers/plans/2026-12-02-enemy-ai-plan.md
git diff --cached --check
git commit -m "敌人：加入感知、优先级决策、硬直与共用武器开火"
```

---
## Task 7: 玩家 `Targetable` 与受击

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/Combat/MechaStats.cs`
- Create: `Assets/Scrips/Characters/MechaPlayer/Combat/MechaHitReceiver.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/ScriptableObject/MechaSO.cs`（加生命值）
- Modify: `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Debug/MechaDebugHud.cs`
- Modify: `Assets/Scenes/MechaSandbox.unity`（玩家根补组件）
- Test: `Assets/Tests/Editor/MechaCombatTests.cs`（新建）

> **为什么拆这一步**：敌人的导弹要打玩家，玩家必须先有一个 `Targetable` 当制导锚点；而 `Targetable` 只描述「能否被锁定」，不处理伤害。伤害是第二件事，放同一 Task 是因为两处改动都落在 `MechaPlayer` 的组合根，一起验一次 Play 即可。
>
> **锁定侧不受影响**：`TargetingService.CollectCandidates` 用 `targetLayerMask`（`Mecha.asset` 里是 256 = layer 8 Enemy），玩家根在 layer 0，所以玩家永远不会被自己锁定；敌人取 `Targetable` 是直接引用，不经 layer。

- [x] **Step 1: 写失败的测试**

新建 `Assets/Tests/Editor/MechaCombatTests.cs`：

```csharp
using NUnit.Framework;
using UnityEngine;

public class MechaCombatTests
{
    private GameObject root;

    [TearDown]
    public void TearDown()
    {
        if (root != null)
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void Stats_DeathBroadcastsExactlyOnce()
    {
        MechaStats stats = CreateStats(10f);
        int deaths = 0;
        stats.Died += () => deaths++;

        // 连续结算致死与后续伤害。
        stats.TakeDamage(10f);
        stats.TakeDamage(5f);

        Assert.That(stats.IsDead, Is.True);
        Assert.That(stats.CurrentHealth, Is.EqualTo(0f));
        Assert.That(deaths, Is.EqualTo(1));
    }

    [Test]
    public void HitReceiver_ForwardsDamageToStats()
    {
        MechaStats stats = CreateStats(100f);
        MechaHitReceiver receiver = root.AddComponent<MechaHitReceiver>();
        receiver.Initialize(stats);

        // 转发命中中的伤害。
        receiver.ReceiveHit(new HitContext(Vector3.zero, Vector3.forward, AttackForce.Medium, 35f));

        Assert.That(stats.CurrentHealth, Is.EqualTo(65f));
    }

    private MechaStats CreateStats(float maxHealth)
    {
        // 创建带属性的机娘对象。
        root = new GameObject("Mecha");
        MechaStats stats = root.AddComponent<MechaStats>();
        stats.Initialize(maxHealth);
        return stats;
    }
}
```

- [x] **Step 2: 跑测试确认失败**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: FAIL，`CS0246`（`MechaStats` / `MechaHitReceiver` 不存在）

- [x] **Step 3: 属性组件**

`Assets/Scrips/Characters/MechaPlayer/Combat/MechaStats.cs`：

```csharp
using System;
using UnityEngine;

public class MechaStats : MonoBehaviour
{
    public event Action Died;

    public float MaxHealth { get; private set; }
    public float CurrentHealth { get; private set; }
    public bool IsDead => CurrentHealth <= 0f;

    public void Initialize(float maxHealth)
    {
        if (maxHealth <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(maxHealth), "最大生命值必须大于 0。");
        }

        // 初始化生命值。
        MaxHealth = maxHealth;
        CurrentHealth = maxHealth;
    }

    public void TakeDamage(float damage)
    {
        if (damage < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(damage), "伤害不能为负数。");
        }

        if (IsDead)
        {
            return;
        }

        // 结算伤害并广播死亡。
        CurrentHealth = Mathf.Max(CurrentHealth - damage, 0f);

        if (IsDead)
        {
            Died?.Invoke();
        }
    }
}
```

- [x] **Step 4: 受击入口**

`Assets/Scrips/Characters/MechaPlayer/Combat/MechaHitReceiver.cs`：

```csharp
using UnityEngine;

public class MechaHitReceiver : MonoBehaviour, IHitReceiver
{
    private MechaStats stats;

    public void Initialize(MechaStats mechaStats)
    {
        stats = mechaStats;
    }

    public void ReceiveHit(HitContext context)
    {
        // 将命中转为属性伤害。
        if (stats.IsDead)
        {
            return;
        }

        stats.TakeDamage(context.Damage);
    }
}
```

- [x] **Step 5: `MechaSO` 加生命值**

`MechaSO.cs` 字段区追加（放 `FiringData` 之后）：

```csharp
    [field: Header("Health")]
    [field: SerializeField, Min(1f)] public float MaxHealth { get; private set; } = 300f;
```

> 数值依据：导弹 `Damage = 35` × 整舱 6 发 = 210，300 血一套齐射掉 70%，有压迫感但不会秒；低于 250 会被一套齐射直接打死。

- [x] **Step 6: `MechaPlayer` 装配与倒地**

`MechaPlayer.cs` 属性区加：

```csharp
    public MechaStats Stats { get; private set; }

    public MechaHitReceiver HitReceiver { get; private set; }

    public Targetable Targetable { get; private set; }

    public bool IsDown { get; private set; }
```

`ResolveDependencies` 末尾加：

```csharp
        // 解析战斗组件依赖。
        Targetable = GetComponent<Targetable>();
        if (Targetable == null)
        {
            throw new InvalidOperationException(
                nameof(MechaPlayer) + " 所在物体缺少 " + nameof(Targetable) + "，敌人无法瞄准或制导它。");
        }

        Stats = GetComponent<MechaStats>();
        if (Stats == null)
        {
            throw new InvalidOperationException(
                nameof(MechaPlayer) + " 所在物体缺少 " + nameof(MechaStats) + "，玩家不会受伤。");
        }

        HitReceiver = GetComponent<MechaHitReceiver>();
        if (HitReceiver == null)
        {
            throw new InvalidOperationException(
                nameof(MechaPlayer) + " 所在物体缺少 " + nameof(MechaHitReceiver) + "，命中不会被结算。");
        }
```

`Awake` 里 `ResolveDependencies();` 之后加：

```csharp
        // 推导胸部锁定点。
        if (!Targetable.HasLockPoint && Animancer.Animator != null)
        {
            Targetable.SetLockPoint(Animancer.Animator.GetBoneTransform(HumanBodyBones.Chest));
        }

        // 初始化属性并订阅死亡。
        Stats.Initialize(Data.MaxHealth);
        HitReceiver.Initialize(Stats);
        Stats.Died += OnDown;
```

`Update` 第一行改为：

```csharp
        // 在倒地后清空输入意图。
        RuntimeData.Intent = IsDown ? default : intentReader.Read();
```

新增 `OnDestroy` 退订（`MechaPlayer` 原本没有这个方法，与 `Awake` 的订阅配对）：

```csharp
    private void OnDestroy()
    {
        // 退订死亡事件。
        Stats.Died -= OnDown;
    }
```

新增：

```csharp
    private void OnDown()
    {
        // 关闭运动、射击和锁定。
        IsDown = true;

        MovementStateMachine.ChangeState(MovementStateMachine.IdlingState);
        FiringStateMachine.ChangeState(FiringStateMachine.IdlingState);
        Targetable.SetAvailable(false);
    }
```

- [x] **Step 7: 场景接线**

Unity 里选中 `Player`（层 0），加 `Targetable`、`MechaStats`、`MechaHitReceiver`：
- `Targetable.Faction` = **Player**（缺省 Hostile，不改就会被自己人当敌人）
- `Targetable.lockPoint` 留空，由 `Awake` 按 Chest 推导

- [x] **Step 8: HUD 加血量**

`MechaDebugHud.BuildText` 最后一行改为：

```csharp
            // 拼接状态与生命值显示。
            + "状态     : " + player.MovementStateMachine.CurrentStateName + "\n"
            + "生命     : " + player.Stats.CurrentHealth.ToString("0") + "/" + player.Stats.MaxHealth.ToString("0")
            + (player.IsDown ? "（倒地）" : "");
```

- [x] **Step 9: 跑测试与 Play 验证**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none`
Expected: 0 error；`MechaCombatTests` 全绿

进 Play 验证：
1. 被敌人子弹命中 → HUD 血量 −10
2. 被导弹命中 → 血量 −35
3. 血量归零 → HUD 显示「倒地」，运动回待命，输入无效
4. 倒地后敌人的导弹不再追踪（`Targetable.IsAvailable` = false → 导弹冻结最后位置）

退出 Play 并回读 `is_playing == false`。

- [x] **Step 10: 提交（仅经明确授权后按文件点名暂存）**

```bash
git add Assets/Scrips/Characters/MechaPlayer/Combat/MechaStats.cs Assets/Scrips/Characters/MechaPlayer/Combat/MechaStats.cs.meta Assets/Scrips/Characters/MechaPlayer/Combat/MechaHitReceiver.cs Assets/Scrips/Characters/MechaPlayer/Combat/MechaHitReceiver.cs.meta Assets/Scrips/Characters/MechaPlayer/Combat.meta Assets/Scrips/Characters/MechaPlayer/Data/ScriptableObject/MechaSO.cs Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs Assets/Scrips/Characters/MechaPlayer/Utilities/Debug/MechaDebugHud.cs Assets/Scenes/MechaSandbox.unity Assets/Tests/Editor/MechaCombatTests.cs Assets/Tests/Editor/MechaCombatTests.cs.meta docs/superpowers/plans/2026-12-02-enemy-ai-plan.md
git diff --cached --check
git commit -m "玩家：接入 Targetable 与受击，倒地后关闭运动输入与制导锚点"
```

---
## Task 8: 导弹意图上移，挂载去角色化并改为显式 `Tick()`

**Files:**
- Create: `Assets/Scrips/Weapons/Missiles/MissileSocket.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaMissileMount.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs`
- Test: `Assets/Tests/Editor/MechaArchitectureTests.cs`（改写一条护栏）
- Test: `Assets/Tests/Editor/MissileLauncherTests.cs`（同步更新挂载测试与反射桩）

> **为什么改走宿主显式 `Tick()` 而不是独立 `Update()`**：Unity 同优先级 `MonoBehaviour.Update()` 顺序未定义；若挂载先于宿主执行，读到的是上一帧意图（在玩家刚倒地或敌人刚进硬直当帧仍会把上一帧残留请求打出去）。改为 `public void Tick()` 由宿主 `Update` 末尾显式调用，帧内时序 100% 确定，且玩家双巢与敌人单/双巢共用同一个 `MechaMissileMount`。

- [x] **Step 1: 写失败的护栏**

`MechaArchitectureTests.cs` 里把 `MissileMountDoesNotBecomeASecondInputOwner` 整段替换为：

```csharp
    [Test]
    public void MissileMountOnlyReadsIntentAndTarget()
    {
        // 读取并检查导弹挂载源码。
        string source = File.ReadAllText(ProjectPath(MechaScriptRoot + "/Utilities/Weapons/MechaMissileMount.cs"));
        Assert.That(source, Does.Not.Contain("InputSystem"), "导弹触发走 MechaIntent 电平。");
        Assert.That(source, Does.Not.Contain("MechaActions"), "动作表属于输入所有者。");
        Assert.That(source, Does.Not.Contain("LockOnController"), "目标由 IMechaAgent.AttackTarget 给出。");
        Assert.That(source, Does.Not.Contain("MechaPlayer"), "挂载只依赖 IMechaAgent，供玩家与敌人共用。");
        Assert.That(source, Does.Contain("RuntimeData.Intent.Missile"), "必须消费意图电平。");
    }
```

- [x] **Step 2: 跑测试确认失败**

Run Unity Test Runner（EditMode）：`MechaArchitectureTests.MissileMountOnlyReadsIntentAndTarget`
Expected: FAIL，源码仍含 `InputSystem` 与 `MechaPlayer`

- [x] **Step 3: 挂点查找上提**

`Assets/Scrips/Weapons/Missiles/MissileSocket.cs`：

```csharp
using System;
using UnityEngine;

public static class MissileSocket
{
    public static Transform Find(Transform root, string socketName)
    {
        if (root == null)
        {
            throw new InvalidOperationException("找不到挂点 " + socketName + "，角色根节点为空。");
        }

        Transform found = null;
        int count = 0;

        // 遍历层级查找同名挂点。
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name != socketName)
            {
                continue;
            }

            found = child;
            count++;

            if (count > 1)
            {
                break;
            }
        }

        // 校验挂点数量唯一性。
        if (count == 0)
        {
            throw new InvalidOperationException(
                "角色模型里找不到名为 " + socketName + " 的节点，导弹没有挂点。");
        }

        if (count > 1)
        {
            throw new InvalidOperationException(
                "角色模型里有多个名为 " + socketName + " 的节点，无法判断导弹该挂哪个。");
        }

        return found;
    }
}
```

- [x] **Step 4: `MechaMissileMount` 改依赖 `IMechaAgent`、支持单/双巢并暴露 `Tick()`**

`Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaMissileMount.cs` 全文替换为：

```csharp
using System;
using UnityEngine;

public class MechaMissileMount : MonoBehaviour
{
    [field: Tooltip("左巢的发射器预制体；单巢配置时可只填一侧，但左右不能同时为空。")]
    [field: SerializeField] public MissileLauncher LeftLauncherPrefab { get; private set; }

    [field: Tooltip("右巢的发射器预制体；单巢配置时可留空。")]
    [field: SerializeField] public MissileLauncher RightLauncherPrefab { get; private set; }

    [field: Tooltip("左巢挂点节点名，在角色根下按名查找。")]
    [field: SerializeField] public string LeftSocketName { get; private set; } = "MissileSocket_L";

    [field: Tooltip("右巢挂点节点名，在角色根下按名查找。")]
    [field: SerializeField] public string RightSocketName { get; private set; } = "MissileSocket_R";

    private IMechaAgent agent;
    private IMissileLauncher leftLauncher;
    private IMissileLauncher rightLauncher;

    public MissileRequest ConfiguredSides =>
        (LeftLauncherPrefab != null ? MissileRequest.Left : MissileRequest.None)
        | (RightLauncherPrefab != null ? MissileRequest.Right : MissileRequest.None);

    #region Lifecycle

    private void Awake()
    {
        // 解析同一根对象上的代理宿主。
        agent = GetComponent<IMechaAgent>();
        if (agent == null)
        {
            throw new InvalidOperationException(name + " 缺少 " + nameof(IMechaAgent) + " 宿主，导弹无法挂载。");
        }
    }

    private void Start()
    {
        // 校验至少配置了一侧发射器并完成挂载。
        if (LeftLauncherPrefab == null && RightLauncherPrefab == null)
        {
            throw new InvalidOperationException(
                name + " 的左右两侧都没有指定发射器预制体，导弹挂载无效。");
        }

        if (LeftLauncherPrefab != null)
        {
            leftLauncher = MountLauncher(LeftLauncherPrefab, LeftSocketName, "左");
        }

        if (RightLauncherPrefab != null)
        {
            rightLauncher = MountLauncher(RightLauncherPrefab, RightSocketName, "右");
        }
    }

    private void OnDestroy()
    {
        // 清理已挂载的发射器对象。
        if (leftLauncher is Component left)
        {
            if (Application.isPlaying)
            {
                Destroy(left.gameObject);
            }
            else
            {
                DestroyImmediate(left.gameObject);
            }
        }

        if (rightLauncher is Component right)
        {
            if (Application.isPlaying)
            {
                Destroy(right.gameObject);
            }
            else
            {
                DestroyImmediate(right.gameObject);
            }
        }
    }

    #endregion

    #region Dispatch

    public void Tick()
    {
        // 比较并记录导弹请求电平。
        MissileRequest request = agent.RuntimeData.Intent.Missile;
        MissileRequest pressed = request & ~agent.RuntimeData.WasMissile;
        agent.RuntimeData.WasMissile = request;

        if (pressed == MissileRequest.None)
        {
            return;
        }

        Targetable target = agent.AttackTarget;

        // 发射左侧导弹。
        if ((pressed & MissileRequest.Left) != 0 && leftLauncher != null)
        {
            leftLauncher.FireSalvo(target);
        }

        // 发射右侧导弹。
        if ((pressed & MissileRequest.Right) != 0 && rightLauncher != null)
        {
            rightLauncher.FireSalvo(target);
        }
    }

    #endregion

    #region Mounting

    public static Transform FindSocket(Transform root, string socketName)
    {
        return MissileSocket.Find(root, socketName);
    }

    private IMissileLauncher MountLauncher(MissileLauncher prefab, string socketName, string side)
    {
        if (prefab == null)
        {
            string fieldName = side == "右" ? nameof(RightLauncherPrefab) : nameof(LeftLauncherPrefab);
            throw new InvalidOperationException(
                name + " 的" + side + "侧没有指定 " + fieldName + "，该侧不会有导弹。");
        }

        // 在挂点实例化发射器并注入发射者与刚体。
        Transform socket = MissileSocket.Find(transform.root, socketName);
        MissileLauncher launcher = Instantiate(prefab, socket, false);
        launcher.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        launcher.Initialize(transform.root, agent.Rigidbody);
        return launcher;
    }

    #endregion
}
```

- [x] **Step 5: `MechaPlayer` 显式调用 `MissileMount?.Tick()` 并同步更新 `MissileLauncherTests`**

`MechaPlayer.cs`：
- 属性区加 `public MechaMissileMount MissileMount { get; private set; }`；
- `ResolveDependencies()` 末尾加 `MissileMount = GetComponent<MechaMissileMount>();`；
- `Update()` 末尾（`FiringStateMachine.Update();` 之后）加一行 `MissileMount?.Tick();`。

`Assets/Tests/Editor/MissileLauncherTests.cs`：
- `CreateMountHarness()` 中增加 `SetAutoProperty(mecha, "RuntimeData", new MechaRuntimeData());`，并将 `SetPrivateField(mount, "mecha", mecha);` 改为 `SetPrivateField(mount, "agent", mecha);`；
- 删除不再使用的 `StartedCallbackCount` 反射辅助函数，把 `MountInputForwardsTargetAndRestoresAfterDisable` 替换为边沿测试：

```csharp
    [Test]
    public void MountTickFiresOnRisingEdgeAndForwardsTarget()
    {
        MountHarness harness = CreateMountHarness();

        // 按下左侧请求触发一次齐射。
        harness.Mecha.RuntimeData.Intent = new MechaIntent(
            Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.Left);
        harness.Mount.Tick();
        Assert.That(harness.Left.FireCount, Is.EqualTo(1));
        Assert.That(harness.Left.LastTarget, Is.SameAs(harness.Target));
        Assert.That(harness.Right.FireCount, Is.Zero);

        // 持续按住左侧不重复齐射。
        harness.Mount.Tick();
        Assert.That(harness.Left.FireCount, Is.EqualTo(1));

        // 叠加按下右侧只触发右侧新边沿。
        harness.Mecha.RuntimeData.Intent = new MechaIntent(
            Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false,
            MissileRequest.Left | MissileRequest.Right);
        harness.Mount.Tick();
        Assert.That(harness.Left.FireCount, Is.EqualTo(1));
        Assert.That(harness.Right.FireCount, Is.EqualTo(1));
        Assert.That(harness.Right.LastTarget, Is.SameAs(harness.Target));

        // 松开后再按下可再次触发。
        harness.Mecha.RuntimeData.Intent = default;
        harness.Mount.Tick();
        harness.Mecha.RuntimeData.Intent = new MechaIntent(
            Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.Left);
        harness.Mount.Tick();
        Assert.That(harness.Left.FireCount, Is.EqualTo(2));
    }
```

- [x] **Step 6: 跑测试与 Play 验证**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none`
Expected: 0 error

Run Unity Test Runner（EditMode）：`MechaArchitectureTests`、`MissileLauncherTests`
Expected: 全绿

进 Play 验证：
1. Q 点一次 → 左巢齐射六发
2. 按住 Q 不放 → 只齐射一次
3. Q、E 同帧按下 → 两侧都齐射
4. 目标从框内移出后再按 → 无目标直飞（`FireSalvo(null)`）

退出 Play 并回读 `is_playing == false`。

- [x] **Step 7: 提交（仅经明确授权后按文件点名暂存）**

```bash
git add Assets/Scrips/Weapons/Missiles/MissileSocket.cs Assets/Scrips/Weapons/Missiles/MissileSocket.cs.meta Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaMissileMount.cs Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs Assets/Tests/Editor/MechaArchitectureTests.cs Assets/Tests/Editor/MissileLauncherTests.cs docs/superpowers/plans/2026-12-02-enemy-ai-plan.md
git diff --cached --check
git commit -m "导弹：触发改走宿主显式 Tick 与意图电平，挂载脱离具体玩家类"
```

---
## Task 9: 护栏扩展与 `AGENTS.md` 同步

**Files:**
- Modify: `Assets/Tests/Editor/MechaArchitectureTests.cs`
- Modify: `AGENTS.md`

- [x] **Step 1: 扫描根扩展**

`MechaArchitectureTests.cs` 顶部常量区加：

```csharp
    private const string EnemyScriptRoot = "Assets/Scrips/Characters/Enemy";
```

- [x] **Step 2: 五条新护栏**

在 `MechaArchitectureTests.cs` 末尾加：

```csharp
    [Test]
    public void EachCharacterStackHasOneVelocityAuthority()
    {
        // 扫描敌人的速度直接赋值。
        Assert.That(
            FilesContainingUnder(EnemyScriptRoot, "linearVelocity ="),
            Is.Empty,
            "敌人的速度必须经 MechaThruster 写入。");
    }

    [Test]
    public void EnemyDoesNotConstructHitContext()
    {
        // 扫描敌人的命中构造。
        Assert.That(FilesContainingUnder(EnemyScriptRoot, "new HitContext"), Is.Empty);
    }

    [Test]
    public void MovementTreeDoesNotKnowTheCamera()
    {
        // 扫描运动树中的相机引用。
        Assert.That(
            FilesContainingUnder(MechaScriptRoot + "/StateMachine/Movement", "Camera"),
            Is.Empty);
    }

    [Test]
    public void HitFilteringIsGeometryAndFactionNotLayers()
    {
        // 检查弹丸的命中过滤规则。
        string source = File.ReadAllText(ProjectPath("Assets/Scrips/Weapons/Firearms/Projectile.cs"));
        Assert.That(source, Does.Not.Contain("LayerMask"), "弹丸不得用图层过滤命中。");
        Assert.That(source, Does.Contain("HitFaction"), "阵营判定必须经 Targetable 的 Faction。");
    }

    [Test]
    public void FactionHasExactlyOneSource()
    {
        // 扫描独立的阵营组件。
        Assert.That(
            FilesContainingUnder("Assets/Scrips/Weapons", "HitFactionMember"),
            Is.Empty,
            "没有 HitFactionMember 这种组件，阵营只在 Targetable 上。");
    }
```

- [x] **Step 3: 跑测试确认通过**

Run Unity Test Runner（EditMode）：`MechaArchitectureTests`、`CombatArchitectureTests`
Expected: 全绿

- [x] **Step 4: 更新 `AGENTS.md`**

1. 在 `### State Machine` 段把 `IMechaAgent` 说明更新为最终形态：

```markdown
- `IMechaAgent`（`MechaPlayer/IMechaAgent.cs`）是状态机与共享武器/导弹挂载对宿主的全部要求：
  `Data` / `Rigidbody` / `Animancer` / `Thruster` / `CurveSampler` /
  `MovementStateMachine` / `RuntimeData` / `AttackTarget` / `Weapon` /
  `AttackTargetPosition`。两棵状态机只依赖该接口，`MechaPlayer` 与 `MechaEnemy`
  各自实现（旧 `Enemy.cs` 保留给 `SampleScene` 遗留受击靶不动）。
- **每棵角色栈各有一棵速度权威树**：`MechaThruster` 是唯一 `linearVelocity`
  写入点，`MechaMovementState` 是唯一 `MoveRotation` 调用点。`MechaEnemy` 复用同一套
  状态机与推力器，规则自动成立；`MechaArchitectureTests` 同时扫描两个角色目录。
- **决策层与执行层分离**：`EnemyBrain` 只写 `RuntimeData.Intent`，不碰
  `Rigidbody`；枪械与导弹挂载（`MechaWeaponMount` / `MechaMissileMount`）敌我共用，
  导弹由组合根 `Update` 显式调用 `Tick()` 消费边沿。
```

2. 在 `### Weapons and Projectiles` 最后一条（`Hit filtering is geometry, not layers`）补记阵营过滤规则：同阵营（`Targetable.Faction` 非 `None` 且与发射方相同）既不阻挡弹道也不结算伤害，无 `Targetable` 的环境碰撞体对所有阵营均阻挡。

- [x] **Step 5: 提交（仅经明确授权后按文件点名暂存）**

```bash
git add Assets/Tests/Editor/MechaArchitectureTests.cs AGENTS.md docs/superpowers/plans/2026-12-02-enemy-ai-plan.md
git diff --cached --check
git commit -m "测试：扩展架构护栏到敌人栈并同步 AGENTS.md"
```

---

## Task 10: 敌人 Prefab 生成工具与场景靶子替换

**Files:**
- Create: `Assets/Scrips/Characters/Enemy/Editor/EnemyPrefabGenerator.cs`
- Create: `Assets/Scrips/Characters/Enemy/Editor/EnemyPrefabGeneratorWindow.cs`
- Modify: `Assets/Scenes/MechaSandbox.unity`（三个内联 `Enemy` 替换为 `Enemy_YBot.prefab` 实例）

- [x] **Step 1: 生成器（复用右手挂点写入器，支持可选导弹挂载，`try/finally` 防泄漏）**

`Assets/Scrips/Characters/Enemy/Editor/EnemyPrefabGenerator.cs`：

```csharp
using System;
using Animancer;
using UnityEditor;
using UnityEngine;

internal static class EnemyPrefabGenerator
{
    public static void Generate(
        GameObject modelPrefab,
        MechaSO data,
        EnemySO enemyData,
        Firearm weaponPrefab,
        MissileLauncher leftLauncherPrefab,
        MissileLauncher rightLauncherPrefab,
        int layer,
        string outputPath)
    {
        // 校验必填生成参数。
        if (modelPrefab == null) throw new ArgumentNullException(nameof(modelPrefab));
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (enemyData == null) throw new ArgumentNullException(nameof(enemyData));
        if (string.IsNullOrEmpty(outputPath)) throw new ArgumentException("输出路径不能为空。", nameof(outputPath));

        // 预制体实例化前先按右手骨长规范补齐武器挂点。
        if (weaponPrefab != null)
        {
            CharacterModelSwitcherSocketWriter.EnsureSocket(modelPrefab, weaponPrefab.SocketName);
        }

        GameObject root = new GameObject("Enemy_" + modelPrefab.name);
        try
        {
            root.layer = layer;

            // 配置刚体与碰撞胶囊。
            Rigidbody body = root.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

            CapsuleCollider capsule = root.AddComponent<CapsuleCollider>();

            // 实例化嵌套模型预制体并绑定 Animator。
            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, root.transform);
            model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

            Animator animator = model.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                throw new InvalidOperationException(modelPrefab.name + " 内没有 Animator。");
            }

            AnimancerComponent animancer = root.AddComponent<AnimancerComponent>();
            SerializedObject animancerObject = new SerializedObject(animancer);
            animancerObject.FindProperty("_Animator").objectReferenceValue = animator;
            animancerObject.ApplyModifiedPropertiesWithoutUndo();

            // 装配受击、锁定与共用武器挂载。
            EnemyStats stats = root.AddComponent<EnemyStats>();
            EnemyHitReceiver hitReceiver = root.AddComponent<EnemyHitReceiver>();
            Targetable targetable = root.AddComponent<Targetable>();

            if (weaponPrefab != null)
            {
                MechaWeaponMount weaponMount = root.AddComponent<MechaWeaponMount>();
                SerializedObject weaponMountObject = new SerializedObject(weaponMount);
                weaponMountObject.FindProperty("<WeaponPrefab>k__BackingField").objectReferenceValue = weaponPrefab;
                weaponMountObject.ApplyModifiedPropertiesWithoutUndo();
            }

            if (leftLauncherPrefab != null || rightLauncherPrefab != null)
            {
                MechaMissileMount missileMount = root.AddComponent<MechaMissileMount>();
                SerializedObject missileMountObject = new SerializedObject(missileMount);
                missileMountObject.FindProperty("<LeftLauncherPrefab>k__BackingField").objectReferenceValue = leftLauncherPrefab;
                missileMountObject.FindProperty("<RightLauncherPrefab>k__BackingField").objectReferenceValue = rightLauncherPrefab;
                missileMountObject.ApplyModifiedPropertiesWithoutUndo();
            }

            // 配置 MechaEnemy 序列化引用与身高胶囊参数。
            MechaEnemy enemy = root.AddComponent<MechaEnemy>();
            float height = MeasureHeight(model);
            SerializedObject enemyObject = new SerializedObject(enemy);
            enemyObject.FindProperty("<Data>k__BackingField").objectReferenceValue = data;
            enemyObject.FindProperty("<EnemyData>k__BackingField").objectReferenceValue = enemyData;
            enemyObject.FindProperty("<Stats>k__BackingField").objectReferenceValue = stats;
            enemyObject.FindProperty("<HitReceiver>k__BackingField").objectReferenceValue = hitReceiver;
            enemyObject.FindProperty("<Targetable>k__BackingField").objectReferenceValue = targetable;

            SerializedProperty grounding = enemyObject.FindProperty("<GroundingData>k__BackingField");
            grounding.FindPropertyRelative("defaultHeight").floatValue = height;
            grounding.FindPropertyRelative("defaultYCenter").floatValue = height * 0.5f;
            grounding.FindPropertyRelative("defaultRadius").floatValue = 0.2f;
            enemyObject.ApplyModifiedPropertiesWithoutUndo();

            MechaCapsuleSizing.Apply(capsule, enemy.GroundingData);

            // 在敌人根对象下建立左右导弹挂点。
            EnsureRootSocket(root.transform, "MissileSocket_L", new Vector3(-0.35f, height * 0.9f, 0f));
            EnsureRootSocket(root.transform, "MissileSocket_R", new Vector3(0.35f, height * 0.9f, 0f));

            // 保存为预制体资产。
            PrefabUtility.SaveAsPrefabAsset(root, outputPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }

        AssetDatabase.Refresh();
    }

    private static void EnsureRootSocket(Transform root, string socketName, Vector3 localPosition)
    {
        // 在根层级下创建导弹挂点。
        Transform existing = root.Find(socketName);
        if (existing != null)
        {
            return;
        }

        GameObject socket = new GameObject(socketName);
        socket.transform.SetParent(root, false);
        socket.transform.localPosition = localPosition;
    }

    private static float MeasureHeight(GameObject model)
    {
        // 测量模型所有渲染器的总高度。
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            throw new InvalidOperationException(model.name + " 内没有 Renderer，无法测量身高。");
        }

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        return bounds.size.y;
    }
}
```

- [x] **Step 2: 菜单窗口**

`Assets/Scrips/Characters/Enemy/Editor/EnemyPrefabGeneratorWindow.cs`：

```csharp
using UnityEditor;
using UnityEngine;

internal class EnemyPrefabGeneratorWindow : EditorWindow
{
    private GameObject modelPrefab;
    private MechaSO data;
    private EnemySO enemyData;
    private Firearm weaponPrefab;
    private MissileLauncher leftLauncherPrefab;
    private MissileLauncher rightLauncherPrefab;
    private int layer = 8;
    private string outputPath = "Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab";

    [MenuItem("Tools/Characters/Enemy Prefab Generator")]
    private static void Open()
    {
        GetWindow<EnemyPrefabGeneratorWindow>("Enemy Prefab");
    }

    private void OnGUI()
    {
        // 绘制生成参数输入项。
        modelPrefab = (GameObject)EditorGUILayout.ObjectField("模型 Prefab", modelPrefab, typeof(GameObject), false);
        data = (MechaSO)EditorGUILayout.ObjectField("MechaSO", data, typeof(MechaSO), false);
        enemyData = (EnemySO)EditorGUILayout.ObjectField("EnemySO", enemyData, typeof(EnemySO), false);
        weaponPrefab = (Firearm)EditorGUILayout.ObjectField("武器 Prefab", weaponPrefab, typeof(Firearm), false);
        leftLauncherPrefab = (MissileLauncher)EditorGUILayout.ObjectField(
            "左导弹巢（可选）", leftLauncherPrefab, typeof(MissileLauncher), false);
        rightLauncherPrefab = (MissileLauncher)EditorGUILayout.ObjectField(
            "右导弹巢（可选）", rightLauncherPrefab, typeof(MissileLauncher), false);
        layer = EditorGUILayout.IntField("Layer", layer);
        outputPath = EditorGUILayout.TextField("输出路径", outputPath);

        // 按当前参数生成敌人预制体。
        if (GUILayout.Button("生成"))
        {
            EnemyPrefabGenerator.Generate(
                modelPrefab,
                data,
                enemyData,
                weaponPrefab,
                leftLauncherPrefab,
                rightLauncherPrefab,
                layer,
                outputPath);
        }
    }
}
```

- [x] **Step 3: 用工具重新生成并对比验证 `Enemy_YBot.prefab`**

调用 `EnemyPrefabGenerator.Generate`（模型 `Y Bot.prefab`、`Enemy_Mecha.asset`、`Enemy.asset`、武器 `Assets/Prefabs/Weapons/Firearm/Firearm_Test.prefab`、导弹暂留空、Layer `8`），确认：
1. `Y Bot.prefab` 内无新增重复 `WeaponSocket`，`MissileSocket_L/R` 挂在 `Enemy_YBot` 根下
2. `GroundingData` 身高参数与胶囊尺寸一致
3. Play 中移动、停步、开火、硬直、死亡消失与手工版一致

- [x] **Step 4: 替换 `MechaSandbox` 三个内联敌人**

在 `MechaSandbox` 里（**不动 `SampleScene.unity`**）：
1. 记录三个内联敌人的位置：`(3.13, 0, 0)`、`(-3, 0, 8)`、`(3, 0, 8)`
2. 删除三个内联 `Enemy` 对象
3. 用 `PrefabUtility.InstantiatePrefab` 放入三个 `Enemy_YBot.prefab` 实例，设回原位置，命名为 `Enemy` / `Enemy (Left)` / `Enemy (Right)`

- [x] **Step 5: 验证场景 diff 与测试**

```bash
cd D:/data/code/Unity/Project/ARPG-mecha
git diff --numstat Assets/Scenes/MechaSandbox.unity
```

Expected: 删除旧内联展开节点、只新增三个 `PrefabInstance`（**绝不出现 65 根骨骼逐个展开**）；`CombatArchitectureTests.SampleSceneUsesEnemyComposition` 仍全绿。

- [x] **Step 6: Play 验证**

进 Play，三个敌人各自感知、追击、停步开火且互不挡弹/互不误伤（Task 4 阵营生效）。退出 Play 并回读 `is_playing == false`。

- [x] **Step 7: 提交（仅经明确授权后按文件点名暂存）**

```bash
git add Assets/Scrips/Characters/Enemy/Editor/EnemyPrefabGenerator.cs Assets/Scrips/Characters/Enemy/Editor/EnemyPrefabGenerator.cs.meta Assets/Scrips/Characters/Enemy/Editor/EnemyPrefabGeneratorWindow.cs Assets/Scrips/Characters/Enemy/Editor/EnemyPrefabGeneratorWindow.cs.meta Assets/Scrips/Characters/Enemy/Editor.meta Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab Assets/Scenes/MechaSandbox.unity docs/superpowers/plans/2026-12-02-enemy-ai-plan.md
git diff --cached --check
git commit -m "敌人：新增 prefab 生成工具并将 MechaSandbox 靶子替换为实例"
```

---
## Task 11: 敌人接入共用导弹挂载

**Files:**
- Modify: `Assets/Scrips/Weapons/Missiles/IMissileLauncher.cs`（暴露 `MissileLauncherState State { get; }`）
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaMissileMount.cs`（暴露 `ReadySides`）
- Modify: `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs`
- Modify: `Assets/Scrips/Characters/Enemy/MechaEnemy.cs`
- Modify: `Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab`（经生成器绑定单侧 `MissileLauncher_Mk12.prefab`）
- Modify: `Assets/Tests/Editor/MissileAssetTests.cs`（玩家双巢断言按 `MechaPlayer` 过滤）
- Test: `Assets/Tests/Editor/EnemyBrainTests.cs`（新建）

> **零重复挂载、能力与玩家完全对等**：Task 8 已让 `MechaMissileMount` 依赖 `IMechaAgent` 并支持单/双巢可空配置，这里直接给 `Enemy_YBot.prefab` 挂 `MechaMissileMount`（仅配左巢 `MissileLauncher_Mk12`）。`EnemySO` 不重复定义导弹冷却；冷却与装填完全归属 `MissileLauncher` 自身。`MechaMissileMount` 仅额外暴露各侧是否就绪的只读掩码 `ReadySides`，`EnemyBrain` 可按实际就绪侧请求单发、连发或双侧同时齐射，不与玩家割裂。

- [x] **Step 1: 写失败的测试**

新建 `Assets/Tests/Editor/EnemyBrainTests.cs`：

```csharp
using NUnit.Framework;
using UnityEngine;

public class EnemyBrainTests
{
    private GameObject self;
    private GameObject target;

    [TearDown]
    public void TearDown()
    {
        if (self != null) Object.DestroyImmediate(self);
        if (target != null) Object.DestroyImmediate(target);
    }

    [Test]
    public void Brain_RequestsAllReadySidesSimultaneouslyAndReleasesWhenNotReady()
    {
        EnemyBrain brain = CreateBrain();
        MechaRuntimeData data = new MechaRuntimeData();
        MissileRequest both = MissileRequest.Left | MissileRequest.Right;

        // 双侧都就绪时允许同时请求双侧齐射。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, true, both);
        Assert.That(data.Intent.Missile, Is.EqualTo(both));

        // 进入发射或冷却后就绪掩码清空，意图自动回落以复位上升沿。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, true, MissileRequest.None);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));

        // 任一侧恢复就绪后立即允许再次请求。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, true, both);
        Assert.That(data.Intent.Missile, Is.EqualTo(both));
    }

    [Test]
    public void Brain_RequestsEachSideIndependentlyWithoutCrossSideLockout()
    {
        EnemyBrain brain = CreateBrain();
        MechaRuntimeData data = new MechaRuntimeData();

        // 先请求左侧，下一帧右侧就绪时可直接请求右侧，不被左侧锁死。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, true, MissileRequest.Left);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.Left));

        brain.Tick(target.transform, target.transform.position, data, 0.016f, true, MissileRequest.Right);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.Right));
    }

    [Test]
    public void Brain_DoesNotConsumeGunCooldownWhileCannotFire()
    {
        EnemyBrain brain = CreateBrain();
        MechaRuntimeData data = new MechaRuntimeData();

        // 停步门控期间不开枪且保留首发冷却。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, canFire: false, MissileRequest.None);
        Assert.That(data.Intent.FireHeld, Is.False);

        // 停稳解除门控后立即打出首枪。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, canFire: true, MissileRequest.None);
        Assert.That(data.Intent.FireHeld, Is.True);
    }

    [Test]
    public void Brain_DoesNotRequestWeaponsWithoutSight()
    {
        EnemyBrain brain = CreateBrain();
        MechaRuntimeData data = new MechaRuntimeData();

        // 将目标移到背后视锥外。
        target.transform.position = new Vector3(0f, 1f, -5f);

        brain.Tick(
            target.transform,
            target.transform.position,
            data,
            0.016f,
            true,
            MissileRequest.Left | MissileRequest.Right);

        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));
        Assert.That(data.Intent.FireHeld, Is.False);
    }

    private EnemyBrain CreateBrain()
    {
        // 创建朝向目标的观察者与追击目标。
        self = new GameObject("Self");
        self.transform.position = Vector3.zero;

        target = new GameObject("Target");
        target.transform.position = new Vector3(0f, 1f, 3f);

        Physics.SyncTransforms();

        EnemyPerception perception = new EnemyPerception(self.transform, 0, 30f, 120f);
        EnemyIntentSource intentSource = new EnemyIntentSource(self.transform, 6f);

        return new EnemyBrain(perception, intentSource, 1.5f);
    }
}
```

- [x] **Step 2: 跑测试确认失败**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none -m:1`
Expected: FAIL，`CS1501`（`EnemyBrain.Tick` 尚无 `readyMissiles` 参数）

- [x] **Step 3: `IMissileLauncher` 与 `MechaMissileMount` 暴露就绪侧掩码**

`Assets/Scrips/Weapons/Missiles/IMissileLauncher.cs` 增加只读状态（`MissileLauncher.cs` 已有 `public MissileLauncherState State { get; private set; }`，无需改实现）：

```csharp
using UnityEngine;

public interface IMissileLauncher
{
    MissileLauncherState State { get; }

    void Initialize(Transform fireOwner, Rigidbody ownerBody);

    void FireSalvo(Targetable target);
}
```

`Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaMissileMount.cs` 在 `ConfiguredSides` 后追加：

```csharp
    public MissileRequest ReadySides =>
        (leftLauncher != null && leftLauncher.State == MissileLauncherState.Ready ? MissileRequest.Left : MissileRequest.None)
        | (rightLauncher != null && rightLauncher.State == MissileLauncherState.Ready ? MissileRequest.Right : MissileRequest.None);
```

- [x] **Step 4: `EnemyBrain` 按就绪侧产出导弹请求**

`Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs` 全文替换为：

```csharp
using UnityEngine;

public class EnemyBrain
{
    private readonly EnemyPerception perception;
    private readonly EnemyIntentSource intentSource;
    private readonly float fireInterval;

    private float fireCooldown;

    public EnemyBrain(EnemyPerception perception, EnemyIntentSource intentSource, float fireInterval)
    {
        this.perception = perception;
        this.intentSource = intentSource;
        this.fireInterval = fireInterval;
    }

    public void Tick(
        Transform target,
        Vector3 targetAimPoint,
        MechaRuntimeData runtimeData,
        float deltaTime,
        bool canFire = true,
        MissileRequest readyMissiles = MissileRequest.None)
    {
        // 推进枪械开火冷却。
        fireCooldown = Mathf.Max(fireCooldown - deltaTime, 0f);

        // 在不可见时清空本帧意图。
        if (!perception.CanSee(target, targetAimPoint))
        {
            runtimeData.Intent = new MechaIntent(
                Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
            return;
        }

        MechaIntent move = intentSource.Read(target);
        bool inRange = move.Gear == MoveGear.Idle;
        bool shouldFire = inRange && canFire && fireCooldown <= 0f;
        MissileRequest missile = inRange ? readyMissiles : MissileRequest.None;

        // 组合本帧移动、开火与导弹意图。
        runtimeData.Intent = new MechaIntent(
            inRange ? Vector3.zero : move.Move,
            inRange ? MoveGear.Idle : move.Gear,
            false,
            VerticalIntent.None,
            shouldFire,
            missile);

        // 记录本次枪械开火冷却。
        if (shouldFire)
        {
            fireCooldown = fireInterval;
        }
    }
}
```

- [x] **Step 5: `MechaEnemy` 接入共用 `MechaMissileMount` 并显式 `Tick()`**

`MechaEnemy.cs`：
- 属性区加 `public MechaMissileMount MissileMount { get; private set; }`；
- `Awake()` 中加 `MissileMount = GetComponent<MechaMissileMount>();`（`new EnemyBrain(...)` 保持 3 参不变）；
- `Update()` 中给 `brain.Tick(...)` 传入 `MissileMount != null ? MissileMount.ReadySides : MissileRequest.None`，并在 `FiringStateMachine.Update();` 之后追加一行 `MissileMount?.Tick();`。

- [x] **Step 6: 重新生成 `Enemy_YBot.prefab`（绑定左导弹巢）并同步 `MissileAssetTests`**

1. 调用 `EnemyPrefabGenerator.Generate`，左导弹巢传入 `Assets/Prefabs/Weapons/Missiles/MissileLauncher_Mk12.prefab`（右巢传 `null`），覆写 `Enemy_YBot.prefab`（场景三个 prefab 实例自动继承该挂载）。
2. 在 `Assets/Tests/Editor/MissileAssetTests.cs` 的 `SceneHasOneMountWithMatchingLauncherReferences` 中，把原本全场景搜 `MechaMissileMount` 断言唯一（会因敌人也挂 `MechaMissileMount` 而变红）改为定位场景唯一的 `MechaPlayer` 并验证其上的双巢 `MechaMissileMount`：

```csharp
            MechaPlayer[] players = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MechaPlayer>(true)).ToArray();
            Assert.That(players, Has.Length.EqualTo(1));

            MechaPlayer player = players[0];
            MechaMissileMount playerMount = player.GetComponent<MechaMissileMount>();
            Assert.That(playerMount, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(playerMount.LeftLauncherPrefab), Is.EqualTo(LauncherPath));
            Assert.That(AssetDatabase.GetAssetPath(playerMount.RightLauncherPrefab), Is.EqualTo(LauncherPath));
            Assert.That(playerMount.LeftSocketName, Is.EqualTo("MissileSocket_L"));
            Assert.That(playerMount.RightSocketName, Is.EqualTo("MissileSocket_R"));
```

- [x] **Step 7: 跑测试与 Play 验证**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none`
Expected: 0 error；`EnemyBrainTests`、`MissileAssetTests`、`MissileLauncherTests` 全绿

进 Play 验证：
1. 敌人进入射程停稳后立即开枪并放首轮左巢导弹齐射，武器自身 4.6s 整舱装填完成后自动打出下一轮
2. 导弹制导追向机娘胸口，命中掉血 35
3. 任一敌人的弹丸与导弹穿过同伴不误伤也不挡弹
4. 机娘倒地后在飞导弹冻结最后位置；敌人被打死后立即消失且不再发射导弹

退出 Play 并回读 `is_playing == false`。

- [x] **Step 8: 提交（仅经明确授权后按文件点名暂存）**

```bash
git add Assets/Scrips/Weapons/Missiles/IMissileLauncher.cs Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaMissileMount.cs Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs Assets/Scrips/Characters/Enemy/MechaEnemy.cs Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab Assets/Tests/Editor/EnemyBrainTests.cs Assets/Tests/Editor/EnemyBrainTests.cs.meta Assets/Tests/Editor/MissileAssetTests.cs Assets/Tests/Editor/MissileLauncherTests.cs docs/superpowers/plans/2026-12-02-enemy-ai-plan.md
git diff --cached --check
git commit -m "敌人：接入共用 MechaMissileMount 与决策层导弹齐射"
```

## Task 12: 重写机娘栈注释

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/**/*.cs`（含 `Editor/CharacterModelSwitcher/`，不含 `.meta`）
- Test: `Assets/Tests/Editor/MechaArchitectureTests.cs`
- Modify: `docs/superpowers/plans/2026-12-02-enemy-ai-plan.md`（记录实际清单）
- Modify（确有未记录的设计依据时）: `docs/superpowers/specs/2026-10-14-mecha-motion-model.md` 或 `AGENTS.md` 的对应既有小节

> 本 Task 在功能完成后独立执行。清理前 11 个 Task 新增的注释，也清理机娘栈原有注释；不改逻辑、命名、成员顺序、目录、序列化配置或 `.meta`。

- [x] **Step 1: 保存基线并写代码等价校验**

逐文件读取实际范围内的源码，列出本次处理的全部 `.cs`，不能只处理下面点名的文件。将不含 `.meta` 的基线复制到 Unity 忽略的 `Temp`：

Run: `python -c "from shutil import copytree, ignore_patterns; copytree('Assets/Scrips/Characters/MechaPlayer', 'Temp/mecha-comment-baseline', ignore=ignore_patterns('*.meta'), dirs_exist_ok=True)"`
Expected: 基线已保存；源码尚未改变。

在 `Temp/compare-comment-edits.py` 写下面的校验器。它删除注释、压缩代码空白、保留字符串内容，用于发现清理注释时误改逻辑；遇到无法解析的字符串必须报错，不得猜：

```python
from pathlib import Path
import sys


def literal_end(source, start):
    i = start
    while i < len(source) and source[i] == "$":
        i += 1
    if i < len(source) and source[i] == "@":
        i += 1
    if i >= len(source) or source[i] not in "\"'":
        return None

    quote = source[i]
    raw = source.startswith(quote * 3, i)
    if raw:
        while i < len(source) and source[i] == quote:
            i += 1
        delimiter = source[start:i]
        count = i - start
        while delimiter.startswith("$"):
            delimiter = delimiter[1:]
            count -= 1
        delimiter = quote * count
        end = source.find(delimiter, i)
        if end < 0:
            raise ValueError("原始字符串未闭合")
        return end + len(delimiter)

    verbatim = "@" in source[start:i]
    i += 1
    while i < len(source):
        if source[i] == "\\" and not verbatim:
            i += 2
            continue
        if source[i] == quote:
            if verbatim and source.startswith(quote * 2, i):
                i += 2
                continue
            return i + 1
        i += 1
    raise ValueError("字符串或字符字面量未闭合")


def signature(source):
    output = []
    i = 0
    while i < len(source):
        if source.startswith("//", i):
            end = source.find("\n", i)
            i = len(source) if end < 0 else end
            continue
        if source.startswith("/*", i):
            end = source.find("*/", i + 2)
            if end < 0:
                raise ValueError("块注释未闭合")
            i = end + 2
            continue

        end = literal_end(source, i)
        if end is not None:
            output.append(source[i:end])
            i = end
            continue

        if not source[i].isspace():
            output.append(source[i])
        i += 1
    return "".join(output)


before = Path("Temp/mecha-comment-baseline")
after = Path("Assets/Scrips/Characters/MechaPlayer")
failed = False
for old_path in sorted(before.rglob("*.cs")):
    new_path = after / old_path.relative_to(before)
    old_signature = signature(old_path.read_text(encoding="utf-8-sig"))
    new_signature = signature(new_path.read_text(encoding="utf-8-sig"))
    same = old_signature == new_signature
    failed |= not same
    print(f"{old_path.relative_to(before)}: {len(old_signature)} / {len(new_signature)} / {same}")
sys.exit(1 if failed else 0)
```

Run: `python -c "from pathlib import Path; ns={'__name__':'signature_test'}; exec(Path('Temp/compare-comment-edits.py').read_text(encoding='utf-8'), ns); p=Path('Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs'); s=p.read_text(encoding='utf-8-sig'); assert ns['signature'](s)==ns['signature'](s); assert ns['signature']('var s=\"http://x\"; // note')=='vars=\"http://x\";'; assert ns['signature']('var s=@\"a//b\";')=='vars=@\"a//b\";'; assert ns['signature']('var s=\"\"\"a//b\"\"\";')=='vars=\"\"\"a//b\"\"\";'; print('校验器可运行')"`
Expected: 输出「校验器可运行」，没有解析异常。该校验器的执行比较放在清理之后，避免此时仅因基线相同而误判完成。

- [x] **Step 2: 写失败的注释护栏**

在 `Assets/Tests/Editor/MechaArchitectureTests.cs` 加：

```csharp
    [Test]
    public void MechaCommentsOnlyLabelCodeBlocks()
    {
        // 扫描所有机娘源码的注释。
        string[] paths = Directory.GetFiles(ProjectPath(MechaScriptRoot), "*.cs", SearchOption.AllDirectories);

        // 逐行检查注释形式。
        foreach (string path in paths)
        {
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                string comment = lines[i].TrimStart();
                if (!comment.StartsWith("//"))
                {
                    continue;
                }

                string location = path + ":" + (i + 1);
                Assert.That(comment.StartsWith("///"), Is.False, location);
                Assert.That(comment, Does.Not.Contain("："), location);
                Assert.That(comment, Does.Not.Contain("实测"), location);
                Assert.That(comment, Does.Not.Contain("曾经"), location);
                Assert.That(comment, Does.Not.Contain("刻意"), location);
                Assert.That(comment, Does.Match(@"^// [^。\r\n]+。$"), location);
            }
        }
    }
```

Run Unity Test Runner（EditMode）：`MechaArchitectureTests.MechaCommentsOnlyLabelCodeBlocks`
Expected: FAIL，列出既有 XML 注释、「XX：XX」或设计理由注释。

- [x] **Step 3: 删除不复述代码价值的注释**

逐文件按下面的实际锚点处理；若前序 Task 已删除某条，记录「已不适用」，不要重新添加：

| 文件 | 删除内容 |
|---|---|
| `MechaIntent.cs` | `MoveGear` 的枚举说明、`Move` 的字段说明 |
| `MechaReusableData.cs`（前序改名后为 `MechaRuntimeData.cs`） | `HorizontalSpeed` 的字段说明 |
| `MechaMovementStateMachine.cs` | `StateEntered` 的事件说明 |
| `MechaLocomotionState.cs`、`MechaWalkingState.cs`、`MechaRunningState.cs`、`MechaWalkStoppingState.cs`、`MechaRunStoppingState.cs` | 文件顶的档位或停步状态说明 |
| `MechaFiringStateMachine.cs` | `Prewarm` 上方的方法职责说明 |
| `MechaFiringAim.cs`、`MechaLockOnController.cs`、`MechaLockOnDriver.cs`、`MechaCameraController.cs` | 文件顶的类型职责说明 |
| `MechaCameraController.cs` | 「换目标牵引」字段说明 |
| `MechaWeaponMount.cs` | `Weapon` 属性与 `Mount` 方法上方的说明 |
| `Editor/CharacterModelSwitcher/*.cs` | 所有 `/// <summary>` 块，以及常量、字段上方关于序列化路径、`EditorPrefs`、撤销和踩坑过程的说明 |

`Tooltip`、`Header` 等序列化配置原样保留。没有解释价值的短句（例如「深色底衬。」）也删除，不为保留而改写。

设计依据先对照 `AGENTS.md` 与 `docs/superpowers/specs/2026-10-14-mecha-motion-model.md` 的既有段落；已记录的内容不重复搬运。注释中的「实测」「曾经」没有当前证据时，不得当作事实写入设计文档。

- [x] **Step 4: 保留方法内的一句话块注释**

只保留能划分一段操作的注释，放在该段内部，不挪到方法上方。原先位于方法上方的短句也要移入对应的代码块，而不是留在方法头。以下按现有源码逐条改写：

| 文件 | 保留后的注释 |
|---|---|
| `MechaMovementState.cs` | 「比较并记录油门电平。」「分发曲线段或输入段。」「采样运动曲线并提交速度。」「推进旋转阻尼。」 |
| `MechaDashState.cs` | 「锁定冲刺方向并旋转机体。」「解绑动画结束事件。」「压缩超出剪辑的加速段和减速段。」 |
| `MechaSprintState.cs` | 「播放冲刺循环动画。」「处理冲刺输入。」「累计无输入时长。」 |
| `MechaGroundedState.cs` | 「处理贴地状态的冲刺输入。」「处理起飞输入。」「在失去地面时进入下落。」 |
| `MechaAirborneState.cs` | 「处理空中冲刺输入。」「在落地且有输入时进入冲刺。」 |
| `MechaStoppingState.cs` | 「处理贴地状态的过渡。」「校验停步动画。」「解绑动画结束事件。」「同步动画与曲线进度。」 |
| `MechaFallingState.cs` | 「记录落地高度。」「计算落地冲击速度。」 |
| `MechaFlightState.cs` | 「设置起飞上升速度。」「处理受控落地。」 |
| `MechaFiringStateMachine.cs` | 「校验上半身遮罩。」「获取并初始化开火层。」「归零开火层并同步约束。」 |
| `MechaFireState.cs` | 「同步约束权重。」 |
| `MechaFireShootingState.cs` | 「淡出开火层。」「在射击时机发射弹丸。」 |
| `MechaInputReader.cs` | 「组合移动意图。」「将输入投影到水平面。」「判定走行档位。」「解析垂直输入。」 |
| `MechaCameraController.cs` | 「初始化换目标弹簧。」「积分换目标弹簧。」「将跟随率换算为阻尼时长。」「按速度更新位置跟随阻尼。」 |
| `MechaLockOnController.cs` | 「订阅锁定输入。」「在玩家操控相机时只切换目标。」「选择当前目标。」 |
| `MechaMissileMount.cs` | 「发射左侧导弹。」「发射右侧导弹。」；挂点与挂载方法中的长说明直接删除 |
| `MechaWeaponMount.cs` | 「在挂点实例化武器。」 |
| `MechaGrounding.cs` | 「初始化地面探测结果。」「探测本步地面。」 |
| `MechaThruster.cs` | 「处理垂直速度政策。」「写入垂直速度。」 |
| `MechaFiringAim.cs` | 「将瞄准目标放在世界空间。」「更新腰部目标与约束权重。」「计算瞄准偏航角。」「累计连续偏航角。」「计算并限制腰部扭角。」「计算左臂瞄准方向。」「对齐手掌朝向。」「计算开火瞄准点。」「创建躯干与左臂约束。」 |
| `MechaEffectController.cs` | 「绑定状态切换事件。」「应用特效跟随方式。」「销毁限时特效。」 |

这些行替换原有长注释，不是叠加在旧注释上。若某句与紧邻代码字面重复且不能帮助分块，直接删除。其余文件和本计划新增的代码按同一标准逐个复核；生僻或专业标识符只在定义处保留一行中文释义。

- [x] **Step 5: 校验只有注释变化**

Run: `python Temp/compare-comment-edits.py`
Expected: 每个机娘 `.cs` 的最后一列均为 `True`，退出码 0；出现 `False` 时先恢复该文件的基线，再重新整理，禁止改逻辑迎合校验。

Run Unity Test Runner（EditMode）：`MechaArchitectureTests.MechaCommentsOnlyLabelCodeBlocks`
Expected: PASS。

Run: `git diff --check -- Assets/Scrips/Characters/MechaPlayer Assets/Tests/Editor/MechaArchitectureTests.cs docs/superpowers/plans/2026-12-02-enemy-ai-plan.md`
Expected: 无输出。

逐个查看源码 diff，确认除注释外没有成员、命名、顺序或序列化配置变化，没有 `.meta` 改动；将实际处理清单与保留/删除结论附到本 Task 的「执行记录」小节。

- [x] **Step 6: 构建与回归**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none`
Expected: 0 error。

Run Unity Test Runner（EditMode）：`MechaArchitectureTests`、`MechaIntentTests`、`MechaCurveSamplerTests`、`MechaThrusterHorizontalTests`、`MechaThrusterVerticalTests`、`MechaCapsuleSizingTests`、`MechaDashCurveTests`、`MissileLauncherTests`、`MissileTests` 及 `CharacterModelSwitcher` 相关测试。
Expected: 全部通过，Unity Console 没有编译错误。

本 Task 不改逻辑，不重复前序 Task 的 Play 手感验证；若 Unity 已因编译进入 Play，则停止并回读 `is_playing == false`。

- [x] **Step 7: 提交**

仅在有明确提交授权时执行。按实际修改文件逐个暂存，不使用 `git add -A`；若更新了 `AGENTS.md` 或设计文档，单独点名对应文件。

```bash
git add Assets/Scrips/Characters/MechaPlayer Assets/Tests/Editor/MechaArchitectureTests.cs docs/superpowers/plans/2026-12-02-enemy-ai-plan.md
git diff --cached --check
git commit -m "重构：统一机娘栈注释风格"
```

### 执行记录

#### Task 1（2026-12-04）

- 实际修改：`MechaIntent.cs`（加 `FireHeld`、`MissileRequest` 枚举与 `Missile`）、`MechaInputReader.cs`（读 `Fire` 与左右导弹电平，新增 `ResolveMissile`）、`MechaRuntimeData.cs`（由 `Data/States/Movement/MechaReusableData.cs` 连 `.meta` 移入 `Data/`，新增 `WasFireHeld`、`WasMissile`）、`MechaMovementStateMachine.cs`（两处类型引用）、`MechaIntentTests.cs`（新增 3 例）、`AGENTS.md`（改名引用 3 处 + `MechaIntent` 成员列表补 `FireHeld`/`Missile`）。
- 生成物：`Assembly-CSharp.csproj` 中该文件的 `Compile Include` 路径手工同步（文件被 git 忽略，Unity 刷新后会重生成）。
- 与计划的偏差：Step 1/2 未单独跑红，测试与实现同一批落盘后统一构建、跑测试；Step 7 预期写的「5 个用例」实为 7 例（含 4 例既有方向测试）。
- 验证：`dotnet build Assembly-CSharp-Editor.csproj --no-restore` → 0 error；Unity EditMode 全量 313 例 = 309 通过 / 3 失败 / 1 跳过，`MechaIntentTests` 7/7 通过。
- 3 个失败均为既有遗留，与本 Task 无关：`ForwardPlusToonShaderTests.ToonShaderReceivesAdditionalPointLightInForwardPlus`、`Unity6MigrationBehaviorTests.PlayerInputActionsFollowComponentLifecycle`、`Unity6MigrationBehaviorTests.SampleSceneSupportsPlayerInputPhysicsAndMagicaClothLifecycle`。
- Step 8 已提交：`7ff296c`。

#### Task 2（2026-12-04）

- 实际修改：新建 `IMechaAgent.cs`；两棵状态机的构造参数与 `Agent` 属性改接口，运动/射击状态中的宿主访问改走 `Agent`；`MechaPlayer` 实现接口并持有 `RuntimeData`、`AttackTarget` 与 `IntentReader`；`MechaArchitectureTests` 新增 `StateMachinesDependOnTheAgentContract`；`AGENTS.md` 记录接口与运行时状态归属。
- 与计划的偏差：计划全文替换会删掉 Task 3 仍需使用的 `IntentReader`，且射击树仍读 `Input`/`WeaponMount`，`MechaFiringAim` 也只接受 `MechaPlayer`。为保持本 Task 只改宿主契约，接口暂为 11 个成员（计划 8 个 + 过渡成员 `Input`、`WeaponMount`、`IntentReader`），读取器由宿主构造；`BuildAim` 暂在具体宿主边界转换。Task 3 删除 `Input`/`IntentReader`，Task 6 用 `Weapon`/`AttackTargetPosition` 取代 `WeaponMount` 并移除该转换。
- 红测证据：新增护栏先命中 `MechaFiringStateMachine.cs`、`MechaMovementStateMachine.cs`；实现后 16 个 `MechaArchitectureTests` 全绿。
- 验证：`dotnet build Assembly-CSharp-Editor.csproj --no-restore` 0 error；Unity EditMode 全量 314 例 = 310 通过 / 3 个既有失败 / 1 跳过。
- Play 只完成启动与静止冒烟：机娘正常落地并显示 Idle，Console 0 error，已截图并退出，`is_playing == false`。走/跑/停/冲刺/飞行/落地与锁定手感未人工验证，Step 9 不勾选。
- 已执行：Step 10 按授权独立提交（`ea4e4dd`）。

#### Task 12（2026-12-14）

- 实际修改：清理 `Assets/Scrips/Characters/MechaPlayer/**/*.cs` 下 22 个违规文件（含 `Editor/CharacterModelSwitcher/*.cs` 6 个、`StateMachine/` 9 个、`Utilities/` 6 个、`Data/` 1 个，共处理 209 条违规注释：删除 `/// <summary>`、文件头/字段/方法头说明，并将方法内块注释统一为单句 `// ...。`），并在 `Assets/Tests/Editor/MechaArchitectureTests.cs` 新增 `MechaCommentsOnlyLabelCodeBlocks` 护栏。
- 代码等价校验：`python Temp/compare-comment-edits.py` 全量 70 个 `.cs` 文件均为 `True`（`mismatches=0`，退出码 0），`remaining_violations=0`，`git diff --check` 无异常，`CR=0`。
- 构建与测试：`dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none -m:1` 0 error，Unity Console 0 error，EditMode 全量回归 `328/332` 通过（仅既有 3 项无关失败 + 1 skip）。

---

## 自检

**规格覆盖**：
- §2 A（Animancer + 复制 `Mecha.asset` 生成 `Enemy_Mecha.asset`）→ Task 5 Step 4/5
- §2 B（保留旧 `Enemy.cs`，新建 `MechaEnemy`）→ Task 5 Step 3
- §2 C（射击树复用 + `MechaFiringAim` 改吃 `IMechaAgent` 敌我共用）→ Task 3 Step 5/6 + Task 6 Step 5
- §2 D（Intent 上移 + `WasFireHeld` 归基类）→ Task 3 Step 4/5/6
- §2 E/F（枪械与导弹挂载去角色化共用 + 导弹显式 `Tick()`）→ Task 3 Step 6 + Task 8 + Task 11
- §2 G（阵营并入 `Targetable` + 玩家受击）→ Task 4 + Task 7
- §2 H（敌人 prefab 与生成器）→ Task 5 Step 5 + Task 10
- §2 I（敌人死亡 `SetAvailable(false)` + `SetActive(false)`）→ Task 5 Step 3
- 架构护栏与 `AGENTS.md` → Task 3 Step 1 + Task 8 Step 1 + Task 9
- 注释风格统一与零逻辑变更校验 → Task 12

**2026-12-04 复审修订要点**：
1. **消除敌人开火首帧 NRE、姿势偏左 90° 与状态机强转**：`MechaFiringAim` 改依赖 `IMechaAgent`（读 `AttackTargetPosition` 与 `Rigidbody.transform`），留归 `MechaFiringStateMachine` 与相机解耦并供敌我共用；`IMechaAgent` 在 Task 3 一次性收敛为最终 10 成员，`StateMachine/` 下零 `MechaPlayer` 引用。
2. **保护 `SampleScene` 遗留栈与测试**：`Enemy.cs` 零改动，机娘栈敌人独立为 `MechaEnemy.cs`；`Enemy_Mecha.asset` 通过复制 `Mecha.asset` 继承全套剪辑、烘焙停步曲线与 `UpperBodyMask`。
3. **武器与导弹挂载敌我共用、时序确定**：取消重复的 `EnemyWeaponMount` / `EnemyMissileMount`；`MechaMissileMount` 依赖 `IMechaAgent`、支持单/双巢可空配置，改由组合根 `Update` 显式调用 `Tick()`，同步更新 `MissileLauncherTests` 与 `MissileAssetTests`。
4. **控制流与几何修正**：`WasFireHeld` 上移到 `MechaFireState.HandleInput()`；`EnemyBrain.Tick` 接收 `canFire` 防止进射程切停步时白吞首枪冷却，并按 `ConfiguredSides` 请求导弹；感知视线与瞄准点统一优先指向目标胸口 `LockPoint`；武器挂点复用 `CharacterModelSwitcherSocketWriter.EnsureSocket`（`RightHand + hand.up` 口径），导弹挂点归敌人根下。
5. **代码与提交流程卫生**：修复 Task 7 字符串跨行 `CS1010` 与 4 处错位注释；Task 3–12 全部改为按文件点名 `git add`，严禁 `git add -A` 混入工作树无关改动。

**执行顺序**：Task 1（`7ff296c`）→ Task 2（`ea4e4dd`）→ **Task 3** → **Task 4** → 5 → 6 → 7 → 8 → 9 → 10 → 11 → 12。
