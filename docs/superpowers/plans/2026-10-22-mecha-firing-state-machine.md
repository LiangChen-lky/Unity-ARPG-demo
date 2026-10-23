# 机娘开火子系统升级为状态机 实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把 `MechaFiringController` 升级为 `MechaFiringStateMachine`（Idling / Shooting 两态），修掉「开火动画播完不结束、上半身卡在最后一帧」的缺陷。

**Architecture:** 开火子系统沿用移动状态机的形状——`StateMachine` 基类 + `MechaFireState` 抽象基类 + 两个状态。冷却**不是计时器**，而是「当前在 ShootingState」这个事实本身：进 Shooting 即冷却中，播完切回 Idling 即可再次开火。开火门限在按下瞬间实时读取 `currentState`，不订阅任何事件。

**Tech Stack:** Unity 6000.5.3f1、C#、Input System、Animancer 8.2.2 Pro、NUnit EditMode

**设计依据：** `docs/superpowers/specs/2026-10-21-mecha-firing-design.md`（其 §1.3「退化为普通类」在本计划中作废）

---

## 背景：为什么必须升级

当前 `MechaFiringController` 是普通 C# 类，**没有 `Exit()` 生命周期**，因此没有任何地方负责「把上半身交还」。实测现象：开火剪辑播完后 `AnimancerState` 仍持有满权重，Layer 1 的遮罩把上半身永久冻结在开火末帧，移动动画的腿照常但上身不动。

对比既有的一次性动画状态，收尾都写在 `Exit()`：

| 文件 | 收尾 |
|---|---|
| `MechaDashState.cs:30` | `dashingAnimationState.Events(this).OnEnd = FinishDash;` |
| `MechaLandingState.cs:22` | `landingAnimationState.Events(this).OnEnd = OnLandingAnimationEnded;` |
| `MechaStoppingState.cs:26` | `stoppingAnimationState.Events(this).OnEnd = FinishStop;` |

状态机天然保证 Enter/Exit 成对，收尾写进 Exit 就不会漏。

---

## 关键设计决策

### 冷却 = 状态，不设计时器

剪辑时长就是 ShootingState 的持续时间。于是：

| 在 IdlingState | 在 ShootingState |
|---|---|
| 可开火 | 冷却中 |

不需要 `cooldownRemaining` 字段、`StartCooldown()`、`TickCooldown()`，也不需要 `MechaPlayer.Update()` 驱动。**`MechaFiringData.Cooldown` 字段随之删除**（它只在「没配剪辑」时有意义，而没配剪辑时开火根本无法工作）。

### 订阅放在 Idling 状态，不放在状态机

`Fire.started` 的订阅写在 `MechaFireIdlingState.Enter`，退订写在 `Exit`。

**这样「只在待命时能开火」由状态本身保证**——不在 Idling 状态就收不到回调，不需要 `currentState != IdlingState` 这种判断。状态机因此只剩构造函数。

**为什么 `StateEntered` 那套被废弃**：订阅者必须全程存活才能收到一次性事件。若把 `StateEntered` 订阅放进状态，Idling 在 `Enter` 时订阅，会错过它进入之前已经发生的「移动状态切到 Dash」，导致冲刺中可开火。`Fire.started` 没有这个问题——它是随时可能发生的独立输入，不存在「错过历史」。

**门限读移动状态机的当前状态**：`MechaMovementStateMachine.CurrentState` 是新增的一行只读属性（`StateMachine.currentState` 是 `protected`，`:24` 的 `CurrentStateName` 是既有先例）。

**已知边界**：Input System 回调在 `Update` 之前触发，所以读到的是上一帧末的移动状态。同一帧内同时按 Throttle 和左键属于人类做不到的边界，不处理。

### 不暴露 `Data` / `Layer` 属性到状态机

与 `MechaMovementStateMachine` 同构——它只暴露 `MechaPlayer`、`IntentReader`、`ReusableData`（后两个是自己 new 的）。`FiringData` 与 `AnimancerLayer` 都是借来的，放在 `MechaFireState` 基类作为 `protected` 访问器给两个状态用，不进机器。

### 要基类

`IState` 有 5 个方法，两个状态若各自实现，会有 **7 个空方法**。基类把它们变成 `virtual` 空实现，状态只 override 真正需要的：Idling 1 个、Shooting 2 个。这不是「把重复改个名字」，是**删掉可以直接删除的代码**。项目既有 `MechaMovementState` 也是同样形状。

---

## 文件结构

| 文件 | 动作 | 职责 |
|---|---|---|
| `Assets/Scrips/Characters/MechaPlayer/Firing/MechaFiringStateMachine.cs` | 新建 | 持有 MechaPlayer 与两个状态，构造函数配遮罩 |
| `Assets/Scrips/Characters/MechaPlayer/Firing/State/MechaFireState.cs` | 新建 | 抽象基类：5 个虚方法 + FiringData/Layer 访问器 |
| `Assets/Scrips/Characters/MechaPlayer/Firing/State/MechaFireIdlingState.cs` | 新建 | 待命：层权重归零、订阅 Fire、门限 |
| `Assets/Scrips/Characters/MechaPlayer/Firing/State/MechaFireShootingState.cs` | 新建 | 开火：播剪辑、OnEnd 切回 Idling、Exit 淡出 |
| `Assets/Scrips/Characters/MechaPlayer/Firing/MechaFiringController.cs` | 删除 | 被状态机取代 |
| `Assets/Scrips/Characters/MechaPlayer/Data/Firing/MechaFiringData.cs` | 改 | 删 `Cooldown` 字段 |
| `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/MechaMovementStateMachine.cs` | 改 | 加 `public IState CurrentState => currentState;` |
| `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs` | 改 | `FiringController` → `FiringStateMachine`，接线 3 处 |
| `Assets/Tests/Editor/MechaFiringTests.cs` | 新建 | 资产配平测试 |

**四个类必须一起建。** 状态机构造函数里 `new MechaFireIdlingState(this)` / `new MechaFireShootingState(this)`，三个类互相引用，拆开提交会得到编译失败的历史。

---

## Task 1: 四个类一起落地

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/Firing/MechaFiringStateMachine.cs`
- Create: `Assets/Scrips/Characters/MechaPlayer/Firing/State/MechaFireState.cs`
- Create: `Assets/Scrips/Characters/MechaPlayer/Firing/State/MechaFireIdlingState.cs`
- Create: `Assets/Scrips/Characters/MechaPlayer/Firing/State/MechaFireShootingState.cs`

- [ ] **Step 1: 新建抽象基类**

```csharp
using Animancer;

public abstract class MechaFireState : IState
{
    protected readonly MechaFiringStateMachine StateMachine;

    protected MechaFireState(MechaFiringStateMachine stateMachine)
    {
        StateMachine = stateMachine;
    }

    protected MechaFiringData FiringData => StateMachine.MechaPlayer.Data.FiringData;

    protected AnimancerLayer Layer => StateMachine.MechaPlayer.Animancer.Layers[MechaFiringStateMachine.LayerIndex];

    public virtual void Enter() { }

    public virtual void Exit() { }

    public virtual void HandleInput() { }

    public virtual void Update() { }

    public virtual void PhysicsUpdate() { }
}
```

- [ ] **Step 2: 新建状态机**

```csharp
using System;

public class MechaFiringStateMachine : StateMachine
{
    public const int LayerIndex = 1;

    public MechaPlayer MechaPlayer { get; }

    public MechaFireIdlingState IdlingState { get; }
    public MechaFireShootingState ShootingState { get; }

    public MechaFiringStateMachine(MechaPlayer mecha)
    {
        MechaPlayer = mecha;

        // 遮罩为空时 Animancer 会静默换成默认遮罩（全身），开火剪辑会盖住腿部。
        if (mecha.Data.FiringData.UpperBodyMask == null)
        {
            throw new InvalidOperationException(
                nameof(MechaFiringData) + " 没有指定 " + nameof(MechaFiringData.UpperBodyMask) + "，开火会覆盖移动动画的腿部。");
        }

        // 层不存在时索引器按需新建；GetLayer 只取不建，越界会直接抛。
        mecha.Animancer.Layers[LayerIndex].Mask = mecha.Data.FiringData.UpperBodyMask;

        IdlingState = new MechaFireIdlingState(this);
        ShootingState = new MechaFireShootingState(this);
    }
}
```

- [ ] **Step 3: 新建 Idling 状态**

```csharp
using UnityEngine.InputSystem;

public class MechaFireIdlingState : MechaFireState
{
    public MechaFireIdlingState(MechaFiringStateMachine stateMachine) : base(stateMachine) { }

    // 进待命即退订；不在待命状态时收不到开火回调，门限天然生效。
    public override void Enter()
    {
        Layer.StartFade(0f, 0f);
        StateMachine.MechaPlayer.Input.MechaActions.Fire.started += OnFireStarted;
    }

    public override void Exit()
    {
        StateMachine.MechaPlayer.Input.MechaActions.Fire.started -= OnFireStarted;
    }

    // 冲刺与停步占用了本步的位移权。
    private void OnFireStarted(InputAction.CallbackContext context)
    {
        if (StateMachine.MechaPlayer.MovementStateMachine.CurrentState is MechaDashState or MechaStoppingState)
        {
            return;
        }

        StateMachine.ChangeState(StateMachine.ShootingState);
    }
}
```

- [ ] **Step 4: 新建 Shooting 状态**

```csharp
using Animancer;

public class MechaFireShootingState : MechaFireState
{
    private AnimancerState shootingState;

    public MechaFireShootingState(MechaFiringStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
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

    private void OnShootingEnded()
    {
        StateMachine.ChangeState(StateMachine.IdlingState);
    }
}
```

- [ ] **Step 5: 刷新 Unity 让新文件进 csproj**

Run（MCP）: `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`

Expected: `is_compiling` 变 false、`ready_for_tools` 为 true。**必须先做这步**——Unity 生成的 `.csproj` 不含新文件时 `dotnet build` 会报 `CS0246` 假失败。

- [ ] **Step 6: 编译验证**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: 报 `CS1061: MechaMovementStateMachine 未包含 CurrentState` —— Task 2 才加，属预期。其余错误应为 0。

- [ ] **Step 7: Commit**

```bash
git add Assets/Scrips/Characters/MechaPlayer/Firing
git commit -m "射击：新增开火状态机与待命/开火两态"
```

---

## Task 2: 组合根切换与状态暴露

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/MechaMovementStateMachine.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs`
- Delete: `Assets/Scrips/Characters/MechaPlayer/Firing/MechaFiringController.cs`

- [ ] **Step 1: 暴露移动状态机的当前状态**

在 `MechaMovementStateMachine.cs` 的 `CurrentStateName` 属性（`:24`）之前加：

```csharp
    public IState CurrentState => currentState;
```

- [ ] **Step 2: 换字段**

把 `MechaPlayer.cs:24` 的

```csharp
    public MechaFiringController FiringController { get; private set; }
```

改为

```csharp
    public MechaFiringStateMachine FiringStateMachine { get; private set; }
```

- [ ] **Step 3: 换构造**

把 `Awake` 里 `:46` 的

```csharp
        FiringController = new MechaFiringController(this);
```

改为

```csharp
        FiringStateMachine = new MechaFiringStateMachine(this);
```

- [ ] **Step 4: 删掉生命周期里的开火调用**

把 `:69-77` 的 `OnEnable` / `OnDisable` **整个删除**——`MechaPlayer` 不再需要为开火做任何事，订阅由 `MechaFireIdlingState` 自己的 `Enter` / `Exit` 负责。

- [ ] **Step 5: 删掉 Update 里的开火驱动**

把 `Update` 里 `:83` 的 `FiringController.Update();` **整行删除**。

**注意不要改成 `FiringStateMachine.Update()`**——`StateMachine.Update()` 是非虚方法，派生类再声明同名方法会触发 `CS0108` 隐藏基类，`MechaPlayer` 调到派生版本，基类的状态分发被静默绕过。开火状态不需要逐帧驱动，删掉即可。

- [ ] **Step 6: 进初始状态**

在 `Start()` 里 `MovementStateMachine.ChangeState(...)` 之后加：

```csharp
        FiringStateMachine.ChangeState(FiringStateMachine.IdlingState);
```

- [ ] **Step 7: 删除旧控制器**

```bash
git rm Assets/Scrips/Characters/MechaPlayer/Firing/MechaFiringController.cs Assets/Scrips/Characters/MechaPlayer/Firing/MechaFiringController.cs.meta
```

- [ ] **Step 8: 刷新并编译**

Run（MCP）: `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`
Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: `0 Error(s)`，且 Console 无 error

- [ ] **Step 9: 确认新文件真的被编译**

Run: `grep -n "MechaFiringStateMachine\|MechaFireState\|MechaFireIdlingState\|MechaFireShootingState" Assembly-CSharp.csproj`
Expected: 4 行 `<Compile Include=...>` 命中。**缺任何一行说明 Step 8 没生效，0 error 是假绿。**

- [ ] **Step 10: Commit**

```bash
git add Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/MechaMovementStateMachine.cs
git commit -m "射击：组合根改用开火状态机，删除旧控制器"
```

---

## Task 3: 删除废弃的 Cooldown 字段

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/Firing/MechaFiringData.cs`
- Modify: `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`

- [ ] **Step 1: 从数据类删字段**

把 `MechaFiringData.cs:14-16` 的

```csharp
    [field: Tooltip("没有配置剪辑时使用的冷却秒数；配了剪辑则以剪辑时长为准。")]
    [field: SerializeField]
    public float Cooldown { get; private set; } = 0.3f;
```

**整段删除**。文件应只剩 `Animation` 与 `UpperBodyMask` 两个字段。

- [ ] **Step 2: 刷新让 Unity 重写资产**

Run（MCP）: `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`

Expected: `Mecha.asset` 里的 `<Cooldown>k__BackingField` 行被 Unity 自动移除。

- [ ] **Step 3: 确认资产已清理**

Run: `grep -n "Cooldown" Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`
Expected: **无输出**（0 命中）。

若仍有残留，说明 Unity 没重写资产，手动删除该行后再刷新一次。

- [ ] **Step 4: 编译验证**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: `0 Error(s)`

- [ ] **Step 5: Commit**

```bash
git add Assets/Scrips/Characters/MechaPlayer/Data/Firing/MechaFiringData.cs Assets/ScriptableObjects/Characters/Mecha/Mecha.asset
git commit -m "射击：删除废弃的开火冷却字段"
```

---

## Task 4: 测试

**Files:**
- Create: `Assets/Tests/Editor/MechaFiringTests.cs`

- [ ] **Step 1: 写测试**

```csharp
using Animancer;
using NUnit.Framework;
using UnityEditor;

public class MechaFiringTests
{
    private const string MechaAssetPath = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";

    [Test]
    public void FiringClipIsConfigured()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null);
        Assert.That(mecha.FiringData, Is.Not.Null);

        ClipTransition animation = mecha.FiringData.Animation;
        Assert.That(animation, Is.Not.Null);
        Assert.That(animation.Clip, Is.Not.Null, "开火剪辑缺失：开火会直接抛异常。");
        Assert.That(animation.Clip.length, Is.GreaterThan(0f), "剪辑时长决定冷却，必须为正。");
    }

    [Test]
    public void UpperBodyMaskIsConfiguredAndExcludesLegs()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null);

        AvatarMask mask = mecha.FiringData.UpperBodyMask;
        Assert.That(mask, Is.Not.Null, "没有指定上半身遮罩，开火会覆盖移动动画的腿部。");
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Body), Is.True);
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm), Is.True);
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm), Is.True);
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg), Is.False, "腿部必须被遮罩排除。");
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg), Is.False, "腿部必须被遮罩排除。");
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Root), Is.False, "Root 必须被遮罩排除。");
    }
}
```

- [ ] **Step 2: 跑测试**

先 `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`，再 `run_tests(mode="EditMode")`，读 `%LOCALAPPDATA%\..\LocalLow\DefaultCompany\ARPG demo\TestResults.xml`。

Expected: `MechaFiringTests` 2 个用例全过；`MechaArchitectureTests` 6 个仍全过。基线已有的 3 个失败（`ForwardPlusToonShaderTests` 1 个 + `Unity6MigrationBehaviorTests` 2 个）不算回归。

- [ ] **Step 3: Commit**

```bash
git add Assets/Tests/Editor/MechaFiringTests.cs Assets/Tests/Editor/MechaFiringTests.cs.meta
git commit -m "测试：新增开火资产配平用例"
```

---

## Task 5: 文档同步

**Files:**
- Modify: `AGENTS.md`
- Modify: `docs/superpowers/specs/2026-10-21-mecha-firing-design.md`

- [ ] **Step 1: AGENTS.md 登记输入例外**

在 `### Input` 段末尾加：

```markdown
- Event-style inputs are subscribed by their consumer, not routed through
  `MechaIntent`: `MechaFireIdlingState` subscribes `Fire.started` in its
  `Enter` and unsubscribes in `Exit`, and `PlayerLockOnController` subscribes
  `LockOn.started`. `MechaIntent` carries levels only.
```

- [ ] **Step 2: AGENTS.md 登记开火状态机**

在 `### Mecha Character` 段 bullet 末尾加：

```markdown
- Firing is a peer state machine, not a movement state: `MechaFiringStateMachine`
  owns Animancer layer 1 with `MechaFiringData.UpperBodyMask` and does nothing
  else. `MechaFireIdlingState.Enter` fades that layer to zero and subscribes
  `Fire.started`; `Exit` unsubscribes. `MechaFireShootingState.Exit` unbinds
  `OnEnd` and fades the layer out. There is no cooldown timer: being in
  `ShootingState` *is* the cooldown. Fire gating blocks only `MechaDashState` /
  `MechaStoppingState`, read from `MechaMovementStateMachine.CurrentState`.
```

- [ ] **Step 3: spec 标注 §1.3 作废**

在 `docs/superpowers/specs/2026-10-21-mecha-firing-design.md` 的 §1.3 开头加：

```markdown
> **2026-10-22 作废：** 本节的「退化为普通 C# 类」判据被实测推翻——普通类没有
> `Exit()`，开火播完后无人把上半身交还，层权重保持 1，上半身永久冻结在末帧。
> 已升级为 `MechaFiringStateMachine`（Idling / Shooting），见
> `docs/superpowers/plans/2026-10-22-mecha-firing-state-machine.md`。
```

- [ ] **Step 4: Commit**

```bash
git add AGENTS.md docs/superpowers/specs/2026-10-21-mecha-firing-design.md
git commit -m "文档：登记开火状态机与事件型输入例外"
```

---

## Task 6: Play 验收

**Files:** 无（手测）

- [ ] **Step 1: 跑动中开火**

进入 Play，按住 W 跑动，点鼠标左键。
Expected: 上身播 `shoot_s1_start`，腿部继续跑动；**播完后上半身回到跑动姿势**（本次修复的核心）。

- [ ] **Step 2: 连点验证冷却**

快速连点左键 5 次。
Expected: 只有第一下开火，0.33 s（剪辑时长）内其余无效。

- [ ] **Step 3: 飞行中开火**

按 Space 起飞，保持飞行中按左键。
Expected: 开火正常，飞行循环不受影响，播完上身回到飞行姿势。

- [ ] **Step 4: Dash 与停步被拦**

跑动中按 Throttle 进 Dash，立刻按左键；松开移动键进入停步，再按左键。
Expected: 两次都无开火反应。

- [ ] **Step 5: 反复开火不累积**

连续开火 5 次，每次等播完。
Expected: 每次都能正常播完并回到移动姿势，不出现上半身僵住。

- [ ] **Step 6: 落地/冲刺后仍可开火**

落地硬直结束、冲刺结束后各按一次左键。
Expected: 都能开火（门限只在 Dash / Stopping 期间拦截）。

---

## 自检

**缺陷覆盖：**

| 现象 | 对应任务 |
|---|---|
| 开火播完不结束 | Task 1 `OnShootingEnded` → Idling |
| 上半身卡在末帧 | Task 1 Idling 淡出 + Shooting `Exit` 淡出 |
| 旧控制器无 `Exit` | Task 2 删除 |
| 层权重为 0 时下次开火能否恢复 | Animancer `SetLayerWeightOnPlay`（`AnimancerLayer.cs:904-906`），Play 验收 Step 5 覆盖 |

**简化覆盖：**

| 删除项 | 位置 |
|---|---|
| `cooldownRemaining` / `StartCooldown` / `TickCooldown` | 设计决策「冷却 = 状态」 |
| `isBlocked` / `StateEntered` 订阅 | 设计决策「订阅放在 Idling 状态」 |
| `MechaPlayer.Update()` 里的开火驱动 | Task 2 Step 5 |
| `MechaFiringData.Cooldown` | Task 3 |

**已识别的坑：**

| 坑 | 处理 |
|---|---|
| `UpperBodyMask` 为 null 时 Animancer 静默换成全身遮罩 | Task 1 Step 2 构造判空抛异常 |
| 新文件不进 `.csproj` ⇒ `dotnet build` 假绿 | Task 1 Step 5-6、Task 2 Step 8-9 |
| `Update()` 重名隐藏基类（CS0108） | Task 2 Step 5 显式警告 |
| 删字段后资产残留 | Task 3 Step 2-3 校验 grep 无命中 |
