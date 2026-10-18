# 机娘 P1：点火 / Sprint / 落地 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
>
> **状态（2026-10-17 更新）：已完成。P1a 由 `2026-10-14-mecha-motion-module-audit.md` 落地并提交；P1b（落地两态）按「与 ARPG 同形」实施（逻辑与动画都照 ARPG，复用其 LightLand / HardLand 剪辑），已提交 `d63a420`，后续收尾见 `2433a50` / `3001e23`；用户 Play 验收已通过。剩余仅 push（分支无 upstream）。**
>
> 承接：P0 高度轴闭环（`VerticalPolicy` + Flight + Fall）。  
> 设计基准：`2026-09-17-mecha-ground-air-loop.md` §0 + 本文件 grill 决议；一次性曲线契约见 `2026-09-16-mecha-oneshot-motion-curve-design.md`（**Land 退出该契约**）。

**Goal:** 沙盒可走通「油门点火 → Dash → Sprint/DashStop →（空中）Fall」与「下落高度分 Light/Hard Land」；垂直门控 `DashGate` 落地；真烘焙与飞行碰撞体不做。

**Architecture:** Dash/Sprint 族**不**挂 `MechaGroundedState`。脉冲与停步走 `MechaCurveSampler` + Thruster；Sprint 为连续水平 + `DashGate`。落地两态无位移：清速 +（Hard）硬直。油门边沿由状态比较「上一帧 `ThrottleHeld`」消费，不放进 `MechaIntent`。

**Tech Stack:** MechaPlayer / Thruster / MechaCurveSampler / AnimationMotionData（手写占位）/ Animancer（可选）/ EditMode 护栏。

---

## 0. grill 决议（不可在实施中静默改写）

| # | 项 | 结论 |
|---|---|---|
| 1 | 里程碑切分 | **P1a** = Dash 族 + Sprint 族 + `DashGate`；**P1b** = LightLand / HardLand；飞行碰撞体 = **可选 backlog**，不进必验收 |
| 2 | 原地油门 | Idle 无 Move 也可 Dash；水平朝向 = **机头 forward** |
| 3 | Fall→Dash | **允许** |
| 4 | Sprint 垂直 | 复用 **`DashGate`**（不新建 SprintCruise） |
| 5 | 曲线载荷 | P1 **手写占位** `AnimationMotionData`；真烘焙 → P2 |
| 6 | 高速碰撞体 | 方案曾选加大胶囊，但 **P1 不做**；需要时另开 |
| 7 | 碰撞切换（若日后做） | Dash/Sprint 四态进高速体（仅备忘） |
| 8 | 软硬判据 | **下落高度**（对齐 ARPG）：Fall Enter 记 Y，触地 `enterY - nowY` |
| 9 | Dash 脉冲打断 | **不可打断**（再边沿 / Move / Space 都不切态） |
| 10 | Sprint 水平 | `HorizontalData.BoostSpeed`；Move=0 时沿机头维持 BoostSpeed；Reader **不**产出 `SpeedTier.Boost` |
| 11 | 占位结束信号 | 归一化时间按 `BakedDuration` 推进（有 clip 可跟 Animancer；无 clip 用 timer） |
| 12 | 落地形态 | **LightLand + HardLand** 两态；均 **无位移**、**不走** `MechaCurveSampler` |
| 13 | Hard 硬直 | 锁 **Move**；**吞 Ascend**；**仅 Throttle 边沿 → Dash** 可打断；结束 → Idle（形态照 ARPG 的 `PlayerHardLandingState`） |
| 14 | Light | 清速；有 Move → Locomotion；可 Ascend→Flight；动画 `OnEnd` → Idle |
| 15 | DashGate 行为 | 进态清一次垂速；重力项=0（2026-10-18 修正：仅贴地保高，离地改按弹道下落）；仅 Ascend 给升力；四态贴地也不切 GroundFloat |

### 0.1 转移表（P1 增量）

```text
Idle / Locomotion / Flight / Sprint / Fall / Stopping
  + 油门边沿（上升沿）     → Dash

Dash 结束
  + ThrottleHeld           → Sprint
  + !ThrottleHeld          → DashStop

Sprint + 松油门            → SprintStop

DashStop / SprintStop 结束
  + 空中                   → Fall
  + 贴地                   → Idle（无水平）/ Locomotion（有水平）
  （不进贴地 Stopping）

Fall + 触地
  + fallDistance < 阈      → LightLand
  + fallDistance ≥ 阈      → HardLand

LightLand
  + Move                   → Locomotion
  + Ascend                 → Flight
  + 动画 OnEnd 且无 Move   → Idle

HardLand
  + 油门边沿               → Dash          （唯一打断）
  + 动画 OnEnd             → Idle
  （Move 无效；Ascend 无效）
```

> 2026-10-18 增补：① Fall 触地改为「有移动输入直接进 Sprint，否则才按 fallDistance 分软硬」（硬着陆硬直不参与）；② Flight 贴地且非 Ascend 即捕获，受控着陆一律软着陆（有输入同样进 Sprint）；③ Sprint 增补贴地/空中按住 Space 转 Flight；④ 空中两态提取 `MechaAirborneState` 基类（点火 + 触地分流）。权威表述见模型 §4。

### 0.2 验收句

**P1a：**  
> 允许源（含 Fall/Idle/Stopping）油门边沿 → Dash（不可打断）→ 仍按住进 Sprint（`BoostSpeed`，零输入沿机头）/ 已松进 DashStop → 空中收束可 Fall；贴地松油门 → SprintStop。全程 `DashGate`。动画可缺。Console 无错。

**P1b：**  
> Fall 触地按 `fallDistance`（Enter 记 Y）与 `HardFallDistance`：低于 → LightLand（清速、可移动取消、可 Flight）；不低于 → HardLand（清速、锁 Move、吞 Ascend；仅 Dash 可打断）。两态无位移曲线。

**不做：** 飞行碰撞体、Rolling、真烘焙、冷却、配平、RunStart、改 Fixed Timestep。

---

## 1. 文件地图

> **本节是 2026-09-16 的原设计快照。** P1a 已由 `2026-10-14-mecha-motion-module-audit.md` 重建（四态 → Dash / Sprint 两态 + `MechaManeuverStoppingState`；`MechaAnimData` 拆成按状态的数据类；速度进各状态数据而非 `BoostSpeed`），P1b 见 Task 4。下表仅作历史对照，现行文件清单以 Task 4 与审计计划为准。

| 文件 | 动作 | 职责 |
|---|---|---|
| `Utilities/Velocity/MechaThruster.cs` | 改 | 实装 `DashGate`；进 Dash 族时由状态调一次清垂速 API（或 Thruster 方法） |
| `Data/MechaHorizontalData.cs` | 改 | 新增 `BoostSpeed` |
| `Data/MechaVerticalData.cs` | 未改 | 不含着陆字段——三字段落在 `Data/States/Grounded/Landing/MechaLandingData.cs`（`HardFallDistance` + 两条 `ClipTransition`，两个 duration 已删）；DashGate 复用既有 Ascend 参数 |
| `Data/MechaReusableData.cs` | 改 | `WasThrottleHeld`（边沿）（`FallEnterHeight` 已于 2026-10-18 移出，见 §3 修正注） |
| `Data/MechaAnimData.cs`（由 `MechaLocomotionAnimData` 改名） | 改 | 新增 `DashMotion` / `DashStopMotion` / `SprintStopMotion` 三个 `AnimationMotionData` 字段（内联，同 WalkStop/RunStop 模式） |
| `Data/ScriptableObject/MechaSO.cs` | 改 | 类型 `MechaAnimData`、属性 `LocomotionAnimData`→`AnimData`、加 `FormerlySerializedAs` 无损迁移 |
| `Mecha.asset` | 改 | 迁移保存；Inspector 手填三条占位曲线 |
| `Statemachine/.../MechaMovementState.cs` | 改 | 油门边沿辅助；可选「抑制 Move」钩子供 HardLand |
| `Statemachine/.../MechaMovementStateMachine.cs` | 改 | 注册 12 态（含 Landing 两态与机动停步） |
| `Statemachine/.../State/Maneuver/MechaDashState.cs` | 新建 | 脉冲 + DashGate；不可打断 |
| `.../MechaDashStopState.cs` | 新建 | 停步曲线 |
| `.../MechaSprintState.cs` | 新建 | 连续 Boost + DashGate |
| `.../MechaSprintStopState.cs` | 新建 | 停步曲线 |
| `Statemachine/.../State/Grounded/Landing/MechaLandingState.cs` | 新建 | 两态共用基类（抽象）：清速 + 播片 + 绑 / 解 `OnEnd` → Idle；子类只声明 `LandAnimation` |
| `Statemachine/.../State/Grounded/Landing/MechaLightLandingState.cs` | 新建 | 无曲线 |
| `.../MechaHardLandingState.cs` | 新建 | 硬直 |
| `Statemachine/.../State/Airborne/MechaFallingState.cs` | 改 | 记高度；触地分 Light/Hard；可 Dash |
| `.../Grounded/MechaIdlingState.cs` 等 | 改 | 油门边沿 → Dash |
| `.../Airborne/MechaFlightState.cs` | 改 | 油门边沿 → Dash |
| `Utilities/Debug/MechaDebugHud.cs` | 改 | 显示状态 / Policy / fallDistance 候选 |
| `Assets/Tests/Editor/MechaThrusterVerticalTests.cs` | 改 | DashGate 护栏 |
| （可选）`MechaFallLandingTests.cs` | 新建 | 纯高度阈值函数测，若抽出静态判定 |

目录约定：Dash/Sprint 放 `State/Maneuver/`（地空共用，不挂 Grounded）；Landing 放 `State/Grounded/Landing/`。

---

## 2. P1a 行为契约（实施时对照）

1. **边沿**  
   - `HandleInput` 读 Intent 后：`edge = Intent.ThrottleHeld && !WasThrottleHeld`；帧末 `WasThrottleHeld = Intent.ThrottleHeld`。  
   - 仅在允许源状态的 `Update` 开头消费 edge → `ChangeState(Dash)`。  
   - Dash 内**不**消费 edge（忽略连按）。

2. **Dash**  
   - Enter：`VerticalPolicy = DashGate`；清垂速；`CurveSampler.Begin(dashMotion, dir, 起始进度)`；`Thruster.BindCurve`；dir = 有水平速则用水平速方向，否则机头 forward。  
   - Update：只推进归一化时间；**禁止**切 Flight/Fall/Locomotion。  
   - 结束（t≥1 或 OnEnd）：`ThrottleHeld` ? Sprint : DashStop。

3. **Sprint**  
   - Enter：`DashGate`；UnbindCurve。  
   - Physics：有 Move → 转向 + `BoostSpeed * moveDir`；无 Move → `BoostSpeed * forward`。  
   - 松油门 → SprintStop。  
   - 油门边沿：已在 Sprint 且仍按住时无边沿；若实现「再点按刷新」——**P1 不做**（与不可打断一致）。

4. **DashStop / SprintStop**  
   - 同 Stopping 契约：Begin 占位曲线、BindCurve、推进时间；**有 Move 不取消**（P1 与 Dash 脉冲一致，避免窗口被取消毁掉；若手感需要取消 → P2）。  
   - 结束：`IsGrounded` ? (Move ? Locomotion : Idle) : Fall。

5. **DashGate（Thruster）**  
   ```text
   进态清垂速一次（状态 Enter 调 Thruster.ClearVerticalVelocity() 或 SetVerticalVelocity(0)）
   每步：
     Ascend → MoveTowards(vy, AscendSpeed, accel*dt)   // 复用 VerticalData
     否则   → vy = 0                                   // 高度保持，不积分 Gravity
     Descend 忽略
   ```

   > 2026-10-18 修正：「否则」分支拆为贴地 / 离地两支——贴地仍 `vy = 0`（与本块一致）；离地改为积分 `Gravity` 并受 `GlideSpeed` 钳制（复用 `ApplyBallistic`）。

---

## 3. P1b 行为契约（2026-10-16 定稿：与 ARPG 同形）

1. **Fall Enter**：`ReusableData.FallEnterHeight = Rigidbody.position.y`（项目统一读刚体位置，不用 `transform.position`）。  
2. **触地**：`fallDistance = FallEnterHeight - Rigidbody.position.y`。  
   - `< HardFallDistance` → LightLand  
   - `≥ HardFallDistance` → HardLand  
   （机娘**不做** Rolling ⇒ ARPG「硬着陆 + 有输入 → Rolling」这一支不移植。）  

> 2026-10-18 修正：`FallEnterHeight` 已移出 `MechaReusableData`，改为 `MechaFallingState` 的私有字段 `fallEnterHeight`（Enter 记快照，不跨状态存活）；空中基类的触地分流收紧为「有移动输入 → Sprint，否则各自落地」，Flight 不参与分级、触地即软着陆。见模型 §4。
3. **两态共用基类** `MechaLandingState`（抽象）：基类 `Enter` 一次做完「清速 + 播一次性动画（`PlayAnimationFromStart`，缺 Clip 即抛）+ 绑 `OnEnd`」，`Exit` 解绑，`OnEnd` → Idle；子类只声明 `protected override ClipTransition LandAnimation`（软 / 硬各一条）——形态与 `MechaStoppingState`（子类只声明 `StopMotion`）一致。  
4. **LightLand**：只有 `OnGroundedUpdate`（有 Move → Locomotion）；Ascend → Flight、Dash → 由基类链给； `OnEnd` → Idle。  
5. **HardLand**：覆盖 `TrySwitchToFlightFromAscend` 使其返回 `false` 来吞掉 Space 起飞（不再用 `CanTakeOff` 谓词；取消顺序仍只有基类一处）；不接 `OnGroundedUpdate` ⇒ Move 无效；覆盖 `PhysicsUpdate` 不调 Move / 不刷朝向并每步清残余水平速度；Throttle 边沿 → Dash（基类链）。  
6. **不** BindCurve。

初值（已填 `Mecha.asset`）：`HardFallDistance = 3`（对齐 Player.asset）、`LightAnimation` = `LightLand.anim`、`HardAnimation` = `HardLand.anim`（与 `Player.asset` 指向**同一对剪辑**；两者 `isHumanMotion = true`，Humanoid 可跨骨架复用）、`FadeDuration = 0.1`（对齐 ARPG）。

> 时长**由剪辑决定**（= 该 `ClipTransition` 的 End 事件，未设即片尾）——`LightLand` 1.03 s；`HardLand` 全片 1.67 s，当前 End 事件设在 0.657 ⇒ 硬直 **1.10 s**（可在 Inspector 调；改回片尾即 1.67 s）。原 `LightLandDuration` / `HardLandDuration` 两个 timer 字段已删除（照 `PlayerLandingData` 只有两条动画）。
>
> `BoostSpeed = 28` 一条早已过期：现行 sprint 8.5 / dash 10（数值量纲 2026-10-16 已统一）。

---

## 4. 实施任务

### Task 1: DashGate + 数据字段

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Physics/MechaThruster.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/MechaHorizontalData.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/MechaVerticalData.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/MechaReusableData.cs`
- Modify: `Assets/Tests/Editor/MechaThrusterVerticalTests.cs`
- Modify: `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`（填初值）

- [x] **Step 1: 扩展 Vertical 测试（先红）**

覆盖：`DashGate` + Ascend → vy 上升；`DashGate` + None → 重力不拉低（vy 保持 0）；误用已删除。

- [x] **Step 2: 实装 `DashGate` 分支**；去掉 P0 的「属 P1 抛异常」。

- [x] **Step 3: 数据字段**  
  - `BoostSpeed`  
  - `HardFallDistance` / `LightLandDuration` / `HardLandDuration`  
  - `WasThrottleHeld` / `FallEnterHeight`

- [x] **Step 4: EditMode 垂直测试全绿**；`refresh_unity` 后跑 `MechaThrusterVerticalTests`。

- [x] **Step 5: 用户授权后再 commit**（中文 message，例：「机娘：实装 DashGate 与 P1 数据字段」）。

---

### Task 2: MechaAnimData 改名 + 机动占位曲线字段

**Files:**
- Rename: `Assets/Scrips/Characters/MechaPlayer/Data/MechaLocomotionAnimData.cs` → `MechaAnimData.cs`（+ .meta 一起搬，guid 不变）
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/ScriptableObject/MechaSO.cs`（类型 `MechaAnimData`、属性 `AnimData`、加 `[FormerlySerializedAs("LocomotionAnimData")]`）
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/MechaMovementState.cs`（同步类型与属性名）
- Modify: `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`（迁移保存 + Inspector 手填曲线）

- [x] **Step 1: 改名 + 无损迁移（三步）**
  - ① 改代码：类 `MechaAnimData`、属性 `AnimData` + `[FormerlySerializedAs("LocomotionAnimData")]`
  - ② MCP `refresh_unity` 编译 → `execute_code` 验证数据完整 → `SetDirty` + `SaveAssets` 强制按新字段名保存（确认 YAML 变 `<AnimData>k__BackingField:`）
  - ③ 删 `FormerlySerializedAs` → 再验证（Idle/Walk/Run clip、WalkStop/RunStop 曲线不丢）

- [x] **Step 2: `MechaAnimData` 加三个 `AnimationMotionData` 字段**
  - `DashMotion` / `DashStopMotion` / `SprintStopMotion`（与 `WalkStopMotion` 同款内联字段，序列化在 `Mecha.asset` 内）

- [x] **Step 3: `Mecha.asset` Inspector 手填三条占位曲线**
  - `BakedDuration` 建议：Dash ≈ 0.25–0.35 s；Stop ≈ 0.2–0.3 s
  - `SpeedCurve`：Dash 先冲高再回落；Stop 从当前语义峰值收到 0
  - `Animation` 可空；状态用 timer 推进 `normalizedTime += dt / BakedDuration`

- [x] **Step 4: 文档同步**：AGENTS.md「MechaSO holds ... LocomotionAnimData」、oneshot 设计 spec §4.2 同步为 `MechaAnimData` / `AnimData`（P0 历史计划不动）。

- [x] **Step 5: 授权后 commit**（中文 message，可拆「改名迁移」与「机动字段」两笔）。

---

### Task 3: 油门边沿 + Maneuver 四态（P1a 核心，已废弃）

> **已被 `2026-10-14-mecha-motion-module-audit.md` 取代**（2026-10-16 标注）：本 Task 的实现（Maneuver 四态 + 基类签名 + 允许源接线）曾落地后被 `git stash@{0}` 撤销，改由审计计划 Task 1-3、5-7 重建——四态改为「Dash / Sprint 两态 + 机动停步」，油门边沿 API 落在基类 `HandleInput`。以下逐步骤原文保留、**不跟踪进度**，不要按它施工。

**Files:**
- Modify: `MechaMovementState.cs`（`TryConsumeThrottleEdge()`、可选 `IsMovementLocked`）
- Create: `State/Maneuver/MechaDashState.cs`
- Create: `State/Maneuver/MechaDashStopState.cs`
- Create: `State/Maneuver/MechaSprintState.cs`
- Create: `State/Maneuver/MechaSprintStopState.cs`
- Modify: `MechaMovementStateMachine.cs`
- Modify: Idle / Locomotion / Flight / Falling / Stopping（边沿 → Dash）
- Modify: `MechaDebugHud.cs`

- **Step 1: 基类边沿 API**

```csharp
// 伪代码：在 ReadIntent 之后由子类调用
protected bool TryConsumeThrottleEdge()
{
    MechaIntent intent = stateMachine.ReusableData.Intent;
    bool edge = intent.ThrottleHeld && !stateMachine.ReusableData.WasThrottleHeld;
    stateMachine.ReusableData.WasThrottleHeld = intent.ThrottleHeld;
    return edge;
}
```

注意：若基类每帧都写 `WasThrottleHeld`，子类就吃不到边沿——**只在调用 `TryConsumeThrottleEdge` 的路径更新**，或基类 `HandleInput` 末尾统一更新、边沿用「本帧 Intent vs 更新前快照」。推荐：**HandleInput 开头快照旧值，读 Intent，暴露 `ThrottleEdge`，末尾写回 Was**。

- **Step 2: 实现四态**（契约见 §2）；Dash/Sprint Enter 设 `DashGate` 并清垂速。

- **Step 3: 允许源接线**；Stopping 接油门边沿 → Dash（用户 2026-10-12 定）；DashStop/SprintStop **不**接（不可打断，P1 保持）。

- **Step 4: 编译 0 error；用户 Play 按 P1a 验收句。**

- **Step 5: 授权后 commit。**

---

### Task 4: LightLand / HardLand（P1b）

**Files:**
- Create: `State/Grounded/Landing/MechaLandingState.cs`（两态共用基类）
- Create: `State/Grounded/Landing/MechaLightLandingState.cs`
- Create: `State/Grounded/Landing/MechaHardLandingState.cs`
- Create: `Assets/Tests/Editor/MechaFallLandingTests.cs`（护栏：Mecha.asset 两条落地动画必须填）
- Modify: `State/Airborne/MechaFallingState.cs`（原文写 `State/Aerial/`，路径已过期）
- Modify: `State/Grounded/MechaGroundedState.cs`（删 `CanTakeOff` 守卫，起飞这一支直接调 `TrySwitchToFlightFromAscend`）
- Modify: `State/MechaMovementState.cs`（`TrySwitchToFlightFromAscend` 转 `virtual`，供硬直态吞掉起飞）
- Modify: `MechaMovementStateMachine.cs`
- Modify: `Data/States/Grounded/Landing/MechaLandingData.cs`（三字段早已由审计计划搬到此；本次把两个 timer 换成两条 `ClipTransition`）
- Modify: `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`（填两条剪辑）

- [x] **Step 1: Fall Enter 记 `FallEnterHeight`**（`Rigidbody.position.y`）。
- [x] **Step 2: 触地分支改 Light/Hard**（替换 P0 直接 Idle/Locomotion）。
- [x] **Step 3: Light / Hard 态**（契约 §3，与 ARPG 同形）；Hard 仅 Dash 打断。
- [x] **Step 4: 用户 Play 按 P1b 验收句**（2026-10-17 用户确认已验收）。
- [x] **Step 5: 授权后 commit。**（`d63a420`；后续 `2433a50` / `3001e23` 收尾）

**已完成的核对**：`dotnet build` 0 error；机娘 EditMode 31/31 通过（含新增 `MechaFallLandingTests`）；运行时读回的场景机娘 SO 即 `Mecha.asset`，其 `LandingData` 解析出 `LightLand` / `HardLand`。

---

### Task 5: 收尾（文档与护栏）

- [x] **Step 1: 更新 `2026-09-17-mecha-ground-air-loop.md` §4 为「已拆 P1 计划」链接。**（已是「P1（已拆文件级计划）」并链到本文件的 §4）
- [x] **Step 2: HUD 确认 Policy/状态名可读。**（`MechaDebugHud` 已显示垂直政策 / 状态名 / 机体高度 / 贴地）
- [x] **Step 3: EditMode：既有 Mecha* 测试回归 + DashGate。**（机娘 31/31）
- [x] **Step 4: 不把飞行碰撞体做进本里程碑。**（未做，留在 backlog）

---

## 5. 风险与非目标

| 风险 | 处理 |
|---|---|
| 占位曲线手感差 | 验收不考核数值；P2 换真烘焙 |
| DashGate 贴地微悬停 | 已知；P1 接受 |
| Hard 仅 Dash 取消偏强 | 已拍板；不改为 Space |
| 高速穿模 | 碰撞体 backlog；测 Sprint 时选开阔地形 |
| Stopping 与 DashStop 两套停 | 有意分家（贴地走跑停 vs 点火后停） |

**非目标：** RunStart、配平、相机、战斗、Dodge、改 ARPG Player、改 Fixed Timestep。

---

## 6. 自检（对照 grill）

| 决议 | 对应任务 |
|---|---|
| P1a/P1b 切分 | Task 3 / Task 4 |
| Fall→Dash、原地 forward | Task 3 |
| DashGate + BoostSpeed | Task 1 + 3 |
| 占位曲线 | Task 2 |
| 高度落地 + Light/Hard | Task 4 |
| Land 无曲线 | Task 4 |
| Hard 仅 Dash 打断 | Task 4 |
| 碰撞体不做 | Task 5 / §0 |

无 TBD 步骤；类型名与 §1 文件地图一致。
