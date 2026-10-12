# 设计：机娘一次性动作曲线驱动（Stop / Dash / Land 统一契约）

日期：2026-09-16  
状态：已批准（用户 2026-09-16「开工」）  
范围：机娘沙盒（`MechaPlayer` / `MechaSO`）；**不改** ARPG `Player` 侧 `MotionDriver` 行为

## 1. 背景与问题

Task 6 已让 Idle / Locomotion / Stopping 各自 `Animancer.Play` BBB 片。Stop 的**位移**仍用 `Deceleration` 比例衰减，与停步片 Root Motion 路程无关 → 脚滑、刹停距离不准。

ARPG 侧解法：离线烘焙 `AnimationMotionData`（SpeedCurve + RotationCurve）+ 运行时 `MotionDriver` 按 Animancer `NormalizedTime` 复放。机娘要对齐这条**语义**，但不能照搬「Driver 直接写 Rigidbody」——骨架草案要求速度写入收敛到推力器。

## 2. 已拍板决策


| #   | 问题       | 结论                                                                                        |
| --- | -------- | ----------------------------------------------------------------------------------------- |
| 1   | 范围       | **C**：Stop + 后续 Dash / Land 统一走「曲线复放」契约；日常走跑仍是连续轴，不进曲线驱动                                  |
| 2   | 谁写速度     | **B**：`MechaThruster` = **唯一** `linearVelocity` 写入者；曲线层只出水平候选                             |
| 3   | 驱动形态     | **方案 2**：机娘新建窄复放类；**不**改 Player 现有 `MotionDriver`（避免双契约塞进一类、避免 ARPG 回归）                   |
| 4   | 曲线载荷     | 继续用共享 `AnimationMotionData`（Clip + SpeedCurve + RotationCurve + BakedDuration）；烘焙器已按该类型扫描 |
| 5   | BBB 借鉴边界 | 借鉴：窄曲线复放、Interrupt 清缓存、进度由状态喂入。**不**搬中心引擎 / Warp / 输入驱动进驱动类                               |




## 3. 架构

```
状态（Stop / 未来 Dash·Land）
  ├─ Animancer.Play(motionData.Animation)
  ├─ curve.Begin(motionData, mode…)
  └─ 每帧 SetNormalizedTime(animState.NormalizedTime)
         │
         ▼
MechaMotionCurve（纯 C#，不碰 Rigidbody）
  └─ Sample(t) → HorizontalSample { velocityXZ, deltaYaw? }
         │
         ▼
MechaThruster（唯一写入者）
  ├─ 垂直：贴地 /（M2）重力·升力·缓降
  └─ 水平：连续轴候选 或 曲线 HorizontalSample → 写 linearVelocity；可选 MoveRotation(deltaYaw)
```



### 3.1 `MechaMotionCurve`（新建，推荐落点 `Utilities/Motion/`）

职责（与现有 `MotionDriver` 同构的**计算**部分，去掉写入）：

- `Begin(AnimationMotionData data, Vector3 lockedDirection)` — 对应经典锁定方向（Stop / 多数 Dash）
- `Begin(AnimationMotionData data)` — 对应方向跟随 forward + 消费 RotationCurve（需要转身的一次性动作）
- `SetNormalizedTime(float)` — 由状态在 `Update` 喂入
- `TrySample(out HorizontalSample sample)` — 仅在已 Begin 且已有进度时成功；否则失败（调用方不得静默当零速）
- `Stop()` / 打断语义 — 清 `lastCurveYaw` 与激活标志；**不**清刚体速度（写入权在 Thruster）

`HorizontalSample`：

- `Vector3 velocityXZ`（y=0）
- `float deltaYaw`（本物理步增量；锁定方向模式恒为 0）

约束：

- 不读 Input / Animancer / 状态机
- 不写 Rigidbody
- 时间轴：`Clamp01(normalizedTime) * BakedDuration` 后 `Evaluate`（与 `MotionDriver` 一致）



### 3.2 `MechaThruster`（扩展）

从「只写垂直」扩为「唯一速度写入者」，水平来源分两路：


| 模式         | 水平来源                                        | 何时                                    |
| ---------- | ------------------------------------------- | ------------------------------------- |
| Continuous | 状态（或后续意图层）提交的目标水平速度 / 力候选                   | Idle 无水平；Locomotion 跟档；非曲线 Stop 过渡期可删 |
| Curve      | `MechaMotionCurve.TrySample` 的 `velocityXZ` | Stop / Dash / Land 曲线段                |


每物理步顺序（组合根 `FixedUpdate`）：

1. 状态机 `PhysicsUpdate`：更新转向阻尼、向 Thruster **提交**本帧水平候选（连续或声明「本帧走曲线」），曲线状态同步进度已在 `Update` 完成。
2. Thruster `PhysicsUpdate`：垂直分支 → 取水平候选 → **一次**写 `linearVelocity`（保留/覆盖 Y 按垂直结果）；若 sample 带 `deltaYaw` 则 `MoveRotation`。

> 相对现状：现在是「先 Thruster 后状态机」，状态机自己 `AddForce` 水平。收口后必须改成 **状态只提交、Thruster 最后写**，否则唯一写入者名不副实。推荐最终序：**状态机提交 → Thruster 合成写入**（垂直与水平同一步完成）。

连续轴候选形态（第一期可最小）：

- `SetHorizontalVelocityCandidate(Vector3 velocityXZ)` 或等价「目标速度 − 当前」由 Thruster 用现有 `VelocityChange` 语义实现，保证 Locomotion 行为与现 `Move()` 等价，再换 Stop 曲线。



### 3.3 状态职责

- **选片 / Play / OnEnd / 转移**：仍在状态
- **Stop**：`Enter` 按速度选 Walk/Run 的 `AnimationMotionData` → Play + `curve.Begin(..., 入场水平方向)`；`Update` 喂进度；有输入 → Interrupt 曲线并切 Locomotion；片结束或水平速度低于阈值 → Idle（与现语义对齐时二选一写死：**优先 Animancer OnEnd**，阈值作保险，避免曲线尾速未归零卡在 Stopping）
- **不再**在 Stopping 里 `AddForce` 减速
- **Dash / Land**（本设计只定契约，实施可后置）：同一 `MechaMotionCurve` + Thruster Curve 模式；Land 的 Warp 三轴曲线**不在本设计范围**



## 4. 数据布局



### 4.1 共享载荷

`AnimationMotionData`（已有）：`ClipTransition` + `SpeedCurve` + `RotationCurve` + `BakedDuration`。  
运行时只读；写入只走烘焙管线。

不在通用载荷上塞 `MotionType` / `MotionControlEndTime` / `EndPhase`：

- 纯 Stop / 多数 Dash = 全程曲线（BBB `CurveDriven`）
- 交权时间只挂在「需要 Mixed 的动作」自己的数据组上（如未来机娘 RunStart），避免污染 Stop



### 4.2 `MechaAnimData`（由 `MechaLocomotionAnimData` 改名）


| 字段                 | 现形态              | 目标                       |
| ------------------ | ---------------- | ------------------------ |
| Idle / Walk / Run  | `ClipTransition` | 保持（循环，无烘焙位移）             |
| WalkStop / RunStop | `ClipTransition` | 改为 `AnimationMotionData` |


`Mecha.asset`：Stop 槽改挂同 BBB 片，并用窗口烘焙器扫 `AnimationMotionData` 写入曲线。

档位选择（保持现状）：水平速度 ≥ `(WalkSpeed+RunSpeed)/2` → RunStop，否则 WalkStop。设计「三档是参数」允许日后加 SprintStop，不拆状态。

### 4.3 Dash / Land（预留，可空组）

- `MechaSO` 可增 `MechaDashAnimData` / `MechaLandAnimData`（各含一至多份 `AnimationMotionData`）
- **本里程碑可不建字段**，但契约与 Stop 相同，避免第二套驱动



### 4.4 废弃

- `MechaHorizontalData.Deceleration`：Stop 改曲线后无消费者 → `[Obsolete]` 或删除（删除前清 `Mecha.asset` 序列化，同 ARPG 清旧减速路径）
- `StopSpeedThreshold`：若改 OnEnd 为主，可降为保险阈值或删除；实施计划里二选一钉死



## 5. 与现有 `MotionDriver` / BBB 的关系


|                   | Player `MotionDriver` | 本设计 `MechaMotionCurve` | BBB `MotionDriver` |
| ----------------- | --------------------- | ---------------------- | ------------------ |
| 采样 Speed/Rotation | ✓                     | ✓                      | ✓                  |
| 写 Rigidbody       | ✓                     | ✗                      | ✓（经 CC）            |
| 输入驱动 / Mixed 交权   | 部分在状态                 | 不进本类                   | 全在驱动内              |
| Warp              | ✗                     | ✗（本阶段）                 | ✓                  |


改进点（相对直接复用 Player Driver）：

1. 写入与采样分离 → 满足机娘唯一写入者
2. Interrupt 语义明确（清缓存，不擅自清速度）
3. 进度仍由状态喂（可测、可打断），不绑死 Animancer 引用进驱动类



## 6. 落地序（实施时拆 Task，本 spec 只定序）

1. **Thruster 水平候选 API** + `FixedUpdate` 改序；Locomotion/Idle 行为等价迁移（去掉状态里 `AddForce`）
2. **新增** `MechaMotionCurve` **+ EditMode 采样测试**（对标 `MotionDriverTests` 的计算断言，断言**不**写刚体）
3. **Stop 数据改** `AnimationMotionData` **+ 烘焙 + Stopping 接曲线**
4. Dash / Land 同契约接线（M3 或独立增量）

验收（每步）：用户 Play `MechaSandbox`；Stop 步以「停步片路程与机体位移一致、无明显脚滑」为准。

## 7. 明确不做

- 不把日常 Walk/Run 水平移动改成曲线驱动
- 不整体 HFSM 化、不引入 BBB 中心引擎
- 不改 Player `MotionDriver` / 不强制 ARPG Stop 改经 Thruster
- 不做 Warp / 三轴局部速度曲线（Land 进阶）
- 本设计不调手感数值（曲线来自烘焙，不手绘减速系数）



## 8. 测试与风险


| 项                 | 要求                                                                                           |
| ----------------- | -------------------------------------------------------------------------------------------- |
| EditMode          | `MechaMotionCurve`：归一化映射、有符号速度、Y 不进 sample、未 SetTime 不产出、Stop 后不产出、Rotation 增量、Begin 重入清 yaw |
| EditMode          | Thruster：连续候选与曲线候选互斥时以后者优先（或显式模式枚举，实施钉死一种）                                                   |
| 回归                | 不跑挂 Player `MotionDriverTests` 预期的行为变更                                                       |
| 风险：资产未烘焙          | `BakedDuration==0` 或空曲线 → 配置错误应抛，禁止静默零速                                                      |
| 风险：FixedUpdate 改序 | 先做行为等价迁移再接曲线，避免一次改两处无法归因                                                                     |


