# 机娘运动模块审计：逐模块择优（ARPG vs 机娘）

日期：2026-10-14
状态：Task 1 已实现（待用户 Play 验收）；Task 0 前置小修已实现（未提交、未跑 EditMode）；Task 2 起未开工
承接：本文件是 `specs/2026-10-14-mecha-motion-model.md` 的判据附录——模型写「是什么」，本文件写「为什么机娘这样、ARPG 那样」。
前置：P1 Task3（Maneuver 四态 + 基类签名 + 允许源接线）已撤销（`git stash@{0}`），按本文件重建。

**Goal:** 在机娘栈内逐模块择优：保留机娘已验证的技术点，把 09-14 轴模型留下的四个残件按 ARPG 形状改掉；不建共享核、不动 ARPG。

**判据（模型 §5）：** ①玩法事实（高速 / 持续垂直管控 / 地空连续）；②能被证据钉死的技术点。其余差异一律回退 ARPG 形状。

## 1. 逐模块对照

| # | 模块 | ARPG 做法 | 机娘做法 | 判据 | 结论 |
|---|---|---|---|---|---|
| 1 | 输入层 | 状态挂 `InputAction` 回调，边沿塞进状态 | `MechaInputReader` 采样成结构化 `MechaIntent`，只带电平 | ② | 保留机娘 |
| 2 | 档位载体 | `ReusableData.MovementSpeedModifier`，状态 Enter 写、基类读 | `Intent.Tier` + `virtual GetMovementSpeed`，Sprint 再 override | ②（残件 1、2） | 照 ARPG 改 |
| 3 | 早退门 | `Modifier == 0 \|\| input == 0`，Move / Rotate 共用 | 只有 `HasMovementInput()` | ② | 照 ARPG 改 |
| 4 | 转向 | `CurrentTargetRotation.y` + `TimeToReachTargetRotation.y`，物理步里用 `Time.deltaTime` | 阻尼目标角在 `ReusableData`，`fixedDeltaTime`，曲线激活时让位 | ② | 保留机娘 |
| 5 | 水平写入 | `AddForce(VelocityChange)`，同步内不可见、两次写入相加 | 状态只提交候选，`MechaThruster` 在状态机后写一次 | ②已证伪 ARPG | 保留机娘 |
| 6 | 站立 / 浮动 | 长在 `PlayerGroundedState` 内（Float / OverlapBox / Raycast） | `MechaGrounding` + `MechaVerticalPolicy`，Thruster 单点写 Y | ② | 保留机娘 |
| 7 | 曲线回放 | `MotionDriver` 持 Rigidbody 直接写 | `MechaCurveSampler` 只采样，状态喂进度 | ② | 保留机娘 |
| 8 | 动作进度源 | 统一 Animancer `NormalizedTime` + `OnEnd` | Stopping 用 Animancer，机动停步用 timer 占位 | ② | 照 ARPG 改（P2 真烘焙时统一） |
| 9 | 停步分档 | 由入口状态身份决定（Walking→Light、Running→Medium、Sprinting/Dashing→Hard） | 状态内按 `(WalkSpeed+RunSpeed)/2` 反推 | ②（残件 3） | 照 ARPG 改 |
| 10 | 停步状态数 | 3 个 Stopping 状态，各自只选曲线 | `Stopping` + `DashStop` + `SprintStop`，三者 Enter/Exit/进度近乎重复 | ②结构 | 合一（见 §2-B） |
| 11 | 每档数据 | 每档一个 Data 对象（速度 + 动画 + 过渡时间同体） | `MechaHorizontalData` 三个 float + 一个共享转向时间 | ②（残件 4） | 照 ARPG 改 |
| 12 | 介质划分 | `Grounded` / `Airborne` 双中间基类 | `Grounded` / `Flight` / `Fall`，Maneuver 地空共用不挂 Grounded | ① | 保留机娘 |
| 13 | 着陆 | Light / Hard / Rolling 三态，`fallDistance` + 走冲意图 | P1b 未落地，规划 Light / Hard 两态 + `fallDistance` | ①（不需要 Rolling） | 保留机娘二态计划 |
| 14 | 测试护栏 | `CombatArchitectureTests` 63 条，直接读源码断言 | `MechaArchitectureTests` 4 条，按 token 归属判定 | ② | 保留机娘，再补一条 |
| 15 | 战斗 / 锁定 / 相机 | 战斗态在运动 HFSM 内，`CombatExecutor` 由状态机 `new` | 机娘无（对删除面零引用） | — | 现在不动；接武器时按 AGENTS.md 抽共享部分 |

## 2. 已裁决

| 议题 | 结论 |
|---|---|
| A 输入层档位表达 | **2 值枚举**（走 / 跑请求）；不用 `ShouldWalk` bool，避免状态再反推；`SpeedTier.Boost` 退役 |
| B 停步是否合一 | **合一**：一个 `MechaStoppingState` + 每档 `MechaStopData`；可取消性做成数据字段并留一个虚方法逃生口 |
| C Locomotion 是否拆 Walk / Run | **不拆**：档位差异用每档 Data 表达，拆状态只会复制类 |

## 3. 改造任务

### Task 0: 曲线进度契约（前置小修）

**Files:** `Utilities/Motion/MechaCurveSampler.cs`、`State/Grounded/MechaStoppingState.cs`、`Assets/Tests/Editor/MechaCurveSamplerTests.cs`

- [x] Step 1: `Begin` 并入起始进度（`Begin(data, direction, startNormalizedTime)` / `Begin(data, startNormalizedTime)`），删 `hasNormalizedTime`——「激活但无进度」不可构造
- [x] Step 2: `MechaStoppingState.Enter` 传 `stoppingAnimationState.NormalizedTime`
- [x] Step 3: 测试改为 `TrySampleFailsBeforeBegin` + `BeginCarriesStartProgressSoTheFirstSampleSucceeds`，其余 `Begin` 调用点补起始进度
- [x] Step 4: 两个程序集 `dotnet build` exit 0 / 0 error
- [ ] Step 5: 机娘 EditMode 未跑；Play 时留意停步的第一个物理步现在就会写曲线速度（此前静默跳一步）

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
- [ ] Step 6: 用户 Play 验收：走 / 跑 / 停步不变；**空中水平移动改用统一空速 `AirSpeed`（默认 5，不再跟走行档）**——这是本次唯一的行为变化

**设计修正记录（2026-10-14）：**

1. 初版把载体写入放在基类输入段（＝基类替状态决定速度），按评审意见改为**状态声明、基类只读**。
2. `MechaIntent` 保留 `MoveGear`（与 `VerticalIntent` 对称，HUD / 动画 / 将来停步档都需要稳定取值）；原提议的 `WalkRequested` bool 撤回。
3. Fall 与 Flight **共用统一空速**：两者都保留水平移动，速度一致（用户定）。
4. `MoveGear` 保留 `Idle`：无输入必须可表达。
5. Sprint 态随 P1 Task3 一起撤销（`git stash@{0}`），Task 2 / P1 重做时按单载体形状建。

### Task 2: 停步合一（含后摇数据结构）

**Files:** `Data/MechaStopData.cs`（新建）、`Data/MechaAnimData.cs`、`State/Grounded/MechaStoppingState.cs`、`State/Maneuver/MechaDashState.cs`、删除 `MechaDashStopState.cs` / `MechaSprintStopState.cs`

- [ ] Step 1: 新增 `MechaStopData`：`Motion`（曲线 / 动画）、`MotionControlEndTime`（后摇起点）、`CancellableByMovement`；每档一条
- [ ] Step 2: `MechaStoppingState` 改为从 `ReusableData.PendingStopGear` 取值选曲线；删 `GetStopMotionForCurrentSpeed` 的阈值反推
- [ ] Step 3: 合一 `DashStop` / `SprintStop`——Dash / Sprint 结束时写 `PendingStopGear` 再切停步态；`CanBeCancelledByMovement` 走数据字段 + 虚方法逃生口
- [ ] Step 4: 出口按 `IsGrounded` 分支（贴地→Idle / Locomotion，空中→Fall）
- [ ] Step 5: 后摇窗口本步只留字段与判定点，实装留 P2（P0 计划已把「Stop 打断窗」列为 P2）
- [ ] Step 6: 机娘 EditMode 全绿

### Task 3: 每档数据形态

**Files:** `Data/MechaGearData.cs`（新建）、`Data/MechaHorizontalData.cs`、`Data/MechaAnimData.cs`、`Data/ScriptableObject/MechaSO.cs`、`Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`

- [ ] Step 1: 新增 `MechaGearData`（速度 + 循环动画 + 停步曲线）；`MechaHorizontalData` 变为「档表 + 转向参数」
- [ ] Step 2: 循环动画由 `MechaAnimData` 迁入档 Data；资产迁移走 MCP `SerializedObject`（注意自动属性必须用 `<Prop>k__BackingField` 路径）
- [ ] Step 3: 编译 0 error；MCP 只读验证资产数据逐项无损

### Task 4: 护栏与文档

- [ ] Step 1: `MechaArchitectureTests` 补两条：只有 `MechaMovementState` 分派 `PhysicsUpdate`；凡调用 `CurveSampler.Begin` 的文件必须调用 `CurveSampler.Stop`
- [ ] Step 2: `AGENTS.md` 同步：Mecha 段指向模型文档；删掉 `SpeedTier` / `GetMovementSpeed` 的旧描述
- [ ] Step 3: 模型文档与本文交叉引用；P1 计划 `2026-09-17-mecha-p1-dash-sprint-land.md` 标注「Task3 已被本文取代」

## 4. 验收

1. 两个程序集编译 0 error。
2. EditMode：机娘 27 条回归 + 新增护栏全绿；ARPG 92 条不受影响。
3. 用户 Play `MechaSandbox`：走 / 跑 / 停步、Space 进 Flight、Fall 触地、油门外沿 → Dash →（按住）Sprint /（松开）停步，Console 无错。

## 5. 不做 / backlog

- 共享运动核、ARPG 是否挂核：不做（模型 §6）。
- ARPG 侧把战斗依赖外移（原深度 1）：降级 backlog，等真的需要共核时再做。
- 真烘焙与动作进度统一：P2。
- Stop 打断窗实装：P2。
- 飞行碰撞体、RunStart、配平、相机、战斗：不在本计划。
