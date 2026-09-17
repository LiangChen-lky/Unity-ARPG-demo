# 机娘一次性动作曲线驱动 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
>
> **状态：Task 1–3 代码已落地；EditMode 全绿；待用户 Play 验收。未提交。**

**Goal:** Stop 位移与 BBB 停步片烘焙曲线一致：状态喂进度 → `MechaMotionCurve` 采样 → `MechaThruster` 唯一写水平/垂直速度。

**Architecture:** 采样与写入分离。`MechaMotionCurve` 不碰 Rigidbody；`MechaThruster` 每物理步合成垂直浮空力 + 连续水平候选或曲线样本后一次写入。`FixedUpdate` 改为先状态机提交、后 Thruster 写入。

**Tech Stack:** Unity 6000.5.3f1、Animancer、既有 `AnimationMotionData` + Animation Motion Baker、EditMode NUnit。

**Spec:** `docs/superpowers/specs/2026-09-16-mecha-oneshot-motion-curve-design.md`

---

## 文件地图

| 文件 | 职责 |
|---|---|
| `Assets/Scrips/Characters/MechaPlayer/Utilities/Motion/MechaMotionCurve.cs` | 新建：曲线采样（Locked / CurveDriven） |
| `Assets/Scrips/Characters/MechaPlayer/Utilities/Motion/MechaHorizontalSample.cs` | 新建：`velocityXZ` + `deltaYaw` |
| `Assets/Scrips/Characters/MechaPlayer/Utilities/Physics/MechaThruster.cs` | 扩展：连续候选 / 绑定曲线 / 唯一写速度 |
| `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs` | 持有 Curve；FixedUpdate 改序 |
| `Assets/Scrips/Characters/MechaPlayer/Statemachine/Movement/State/MechaMovementState.cs` | `Move` 改提交候选；可选 `PlayAnimation(AnimationMotionData)` |
| `Assets/Scrips/Characters/MechaPlayer/Statemachine/Movement/State/MechaStoppingState.cs` | 曲线 Begin/进度/OnEnd；删减速力 |
| `Assets/Scrips/Characters/MechaPlayer/Data/MechaLocomotionAnimData.cs` | Walk/Run Stop → `AnimationMotionData` |
| `Assets/Scrips/Characters/MechaPlayer/Data/MechaHorizontalData.cs` | `Deceleration` → `[Obsolete]` |
| `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset` | 迁移 Stop 槽 + 烘焙曲线 |
| `Assets/Tests/Editor/MechaMotionCurveTests.cs` | 新建采样测试 |
| `Assets/Tests/Editor/MechaThrusterHorizontalTests.cs` | 新建写入优先级测试 |

钉死（原 spec §9）：

- 类名：`MechaMotionCurve` / `MechaHorizontalSample`
- Stop 结束：**OnEnd 优先**切 Idle；`StopSpeedThreshold` 保留作保险
- `Deceleration`：`[Obsolete]`，本里程碑不删资产字段

---

### Task 1: Thruster 水平候选 + FixedUpdate 改序（行为等价）

**Files:**
- Modify: `MechaThruster.cs`、`MechaPlayer.cs`、`MechaMovementState.cs`

- [ ] **Step 1:** `MechaThruster` 持有 `Rigidbody`；每帧 `SetContinuousHorizontalVelocity(Vector3 xz)`；`PhysicsUpdate`：Probe→Float→若有连续候选则写 `linearVelocity`（xz=候选，y=浮空后当前 y），再清空候选标志。无候选则不碰 xz。
- [ ] **Step 2:** `MechaPlayer.FixedUpdate`：`StateMachine.PhysicsUpdate()` → `Thruster.PhysicsUpdate()`。
- [ ] **Step 3:** `MechaMovementState.Move` 改为 `Thruster.SetContinuousHorizontalVelocity(movementDirection * speed)`，删除 `AddForce`。
- [ ] **Step 4:** 编译 0 error；用户可 Play 确认走跑手感等价（本步不接曲线）。

---

### Task 2: `MechaMotionCurve` + EditMode 测试

**Files:**
- Create: `Utilities/Motion/MechaHorizontalSample.cs`、`MechaMotionCurve.cs`、`Tests/Editor/MechaMotionCurveTests.cs`

- [ ] **Step 1:** 写失败测试（对标 MotionDriver 计算语义，断言 sample 而非刚体）：未 SetTime→`TrySample` false；Locked 映射归一化时间与有符号速度；y 分量恒 0；Stop 后 false；CurveDriven 返回 deltaYaw 与沿转身后 forward 的速度；Begin 重入清 yaw 基线；`BakedDuration<=0` 的 Begin 抛异常。
- [ ] **Step 2:** 实现 `MechaMotionCurve`（`TrySample(Quaternion bodyRotation, out MechaHorizontalSample)`）。
- [ ] **Step 3:** Unity EditMode 跑 `MechaMotionCurveTests` 全绿。

---

### Task 3: Stop 接曲线 + 数据迁移 + 烘焙

**Files:**
- Modify: `MechaLocomotionAnimData`、`MechaStoppingState`、`MechaThruster`（BindCurve）、`MechaHorizontalData`、`Mecha.asset`

- [ ] **Step 1:** WalkStop/RunStop 改为 `AnimationMotionData`；`PlayAnimation` 增加读 `motionData.Animation` 的重载。
- [ ] **Step 2:** Thruster：`BindCurve`/`UnbindCurve`；曲线优先于连续候选；写速度 + `MoveRotation(deltaYaw)`。
- [ ] **Step 3:** Stopping：Enter 选 MotionData → Play + `curve.Begin(data, 水平速度方向)` + Bind；Update 喂 `NormalizedTime`；有输入 Unbind+Stop 曲线再切 Locomotion；OnEnd → Idle；删减速 `AddForce`；阈值保险保留。
- [ ] **Step 4:** MCP/`Mecha.asset`：Stop 槽挂回 BBB Walk/Run Stop clip，窗口烘焙器写入曲线；`BakedDuration==0` 运行期抛。
- [ ] **Step 5:** Play 验收：停步路程与动画一致、无明显脚滑。

---

### 不做

- Dash/Land 字段与状态
- 改 Player `MotionDriver`
- 删除 `Deceleration` 序列化（只 Obsolete）
- 未授权不 commit
