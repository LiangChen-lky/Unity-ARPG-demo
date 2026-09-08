# RunStart 阶段一：L0 曲线完全控制（BBB 同构）实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把 PlayerRunningStartState 从「曲线速度 + 全程代码转向」改为「T 前完全曲线控制（RotationCurve 转身 + SpeedCurve 沿 forward）、T 后交还输入」，在单方向 L0 上验证机制，数据类不动。

**Architecture:** 只改 `PlayerRunningStartState.cs` 一个文件。曲线段暂停代码预测转向，新增 `ApplyCurveRotation`（RotationCurve 增量驱动 yaw）与 `ResetRotationForInputTransition`（交权时对齐代码转向起点，BBB `AlignAndResetForInputTransition` 同构）；L0 的 RotationCurve 恒 0，机制就位但不触发，供八向阶段复用。`PlayerRunStartData` 结构、`Player.asset` 资产全部不动。

**Tech Stack:** Unity 6000.5.3f1、Animancer 8.2.2、Rigidbody（MoveRotation / linearVelocity）、现有 HFSM。

**前置事实（已核查，勿改动）：**
- Player Animator `m_ApplyRootMotion = 0` → 动画 root rotation 不写 transform，曲线转身无竞争。
- `PlayerRunStartData.MotionControlEndTime = 0.75f`、`VelocityBlendDuration = 0.15f`，bakedDuration = 1.0667s（0.75 < 1.0667 合法）。
- `AnimationMotionData` 公开只读属性：`SpeedCurve` / `RotationCurve` / `BakedDuration` / `Animation`。
- `PlayerMovementState.Rotate()`/`Move()` 以 `MovementSpeedModifier == 0` 早退——本状态置 0 后基类 `PhysicsUpdate` 不产生位移与转向，全部由本状态显式写入。

---

### Task 1: 改造 PlayerRunningStartState 为 BBB 同构曲线控制

**Files:**
- Modify: `Assets/Scrips/Characters/Player/Statemachine/Movement/State/Grounded/Moving/PlayerRunningStartState.cs`（整个文件）

- [ ] **Step 1: 用以下完整内容替换整个文件**（改动点：删 `curveDirection` 字段、新增 `lastCurveYaw`；`PhysicsUpdate` 转向时机；新增 `ApplyCurveRotation` / `ResetRotationForInputTransition`；`UpdateHorizontalMotion` 曲线段转身 + forward 速度 + 交权衔接）

```csharp
using Animancer;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Run 起步状态：单时间点交权（BBB Mixed 同构）。
/// T = MotionControlEndTime 前完全曲线控制——转身由 RotationCurve 增量驱动（L0 恒 0）、
/// 速度沿动画当前 forward；T 后交还输入——代码预测转向接管 + 速度 SmoothDamp 收敛 Run。
/// 全程只写一次 Rigidbody 水平速度与旋转并保留垂直速度。
/// </summary>
public class PlayerRunningStartState : PlayerLocomotionState
{
    private readonly PlayerRunStartData runStartData;

    private AnimancerState startAnimationState;
    private Vector3 inputVelocity;
    private Vector3 inputDampVelocity;
    private float animationTime;
    private float normalizedTime;
    private bool hasAnimationTime;
    // 是否已越过交权点进入输入段；输入平滑以交权时刻的真实速度为起点，保证与曲线尾速连续。
    private bool inputBlendStarted;
    // 曲线转身增量缓存：上一帧的累计 yaw，本帧差值即为增量；Exit 清零防下次进入瞬回。
    private float lastCurveYaw;

    public PlayerRunningStartState(PlayerMovementStateMachine stateMachine) : base(stateMachine)
    {
        runStartData = stateMachine.Player.Data.GroundedData.RunStartData;
    }

    #region IState Methods

    public override void Enter()
    {
        base.Enter();

        runStartData.Validate();

        // 基类 Move/Rotate 以 modifier=0 早退，水平速度只由本状态按单时间点交权写入。
        stateMachine.ReusableData.MovementSpeedModifier = 0f;
        stateMachine.ReusableData.CurrentJumpForce = AirborneData.JumpData.MediumForce;

        startAnimationState = stateMachine.Player.Animancer.Play(runStartData.MotionData.Animation);
        startAnimationState.Events(this).OnEnd = OnStartAnimationEnded;

        BeginHorizontalMotion();
    }

    public override void Exit()
    {
        StopHorizontalMotion();
        startAnimationState = null;
        base.Exit();
    }

    public override void Update()
    {
        if (stateMachine.ReusableData.FacingTarget != null)
        {
            stateMachine.ChangeState(stateMachine.AimMoveState);
            return;
        }

        base.Update();

        // Update 只缓存 Animancer 时间，FixedUpdate 消费同一份明确快照，避免两个时钟各自求值。
        animationTime = startAnimationState.Time;
        normalizedTime = startAnimationState.NormalizedTime;
        hasAnimationTime = true;
    }

    public override void PhysicsUpdate()
    {
        base.PhysicsUpdate();

        Vector3 targetHorizontalVelocity =
            GetMovementDirection() * GetMovementSpeed(GroundedData.RunData.SpeedModifier);
        UpdateHorizontalMotion(targetHorizontalVelocity);

        // 曲线段角色朝向完全由动画曲线驱动（ApplyCurveRotation），代码预测转向只在交权后接管。
        if (hasAnimationTime && animationTime >= runStartData.MotionControlEndTime)
        {
            UpdateTargetRotation(GetMovementInput());
            RotateTowardTargetRotation();
        }
    }

    #endregion

    #region Main Methods

    /// <summary>
    /// 初始化输入平滑缓存与曲线转身基线；输入候选以交权时刻的真实速度为起点，因此这里只清零状态。
    /// </summary>
    private void BeginHorizontalMotion()
    {
        animationTime = 0f;
        normalizedTime = 0f;
        inputVelocity = Vector3.zero;
        inputDampVelocity = Vector3.zero;
        lastCurveYaw = 0f;
        hasAnimationTime = false;
        inputBlendStarted = false;
    }

    /// <summary>
    /// 停止后续运动写入但保留 Rigidbody 当前速度，让下一个状态从真实交接结果继续接管。
    /// </summary>
    private void StopHorizontalMotion()
    {
        animationTime = 0f;
        normalizedTime = 0f;
        inputVelocity = Vector3.zero;
        inputDampVelocity = Vector3.zero;
        lastCurveYaw = 0f;
        hasAnimationTime = false;
        inputBlendStarted = false;
    }

    /// <summary>
    /// 按曲线累计 yaw 增量推进角色朝向：上一帧值与当前值的差即本帧增量，只写一次 Rigidbody 旋转。
    /// L0 的 RotationCurve 恒 0（无转身），此机制就位供八向阶段直接复用。
    /// </summary>
    private void ApplyCurveRotation(float curveYaw)
    {
        if (Mathf.Approximately(curveYaw, lastCurveYaw))
        {
            return;
        }

        float deltaYaw = curveYaw - lastCurveYaw;
        lastCurveYaw = curveYaw;

        Quaternion targetRotation =
            stateMachine.Player.Rigidbody.rotation * Quaternion.Euler(0f, deltaYaw, 0f);
        stateMachine.Player.Rigidbody.MoveRotation(targetRotation);
    }

    /// <summary>
    /// 交权衔接（BBB AlignAndResetForInputTransition 同构）：代码转向以当前曲线朝向为起点，
    /// 清空平滑速度与计时，避免 SmoothDampAngle 残留导致交权瞬间突兀转动。
    /// </summary>
    private void ResetRotationForInputTransition()
    {
        stateMachine.ReusableData.CurrentTargetRotation.y =
            stateMachine.Player.Rigidbody.rotation.eulerAngles.y;
        stateMachine.ReusableData.DampedTargetRotationVelocity.y = 0f;
        stateMachine.ReusableData.DampedTargetRotationPassedTime.y = 0f;
    }

    /// <summary>
    /// 单时间点交权：交权点之前完全曲线控制（RotationCurve 转身 + SpeedCurve 沿动画当前 forward）；
    /// 到达交权点后以当时真实速度为起点，SmoothDamp 收敛到 Run 目标速度，与曲线尾速数学连续。
    /// 全程只写一次 Rigidbody 水平速度并保留垂直速度。
    /// </summary>
    private void UpdateHorizontalMotion(Vector3 targetHorizontalVelocity)
    {
        if (!hasAnimationTime)
        {
            return;
        }

        targetHorizontalVelocity.y = 0f;
        Rigidbody rigidbody = stateMachine.Player.Rigidbody;

        if (animationTime < runStartData.MotionControlEndTime)
        {
            // 曲线段：动画说了算，输入完全退出；交权点前不更新输入平滑缓存。
            float sampleTime =
                Mathf.Clamp01(normalizedTime) * runStartData.MotionData.BakedDuration;
            ApplyCurveRotation(runStartData.MotionData.RotationCurve.Evaluate(sampleTime));

            // 速度沿动画当前 forward：跟随曲线转身后的朝向（L0 无转身时等价于锁定输入方向）。
            Vector3 forward = stateMachine.Player.transform.forward;
            forward.y = 0f;
            float curveSpeed = runStartData.MotionData.SpeedCurve.Evaluate(sampleTime);
            Vector3 curveVelocity = forward.normalized * curveSpeed;

            curveVelocity.y = rigidbody.linearVelocity.y;
            rigidbody.linearVelocity = curveVelocity;
            inputBlendStarted = false;
            return;
        }

        // 输入段：首个越过交权点的物理帧以真实速度为起点初始化平滑，保证与曲线尾速连续；
        // 同时把代码转向的起点对齐到曲线结束时的朝向。
        if (!inputBlendStarted)
        {
            Vector3 currentVelocity = rigidbody.linearVelocity;
            inputVelocity = new Vector3(currentVelocity.x, 0f, currentVelocity.z);
            inputDampVelocity = Vector3.zero;
            inputBlendStarted = true;

            ResetRotationForInputTransition();
        }

        inputVelocity = Vector3.SmoothDamp(
            inputVelocity,
            targetHorizontalVelocity,
            ref inputDampVelocity,
            runStartData.VelocityBlendDuration,
            Mathf.Infinity,
            Time.fixedDeltaTime);

        Vector3 blendedVelocity = inputVelocity;
        blendedVelocity.y = rigidbody.linearVelocity.y;
        rigidbody.linearVelocity = blendedVelocity;
    }

    private void OnStartAnimationEnded()
    {
        stateMachine.ChangeState(stateMachine.RunningState);
    }

    #endregion

    #region Input Methods

    protected override void OnMovementCanceled(InputAction.CallbackContext context)
    {
        base.OnMovementCanceled(context);

        stateMachine.ChangeState(stateMachine.IdlingState);
    }

    #endregion
}
```

---

### Task 2: 编译验证

**Files:**
- 无（只读验证）

- [ ] **Step 1: 运行编译检查**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: 0 error（可存在既有警告）。若报错，检查 `ApplyCurveRotation`/`ResetRotationForInputTransition` 引用的 `ReusableData` 字段名（`CurrentTargetRotation.y`、`DampedTargetRotationVelocity.y`、`DampedTargetRotationPassedTime.y`）与 `PlayerReusableData` 一致。

---

### Task 3: EditMode 回归（架构守卫）

**Files:**
- 无（只读验证）

- [ ] **Step 1: 运行相关测试类**

Run（Unity CLI，路径替换为实际 Unity 安装）：
```powershell
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . -testPlatform EditMode -testFilter "PlayerRunStartDataTests|MotionDriverTests|CombatArchitectureTests" -logFile -
```
Expected: 全部通过。已知环境性失败（非本次改动引入，可忽略）：`ForwardPlusToonShaderTests` GPU 用例、`BakerSettingsCopiesWindowConfiguration`（ScriptableSingleton 环境日志）。

- [ ] **Step 2: 确认数据层未改动**

Run: `git diff --stat`
Expected: 仅 `PlayerRunningStartState.cs` 一个文件有改动（PlayerRunStartData.cs、Player.asset、PlayerRunStartDataTests.cs 均不变）。

---

### Task 4: PlayMode 手感验证（用户手动验收，最终标准）

**Files:**
- 无（Unity 编辑器 Play 模式）

- [ ] **Step 1: 打开 SampleScene 进入 Play 模式，逐项验证**

| # | 场景 | 预期 |
|---|---|---|
| 1 | Idle 按 W 正前起步 | 交权前角色朝向锁定无抖动；交权点后平滑前向；速度从曲线尾速（≈2.78 m/s）连续收敛到 Run（≈5 m/s），无卡顿/突变 |
| 2 | Idle 按斜向（如 W+A）起步 | 交权前朝向锁定（相比旧版"边起步边转"的变化点）；交权后平滑转向输入方向，无突兀感 |
| 3 | 起步中途松键 | 立即回 Idle（无停止动画，行为与旧版一致） |
| 4 | 起步中途按攻击 | 正常进 Attack（预输入/取消边界不受影响） |
| 5 | 起步中途锁定目标 | 立即切 AimMove，无瞬回/转角跳变 |
| 6 | 连续多次起步 | 每次起步转角基线一致，无累积漂移（验证 lastCurveYaw 清理） |
| 7 | 对比旧版（可选 git stash 后试） | 差异仅在"交权前朝向行为"；若手感退化可回退 Task 1 改动重新讨论 |

- [ ] **Step 2: 记录结果**：逐项记 通过/不通过 与观感，不通过项反馈到本计划。

---

### Task 5: 提交（需用户显式授权）

**Files:**
- Modify: `Assets/Scrips/Characters/Player/Statemachine/Movement/State/Grounded/Moving/PlayerRunningStartState.cs`
- Add: `docs/superpowers/plans/2026-09-10-runstart-stage1-l0-curve-control.md`（本计划，如未随 spec 提交）

- [ ] **Step 1: 提交前向用户确认**：列出改动文件与提交信息，用户显式同意后才执行。

- [ ] **Step 2: 提交**（提交信息中文、只暂存任务相关文件）

```bash
git add Assets/Scrips/Characters/Player/Statemachine/Movement/State/Grounded/Moving/PlayerRunningStartState.cs
git add docs/superpowers/plans/2026-09-10-runstart-stage1-l0-curve-control.md
git commit -m "RunStart 曲线段改为完全曲线控制：RotationCurve 转身就位并交权后交还代码转向"
```

### Task 6: MotionDriver 曲线模式重构（grill 对齐后新增，行为中性）

**Files:**
- Modify: `Assets/Scrips/Characters/Player/Utilities/Motion/MotionDriver.cs`（扩展：经典模式保留 + 新增曲线模式）
- Modify: `Assets/Scrips/Characters/Player/Statemachine/Movement/State/Grounded/Moving/PlayerRunningStartState.cs`（曲线段委托驱动，删内联 `ApplyCurveRotation`/`lastCurveYaw`）
- Modify: `Assets/Tests/Editor/MotionDriverTests.cs`（新增曲线模式测试，旧 6/6 不动）
- Modify: `AGENTS.md`、`CLAUDE.md`（护栏措辞：curve replay（velocity + rotation）stays in MotionDriver）

- [ ] **Step 1: 扩展 MotionDriver**
  - 新增 `Mode { None, LockedDirection, CurveDriven }`；经典 `Begin(data, direction)` 契约与旧测试零改动；新增 `Begin(data)` 曲线模式（方向跟随 forward + RotationCurve 累计 yaw 增量转身，旋转/速度同帧单写）。
  - `PhysicsUpdate` = 门控 + 采样换算 + 按模式分发到 `ApplyLockedDirectionVelocity` / `ApplyCurveDrivenVelocity`；`ApplyCurveRotation`（增量 + MoveRotation）与 `lastCurveYaw` 缓存（Begin/Stop 清零）进驱动。

- [ ] **Step 2: 状态薄化**
  - `PlayerRunningStartState`：Enter `motionDriver.Begin(data)`、Exit `motionDriver.Stop()`、Update `SetNormalizedTime`；曲线段缩为 `motionDriver.PhysicsUpdate()`；删 `ApplyCurveRotation`、`lastCurveYaw`、曲线段速度写（约 -30 行）；T 门控 / `ResetRotationForInputTransition` / 输入段平滑留状态。

- [ ] **Step 3: 测试**
  - MotionDriverTests 新增（合成曲线，ConfigureMotionData 既有模式）：非零 RotationCurve 增量转身 + 速度方向随 forward；平曲线不转且方向保持；保留 Y；Begin 重入清缓存防瞬回；等首个 SetNormalizedTime。

- [ ] **Step 4: 护栏文字**
  - AGENTS/CLAUDE：velocity writing stays in MotionDriver → curve replay (velocity and rotation writes) stays in MotionDriver；补两种 Begin 模式描述。

- [ ] **Step 5: 编译 + EditMode 回归**：dotnet build 0 error；MotionDriverTests（新旧）+ PlayerRunStartDataTests + CombatArchitectureTests。

- [ ] **Step 6: PlayMode A/B（用户）**：Task 4 清单复用，重点「重构后 L0 手感不变」。

- [ ] **Step 7: 提交（用户授权）**：MotionDriver.cs、PlayerRunningStartState.cs、MotionDriverTests.cs、AGENTS.md、CLAUDE.md、本计划。

- [ ] **Step 8: 状态侧清理（执行中用户确认追加，行为零变化）**
  - 去冗余：`BeginHorizontalMotion`/`StopHorizontalMotion` 同体方法合并为 `ResetHorizontalMotionCaches`（Enter/Exit 共用）；删曲线段死代码 `inputBlendStarted = false`；目标速度移入输入相按需计算（PhysicsUpdate 不再每帧预计算）。
  - 结构：`UpdateHorizontalMotion` 拆 T 分派 + `CurvePhasePhysics`/`InputPhasePhysics` 两相私有方法（与 MotionDriver 的 Apply*Velocity 分派风格对称）；Enter/Exit 统一「驱动→状态」顺序。去冗余后 201→190 行，两相拆分后 205 行（行为等价，结构更清晰）。

---

## 自检记录（执行前核对）

- Spec 覆盖：阶段 1 四项改动（曲线段暂停代码转向 ✓ / 速度沿 forward ✓ / RotationCurve 增量转身就位 ✓ / 交权衔接 + Exit 清理 ✓）全部落在 Task 1。
- 无占位符：所有代码为完整可粘贴内容；PlayMode 验证无法自动断言，明确标注为人工验收（项目惯例：实机手感=最终验收）。
- 类型一致性：`lastCurveYaw`、`ApplyCurveRotation`、`ResetRotationForInputTransition` 命名全文一致；`ReusableData` 三个字段与 `PlayerMovementState` 现有用法一致；`AnimationMotionData.RotationCurve/SpeedCurve/BakedDuration` 为既有公开属性。
