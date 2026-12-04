# 敌人 AI 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 让敌人复用机娘的运动与射击状态机并接入导弹装备，不建第二套状态；同时补上多单位共存所需的敌我归属。

**Architecture:** 两棵状态机的宿主类型由具体类 `MechaPlayer` 改为接口 `IMechaAgent`（8 个成员；Task 6 再加 `Weapon` 与 `AttackTargetPosition` 共 10 个）；运行时状态容器 `MechaReusableData` 改名 `MechaRuntimeData` 并从状态机移到宿主；输入采集上移到宿主。敌人实现同一接口，意图由 AI 产出。

导弹**不是第三棵状态树**：发射器自持节拍，因此只做「意图进 `MechaIntent`、目标由宿主出口 `AttackTarget` 给出」，不为它建状态类。敌我归属并入 `Targetable` 的字段（不新增组件），弹丸按「同阵营不挡弹也不结算」过滤，玩家与敌人共用同一条命中链。

**Tech Stack:** Unity 6000.5.3f1、C#、Animancer、Unity Input System、NUnit（EditMode）

**设计文档：** `docs/superpowers/specs/2026-12-02-enemy-ai-design.md`

---

## 文件结构

| 文件 | 职责 |
|---|---|
| `MechaPlayer/IMechaAgent.cs`（新建） | 状态机对宿主的全部要求 |
| `MechaPlayer/Data/MechaRuntimeData.cs`（由 MechaReusableData 改名） | 运动、射击与导弹共享的运行时状态 |
| `MechaPlayer/Utilities/Input/MechaIntent.cs`（改） | 加 `FireHeld` 与 `Missile`（导弹请求电平） |
| `MechaPlayer/Utilities/Input/MechaInputReader.cs`（改） | 读 `Fire.IsPressed()` |
| `MechaPlayer/StateMachine/Movement/MechaMovementStateMachine.cs`（改） | 宿主改接口，删 ReusableData/IntentReader |
| `MechaPlayer/StateMachine/Firing/MechaFiringStateMachine.cs`（改） | 宿主改接口 |
| `MechaPlayer/StateMachine/Firing/State/MechaFireIdlingState.cs`（改） | 事件订阅改电平边沿 |
| `MechaPlayer/MechaPlayer.cs`（改） | 实现接口、持有 RuntimeData 与 intentReader |
| `Enemy/Enemy.cs`（改） | 实现 `IMechaAgent`，组合根装配 |
| `Enemy/Data/States/EnemyIntentSource.cs`（新建） | AI 意图源 |
| `Enemy/Utilities/Perception/EnemyPerception.cs`（新建） | 距离 + 视锥 + 遮挡 |
| `Enemy/Utilities/Brain/EnemyBrain.cs`（新建） | 决策层 |
| `Enemy/Utilities/Weapons/EnemyWeaponMount.cs`（新建） | 武器挂载 |
| `Enemy/Editor/EnemyPrefabGenerator.cs`（新建） | prefab 生成工具（含武器与导弹挂点） |
| `Targeting/Targetable.cs`（改） | 加 `HitFaction` 枚举与 `faction` 字段，敌我归属的唯一出处 |
| `Weapons/Firearms/Projectile.cs`（改） | `TryFindHit` 加阵营重载；同阵营不挡弹也不结算 |
| `Weapons/Missiles/Missile.cs`（改） | 缓存发射方阵营，调用新重载 |
| `Weapons/Missiles/MissileSocket.cs`（新建） | 挂点查找，玩家与敌人共用 |
| `MechaPlayer/Utilities/Weapons/MechaMissileMount.cs`（改） | 导弹触发改读 `RuntimeData` 边沿，退订 Input System |
| `MechaPlayer/Combat/MechaStats.cs`（新建） | 玩家生命值与死亡广播 |
| `MechaPlayer/Combat/MechaHitReceiver.cs`（新建） | 玩家受击入口 |
| `Enemy/Utilities/Weapons/EnemyMissileMount.cs`（新建） | 敌人导弹挂载 |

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
        MechaIntent intent = new MechaIntent(
            Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false,
            // 组合两侧的导弹请求。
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

- [x] **Step 10: 提交**

```bash
git add -A
git commit -m "重构：两棵状态机改依赖 IMechaAgent，宿主持有运行时状态"
```

---
## Task 3: 输入上移 + 射击树电平化

**Files:**
- Modify: `MechaPlayer.cs`（加 intentReader、Update 顺序）
- Modify: `MechaMovementState.cs`（删 ReadIntent）
- Modify: `MechaMovementStateMachine.cs`（删 IntentReader）
- Modify: `MechaFireIdlingState.cs`（订阅改边沿）
- Modify: `MechaFireState.cs`（加 Intent 访问器）
- Modify: `MechaDebugHud.cs`（改读路径）
- Test: `MechaArchitectureTests.cs`

- [ ] **Step 1: 写失败的测试**

在 `MechaArchitectureTests.cs` 末尾加入：

```csharp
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
        // 扫描状态机中的意图读取调用。
        Assert.That(
            FilesContainingUnder(MechaScriptRoot + "/StateMachine", "IntentReader.Read"),
            Is.Empty);
    }
```

- [ ] **Step 2: 跑测试确认失败**

Run Unity Test Runner（EditMode）：上述两个用例
Expected: FAIL，`MechaFireIdlingState` 命中 `MechaActions`，`MechaMovementState` 命中 `IntentReader.Read`

- [ ] **Step 3: 删运动树的意图生产**

`MechaMovementState.cs`：
- 删除 `ReadIntent()` 方法（原第 56-59 行）
- `HandleInput` 中的 `ReadIntent();` 调用删除，方法变为：

```csharp
    public virtual void HandleInput()
    {
        // 比较并记录油门电平。
        ThrottleEdge = stateMachine.ReusableData.Intent.ThrottleHeld
            && !stateMachine.ReusableData.WasThrottleHeld;
        stateMachine.ReusableData.WasThrottleHeld = stateMachine.ReusableData.Intent.ThrottleHeld;
    }
```

`MechaMovementStateMachine.cs` 删除 `public MechaInputReader IntentReader { get; }` 属性与构造函数里 3 行 `IntentReader = new MechaInputReader(...)`。

- [ ] **Step 4: 宿主采集意图**

`MechaPlayer.cs` 加字段：

```csharp
    private MechaInputReader intentReader;
```

`Awake()` 中 `RuntimeData = new MechaRuntimeData();` 之后加：

```csharp
        intentReader = new MechaInputReader(Input.MechaActions, Data.InputData, MainCameraTransform);
```

`Update()` 全文替换为：

```csharp
    private void Update()
    {
        // 采集输入并推进两棵状态机。
        RuntimeData.Intent = intentReader.Read();

        MovementStateMachine.HandleInput();
        MovementStateMachine.Update();
        FiringStateMachine.HandleInput();
        FiringStateMachine.Update();
    }
```

`FixedUpdate()` 两处改读宿主：
- `MovementStateMachine.ReusableData.VerticalPolicy` → `RuntimeData.VerticalPolicy`
- `MovementStateMachine.ReusableData.Intent.Vertical` → `RuntimeData.Intent.Vertical`

- [ ] **Step 5: 射击树改电平边沿**

`MechaFireState.cs` 在 `FiringData` 属性之后加：

```csharp
    protected MechaRuntimeData RuntimeData => StateMachine.Agent.RuntimeData;

    protected MechaIntent Intent => RuntimeData.Intent;
```

`MechaFireIdlingState.cs` 全文替换为：

```csharp
public class MechaFireIdlingState : MechaFireState
{
    public MechaFireIdlingState(MechaFiringStateMachine stateMachine) : base(stateMachine) { }

    public override void HandleInput()
    {
        // 比较并记录开火电平。
        bool fireHeld = Intent.FireHeld;
        bool fireEdge = fireHeld && !RuntimeData.WasFireHeld;
        RuntimeData.WasFireHeld = fireHeld;

        if (!fireEdge)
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

- [ ] **Step 6: HUD 改读路径**

`MechaDebugHud.cs` 三处：
- `player.MovementStateMachine.ReusableData.Intent` → `player.RuntimeData.Intent`
- `player.MovementStateMachine.ReusableData.HorizontalSpeed` → `player.RuntimeData.HorizontalSpeed`
- `player.MovementStateMachine.ReusableData.VerticalPolicy` → `player.RuntimeData.VerticalPolicy`

- [ ] **Step 7: 跑测试确认通过**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: 0 error

Run Unity Test Runner（EditMode）：`MechaArchitectureTests`
Expected: 全绿

- [ ] **Step 8: Play 验证开火节奏**

进 Play 验证：
1. 左键点一次 → 打一发
2. 按住不放 → 只打一发
3. Dash 中按左键 → 不开火
4. 走/跑/飞中开火 → 正常

退出 Play 并回读 `is_playing == false`。

- [ ] **Step 9: 提交**

```bash
git add -A
git commit -m "重构：输入采集上移到组合根，射击树改消费意图电平"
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

- [ ] **Step 1: 写失败的测试**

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

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: FAIL，`CS1501`（`TryFindHit` 没有 6 个参数的重载）+ `CS0246`（`HitFaction` 不存在）

- [ ] **Step 3: 给 `Targetable` 加阵营**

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

- [ ] **Step 4: `Projectile` 在扫掠里跳过同阵营**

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

- [ ] **Step 5: `Missile` 用解析好的阵营**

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

- [ ] **Step 6: 接线确认（场景不改）**

三个内联敌人的 `Targetable` 缺省即 `Hostile`，**不需要任何操作**；玩家的 `Targetable` 在 Task 7 加，届时设为 `Player`。

此时敌人互炸已被修好：即使玩家还没有 `Targetable`，敌人打敌人也是同阵营跳过。

- [ ] **Step 7: 跑测试确认通过**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: 0 error

Run Unity Test Runner（EditMode）：`ProjectileTests`、`MissileTests`
Expected: 新增 4 例全绿，既有用例（含 3 处 5 参 `TryFindHit` 直调）全部不变

- [ ] **Step 8: 提交**

```bash
git add -A
git commit -m "战斗：命中阵营并入 Targetable，同阵营不挡弹也不结算"
```

---
## Task 5: 敌人接入运动树

**Files:**
- Modify: `Assets/Scrips/Characters/Enemy/Enemy.cs`
- Modify: `Assets/Scrips/Characters/Enemy/Data/ScriptableObject/EnemySO.cs`
- Create: `Assets/Scrips/Characters/Enemy/Data/States/EnemyIntentSource.cs`
- Create: `Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset`（MechaSO 类型）
- Create: `Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab`

- [ ] **Step 1: 建意图源**

`Assets/Scrips/Characters/Enemy/Data/States/EnemyIntentSource.cs`：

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

        // 在停止距离内保持原地。
        if (toTarget.magnitude <= stopDistance)
        {
            return new MechaIntent(Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
        }

        return new MechaIntent(
            toTarget.normalized, MoveGear.Run, false, VerticalIntent.None, false, MissileRequest.None);
    }
}
```

- [ ] **Step 2: `EnemySO` 加追击参数**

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

- [ ] **Step 3: `Enemy` 实现 `IMechaAgent`**

`Assets/Scrips/Characters/Enemy/Enemy.cs` 全文替换为：

```csharp
using Animancer;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
[RequireComponent(typeof(AnimancerComponent))]
public class Enemy : MonoBehaviour, IMechaAgent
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

    private EnemyIntentSource intentSource;

    private void Awake()
    {
        Rigidbody = GetComponent<Rigidbody>();
        Animancer = GetComponent<AnimancerComponent>();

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

        // 初始化受击组件与追击目标。
        Stats.Initialize(EnemyData.MaxHealth);
        HitReceiver.Initialize(Stats);
        Stats.Died += OnDied;

        if (ChaseTarget == null)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            ChaseTarget = player != null ? player.transform : null;
        }
    }

    private void Start()
    {
        MovementStateMachine.ChangeState(MovementStateMachine.IdlingState);
    }

    private void Update()
    {
        // 采样意图并推进运动状态机。
        RuntimeData.Intent = intentSource.Read(ChaseTarget);

        MovementStateMachine.HandleInput();
        MovementStateMachine.Update();
    }

    private void FixedUpdate()
    {
        // 最后统一写入速度。
        MovementStateMachine.PhysicsUpdate();
        Thruster.PhysicsUpdate(RuntimeData.VerticalPolicy, RuntimeData.Intent.Vertical);
    }

    private void OnDestroy()
    {
        Stats.Died -= OnDied;
    }

    private void OnDied()
    {
        Targetable.SetAvailable(false);
    }
}
```

- [ ] **Step 4: 建敌人的 `MechaSO` 资产**

在 Unity 里 `Assets/ScriptableObjects/Characters/Enemy/` 右键 → `Create → Custom → Character → Mecha`，命名 `Enemy_Mecha`。

填值（其余保持默认）：
- `RotationData.TargetRotationReachTime`：0.15
- `GroundedData` 各档 `Speed`：Walk 2 / Run 5
- `AirborneData.AirSpeed`：5
- `FiringData`：本次留空（Task 6 填）
- `LockOnData`：留空

- [ ] **Step 5: 手工搭 `Enemy_YBot.prefab`**

在 `Assets/Prefabs/Characters/Enemies/` 下新建空 GameObject 命名 `Enemy_YBot`：

1. Layer 设为 `Enemy`（8）
2. 加 `Rigidbody`，取消勾选 `useGravity`
3. 加 `CapsuleCollider`
4. 加 `AnimancerComponent`
5. 加 `EnemyStats` / `EnemyHitReceiver` / `Targetable`
6. 加 `Enemy`，字段填：`Data` = `Enemy_Mecha`，`EnemyData` = 现有 `Enemy.asset`，`Stats` / `HitReceiver` / `Targetable` 指向本物体上对应组件
7. 把 `Y Bot.prefab` 从 Project 拖进 `Enemy_YBot` 作子物体（**必须拖，不要复制粘贴**，否则 65 根骨骼被拍平）
8. `AnimancerComponent` 的 `_Animator` 指向 `Y Bot` 内的 `Animator`
9. `Enemy.GroundingData` 填：`groundLayer` = Environment，`groundRayDistance` = 1.3，`defaultHeight` = 1.8，`defaultYCenter` = 0.9，`defaultRadius` = 0.2，`stepHeightPercentage` = 0.25，`groundReachForce` = 25
10. 在 `Y Bot` 的 `RightLowerArm` 骨骼下新建空节点 `WeaponSocket`，位置 `(0, -0.1, 0.1)`——缺它敌人开不了枪
11. 在 `Y Bot` 根下新建空节点 `MissileSocket_L`，位置 `(-0.35, 1.62, 0)`
12. 在 `Y Bot` 根下新建空节点 `MissileSocket_R`，位置 `(0.35, 1.62, 0)`
13. 在 `Y Bot` 下新建空节点 `LockPoint`，位置 `(0, 0.9, 0)`
14. `Targetable.lockPoint` 指向 `LockPoint`
15. 把层级里的 `Enemy_YBot` 拖进 `Assets/Prefabs/Characters/Enemies/`

- [ ] **Step 6: 场景放一个实例验证**

把 `Enemy_YBot.prefab` 拖进 `MechaSandbox`，位置 `(0, 0, 12)`。

- [ ] **Step 7: Play 验证**

进 Play 验证：
1. 敌人朝机娘移动
2. 距离 ≤ 6 米时停下
3. 转向平滑，无抖动
4. 胶囊贴合模型（脚不悬空、头不穿模）

退出 Play 并回读 `is_playing == false`。

- [ ] **Step 8: 提交**

```bash
git add -A
git commit -m "敌人：接入机娘运动状态机，新增 Enemy_YBot prefab"
```

---
## Task 6: 感知 + 决策 + 开火

**Files:**
- Create: `Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerception.cs`
- Create: `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs`
- Create: `Assets/Scrips/Characters/Enemy/Utilities/Weapons/EnemyWeaponMount.cs`
- Modify: `Enemy.cs`（接 brain 与 mount）
- Modify: `EnemyHitReceiver.cs`（硬直）
- Modify: `EnemySO.cs`（感知与攻击参数）
- Modify: `IMechaAgent.cs` + `MechaRuntimeData.cs` + `MechaPlayer.cs`（开火出口）
- Modify: `MechaFireShootingState.cs`（瞄准点来源参数化）

- [ ] **Step 1: 感知**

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

    public bool CanSee(Transform target)
    {
        if (target == null)
        {
            return false;
        }

        // 计算观察点与目标距离。
        Vector3 eye = self.position + Vector3.up * 1.2f;
        Vector3 toTarget = target.position - eye;
        float distance = toTarget.magnitude;

        if (distance > sightRange)
        {
            return false;
        }

        // 跳过过近目标的视锥检查。
        if (distance > 0.5f)
        {
            float angle = Vector3.Angle(self.forward, new Vector3(toTarget.x, 0f, toTarget.z));
            if (angle > fieldOfView * 0.5f)
            {
                return false;
            }
        }

        // 检查视线遮挡。
        return !Physics.Raycast(eye, toTarget.normalized, distance, obstructionMask, QueryTriggerInteraction.Ignore);
    }
}
```

- [ ] **Step 2: 决策层**

`Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs`：

```csharp
using UnityEngine;

public class EnemyBrain
{
    private readonly EnemyPerception perception;
    private readonly EnemyIntentSource intentSource;
    private readonly float attackRange;
    private readonly float fireInterval;

    private float fireCooldown;

    public EnemyBrain(
        EnemyPerception perception, EnemyIntentSource intentSource, float attackRange, float fireInterval)
    {
        this.perception = perception;
        this.intentSource = intentSource;
        this.attackRange = attackRange;
        this.fireInterval = fireInterval;
    }

    public void Tick(Transform target, MechaRuntimeData runtimeData, float deltaTime)
    {
        // 推进开火冷却。
        fireCooldown = Mathf.Max(fireCooldown - deltaTime, 0f);

        // 在不可见时清空意图。
        if (!perception.CanSee(target))
        {
            runtimeData.Intent = new MechaIntent(Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
            return;
        }

        MechaIntent move = intentSource.Read(target);
        bool inRange = move.Gear == MoveGear.Idle;
        bool shouldFire = inRange && fireCooldown <= 0f;

        // 组合移动与开火意图。
        runtimeData.Intent = new MechaIntent(
            inRange ? Vector3.zero : move.Move,
            inRange ? MoveGear.Idle : move.Gear,
            false,
            VerticalIntent.None,
            shouldFire,
            // 记录本次开火冷却。
            MissileRequest.None);

        if (shouldFire)
        {
            fireCooldown = fireInterval;
        }
    }
}
```

> `inRange` 借 `EnemyIntentSource` 的停止距离判定，避免两处各写一遍距离比较。`AttackRange` 在 `EnemySO` 里与 `StopDistance` 取同一值。

- [ ] **Step 3: 武器挂载**

`Assets/Scrips/Characters/Enemy/Utilities/Weapons/EnemyWeaponMount.cs`：

```csharp
using UnityEngine;

public class EnemyWeaponMount : MonoBehaviour
{
    [field: SerializeField] public Firearm WeaponPrefab { get; private set; }

    public IFirearm Weapon { get; private set; }

    public void Remount()
    {
        if (WeaponPrefab == null)
        {
            return;
        }

        // 在挂点实例化武器。
        Transform socket = FindSocket(transform, WeaponPrefab.SocketName);

        Firearm weapon = Instantiate(WeaponPrefab, socket, false);
        weapon.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        Weapon = weapon;
    }

    private static Transform FindSocket(Transform root, string socketName)
    {
        // 查找武器挂点。
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == socketName)
            {
                return child;
            }
        }

        throw new InvalidOperationException(
            "角色模型里找不到名为 " + socketName + " 的节点，武器没有挂点。");
    }
}
```

- [ ] **Step 4: 开火出口加到接口**

`IMechaAgent.cs` 加两个成员：

```csharp
    IFirearm Weapon { get; }

    Vector3 AttackTargetPosition { get; }
```

`MechaRuntimeData.cs` 加：

```csharp
    public Vector3 AttackTargetPosition { get; set; }
```

`MechaPlayer.cs` 加：

```csharp
    public IFirearm Weapon => WeaponMount.Weapon;

    public Vector3 AttackTargetPosition => RuntimeData.AttackTargetPosition;
```

`MechaPlayer.Update()` 末尾加一行：

```csharp
        RuntimeData.AttackTargetPosition = FiringStateMachine.FiringAim != null
            ? FiringStateMachine.FiringAim.AimPoint
            : transform.position + transform.forward;
```

`MechaFireShootingState.Update()` 的开火调用改为：

```csharp
        fired = true;

        StateMachine.Agent.Weapon?.Fire(StateMachine.Agent.AttackTargetPosition);
```

- [ ] **Step 5: 受击硬直**

`EnemyHitReceiver.cs` 全文替换为：

```csharp
using UnityEngine;

public class EnemyHitReceiver : MonoBehaviour, IHitReceiver
{
    [field: Tooltip("命中后禁止移动的秒数。")]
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

        // 结算伤害并进入硬直。
        stats.TakeDamage(context.Damage);
        staggerRemaining = StaggerDuration;
    }

    private void Update()
    {
        // 推进硬直计时。
        staggerRemaining = Mathf.Max(staggerRemaining - Time.deltaTime, 0f);
    }
}
```

- [ ] **Step 6: `EnemySO` 加感知与攻击参数**

`EnemySO.cs` 在 `StopDistance` 之后追加：

```csharp
    [field: Header("Perception")]
    [field: SerializeField] public LayerMask ObstructionMask { get; private set; }
    [field: SerializeField, Min(0f)] public float SightRange { get; private set; } = 30f;
    [field: SerializeField, Range(0f, 360f)] public float FieldOfView { get; private set; } = 120f;

    [field: Header("Attack")]
    [field: SerializeField, Min(0.01f)] public float FireInterval { get; private set; } = 1.5f;
```

- [ ] **Step 7: `Enemy` 接入 brain 与 mount**

`Enemy.cs` 加字段：

```csharp
    private EnemyPerception perception;
    private EnemyBrain brain;
    private EnemyWeaponMount weaponMount;

    public IFirearm Weapon => weaponMount != null ? weaponMount.Weapon : null;

    public Vector3 AttackTargetPosition => RuntimeData.AttackTargetPosition;
```

`Awake()` 中 `intentSource = ...` 之后加：

```csharp
        perception = new EnemyPerception(
            transform, EnemyData.ObstructionMask, EnemyData.SightRange, EnemyData.FieldOfView);
        brain = new EnemyBrain(perception, intentSource, EnemyData.StopDistance, EnemyData.FireInterval);
        weaponMount = GetComponent<EnemyWeaponMount>();
```

`Start()` 改为：

```csharp
    private void Start()
    {
        // 挂载武器并启动两棵状态机。
        weaponMount?.Remount();
        MovementStateMachine.ChangeState(MovementStateMachine.IdlingState);
        FiringStateMachine = new MechaFiringStateMachine(this);
        FiringStateMachine.ChangeState(FiringStateMachine.IdlingState);
    }
```

> `FiringStateMachine` 需在 `Enemy` 上声明为属性，并在 `Awake` 里置空、`Start` 里构造（`MechaFiringAim` 依赖 `Agent.Animancer`，构造时机与 `MechaPlayer` 一致）。

`Update()` 改为：

```csharp
    private void Update()
    {
        // 在硬直期间清空意图。
        if (HitReceiver.IsStaggered)
        {
            RuntimeData.Intent = new MechaIntent(Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
        }
        else
        {
            brain.Tick(ChaseTarget, RuntimeData, Time.deltaTime);
        }

        // 更新攻击目标位置并推进两棵状态机。
        RuntimeData.AttackTargetPosition = ChaseTarget != null ? ChaseTarget.position : transform.position;

        MovementStateMachine.HandleInput();
        MovementStateMachine.Update();
        FiringStateMachine.HandleInput();
        FiringStateMachine.Update();
    }
```

- [ ] **Step 8: Play 验证**

进 Play 验证：
1. 敌人进入 30 米且视锥内才开始追
2. 距离 ≤ 6 米停下开火
3. 子弹命中机娘时无伤害（机娘无 `IHitReceiver`），但特效与弹道正确
4. 敌人被子弹打中时有 0.2 秒硬直

退出 Play 并回读 `is_playing == false`。

- [ ] **Step 9: 提交**

```bash
git add -A
git commit -m "敌人：加入感知、优先级决策与开火"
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

- [ ] **Step 1: 写失败的测试**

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

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: FAIL，`CS0246`（`MechaStats` / `MechaHitReceiver` 不存在）

- [ ] **Step 3: 属性组件**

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

- [ ] **Step 4: 受击入口**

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

- [ ] **Step 5: `MechaSO` 加生命值**

`MechaSO.cs` 字段区追加（放 `FiringData` 之后）：

```csharp
    [field: Header("Health")]
    [field: SerializeField, Min(1f)] public float MaxHealth { get; private set; } = 300f;
```

> 数值依据：导弹 `Damage = 35` × 整舱 6 发 = 210，300 血一套齐射掉 70%，有压迫感但不会秒；低于 250 会被一套齐射直接打死。

- [ ] **Step 6: `MechaPlayer` 装配与倒地**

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

- [ ] **Step 7: 场景接线**

Unity 里选中 `Player`（层 0），加 `Targetable`、`MechaStats`、`MechaHitReceiver`：
- `Targetable.Faction` = **Player**（缺省 Hostile，不改就会被自己人当敌人）
- `Targetable.lockPoint` 留空，由 `Awake` 按 Chest 推导

- [ ] **Step 8: HUD 加血量**

`MechaDebugHud.BuildText` 最后一行改为：

```csharp
            // 拼接状态与生命值显示。
            + "状态     : " + player.MovementStateMachine.CurrentStateName + "
"
            + "生命     : " + player.Stats.CurrentHealth.ToString("0") + "/" + player.Stats.MaxHealth.ToString("0")
            + (player.IsDown ? "（倒地）" : "");
```

- [ ] **Step 9: 跑测试与 Play 验证**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: 0 error；`MechaCombatTests` 全绿

进 Play 验证：
1. 被敌人子弹命中 → HUD 血量 −10
2. 被导弹命中 → 血量 −35
3. 血量归零 → HUD 显示「倒地」，运动回待命，输入无效
4. 倒地后敌人的导弹不再追踪（`Targetable.IsAvailable` = false → 导弹冻结最后位置）

退出 Play 并回读 `is_playing == false`。

- [ ] **Step 10: 提交**

```bash
git add -A
git commit -m "玩家：接入 Targetable 与受击，倒地后关闭运动输入与制导锚点"
```

---
## Task 8: 导弹意图上移，挂载去角色化

**Files:**
- Create: `Assets/Scrips/Weapons/Missiles/MissileSocket.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaMissileMount.cs`
- Test: `Assets/Tests/Editor/MechaArchitectureTests.cs`（改写一条护栏）

> **为什么现在做**：这是让敌人能复用导弹的唯一路径。改之前 `MechaMissileMount` 有三处只对机娘成立——`[RequireComponent(typeof(MechaPlayer))]`、`mecha.Input.MechaActions`、`mecha.LockOnDriver.LockOnController.CurrentTarget`；敌人三者都没有。
>
> **为什么触发走意图**：`FireSalvo` 是「批次」而不是「每帧电平」，但边沿语义与开火完全同型。走 `RuntimeData` 后，玩家的 Q/E 与敌人的决策层写同一个字段，敌人不需要一个假的输入源。

- [ ] **Step 1: 写失败的护栏**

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
        Assert.That(source, Does.Contain("RuntimeData.Intent.Missile"), "必须消费意图电平。");
    }
```

- [ ] **Step 2: 跑测试确认失败**

Run Unity Test Runner（EditMode）：`MechaArchitectureTests.MissileMountOnlyReadsIntentAndTarget`
Expected: FAIL，源码仍含 `InputSystem`

- [ ] **Step 3: 挂点查找上提**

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
            throw new InvalidOperationException("找不到挂点 " + socketName + "：角色根节点为空。");
        }

        Transform found = null;
        int count = 0;

        // 遍历层级查找同名挂点。
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            // 跳过名称不同的节点。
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

        // 校验挂点数量。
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

- [ ] **Step 4: 挂载改读意图**

`MechaMissileMount.cs` 的改动：

1. 删 `using UnityEngine.InputSystem;`
2. 删 `OnEnable` / `OnDisable` / `Subscribe` / `Unsubscribe` / `OnLeftStarted` / `OnRightStarted`
3. `Start` 只保留两侧挂载
4. 新增 `Update`：

```csharp
    private void Update()
    {
        // 比较并记录导弹请求。
        MissileRequest request = mecha.RuntimeData.Intent.Missile;
        MissileRequest pressed = request & ~mecha.RuntimeData.WasMissile;
        mecha.RuntimeData.WasMissile = request;

        if (pressed == MissileRequest.None)
        {
            return;
        }

        // 按新按下的侧边发射导弹。
        Targetable target = mecha.AttackTarget;

        if ((pressed & MissileRequest.Left) != 0)
        {
            leftLauncher.FireSalvo(target);
        }

        if ((pressed & MissileRequest.Right) != 0)
        {
            rightLauncher.FireSalvo(target);
        }
    }
```

5. `FindSocket` 保留为转发，既有测试与调用点零改动：

```csharp
    public static Transform FindSocket(Transform root, string socketName)
    {
        return MissileSocket.Find(root, socketName);
    }
```

6. `MountLauncher` 里 `FindSocket(transform.root, socketName)` 改为 `MissileSocket.Find(transform.root, socketName)`

> `OnDestroy` 原样保留（含 `Application.isPlaying` 分支），`MissileLauncherTests.DestroyingMountDestroysMountedLaunchersButNotLiveMissiles` 依赖它。

- [ ] **Step 5: 跑测试与 Play 验证**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: 0 error

Run Unity Test Runner（EditMode）：`MechaArchitectureTests`、`MissileLauncherTests`
Expected: 全绿

进 Play 验证：
1. Q 点一次 → 左巢齐射六发
2. 按住 Q 不放 → 只齐射一次
3. Q、E 同帧按下 → 两侧都齐射
4. 目标从框内移出后再按 → 无目标直飞（`FireSalvo(null)`）

退出 Play 并回读 `is_playing == false`。

- [ ] **Step 6: 提交**

```bash
git add -A
git commit -m "导弹：触发改走 MechaIntent 电平，挂点查找上提到共用工具"
```

---
## Task 9: 护栏扩展

**Files:**
- Modify: `Assets/Tests/Editor/MechaArchitectureTests.cs`
- Modify: `AGENTS.md`

- [ ] **Step 1: 扫描根扩展**

`MechaArchitectureTests.cs` 顶部常量区加：

```csharp
    private const string EnemyScriptRoot = "Assets/Scrips/Characters/Enemy";
```

- [ ] **Step 2: 三条新护栏**

在 `MechaArchitectureTests.cs` 末尾加：

```csharp
    [Test]
    public void EachCharacterStackHasOneVelocityAuthority()
    {
        // 扫描敌人的速度写入。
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

- [ ] **Step 3: 跑测试确认通过**

Run Unity Test Runner（EditMode）：`MechaArchitectureTests`
Expected: 全绿

- [ ] **Step 4: 更新 `AGENTS.md`**

在 `### State Machine` 段末尾加：

```markdown
- `IMechaAgent`（`MechaPlayer/IMechaAgent.cs`）是状态机对宿主的全部要求：
  `Data` / `Rigidbody` / `Animancer` / `Thruster` / `CurveSampler` /
  `MovementStateMachine` / `RuntimeData` / `Weapon` / `AttackTargetPosition`。
  两棵状态机只依赖这个接口，`MechaPlayer` 与 `Enemy` 各自实现。
- **每棵角色栈各有一棵速度权威树**：`MechaThruster` 是唯一 `linearVelocity`
  写入点，`MechaMovementState` 是唯一 `MoveRotation` 调用点。敌人复用同一套
  状态机与推力器，因此规则自动成立；`MechaArchitectureTests` 同时扫描两个角色目录。
- **决策层与执行层分离**：`EnemyBrain` 只写 `RuntimeData.Intent`，不碰
  `Rigidbody`；状态不懂「为什么选了我」，只懂「执行 Chase」。
- **Humanoid 优先于配置**：凡 Humanoid 已定义的（骨骼、部位、朝向关系），
  一律走 `HumanBodyBones` 与骨骼位置推导，不放 per-model 配置字段。
```

- [ ] **Step 5: 提交**

```bash
git add -A
git commit -m "测试：扩展架构护栏到敌人栈并更新 AGENTS.md"
```

---

## Task 10: 敌人 prefab 生成工具

**Files:**
- Create: `Assets/Scrips/Characters/Enemy/Editor/EnemyPrefabGenerator.cs`
- Create: `Assets/Scrips/Characters/Enemy/Editor/EnemyPrefabGeneratorWindow.cs`
- Modify: `Assets/Scenes/MechaSandbox.unity`（三个内联敌人替换为 prefab 实例）

- [ ] **Step 1: 生成器**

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
        GameObject weaponPrefab,
        int layer,
        string outputPath)
    {
        // 校验生成参数。
        if (modelPrefab == null) throw new ArgumentNullException(nameof(modelPrefab));
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (enemyData == null) throw new ArgumentNullException(nameof(enemyData));

        // 创建敌人根对象。
        GameObject root = new GameObject("Enemy_" + modelPrefab.name);
        root.layer = layer;

        Rigidbody body = root.AddComponent<Rigidbody>();
        body.useGravity = false;

        CapsuleCollider capsule = root.AddComponent<CapsuleCollider>();

        // 实例化模型并绑定 Animator。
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

        // 装配战斗与武器组件。
        EnemyStats stats = root.AddComponent<EnemyStats>();
        EnemyHitReceiver hitReceiver = root.AddComponent<EnemyHitReceiver>();
        Targetable targetable = root.AddComponent<Targetable>();
        EnemyWeaponMount mount = root.AddComponent<EnemyWeaponMount>();

        // 配置敌人的序列化引用。
        Enemy enemy = root.AddComponent<Enemy>();
        SerializedObject enemyObject = new SerializedObject(enemy);
        enemyObject.FindProperty("<Data>k__BackingField").objectReferenceValue = data;
        enemyObject.FindProperty("<EnemyData>k__BackingField").objectReferenceValue = enemyData;
        enemyObject.FindProperty("<Stats>k__BackingField").objectReferenceValue = stats;
        enemyObject.FindProperty("<HitReceiver>k__BackingField").objectReferenceValue = hitReceiver;
        enemyObject.FindProperty("<Targetable>k__BackingField").objectReferenceValue = targetable;
        enemyObject.ApplyModifiedPropertiesWithoutUndo();

        if (weaponPrefab != null)
        {
            SerializedObject mountObject = new SerializedObject(mount);
            mountObject.FindProperty("<WeaponPrefab>k__BackingField").objectReferenceValue = weaponPrefab;
            mountObject.ApplyModifiedPropertiesWithoutUndo();
        }

        // 按模型高度配置胶囊。
        float height = MeasureHeight(model);
        SerializedObject groundingObject = new SerializedObject(enemy);
        SerializedProperty grounding = groundingObject.FindProperty("<GroundingData>k__BackingField");
        grounding.FindPropertyRelative("defaultHeight").floatValue = height;
        grounding.FindPropertyRelative("defaultYCenter").floatValue = height * 0.5f;
        grounding.FindPropertyRelative("defaultRadius").floatValue = 0.2f;
        groundingObject.ApplyModifiedPropertiesWithoutUndo();

        MechaCapsuleSizing.Apply(capsule, enemy.GroundingData);

        // 补齐武器和导弹挂点。
        EnsureSocket(model.transform, "WeaponSocket",
            FindBone(animator, HumanBodyBones.RightLowerArm), new Vector3(0f, -0.1f, 0.1f));
        EnsureSocket(model.transform, "MissileSocket_L", model.transform, new Vector3(-0.35f, height * 0.9f, 0f));
        EnsureSocket(model.transform, "MissileSocket_R", model.transform, new Vector3(0.35f, height * 0.9f, 0f));

        // 创建或复用锁定点。
        Transform lockPoint = FindChild(model.transform, "LockPoint");
        if (lockPoint == null)
        {
            GameObject lockObject = new GameObject("LockPoint");
            lockObject.transform.SetParent(model.transform, false);
            lockObject.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            lockPoint = lockObject.transform;
        }

        SerializedObject targetableObject = new SerializedObject(targetable);
        targetableObject.FindProperty("lockPoint").objectReferenceValue = lockPoint;
        targetableObject.ApplyModifiedPropertiesWithoutUndo();

        // 保存并清理 prefab 编辑对象。
        PrefabUtility.SaveAsPrefabAsset(root, outputPath);
        UnityEngine.Object.DestroyImmediate(root);

        AssetDatabase.Refresh();
    }

    private static void EnsureSocket(Transform model, string socketName, Transform parent, Vector3 localPosition)
    {
        // 保留已配置的挂点。
        if (FindChild(model, socketName) != null)
        {
            return;
        }

        GameObject socket = new GameObject(socketName);
        socket.transform.SetParent(parent != null ? parent : model, false);
        socket.transform.localPosition = localPosition;
    }

    private static Transform FindBone(Animator animator, HumanBodyBones bone)
    {
        return animator != null ? animator.GetBoneTransform(bone) : null;
    }

    private static float MeasureHeight(GameObject model)
    {
        // 测量所有渲染器的总高度。
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            throw new InvalidOperationException(model.name + " 内没有 Renderer，无法量身高。");
        }

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        return bounds.size.y;
    }

    private static Transform FindChild(Transform root, string name)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == name)
            {
                return child;
            }
        }

        return null;
    }
}
```

- [ ] **Step 2: 菜单窗口**

`Assets/Scrips/Characters/Enemy/Editor/EnemyPrefabGeneratorWindow.cs`：

```csharp
using UnityEditor;
using UnityEngine;

internal class EnemyPrefabGeneratorWindow : EditorWindow
{
    private GameObject modelPrefab;
    private MechaSO data;
    private EnemySO enemyData;
    private GameObject weaponPrefab;
    private int layer = 8;
    private string outputPath = "Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab";

    [MenuItem("Tools/Characters/Enemy Prefab Generator")]
    private static void Open()
    {
        GetWindow<EnemyPrefabGeneratorWindow>("Enemy Prefab");
    }

    private void OnGUI()
    {
        // 绘制生成参数。
        modelPrefab = (GameObject)EditorGUILayout.ObjectField("模型 Prefab", modelPrefab, typeof(GameObject), false);
        data = (MechaSO)EditorGUILayout.ObjectField("MechaSO", data, typeof(MechaSO), false);
        enemyData = (EnemySO)EditorGUILayout.ObjectField("EnemySO", enemyData, typeof(EnemySO), false);
        weaponPrefab = (GameObject)EditorGUILayout.ObjectField("武器 Prefab", weaponPrefab, typeof(GameObject), false);
        layer = EditorGUILayout.IntField("Layer", layer);
        outputPath = EditorGUILayout.TextField("输出路径", outputPath);

        // 按当前参数生成敌人。
        if (GUILayout.Button("生成"))
        {
            EnemyPrefabGenerator.Generate(modelPrefab, data, enemyData, weaponPrefab, layer, outputPath);
        }
    }
}
```

- [ ] **Step 3: 用工具生成一个 prefab**

菜单 `Tools → Characters → Enemy Prefab Generator`，填：
- 模型 Prefab：`Y Bot`
- MechaSO：`Enemy_Mecha`
- EnemySO：`Enemy`
- 武器 Prefab：`Firearm_Test`
- Layer：8
- 输出路径：`Assets/Prefabs/Characters/Enemies/Enemy_YBot_Generated.prefab`

点「生成」。

- [ ] **Step 4: 对比验证**

把生成的 prefab 拖进场景，与 Task 5 手工搭的对比：
1. 组件数量与类型一致
2. `GroundingData` 三个默认值一致
3. `LockPoint` 位置一致
4. Play 中行为一致

删除对比用的临时实例。

- [ ] **Step 5: 替换场景三个内联敌人**

在 `MechaSandbox` 里：
1. 记录三个内联敌人的位置：`(3.13,0,0)`、`(-3,0,8)`、`(3,0,8)`
2. 删除三个内联对象
3. 拖入三个 `Enemy_YBot.prefab` 实例，分别设位置，重命名为 `Enemy` / `Enemy (Left)` / `Enemy (Right)`

- [ ] **Step 6: 验证场景 diff**

```bash
cd D:/data/code/Unity/Project/ARPG-mecha
git diff --numstat Assets/Scenes/MechaSandbox.unity
```

Expected: 增删行数在几百行内；**不出现 65 根骨骼逐个展开**（若出现说明用了 `Object.Instantiate`，必须回退重做）。

- [ ] **Step 7: Play 验证**

进 Play，三个敌人行为与 Task 5 一致。
退出 Play 并回读 `is_playing == false`。

- [ ] **Step 8: 提交**

```bash
git add -A
git commit -m "敌人：新增 prefab 生成工具，场景敌人改为 prefab 实例"
```

---
## Task 11: 敌人导弹

**Files:**
- Create: `Assets/Scrips/Characters/Enemy/Utilities/Weapons/EnemyMissileMount.cs`
- Modify: `Assets/Scrips/Characters/Enemy/Enemy.cs`
- Modify: `Assets/Scrips/Characters/Enemy/Data/ScriptableObject/EnemySO.cs`
- Modify: `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs`
- Test: `Assets/Tests/Editor/EnemyBrainTests.cs`（新建）

> **前置**：Task 4（阵营）必须先完成，否则导弹会穿过友军判定失效、把身边敌人一起炸掉；Task 8（意图上移）让 `MechaIntent` 有了 `Missile` 通道；Task 5/6 之后敌人才跑得动、打得响。
>
> **不复用 `MechaMissileMount`**：它 `[RequireComponent(typeof(MechaPlayer))]` 且用 `mecha.Rigidbody`。能共享的部分（`MissileLauncher`、`Missile`、`MissileSocket.Find`）已经全部抽出，这里只写挂载与目标转发。

- [ ] **Step 1: 写失败的测试**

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
        Object.DestroyImmediate(self);
        Object.DestroyImmediate(target);
    }

    [Test]
    public void Brain_RequestsMissileOnIntervalAndAlternatesSides()
    {
        EnemyBrain brain = CreateBrain(missileInterval: 6f);
        MechaRuntimeData data = new MechaRuntimeData();

        // 请求第一轮左侧齐射。
        brain.Tick(target.transform, data, 0.016f);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.Left), "首发用左侧。");

        // 在冷却期间不再请求。
        data.WasMissile = MissileRequest.None;
        brain.Tick(target.transform, data, 0.016f);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None), "冷却内不重复齐射。");

        // 等待冷却后请求右侧齐射。
        for (float t = 0f; t < 6.1f; t += 0.1f)
        {
            brain.Tick(target.transform, data, 0.1f);
        }

        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.Right), "第二轮用右侧。");
    }

    [Test]
    public void Brain_DoesNotRequestMissileWithoutSight()
    {
        EnemyBrain brain = CreateBrain(missileInterval: 6f);
        MechaRuntimeData data = new MechaRuntimeData();

        // 将目标移到视锥外。
        target.transform.position = new Vector3(0f, 0f, -5f);

        brain.Tick(target.transform, data, 0.016f);

        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));
        Assert.That(data.Intent.FireHeld, Is.False);
    }

    private EnemyBrain CreateBrain(float missileInterval)
    {
        // 创建可见的追击目标。
        self = new GameObject("Self");
        self.transform.position = Vector3.zero;

        target = new GameObject("Target");
        target.transform.position = new Vector3(0f, 0f, 3f);

        Physics.SyncTransforms();

        EnemyPerception perception = new EnemyPerception(self.transform, 0, 30f, 120f);
        EnemyIntentSource intentSource = new EnemyIntentSource(self.transform, 6f);

        return new EnemyBrain(perception, intentSource, 6f, 1.5f, missileInterval);
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: FAIL，`CS1729`（`EnemyBrain` 没有 5 个参数的构造函数）

- [ ] **Step 3: `EnemySO` 加导弹间隔**

`EnemySO.cs` 在 `FireInterval` 之后追加：

```csharp
    [field: Header("Missile")]
    [field: Tooltip("两次齐射的最小间隔（秒）；必须大于发射器自身的 0.6s 齐射 + 4s 整舱冷却。")]
    [field: SerializeField, Min(5f)] public float MissileInterval { get; private set; } = 6f;
```

- [ ] **Step 4: 决策层产出导弹请求**

`EnemyBrain.cs` 加字段：

```csharp
    private readonly float missileInterval;

    private float missileCooldown;
    private MissileRequest nextMissileSide = MissileRequest.Left;
```

构造函数签名改为 5 参（末尾加 `float missileInterval`）并赋值。

`Tick` 全文替换为：

```csharp
    public void Tick(Transform target, MechaRuntimeData runtimeData, float deltaTime)
    {
        // 分别推进开火与导弹冷却。
        fireCooldown = Mathf.Max(fireCooldown - deltaTime, 0f);
        // 在失去视野时清空意图。
        missileCooldown = Mathf.Max(missileCooldown - deltaTime, 0f);

        if (!perception.CanSee(target))
        {
            runtimeData.Intent = new MechaIntent(
                Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
            return;
        }

        MechaIntent move = intentSource.Read(target);
        bool inRange = move.Gear == MoveGear.Idle;
        bool shouldFire = inRange && fireCooldown <= 0f;

        // 交替请求两侧导弹。
        MissileRequest missile = MissileRequest.None;
        if (inRange && missileCooldown <= 0f)
        {
            missile = nextMissileSide;
            nextMissileSide = nextMissileSide == MissileRequest.Left
                ? MissileRequest.Right
                : MissileRequest.Left;
            missileCooldown = missileInterval;
        }

        runtimeData.Intent = new MechaIntent(
            inRange ? Vector3.zero : move.Move,
            inRange ? MoveGear.Idle : move.Gear,
            false,
            VerticalIntent.None,
            // 组合移动、开火与导弹意图。
            shouldFire,
            missile);

        if (shouldFire)
        {
            fireCooldown = fireInterval;
        }
    }
```

> `fireCooldown`（Task 6 已有）与 `missileCooldown`（本次新增）分开计时：两者节奏差四倍，共用一份冷却会让导弹被枪的节奏拖慢。

- [ ] **Step 5: 敌人导弹挂载**

`Assets/Scrips/Characters/Enemy/Utilities/Weapons/EnemyMissileMount.cs`：

```csharp
using System;
using UnityEngine;

[RequireComponent(typeof(Enemy))]
public class EnemyMissileMount : MonoBehaviour
{
    [field: Tooltip("发射器预制体；必须指定，缺失时启动抛错。")]
    [field: SerializeField] public MissileLauncher LauncherPrefab { get; private set; }

    [field: Tooltip("挂点节点名，在角色根下按名查找。")]
    [field: SerializeField] public string SocketName { get; private set; } = "MissileSocket_L";

    private Enemy owner;
    private IMissileLauncher launcher;

    public IMissileLauncher Launcher => launcher;

    private void Awake()
    {
        // 获取宿主引用。
        owner = GetComponent<Enemy>();
    }

    private void Start()
    {
        Mount();
    }

    private void Mount()
    {
        // 校验并创建发射器。
        if (LauncherPrefab == null)
        {
            throw new InvalidOperationException(name + " 没有指定 " + nameof(LauncherPrefab) + "，该敌人不会有导弹。");
        }

        Transform socket = MissileSocket.Find(transform.root, SocketName);
        MissileLauncher instance = Instantiate(LauncherPrefab, socket, false);
        instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        instance.Initialize(transform.root, owner.Rigidbody);
        launcher = instance;
    }

    private void Update()
    {
        // 比较并记录导弹请求。
        MissileRequest request = owner.RuntimeData.Intent.Missile;
        MissileRequest pressed = request & ~owner.RuntimeData.WasMissile;
        owner.RuntimeData.WasMissile = request;

        if (pressed == MissileRequest.None || launcher == null)
        {
            return;
        }

        // 向当前目标齐射。
        launcher.FireSalvo(owner.AttackTarget);
    }
}
```

- [ ] **Step 6: `Enemy` 接挂载与目标出口**

`Enemy.cs` 加属性：

```csharp
    public EnemyMissileMount MissileMount { get; private set; }

    public Targetable AttackTarget => ChaseTarget != null ? ChaseTarget.GetComponent<Targetable>() : null;
```

`Awake` 里 `weaponMount = GetComponent<EnemyWeaponMount>();` 之后加：

```csharp
        MissileMount = GetComponent<EnemyMissileMount>();
```

> 挂载在 `EnemyMissileMount.Start` 里完成，与 `Enemy.Start` 的先后无所谓：它只读 `RuntimeData`，而后者在 `Awake` 就已就绪。

- [ ] **Step 7: prefab 补挂点与组件**

`Tools → Characters → Enemy Prefab Generator` 重新生成 `Enemy_YBot.prefab`（Task 10 已补 `MissileSocket_L/R` 与 `WeaponSocket`），然后在 Inspector 里把 `EnemyMissileMount.LauncherPrefab` 指向 `MissileLauncher_Mk12.prefab`，`SocketName` 保持 `MissileSocket_L`。

> 敌人只挂一个导弹巢：左右交替的 `MissileRequest` 最终都落到同一个发射器，`MissileLauncher.FireSalvo` 在非 `Ready` 时静默 return，所以 `MissileInterval` 必须 ≥ 6s。

- [ ] **Step 8: 跑测试与 Play 验证**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: 0 error；`EnemyBrainTests` 全绿

进 Play 验证：
1. 敌人进入射程后先开枪，约 6 秒后放一套齐射
2. 导弹追着机娘转，命中时机娘掉血（Task 7 已接）
3. 任一敌人放导弹，**不会**炸伤旁边的敌人（Task 4 的阵营在起作用）
4. 机娘倒地后导弹冻结最后位置

退出 Play 并回读 `is_playing == false`。

- [ ] **Step 9: 提交**

```bash
git add -A
git commit -m "敌人：加入导弹挂载与决策层齐射请求"
```

## Task 12: 重写机娘栈注释

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/**/*.cs`（含 `Editor/CharacterModelSwitcher/`，不含 `.meta`）
- Test: `Assets/Tests/Editor/MechaArchitectureTests.cs`
- Modify: `docs/superpowers/plans/2026-12-02-enemy-ai-plan.md`（记录实际清单）
- Modify（确有未记录的设计依据时）: `docs/superpowers/specs/2026-10-14-mecha-motion-model.md` 或 `AGENTS.md` 的对应既有小节

> 本 Task 在功能完成后独立执行。清理前 11 个 Task 新增的注释，也清理机娘栈原有注释；不改逻辑、命名、成员顺序、目录、序列化配置或 `.meta`。

- [ ] **Step 1: 保存基线并写代码等价校验**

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

- [ ] **Step 2: 写失败的注释护栏**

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

- [ ] **Step 3: 删除不复述代码价值的注释**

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

- [ ] **Step 4: 保留方法内的一句话块注释**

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

- [ ] **Step 5: 校验只有注释变化**

Run: `python Temp/compare-comment-edits.py`
Expected: 每个机娘 `.cs` 的最后一列均为 `True`，退出码 0；出现 `False` 时先恢复该文件的基线，再重新整理，禁止改逻辑迎合校验。

Run Unity Test Runner（EditMode）：`MechaArchitectureTests.MechaCommentsOnlyLabelCodeBlocks`
Expected: PASS。

Run: `git diff --check -- Assets/Scrips/Characters/MechaPlayer Assets/Tests/Editor/MechaArchitectureTests.cs docs/superpowers/plans/2026-12-02-enemy-ai-plan.md`
Expected: 无输出。

逐个查看源码 diff，确认除注释外没有成员、命名、顺序或序列化配置变化，没有 `.meta` 改动；将实际处理清单与保留/删除结论附到本 Task 的「执行记录」小节。

- [ ] **Step 6: 构建与回归**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none`
Expected: 0 error。

Run Unity Test Runner（EditMode）：`MechaArchitectureTests`、`MechaIntentTests`、`MechaCurveSamplerTests`、`MechaThrusterHorizontalTests`、`MechaThrusterVerticalTests`、`MechaCapsuleSizingTests`、`MechaDashCurveTests`、`MissileLauncherTests`、`MissileTests` 及 `CharacterModelSwitcher` 相关测试。
Expected: 全部通过，Unity Console 没有编译错误。

本 Task 不改逻辑，不重复前序 Task 的 Play 手感验证；若 Unity 已因编译进入 Play，则停止并回读 `is_playing == false`。

- [ ] **Step 7: 提交**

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
- 已执行：Step 10 按授权独立提交。

#### Task 12

执行时在此填写实际处理的文件、删除/保留的注释数量、代码等价比较结果和测试证据；未执行前不写「完成」。

---

## 自检

**规格覆盖**：
- §2 A/B（Animancer + MechaSO）→ Task 5 Step 4/5
- §2 C（射击树复用 + Humanoid）→ Task 3（解耦）+ Task 6（复用）
- §2 D（Intent 上移）→ Task 2 + Task 3
- §2 E（导弹）→ **本轮修订**：Task 1（`Missile` 电平）+ Task 2（`AttackTarget`）+ Task 8（玩家触发上移）+ Task 11（敌人导弹）
- §2 F（敌人 prefab）→ Task 5 Step 5 + Task 10
- §2 G（GroundFloat）→ Task 5 Step 3 的 `MechaThruster` 构造
- §3.1 `IMechaAgent` → Task 2 Step 3
- §3.2 `MechaRuntimeData` → Task 1 Step 5
- §3.3 输入采集在宿主 → Task 3 Step 4
- §3.4 射击树电平 → Task 3 Step 5
- §4.2 组合根 → Task 5 Step 3
- §4.4 分层 → Task 6 Step 2
- §4.5 敌人开火 → Task 6 Step 4
- §5 prefab 结构 → Task 5 Step 5 + Task 10 Step 1
- 新增（原设计未覆盖）：敌我归属 → Task 4
- 新增（原设计未覆盖）：玩家可被打 → Task 7
- 注释只保留一句话块说明 → Task 12

**本轮修订（2026-12-03）**：初稿明确「导弹不做」。补入时发现三个必须先解决的问题，因此拆出四个新 Task：

1. **无阵营过滤**：`Projectile.TryFindHit` 只排 `owner` 层级，敌人导弹会清掉身边同伴（`Damage 35` vs `MaxHealth 3`）。→ Task 4，阵营并入 `Targetable` 字段，零新组件、零签名变更。
2. **玩家没有 `Targetable`**：导弹没有制导锚点；且机娘无 `IHitReceiver`，命中不扣血，加导弹在玩法上零收益。→ Task 7，同时补最小受击。
3. **`MechaMissileMount` 与 `MechaPlayer` 硬绑**（`RequireComponent` / `Input.MechaActions` / `LockOnController`）。→ Task 1/2 预留意图与目标出口，Task 8 把触发上移并抽出 `MissileSocket`。

**缺口**：§4.3 手掌朝向改为推导（`MechaFiringAim.cs:69-77`）没有对应 Task。Task 6 选择「敌人开火走 `AttackTargetPosition`，不复用 `MechaFiringAim`」，所以这条改动对敌人无用；但它对机娘仍是既有精度问题。
**处置**：不纳入本计划，作为独立后续任务。本计划的功能不受影响。

**类型一致性**：
- `IMechaAgent` 在 Task 2 Step 3 定义 8 个成员；Task 6 Step 4 追加 `Weapon` 与 `AttackTargetPosition`，共 10 个。两处需同步，Task 6 Step 4 已显式列出新增代码。
- `MechaIntent` 在 Task 1 变成 6 参（`fireHeld` 之后加 `Missile`）；Task 5/6/11 的所有构造点已按 6 参书写。
- `EnemyBrain` 构造函数在 Task 6 是 4 参，Task 11 Step 4 扩到 5 参（加 `missileInterval`），并给出 `Tick` 全文。
- `EnemySO` 字段按 Task 推进顺序增量追加：`StopDistance`（Task 5）→ 感知与 `FireInterval`（Task 6）→ `MissileInterval`（Task 11），每一步都是「在上一段之后追加」，不要整文件覆盖。

**执行顺序**：Task 1 → 2 → 3 → **4** → 5 → 6 → 7 → 8 → 9 → 10 → 11 → 12。

Task 4 是唯一「不改就出 bug」的项，必须在任何敌人开火/放导弹之前落地；Task 7 与 8 只依赖 Task 1/2 的契约形状，可以并行插入；Task 11 必须在 Task 4 之后，否则 AI 会互炸。Task 12 只做注释整理，放在功能改动与回归之后，避免与结构改动混在一个 diff。
