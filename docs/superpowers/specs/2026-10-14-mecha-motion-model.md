# 机娘运动模型（唯一权威）

日期：2026-10-14
状态：已生效（2026-10-15 起为本栈唯一权威；用户裁决）
权威：本文件与任何 plan / spec 冲突时以本文件为准。plan 若要推翻本文件的条款，必须在 plan 内写明「推翻模型 §X，理由 Y」，否则视为 bug。

## 0. 本文件回答什么

只写不随里程碑变的内容：两条轴、每步三个正交决策、状态的职责边界与判断口诀、机娘栈内部的权威划分。
不写：具体数值、曲线资产、文件级任务——那些进 plan。

## 1. 两条轴

| 轴 | 回答 | 载体 |
|---|---|---|
| 水平速度轴 | 我多快 | 地面＝请求档速度（Walk / Run）；空中＝统一空速 `AirSpeed`（Flight 与 Fall 共用，不跟走行档）；一次性动作走曲线（当前只有锁定方向模式：曲线只给速度） |
| 垂直高度轴 | 我在多高 | `MechaVerticalPolicy`（GroundFloat / FlightControl / Ballistic / DashGate） |

两轴正交：档位不决定高度，高度政策不决定速度。

## 2. 每步三个正交决策

物理步里状态只做三件事，其余都是派生：

1. **水平来源**：提交水平候选（连续轴）或声明走曲线（一次性动作）——二选一，每步恰好一个。
2. **垂直政策**：设置本步用哪条政策。
3. **朝向**：提供目标角（仅有输入时刷新）。

## 3. 权威划分（机娘栈）

| 事实 | 唯一权威 | 其它人 |
|---|---|---|
| `linearVelocity` | `MechaThruster`；`MechaGrounding.ApplyFloatForce` 仅经 `MechaThruster` 的 `GroundFloat` 与 `DashGate` 贴地分支写竖直分量 | 状态只提交候选 |
| 水平速度（载体） | 状态声明 `SetMovementSpeed`：Walking 声明走速 / Running 声明跑速 / Sprint 声明 BoostSpeed / Flight·Fall 声明空速 / Idle 声明 0 | `MechaMovementState.GetMovementSpeed()` 只读，不替状态决定 |
| 旋转 | `MechaMovementState`（`MoveRotation` 唯一调用点） | 状态只提供方向 |
| 冲刺朝向 | 入场由 `MechaDashState` 锁方向并调基类 `SnapRotationToDirection` 一次性落笔；冲刺期间不再刷新目标角 | 基类仍是唯一 `MoveRotation` 调用点 |
| 贴地 | `MechaGrounding.CheckGround`（每物理步一次 + 构造一次） | Thruster 与状态只读结果 |
| 曲线采样 | `MechaMovementState`（每步一次） | `MechaCurveSampler` 只计算 |
| 曲线段速度 | `MechaCurveSampler` 采样所得直接提交候选，不经载体 | 曲线类只计算，不写刚体 |
| 曲线进度 | 状态在 `Begin` 时一并给起始进度，之后每帧喂入 Animancer `NormalizedTime`（停步一律有动画，缺 Clip 即抛） | 曲线类不读时间源 |
| 曲线生命周期 | `Begin`/`Stop` 与 `Enter`/`Exit` 同界，同一时刻只被一个状态持有 | 状态不得把曲线留给下一个状态 |
| 停步曲线 | 每个停步态自带一条（走停 / 跑停 / 机动停），由子类声明；曲线值取自 `MechaStopData` | 状态机与基类都不按当前速度反推 |
| 参数归属 | 按状态分类：每状态一个 Data（`GroundedData` / `AirborneData` / `ManeuverData` / `StopData` 聚合），速度、循环动画与曲线随状态走 | 轴参数（`MechaVerticalData`）只由 Thruster 按政策读；`MechaGroundingData` 在组件上 |
| 油门边沿 | 基类 `HandleInput` 从电平跨帧派生，允许源状态在 `Update` 消费 | `MechaIntent` 只带电平 |

## 4. 状态职责边界与判断口诀

> 差异是**数值 / 时刻** → 放进数据；差异是**行为策略** → 数据字段或最薄子类；差异是**拓扑**（谁能进、进了去哪）→ 才配一个状态。

- **档位是状态**（照 ARPG）：Walking / Running 各自一个状态，档位差异由状态表达；`MechaIntent.Gear` 只是请求，`MechaMovementState.OnMove` 是唯一把它映射成状态的地方（照 ARPG 的 `PlayerGroundedState.OnMove`；住 `MechaMovementState` 而非 `MechaGroundedState`，因为停步不是贴地子类）。
- **档位→值的选择住在各档状态**：Walking 在 Enter 声明走速与走循环，Running 声明跑速与跑循环；数据类只放字段，基类不持有映射。
- **停步也是状态**（照 ARPG）：走停 / 跑停各一个状态，各自写死自己的曲线；机动停（Dash / Sprint）共用一个 `MechaManeuverStoppingState`。曲线与媒介（GroundFloat / DashGate）由类声明，不引入数据包，也不引入参数通道。三个停步一律可在任意帧被打断（照 ARPG 的停步：移动 / 冲刺 / 跳跃都从第 0 帧起可接管）；「前段不可打断」的取消起点等有消费者时再加，形态照 ARPG 的 `ComboConfig.RecoveryStartFrame`（帧号换算成归一化后与 `NormalizedTime` 比较）。
- **Dash 是状态**（照 ARPG）：油门边沿进入（允许源＝贴地两态 / 空中两态 / 可取消的停步 / Sprint），速度＝按时间剖面写入 `方向 × 当前速度`（不再走烘焙曲线、不写共享速度载体，自己每物理步提交候选，位移不依赖其他状态）：入场速度取起手瞬间的水平速度，前 `AccelDuration` 升到 `PeakSpeed`、中段保持、末 `DecelDuration` 回落到 Sprint 速度交棒（2026-10-20 用户裁决，替代原「常速写入」；剪辑装不下两段斜坡时按比例压缩），时长由 `DashData.Animation` 决定；**方向在入场一次性锁定**（有移动输入取输入方向、否则取机头前向）并同时把机体朝向对齐到它，冲刺期间位移与朝向同源、不受输入转向（2026-10-16 用户裁决，偏离 ARPG 的可转向，理由与证据见 `plans/2026-10-14-mecha-motion-module-audit.md` Task 7）。不设连冲次数与冷却——节拍只由 Clip 的 EndTime 决定（Dash 状态内不查油门边沿，故一次 Clip 只能出一次冲刺）。
- **Sprint 是 Dash 的尾巴**（照 ARPG）：Dash 结束时有移动输入就进 Sprint（无输入进机动停步），只维持到移动输入清零——不设时长；期间油门边沿＝再冲（无冷却，节奏只受 Dash 的 Clip 时长限制）。2026-10-18 增补第二条入场：空中落地瞬间有移动输入直接进 Sprint（细则见下条「介质是状态划分」）。
- **介质是状态划分**：Grounded / Flight / Fall；依据是玩法事实（Flight 取代 Jump）。停步自成一个模块：`State/Stopping/` 与 `Grounded/`、`Airborne/`、`Maneuver/` 平级，里面是骨架 `MechaStoppingState` + 走停 / 跑停 / 机动停三个具体状态；贴地用 `GroundFloat`、机动用 `DashGate`，终局都按 `IsGrounded` 分流。`DashGate`（2026-10-18 起，2026-12-17 修订贴地分支）：贴地复用 `MechaGrounding.ApplyFloatForce` 收敛并贴合目标高度（原 `vy = 0` 会在空中落入探针射程但高于 `floatHeight` 时将机体锁死在半空，修订后平地平衡点仍为 `vy = 0` 且空中进 Sprint/机动停可顺滑落回地面）；离地按 `Gravity` 弹道下落并受 `GlideSpeed` 钳制（复用 `Ballistic`，与 Fall 同源）；Ascend 仍可抬升。空中两态共 `MechaAirborneState` 基类（油门点火与「落地有移动 → Sprint」，照 ARPG 的 `PlayerAirborneState` 形状，钩子模式与 `MechaGroundedState` 对称），各自决定何时看接地。触地分流（2026-10-18 定）：① 落地瞬间有移动输入 → Sprint，**先于**软硬分级，且只认触地那一刻（落地后再按方向走 `OnMove` 按档位）；Sprint 维持到输入清零（落地即冲刺、松手才停）。② 无输入时 Fall 按下落高度分软硬（回落速度随高度累积，距离分级即撞击速度分级；`HardFallDistance` 是松手坠落的分级阈值，不是撞击速度阈值），Flight 触地直接软着陆——它不参与分级，捕获分支只有冲刺与软着陆两出口。分级基准是 `MechaFallingState` 在 `Enter` 记的高度快照，不跨状态存活，故不进 `MechaReusableData`。
- **数据按状态归位**（照 ARPG）：状态的数据类镜像状态树（`Data/States/…`），走 / 跑的速度与循环动画进各自 Data、停步曲线进 `MechaStopData`、着陆分级进 `MechaLandingData`；跨状态与按政策消费的参数留成轴数据（`MechaVerticalData` 给 Thruster、`MechaRotationData` 给基类阻尼、`MechaInputData` 给输入读取器）。
- **曲线相＝状态生命周期**：同一时刻曲线只被一个状态持有；`Begin` 带起始进度，故「激活但无进度」不可构造，曲线段不会静默空转。
- **曲线两模式**：锁定方向＝只给速度、方向由入口锁定；曲线驱动＝速度与偏航都归曲线。生产代码当前只用前者，后者与 `MotionDriver` 对等保留。

## 5. 与 ARPG 的关系（判据）

允许偏离 ARPG 的两类理由：

1. **玩法事实**：高速；重力场景下的持续垂直管控；地空连续。
2. **能被证据钉死的技术点**：直接赋值 vs `AddForce`；探针贴地 vs 触发器；旋转用 `fixedDeltaTime`；采样与写入分离。

不在这两类里的差异＝自找的创新，回退到 ARPG 形状。逐条对照见 `plans/2026-10-14-mecha-motion-module-audit.md`。

## 6. 明确不做

- 不建两栈共享运动核；不改 ARPG 运动栈的行为。
- 不把战斗 / 锁定 / 相机写进运动层。
- 不再给移动状态引入档位枚举（`SpeedTier` 退役）。
