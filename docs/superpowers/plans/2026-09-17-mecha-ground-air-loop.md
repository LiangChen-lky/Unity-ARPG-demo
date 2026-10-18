# 机娘地面↔空中闭环 · 后续计划（2026-09-17）

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
>
> **状态：P0 代码已落地，待用户 Play 验收。** EditMode `MechaThrusterHorizontalTests` + `MechaThrusterVerticalTests` 8/8。未授权不 commit。
>
> 承接：M0 地面三态 + 贴地推力器 + Stop 曲线已落地并验收。
> 策略：**先打通地面↔空中状态闭环，再打磨手感。**
> 旧里程碑 M1「水平加速斜坡 + 提前落地飞行碰撞体」**作废**。
> 设计基准 `2026-09-14-mecha-movement-design.md` 仍作背景；本文件 **推翻** 其中「垂直上升也进 Locomotion / 不建 Flight·Fall 态 / Sprint=档」等与 grill 冲突的条款（以本文件为准）。

**Goal:** 沙盒可走通「贴地走停 → Flight → Fall → 触地」，垂直由 `VerticalPolicy` 沉到 Thruster；再接 Dash/Sprint 与打磨。

**Architecture:** `MechaMovementState` 为总基类（输入/转向/水平候选）。**仅贴地**的 Idle/Locomotion/Stopping 再挂 `MechaGroundedState`（统一 GroundFloat + Space→Flight）；Flight/Fall 与日后 Dash/Sprint **不**继承 Grounded。状态设 `VerticalPolicy`，Thruster 写垂直。Walk/Run 仅地面；空中可控 = Flight；下落 = Fall。

**Tech Stack:** MechaPlayer / Thruster / MechaIntent / Animancer；BRS `fly_*` / `fall_*` 可挂可不挂（P0 不挡物理验收）。

---

## 0. grill 已钉结论（2026-09-17）

### 0.1 垂直与基类

| 项 | 结论 |
|---|---|
| 垂直权威 | 基类每帧 → Thruster；子类不各自写 Y |
| 机制 | **`VerticalPolicy`**（状态 Enter/Update 设置），不是每帧强制 `vy=0` |
| 中间层 | **不**建 `MechaGroundedState` / `MechaAirborneState` |
| fly 键 | **Space = Ascend** |
| flyStart oneshot | **暂不考虑**；「起飞」= 按住 Space 进入/维持 Flight |

> 2026-10-18 修正：「中间层」一行的「不建」已被推翻——`MechaGroundedState` 于 Task 8 建立，`MechaAirborneState` 于 Task 17 建立（油门点火 + 落地有移动进 Sprint）。权威表述见模型 §4。

### 0.2 `VerticalPolicy`（初值表）

| 政策 | 谁设置 | 行为 |
|---|---|---|
| `GroundFloat` | Idle / Locomotion / Stopping（贴地） | 现状：Probe + 吸附 |
| `FlightControl` | Flight | 重力 + Ascend/Descend 推力；可水平移动 |
| `Ballistic` | Fall | 重力 + 缓降钳速 |
| `DashGate` | Dash（P1） | **重力项=0**；仅 Ascend 按住时加上升推力；进 Dash 时清一次垂速。未按 Space → 高度保持；按住 → 可抬升。状态仍是 Dash |
| （Sprint 政策） | Sprint（P1） | 与 Dash 门控同构或另表；P1 文件级再定 |

> 2026-10-18 修正：`DashGate` 非 Ascend 时不再是「重力项=0 高度保持」——离地按弹道下落（复用 `Ballistic` 的 `Gravity` / `GlideSpeed`），贴地仍 `vy = 0`。权威表述见模型 §4。

### 0.3 全量状态愿景

| 状态 | 介质 | 备注 |
|---|---|---|
| Idle | 地 | 静止贴地 |
| Locomotion | **仅地** | Walk/Run 循环；**按 Space → Flight**（不能空中走跑） |
| Stopping | **仅地** | Walk/Run 水平停步曲线 |
| Flight | 空 | 可控飞 + fly 循环；松 Space → Fall |
| Fall | 空 | 正式状态；`vy` 下落语义；触地软着陆（P0）/ Land（P1+） |
| Dash | 地空 | 油门点按边沿；可自 Idle / Locomotion / Flight / Sprint |
| DashStop | 地空 | 脉冲后停；垂直按门控（通常无垂直位移）；结束可 → Fall（空中） |
| Sprint | 地空 | **独立状态**（不是 Locomotion 档）；**仅** Dash 结束且油门仍按住进入 |
| SprintStop | 地空 | 与 DashStop 同级；结束可 → Fall |
| Land | 空→地 | 硬着陆；P0 不做 |

### 0.4 关键转移

```text
Idle/Locomotion/Stopping + Space     → Flight
Idle/Locomotion/Stopping + 离地      → Fall          （走下平台等；Probe 打空）
Idle + 油门点按             → Dash          （已拍板：要）
Locomotion/Flight/Sprint
  + 油门点按                → Dash
Flight + 松 Space            → Fall          （非 Dash 族时）
Dash 结束 + 油门仍按住      → Sprint        （Sprint 唯一入口）
Dash 结束 + 油门已松        → DashStop
Sprint 松油门               → SprintStop
DashStop/SprintStop 结束
  + 空中                    → Fall
Fall + 触地（P0 软着陆）    → Idle / Locomotion
Locomotion 水平归零         → Stopping → Idle
```

---

## 1. 推翻 / 延期清单

| 项 | 处置 | 理由 |
|---|---|---|
| 垂直上升也进 Locomotion | **推翻** | 动画与结束语义不同；改为 Flight |
| Rise/Glide/Fall 都不是状态 | **部分推翻** | Fall、Flight 为正式状态；仍不建 Rise/Glide |
| Sprint = Boost 档塞进 Locomotion | **推翻** | Sprint 地空都能，Walk/Run 不能；独立态 + SprintStop |
| Walk↔Run 加速斜坡 | **取消** | 让位 RunStart |
| 提前飞行碰撞体 | **→ P1 随高速** | 无高速验不出 |
| Grounded/Airborne 中间基类 | **仅贴地抽 `MechaGroundedState`**；不建 Airborne 层 | Dash/Sprint 地空共用，不挂 Grounded |
| flyStart / 短按跳长按飞 | **延期** | P0 持续 Space = Flight |
| RunStart / Stop 打断窗 / 配平 | **→ P2** | 打磨 |
| 相机 / 战斗 / Dodge | 不覆盖 | — |

---

## 2. 里程碑（验收级）

| 阶段 | 名称 | 内容 | Play 验收 | 不做 |
|---|---|---|---|---|
| **P0** | 高度轴闭环 | `VerticalPolicy` + **Flight** + **Fall** + 改 Idle/Locomotion/Stopping 门控 | 见 §2.1 | Dash/Sprint/Land、碰撞体、RunStart |
| **P1** | 点火与高速 | Dash/DashStop、Sprint/SprintStop、`DashGate`、Land、飞行碰撞体随高速 | 点按脉冲、按住进 Sprint、空中 Dash 垂直门控、硬着陆 | 精细数值 |
| **P2** | 打磨 | RunStart、Stop 策略、配平、动画精修、数值表 | 无切换感 | 战斗/相机大改 |
| **P3** | 标定 | 原 M4 | 可复述手感基准 | — |

### 2.1 P0 验收句

> 贴地 WASD 走停 → **Space 进 Flight**（可水平移、可升）→ **松 Space 进 Fall** → 触地回 Idle/Locomotion；Console 无错。

手感好坏不算失败。动画可后挂。

---

## 3. P0 文件级草案

### 3.1 行为契约

1. **贴地**（Idle / Locomotion / Stopping）  
   - Policy = `GroundFloat`。  
   - Descend 无效果。  
   - **Ascend → 切 Flight**（不再留在 Locomotion 里「垂直也算移动」）。

2. **Flight**  
   - Policy = `FlightControl`：Thruster 施加重力 + Ascend/Descend。  
   - 允许水平连续候选（与 Locomotion 类似的转向/速度，参数可先共用 Horizontal 的 Run 速或独立字段，P0 可先共用）。  
   - 松 Space（Vertical=None）且未进 Dash → **Fall**。  
   - 有水平输入归零：**不**进贴地 Stopping；水平可保留惯性或清零（P0 默认**保留惯性**，少一条特殊路径）。

3. **Fall**  
   - Policy = `Ballistic`：重力 + 缓降钳。  
   - 可播 `fall_*`；P0 可不挂动画。  
   - 按住 Space → 回 **Flight**。  
   - `IsGrounded` → 无输入切 Idle，有水平输入切 Locomotion（软着陆，无 Land）。

4. **Stopping**  
   - 仅从**贴地** Locomotion 水平归零进入；空中禁止误入。

5. **Thruster**  
   - 保持水平：连续候选 / 曲线优先。  
   - 垂直：按 `VerticalPolicy` 分支；**始终**由 Thruster 写 Y（`useGravity` 继续 false）。

6. **数据**  
   - `MechaVerticalData`：重力、上升终端速、下压、缓降钳等。  
   - `MechaReusableData`（或等价）：当前 `VerticalPolicy`。  
   - 枚举 `MechaVerticalPolicy` 独立小文件或与 VerticalData 同文件。

### 3.2 预计改动文件

| 文件 | 动作 |
|---|---|
| `Utilities/Physics/MechaVerticalPolicy.cs` | 运行时垂直政策枚举（非 SO 数据） |
| `Data/MechaVerticalData.cs` | 新建数值 |
| `Data/MechaReusableData.cs` | 持有当前 Policy |
| `Data/ScriptableObject/MechaSO.cs` | 挂 VerticalData |
| `Mecha.asset` | 填初值 |
| `Utilities/Physics/MechaThruster.cs` | 按 Policy 写垂直 |
| `Statemachine/.../State/MechaMovementState.cs` | 总基类（根目录） |
| `Statemachine/.../State/Grounded/*` | Grounded 基类 + Idle/Locomotion/Stopping |
| `Statemachine/.../State/Aerial/*` | Flight / Falling |
| `MechaMovementStateMachine.cs` | 注册 Flight / Fall |
| `MechaLocomotionAnimData` 或新 `MechaAerialAnimData` | 可选 fly/fall clip |
| `MechaDebugHud.cs` | 显示 Policy / 状态名 / vy |
| `Assets/Tests/Editor/MechaThrusterVerticalTests.cs` | Policy 行为护栏 |

### 3.3 P0 不做

- Dash / DashStop / Sprint / SprintStop / Land  
- `DashGate` 实装（枚举可先占位，P0 可不暴露）  
- 飞行碰撞体、RunStart、改 Fixed Timestep、改 ARPG Player 目录  

---

## 4. P1（已拆文件级计划）

详见 **`2026-09-17-mecha-p1-dash-sprint-land.md`**（grill 2026-09-17 已确认）。

摘要：

- **P1a：** Dash / DashStop / Sprint / SprintStop + `DashGate` + `BoostSpeed` + 占位曲线；来源含 Fall/Idle；脉冲不可打断。  
- **P1b：** 按下落高度（Fall Enter 记 Y）分 **LightLand / HardLand**（无位移）；Hard 锁 Move、吞 Ascend、**仅 Dash 可打断**。  
- **不做：** 飞行碰撞体（可选 backlog）、Rolling、真烘焙、冷却、配平。  

---

## 5. P2 / P3 预告

- **P2：** RunStart、Stop 打断、配平、动画混合、数值。  
- **P3：** 盲标定稿；相机/武器另议。  

---

## 6. 实施顺序（P0）

> 授权开工后按此切 Task；每 Task 用户 Play 验收。

1. `MechaVerticalPolicy` + `MechaVerticalData` + SO 挂载 + ReusableData 字段  
2. Thruster 按 Policy 实装 GroundFloat / FlightControl / Ballistic（EditMode 护栏）  
3. `MechaFlightState` + Idle/Locomotion 的 Space 转移；Locomotion 不再承载垂直起飞  
4. `MechaFallingState` + Flight 松手进入；Fall 触地软着陆；Fall+Space→Flight  
5. Stopping/HUD 门控清理；可选挂 fly/fall 动画  
6. 用户 Play 按 §2.1 验收  

**Commit 需单独授权。**
