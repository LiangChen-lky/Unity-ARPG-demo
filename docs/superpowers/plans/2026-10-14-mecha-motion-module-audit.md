# 机娘运动模块审计：逐模块择优（ARPG vs 机娘）

日期：2026-10-14
状态（2026-10-17）：Task 0-7 全部落地并提交（Task 0 `1f7898b` / `61dbfea` / `31ae3e6`；Task 1 `d286023`；Task 2 `e757d2f` / `51571f2`；Task 3 `1efef59` / `d35e2db`；Task 5 `deecd37` / `ea6d870`；Task 6 `73859c5` / `1108dc8`；Task 7 `6cbb80c`）；**Task 4 护栏与文档已落地**（见下）。数值量纲已定案（run 5 / sprint 8.5 / dash 10）；P1b 着陆已由旧 P1 计划落地并验收；三个 Play 验收项 2026-10-17 全部通过。唯一未开工项是 Task 6 Step 6（「前段不可打断」的取消起点，原文标「将来」，归 P2 backlog）。
承接：本文件是 `specs/2026-10-14-mecha-motion-model.md` 的判据附录——模型写「是什么」，本文件写「为什么机娘这样、ARPG 那样」。
前置：P1 Task3（Maneuver 四态 + 基类签名 + 允许源接线）已撤销（`git stash@{0}`），按本文件重建。

**Goal:** 在机娘栈内逐模块择优：保留机娘已验证的技术点，把 09-14 轴模型留下的四个残件按 ARPG 形状改掉；不建共享核、不动 ARPG。

**判据（模型 §5）：** ①玩法事实（高速 / 持续垂直管控 / 地空连续）；②能被证据钉死的技术点。其余差异一律回退 ARPG 形状。

## 1. 逐模块对照

| # | 模块 | ARPG 做法 | 机娘做法 | 判据 | 结论 |
|---|---|---|---|---|---|
| 1 | 输入层 | 状态挂 `InputAction` 回调，边沿塞进状态 | `MechaInputReader` 采样成结构化 `MechaIntent`，只带电平 | ② | 保留机娘 |
| 2 | 档位载体 | `ReusableData.MovementSpeedModifier`，状态 Enter 写、基类读 | `SetMovementSpeed` 载体 + 各档状态在 Enter 声明（残件 1、2 已清） | ② | 已落地 |
| 3 | 早退门 | `Modifier == 0 \|\| input == 0`，Move / Rotate 共用 | 只有 `HasMovementInput()` | ② | 照 ARPG 改 |
| 4 | 转向 | `CurrentTargetRotation.y` + `TimeToReachTargetRotation.y`，物理步里用 `Time.deltaTime` | 阻尼目标角在 `ReusableData`，`fixedDeltaTime`，曲线激活时让位 | ② | 保留机娘 |
| 5 | 水平写入 | `AddForce(VelocityChange)`，同步内不可见、两次写入相加 | 状态只提交候选，`MechaThruster` 在状态机后写一次 | ②已证伪 ARPG | 保留机娘 |
| 6 | 站立 / 浮动 | 长在 `PlayerGroundedState` 内（Float / OverlapBox / Raycast） | `MechaGrounding` + `MechaVerticalPolicy`，Thruster 单点写 Y | ② | 保留机娘 |
| 7 | 曲线回放 | `MotionDriver` 持 Rigidbody 直接写 | `MechaCurveSampler` 只采样，状态喂进度 | ② | 保留机娘 |
| 8 | 动作进度源 | 统一 Animancer `NormalizedTime` + `OnEnd` | 走停 / 跑停跟 Animancer，机动停步用 timer 占位 | ② | 走停跑停已一致；机动停 P2 真烘焙时统一 |
| 9 | 停步分档 | 由入口状态身份决定（Walking→Light、Running→Medium、Sprinting/Dashing→Hard） | 已改为入口状态身份（Walking→走停、Running→跑停） | ②（残件 3） | 已落地 |
| 10 | 停步状态数 | 3 个 Stopping 状态，各自只选曲线 | 抽象骨架 + 走停 + 跑停 + 机动停（Dash/Sprint 共用） | ②结构 | 照 ARPG 拆（见 §2-B 修订） |
| 11 | 每档数据 | 每档一个 Data 对象（速度 + 动画 + 过渡时间同体） | 已改为按状态分类：走 / 跑速度与循环动画进各自 Data | ②（残件 4） | 已落地（见 Task 3） |
| 12 | 介质划分 | `Grounded` / `Airborne` 双中间基类 | `Grounded` / `Flight` / `Fall`，Maneuver 地空共用不挂 Grounded | ① | 保留机娘 |
| 13 | 着陆 | Light / Hard / Rolling 三态，`fallDistance` + 走冲意图 | P1b 未落地，规划 Light / Hard 两态 + `fallDistance` | ①（不需要 Rolling） | 保留机娘二态计划 |
| 14 | 测试护栏 | `CombatArchitectureTests` 63 条，直接读源码断言 | `MechaArchitectureTests` 4 条，按 token 归属判定 | ② | 保留机娘，再补一条 |
| 15 | 战斗 / 锁定 / 相机 | 战斗态在运动 HFSM 内，`CombatExecutor` 由状态机 `new` | 机娘无（对删除面零引用） | — | 现在不动；接武器时按 AGENTS.md 抽共享部分 |

## 2. 已裁决

| 议题 | 结论 |
|---|---|
| A 输入层档位表达 | **2 值枚举**（走 / 跑请求）；不用 `ShouldWalk` bool，避免状态再反推；`SpeedTier.Boost` 退役 |
| B 停步是否合一 | **合一**（2026-10-14 原裁决）。**2026-10-15 用户改判**：先否决 `MechaStopData`（数据类兼作行为开关不优雅），再要求照 ARPG 拆 —— 最终「走停 / 跑停各一个状态 + 机动停共用一个」，曲线与行为都由类声明 |
| C Locomotion 是否拆 Walk / Run | **不拆**（2026-10-14 原裁决）。**2026-10-15 用户改判：拆** —— `MechaLocomotionState` 变抽象骨架 + `MechaWalkingState` / `MechaRunningState`，各自声明速度与循环动画（照 ARPG） |

## 3. 改造任务

### Task 0: 曲线进度契约（前置小修）

**Files:** `Utilities/Motion/MechaCurveSampler.cs`、`State/Grounded/MechaStoppingState.cs`、`Assets/Tests/Editor/MechaCurveSamplerTests.cs`

- [x] Step 1: `Begin` 并入起始进度（`Begin(data, direction, startNormalizedTime)` / `Begin(data, startNormalizedTime)`），删 `hasNormalizedTime`——「激活但无进度」不可构造
- [x] Step 2: `MechaStoppingState.Enter` 传 `stoppingAnimationState.NormalizedTime`
- [x] Step 3: 测试改为 `TrySampleFailsBeforeBegin` + `BeginCarriesStartProgressSoTheFirstSampleSucceeds`，其余 `Begin` 调用点补起始进度
- [x] Step 4: 两个程序集 `dotnet build` exit 0 / 0 error
- [x] Step 5: 机娘 EditMode 28/28 全绿（2026-10-15 全量 EditMode 162 例：158 passed / 3 failed / 1 skipped；3 failed 与 1 skipped 均为既有无关用例，清单见 DETAILS L.31）；Play 待用户验收——停步的第一个物理步现在就会写曲线速度（此前静默跳一步）

**来源：** 09-16 设计（`specs/2026-09-16-mecha-oneshot-motion-curve-design.md` §3.1）已写明 `TrySample` 失败时「调用方不得静默当零速」，实现只做了「返回 false」而基类静默 `return`；Task 0 是该契约的落地。

**原因：** `StateMachine.Update()` 只调当前状态的 `Update`，而 `ChangeState` 是在旧状态的 `Update` 内完成 Exit→Enter 的，新状态的 `Update` 当帧不再运行；Unity 顺序又是 FixedUpdate → Update。故进入曲线状态后的**第一个物理步必然没有进度**，旧实现 `TrySample` 返回 false 后静默 `return`（速度与旋转都不写）。曲线泄漏（忘 `Stop`）更会让后续状态永久走曲线段。

**命名（2026-10-14）：** `MechaMotionCurve`→`MechaCurveSampler`、`MechaHorizontalSample`→`MechaCurveSample`（连同 `.meta` `git mv`，GUID 不变）；不叫 `MotionDriver`（那名意味着写刚体），也不用裸 `Sampler`（与烘焙器 `AnimationMotionSampler` 撞词）。

**后续调用方：** Task 2 与重建的 Maneuver 四态必须按 `Begin(..., startNormalizedTime)` 调用（`git stash@{0}` 里的旧四态仍是旧签名，重建时改）。

**残余风险：** 曲线泄漏不被本次改动覆盖（漏喂进度已不可构造，但「激活且进度陈旧」仍可能），由 Task 4 的静态护栏兜底。

**CurveDriven 处置（2026-10-14）：** 保留代码。生产只用锁定方向模式；`CurveDriven`（增量偏航）与 `MotionDriver` 对等保留，已有 2 个用例覆盖；删它要动 6 处且不换回任何运行时收益。

### Task 1: 档位单一载体（速度权收回）

**Files:** `Data/States/MechaReusableData.cs`、`Utilities/Input/MechaIntent.cs`、`Utilities/Input/MechaInputReader.cs`、`State/MechaMovementState.cs`、`State/Maneuver/MechaSprintState.cs`、`Utilities/Debug/MechaDebugHud.cs`

- [x] Step 1: `MechaReusableData.HorizontalSpeed` 单一载体；`SpeedTier` → `MoveGear`（删死值 `Boost`）
- [x] Step 2: `MechaInputReader.ResolveGear`；HUD 改为「档位请求 + 档位速度」两行
- [x] Step 3: `Move()` 走读口 `GetMovementSpeed()`，「速度为 0」早退；档位→速度的选择在 `MechaLocomotionState.GetGearSpeed` 内（数据类回到纯字段、无行为）
- [x] Step 4: **速度由状态声明**（`SetMovementSpeed`）：Locomotion 换档时声明档速、Flight / Fall 声明统一空速 `AirSpeed`、Idle 声明 0；基类只读、不再写载体
- [x] Step 5: 两个程序集 `dotnet build` exit 0；Unity 强制 recompile 后 console error = 0（仅 2 条既有 CS0618 + 1 条 MCP WebSocket 警告）
- [x] Step 6: 用户 Play 验收：走 / 跑 / 停步不变；**空中水平移动改用统一空速 `AirSpeed`（默认 5，不再跟走行档）**——这是本次唯一的行为变化（2026-10-17 用户验收通过）

**设计修正记录（2026-10-14）：**

1. 初版把载体写入放在基类输入段（＝基类替状态决定速度），按评审意见改为**状态声明、基类只读**。
2. `MechaIntent` 保留 `MoveGear`（与 `VerticalIntent` 对称，HUD / 动画 / 将来停步档都需要稳定取值）；原提议的 `WalkRequested` bool 撤回。
3. Fall 与 Flight **共用统一空速**：两者都保留水平移动，速度一致（用户定）。
4. `MoveGear` 保留 `Idle`：无输入必须可表达。
5. Sprint 态随 P1 Task3 一起撤销（`git stash@{0}`），Task 2 / P1 重做时按单载体形状建。

### Task 2: 停步拆分（2026-10-15 第三次定稿：照 ARPG）

**Files:** `State/Stopping/`（新目录，与 `Grounded/`、`Airborne/`、`Maneuver/` 平级）= `MechaStoppingState.cs`（抽象骨架）、`MechaWalkStoppingState.cs`、`MechaRunStoppingState.cs`、`MechaManeuverStoppingState.cs`；另有 `State/Grounded/MechaLocomotionState.cs`（改抽象）、`MechaWalkingState.cs`、`MechaRunningState.cs`（新建）、`Data/MechaAnimData.cs`、`Mecha.asset`

- [x] Step 1: `MechaLocomotionState` 拆成抽象骨架 + `MechaWalkingState` / `MechaRunningState`（各自声明速度与循环动画）
- [x] Step 2: 停步拆成 `MechaWalkStoppingState` / `MechaRunStoppingState`（曲线写死在类里）+ `MechaManeuverStoppingState`（Dash / Sprint 共用）
- [x] Step 3: 删掉 `MechaStopData`、`ReusableData.PendingStop`、`GetStopMotionForCurrentSpeed` 阈值反推与所有档位 switch
- [x] Step 4: 出口按 `IsGrounded` 分支（贴地→有输入回走 / 跑、无输入 Idle；空中→Fall）
- [x] Step 5: 后摇窗口仍留 P2（没有消费者就不加字段）
- [x] Step 6: 机娘 EditMode 28/28 全绿

**三次定稿经过（全过程见 DETAILS L.32-L.35）：** v1「合一 + 每档 `MechaStopData`（曲线 + 可取消性 + 竖直政策）+ `PendingStop` 交接」→ 用户判定数据类兼作行为开关不优雅；v2「去数据包、行为回类（两个最薄停步类）」→ 用户进一步要求照 ARPG 拆 Walk / Run 与各自停步；**v3（本文）＝照 ARPG 拆状态**，`MechaStopData` 与 `PendingStop` 全部删除，Dash / Sprint 共用一个机动停步态。

**落地形状：** `State/Stopping/MechaStoppingState.cs` 是抽象骨架（锁入场方向、`Begin`、推进、终局按 `IsGrounded` 分流；`StopMotion` 抽象，`StopPolicy` / `CancellableByMovement` / `IsAnimationDriven` 可覆写）；`MechaWalkStoppingState` / `MechaRunStoppingState` 各三行，`MechaManeuverStoppingState` 声明 DashGate + 不可取消 + timer 占位。`MechaAnimData` 回到四条平铺 `AnimationMotionData`（`WalkStopMotion` / `RunStopMotion` / `DashMotion` / `ManeuverStopMotion`）；Dash 与 Sprint 的两条占位曲线逐值相同（28/20/12/5/0、0.25s、无 Clip），故合并成一条。`MechaLocomotionState` 变抽象骨架，`MechaMovementStateMachine.GetLocomotionState(gear)` 是档位→状态的唯一映射点。

**验证：** 两程序集 `dotnet build` 0 error；Unity console 0 error；EditMode 162 例 = 158 passed / 3 failed / 1 skipped、机娘 **28/28**（3 failed + 1 skipped 与基线相同）；资产反向迁移后逐项对齐（Walk 47+46=93、Run 42+41=83、ManeuverStop 5/0.25、`DashMotion` 的 Clip 保留）。

**未做 / 待裁：** 机动停步的 `ManeuverMotion` **已换真烘焙曲线**（2026-10-17 核对 `Mecha.asset:1745` 起：首帧 5.09 m/s、逐帧递减，不再是 28/20/12/5/0 的占位值）；但 dash 10 m/s → 停步首帧 5.09 仍有约 4.9 m/s 落差，属 P2 配平项。Dash 已改为播 `DashData.Animation` 并由其 `OnEnd` 收尾（Task 5 Step 2/8，timer 分支已删）。

### Task 3: 数据按状态分类（2026-10-15 定稿：照 ARPG，含原「每档数据形态」）

**Files:** `Data/States/**`（12 个新数据类）、`Data/MechaInputData.cs`、`Data/ScriptableObject/MechaSO.cs`、`Data/MechaVerticalData.cs`、10 个状态、`Utilities/Input/MechaInputReader.cs`、`Mecha.asset`；删除 `Data/MechaAnimData.cs` / `Data/MechaHorizontalData.cs`

- [x] Step 1: `Data/States/` 镜像状态树：`MechaRotationData`、`Grounded/{MechaGroundedData, MechaIdleData, Moving/{Walk,Run}Data, Landing/MechaLandingData}`、`Airborne/{MechaAirborneData, MechaFlightData}`、`Maneuver/{MechaManeuverData, MechaDashData, MechaSprintData}`、`Stopping/MechaStopData`
- [x] Step 2: `MechaHorizontalData` / `MechaAnimData` 解散——走 / 跑速度与循环动画进各自档 Data、`AirSpeed` 进 Airborne、`BoostSpeed` 进 Sprint、转向进 `MechaRotationData`、输入阈值进 `MechaInputData`；着陆三字段从 `MechaVerticalData` 移入 `MechaLandingData`；起飞速度移入 `MechaFlightData`
- [x] Step 3: 资产第 3 次迁移（文本级重组 YAML，`SerializedObject` 读回逐项比对）
- [x] Step 4: 两程序集 0 error；EditMode 机娘 28/28

**判断点（2026-10-15 用户批准）：** 重力 / 缓降 / 升降 / 加速度**不按状态拆**（`MechaVerticalData` 保留，Thruster 按政策一次读完；拆了会让 Thruster 从 1 个数据源变 3 个）；停步曲线集中在 `MechaStopData`（只放资产、行为在 `State/Stopping/` 的类里，等于 ARPG 的 `PlayerStopData`）；单字段状态（Idle / Flight）也建数据类，保持一状态一数据。`MechaGroundingData` 仍留在组件上。

### Task 4: 护栏与文档（2026-10-16 完成）

- [x] Step 1: `MechaArchitectureTests` 补两条：`OnlyMovementStateDispatchesPhysicsUpdate`（分派两段的方法名与 `CurveSampler.IsActive` 只允许出现在 `MechaMovementState.cs`）；`CurveSamplerBeginAndStopArePaired`（调用 `CurveSampler.Begin` 的文件集合必须等于调用 `CurveSampler.Stop` 的集合——Task 5 之后 Dash 的曲线已退役，两条现在只在 `MechaStoppingState.cs` 成对，故写集合相等而非写死文件名）
- [x] Step 2: `AGENTS.md` 同步：Mecha 段指向模型文档并声明其权威；`SpeedTier` / `GetMovementSpeed` 旧描述确认无残留（全文已无这两个 token）；`### Mecha Work In Progress` 的状态改写为「P0 与 P1a 已落地、审计计划接管旧 P1 Task 3 且已完成、剩 P1b 与收尾」；同步 `.codebuddy/rules/mecha-status-and-data.md` 副本
- [x] Step 3: 交叉引用落定：模型 §5 指向本文，本文头部写了状态；P1 计划 `2026-09-17-mecha-p1-dash-sprint-land.md` 的 Task 3 已标注「已被本文取代」

### Task 5: 机动照 ARPG（Dash 常速 + Sprint 尾巴）

**Files:** `Data/States/Maneuver/MechaDashData.cs`、`StateMachine/Movement/State/Maneuver/{MechaDashState, MechaSprintState}.cs`、`State/MechaMovementState.cs`、`Data/States/MechaReusableData.cs`、Grounded / Airborne / Stopping 四个允许源、`Mecha.asset`

- [x] Step 1: `MechaDashData` 改为 `Animation` + `Speed` + 连冲三参数（`TimeToBeConsideredConsecutive` / `ConsecutiveDashesLimitAmount` / `DashLimitReachedCooldown`）；`DashMotion` 曲线退役并移出资产（Clip 移进 `Animation`）
- [x] Step 2: `MechaDashState` 照 ARPG——常速写入（有输入跟输入、无输入机头前向补一次写入），播 `Animation`（FromStart）由 OnEnd 收尾，连冲超限写 `ReusableData.DashReadyTime` 冷却
- [x] Step 3: 允许源统一走 `MechaMovementState.TryEnterDash()`（油门边沿 + 不在冷却）
- [x] Step 4: `MechaSprintState` 只从 Dash 进入，维持 `SprintData.Speed` 直到移动输入清零 → 机动停步；期间油门边沿＝再冲
- [x] Step 5: 资产迁移 `SerializedObject` 核对：Clip 保留、Speed 28、window 1、limit 2、cooldown 1.75、旧 `Motion` 已无、StopData 三条曲线不变
- [x] Step 6: 两程序集 0 error；EditMode 机娘 28/28
- [x] Step 8（用户实机反馈「加了 stop 动画还是滑步」后）：删掉 `MechaManeuverStoppingState.IsAnimationDriven => false` 这个占位期开关——它让停步**只跑曲线不播动画**（人滑动画不动＝滑步）。现在停步骨架一律 `PlayAnimation(StopMotion)` 并用动画 `NormalizedTime` 喂曲线，缺 Clip 直接抛；`IsAnimationDriven` / timer 分支整条删除。
- [x] Step 7（用户实机反馈「飞好远」后）：Dash 改为**自持**——`PhysicsUpdate` 自己每物理步提交 `方向 × DashData.Speed`（有输入跟输入、无输入保持入场方向），不再借基类输入段与共享载体；`DashData.Speed` 由 28（借了 Sprint 量级）改为 **10**（＝2× 跑速，ARPG 比例）。

**数值（2026-10-16 已定）：** 整机照 ARPG 量纲——run 5 / sprint 8.5 / dash 10。依据：ARPG `Player.asset` 实读 `BaseSpeed` 5 ×（Run 1 / Sprint 1.7 / Dash 2）；`Mecha.asset` 现值逐项一致（Walk 2 / Run 5 / Sprint 8.5 / Dash 10 / AirSpeed 5），原「run 5 与 sprint 28 两套量纲」的问题已不存在。时长仍由 `DashData.Animation`（ARPG `Dash.anim`，1.333s）决定。

**删除的旧语义：** `SprintToRunTime`（不实现时限）、`ShouldSprint` 独立进入路径、`keepSprint` 续期（ARPG 同键绑定下本就失效，见 DETAILS L.40-L.41 与更正）；Dash 的锁定方向曲线段退役。

## 4. 验收

1. 两个程序集编译 0 error。
2. EditMode：机娘 28 条回归 + 新增护栏全绿；ARPG 92 条不受影响。
3. 用户 Play `MechaSandbox`：走 / 跑 / 停步、Space 进 Flight、Fall 触地、油门外沿 → Dash →（按住）Sprint /（松开）停步，Console 无错。

## 5. 不做 / backlog

- 共享运动核、ARPG 是否挂核：不做（模型 §6）。
- ARPG 侧把战斗依赖外移（原深度 1）：降级 backlog，等真的需要共核时再做。
- 真烘焙与动作进度统一：P2。
- Stop 打断窗实装：P2。
- 飞行碰撞体、RunStart、配平、相机、战斗：不在本计划。

### Task 6: 停步取消性归一 + 删 Dash 连冲限制（2026-10-15）

**背景：** ARPG 的三个停步（Light / Medium / Hard）在基类就订阅 `Movement.started` / `Dash.started` / `Jump.started`，**第 0 帧起可被接管**，子类只差用哪条 motion；ARPG 表达「前段不可切换」的现成手法只有两种——数据时间点（`ComboConfig.RecoveryStartFrame`、`RunStartData.MotionControlEndTime`）与设备层关输入（HardLand 的 `Movement.Disable()`、连冲冷却的 `DisableActionFor`）。机娘不碰设备层，故停步一律取「任意帧可打断」，取消起点等有消费者时再加。

**Files:** `State/Stopping/MechaStoppingState.cs`、`State/Stopping/MechaManeuverStoppingState.cs`、`State/MechaMovementState.cs`、`State/Maneuver/MechaDashState.cs`、`Data/States/MechaReusableData.cs`、`Data/States/Maneuver/MechaDashData.cs`、`Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`

- [x] Step 1: 删 `MechaStoppingState.CancellableByMovement`（含 `MechaManeuverStoppingState` 的 `false` override）⇒ 三个停步一律可在任意帧被打断
- [x] Step 2: 删 Dash 连冲限制：`ReusableData.DashReadyTime`、`MechaDashData` 三个连冲参数、`MechaDashState` 的计数/计时字段与 `UpdateConsecutiveDashes()`；`TryEnterDash()` 只判油门边沿 ⇒ 节拍只由 Clip 的 EndTime 决定
- [x] Step 3: `Mecha.asset` 删三个连冲标量；`MechaDashData` 只剩 `{ Animation, Speed }`（`Speed` 默认值同步为资产值 10）
- [x] Step 4: 两个程序集 `dotnet build` exit 0
- [x] Step 5: 用户 Play 验收：连续按油门可连续冲刺（无冷却）；松手进机动停后按油门 / 移动输入能立即接管（2026-10-17 用户验收通过）
> **取消起点（「前段不可打断」）不在本 Task**：属 P2，见 §5「Stop 打断窗实装：P2」。形态照 ARPG `ComboConfig.RecoveryStartFrame`（帧号 → 归一化 + 越界抛）；移动窗口与冲刺窗口是否分开，同批再定。

### Task 7: 冲刺方向入场锁定（2026-10-16）

**背景：** A+B 实机验收报两个 bug——①原地 Dash 后立刻按移动键换向：位移朝入场方向、朝向朝输入方向；②按住 W 时 Dash 朝输入方向、角色仍面朝前方。代码定位为同一病根：`MechaDashState.PhysicsUpdate` 里朝向（`Rotate()` 读实时输入）与速度（`HasMovementInput() ? 输入方向 : 入场方向`）是**两个独立方向源**；`MechaMovementState` 的目标角是「粘住最后一次输入」（输入消失不清）而阻尼无条件推进，`TargetRotationReachTime = 0.14s`（`Mecha.asset`）才到位。于是输入一松开 / 一反向，位移与朝向各走各的。ARPG 在 `PlayerDashingState.Dash()`（`:94-99`）于 Enter 就 `UpdateTargetRotation(dashDirection, false)` 对齐朝向，机娘缺这一步。

**裁决（用户 2026-10-16）：** 偏离 ARPG 的可转向 Dash，取「入场锁定方向 + 朝向同时对齐」；停步（曲线段）朝向继续按现状冻结，只修冲刺。

**Files:** `State/MechaMovementState.cs`、`State/Maneuver/MechaDashState.cs`

- [x] Step 1: 基类新增 `SnapRotationToDirection(Vector3)`（写目标角 + 清阻尼进度与速度 + 直接 `MoveRotation`），`MoveRotation` 仍只在基类
- [x] Step 2: `MechaDashState.Enter` 锁方向后对齐朝向；`PhysicsUpdate` 只写 `dashDirection * dashSpeed`，删 `Rotate()` 与三分支方向选择
- [x] Step 3: 两程序集 `dotnet build` 0 error；EditMode 162 = 158 passed / 3 failed / 1 skipped（与基线逐项一致）；实机复测原地 Dash → 按 A → 松开：全程「速度方向 − 朝向」= 0.0°（旧代码松手后退化 ~90°）
- [x] Step 4: 提交 `6cbb80c`
- [x] Step 5: 用户 Play 验收（冲刺不再被中途输入带走）（2026-10-17 用户验收通过；实机失配 0.0° 见 Step 3）
- **不修（用户裁决）：** 曲线动作（停步）整段不跑 `Rotate()`、朝向冻结——保留现状，与「锁定入场方向」的停步语义一致
