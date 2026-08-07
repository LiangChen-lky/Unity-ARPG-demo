# 设计：未锁定 Run 起步动画（PlayerRunningStartState）

日期：2026-08-07
状态：已确认（用户逐段确认）

## 背景

未锁定移动从 `Idle` 静止起步时，当前 `OnMove` 直接切 `PlayerRunningState` 播前向循环动画，缺起步动作。BBB 资产提供 `MoveStart/Run/*_Start_L0/L45/L90/L135/R45/R90/R135.fbx` 8 个方向起步 clip，当前代码零引用。

本项目已有 MotionDriver（烘焙 SpeedCurve 驱动 Rigidbody 水平速度）+ AnimationMotionBaker 管线（Stop/Dodge/Combo 均以 AnimationMotionData 消费），起步动画应复用同一模式。

## 决策记录（与用户逐项对齐）

| 问题 | 结论 |
|---|---|
| 触发时机 | 仅 `Idle` 静止起步进 Run 时播；Dodge/Dash 结束、Walk→Run 切换等路径不播 |
| 松键行为 | Start 播完前松键 → 直接回 `Idle`（无停止动画；后续不满意可改停止） |
| 结束判定 | Animancer 动画 `Ended` 事件 → 切 `PlayerRunningState` |
| 方向选择 | Enter 时按 `GetMovementDirection()` 八向分桶选定，**整个起步期间不变**（MotionDriver 方向一次锁定，不支持中途换向） |
| 锁定交互 | 锁定移动不用起步；起步期间 `FacingTarget` 非空 → 立即切 `PlayerAimMoveState` |
| 起步位移 | 起步动画驱动位移：烘焙 SpeedCurve，经 MotionDriver 写入 Rigidbody |
| 起步旋转 | RotationCurve 忽略，旋转交给现有代码旋转（RotateTowardTargetRotation），与 Stopping 一致 |
| 数据 | 独立 `PlayerRunStartData`，挂 `PlayerGroundedData` |

## 数据流

```
Idle（OnMove）
  → FacingTarget != null ? AimMoveState
  → ShouldSprint ? SprintingState
  → ShouldWalk ? WalkingState
  → 否则 RunningStartState
      Enter: 八向分桶选 1 个 MotionData → Play(animation) + motionDriver.Begin(data, direction)
      Update: motionDriver.SetNormalizedTime(animState.NormalizedTime)
      PhysicsUpdate: RotateTowardTargetRotation() + motionDriver.PhysicsUpdate()
      OnEnd → ChangeState(RunningState)
      OnMovementCanceled → ChangeState(IdlingState)
      Exit: motionDriver.Stop()
```

## 架构与组件

### 1. `PlayerRunStartData`（新建，`Data/States/Grounded/Moving/PlayerRunStartData.cs`）

```csharp
[Serializable]
public class PlayerRunStartData
{
    // 8 向起步动画（顺序固定：L0/L45/L90/L135/L180/R135/R90/R45），每份含动画 + 烘焙位移曲线。
    [field: SerializeField] public AnimationMotionData[] DirectionalMotionData { get; private set; }
}
```

- 数组下标 ↔ 八向桶映射集中一处（静态方法，可测试）：输入方向角 → 桶下标。
- 参照 `PlayerStopData`（三个独立 MotionData 字段）与 `PlayerDodgeData.MotionData` 的命名/注释风格。

### 2. `PlayerRunningStartState`（新建，`Statemachine/Movement/State/Grounded/Moving/PlayerRunningStartState.cs`）

继承 `PlayerLocomotionState`（自动获得锁定兜底），结构完全复刻 `PlayerStoppingState`：

- 字段：`MotionDriver motionDriver`、`AnimancerState startAnimationState`、`AnimationMotionData currentMotionData`、`int directionIndex`
- `Enter`：
  - `MovementSpeedModifier = RunData.SpeedModifier`
  - 八向分桶：`GetMovementDirection()` 的角度 → 桶下标 → 取 `RunStartData.DirectionalMotionData[index]`
  - `startAnimationState = Player.Animancer.Play(data.Animation)`；`startAnimationState.Events(this).OnEnd = OnStartEnded`
  - `motionDriver.Begin(data, GetMovementDirection())`
- `Update`：`base.Update()` + `motionDriver.SetNormalizedTime(startAnimationState.NormalizedTime)`
- `PhysicsUpdate`：`base.PhysicsUpdate()` + `RotateTowardTargetRotation()` + `motionDriver.PhysicsUpdate()`
- `Exit`：`motionDriver.Stop()`、`startAnimationState = null`、`base.Exit()`
- `OnStartEnded`：`ChangeState(RunningState)`
- `OnMovementCanceled`：`ChangeState(IdlingState)`
- 订阅/取消：`AddInputActionCallbacks`/`RemoveInputActionCallbacks` 配对（Movement.canceled）

### 3. 接线修改

`PlayerGroundedState.OnMove`（现有 PlayerGroundedState.cs:94）：

```csharp
protected virtual void OnMove()
{
    if (stateMachine.ReusableData.FacingTarget != null)
    {
        stateMachine.ChangeState(stateMachine.AimMoveState);
        return;
    }
    if (stateMachine.ReusableData.ShouldSprint) { ChangeState(SprintingState); return; }
    if (stateMachine.ReusableData.ShouldWalk) { ChangeState(WalkingState); return; }
    stateMachine.ChangeState(stateMachine.RunningStartState);
}
```

`PlayerMovementStateMachine` 注册 `RunningStartState`（与 `RunningState` 并列）。

### 4. 烘焙（资产活）

- 8 个 `Jog_Start_*.fbx`：确认导入（**不循环**、取帧合理、clip 名对方向），在 `Player.asset` 的 `RunStartData.DirectionalMotionData` 数组挂入。
- `AnimationMotionBakerWindow`（Tools → Animation → Animation Motion Baker）扫描：Scanner 用 `NextVisible(true)` + 类型名匹配，**数组元素 MotionData 天然可扫**（propertyPath 含 `Array.data[i]`），无阻断。
- 烘焙产出 SpeedCurve/BakedDuration；RotationCurve 存在但运行期忽略（代码旋转接管）。

## 错误处理

- `RunStartData.DirectionalMotionData` 缺失或某元素 Clip 为空：遵循项目防御性编程约定，`Enter` 抛异常明确失败（而非静默 return），开发期定位。
- 八向分桶边界（45° 邻接处）：用 `Mathf.RoundToInt(angle / 45f)` 取最近桶，溢出 clamp。
- `Ended` 与锁定切换竞态：`OnStartEnded` 回调检测 `FacingTarget` 非空 → 切 `AimMoveState`，否则 `RunningState`。

## 测试（EditMode 守门）

1. `OnMove` 触发接线：`FacingTarget==null && !ShouldSprint && !ShouldWalk` → `RunningStartState`；各优先级分支正确。
2. 八向分桶：输入角度 → 桶下标映射（0°/45°/90°/…/315° 边界）纯函数测试。
3. `Enter` 时 `OnEnd` 已订阅、`Exit` 时取消（配对约定守门）。
4. 编译 0 error + 既有 CombatArchitectureTests 全绿。

## 范围外（明确不做）

- 锁定移动起步（Strafe 起步）。
- Walk/Sprint 档起步（后续按需同模式扩展）。
- 每帧动态换向（MotionDriver 不支持，起步短、收益低）。
- 起步动画的 RotationCurve 生效。
