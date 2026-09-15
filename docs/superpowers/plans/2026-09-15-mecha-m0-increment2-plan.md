# 机娘 M0 增量 2 实施计划（M0 收口：HUD → 朝向阻尼 → 输入映射 → 推力器）

> 承接 `2026-09-15-mecha-m0-increment1-plan-v2.md`（Task 1 已实现，用户 Play 验收通过，提交 `8f10c13`）。
> 设计基准 = `2026-09-14-mecha-movement-design.md`。本文件只负责把「设计基准 + 已拍板决策」翻译成**可被用户在 Play 里逐个验收的 Task**。
> **状态：已批准，执行中。** Task 2（`4a603d7`）、Task 3（`a18e38a`）、Task 4（`375c0d4` + `dd95d61`）均已由用户在 Play 里验收通过并提交；Task 5 已按用户裁决拆为 **5a（参数 SO 化）/ 5b（推力器 + 贴地）** 两个独立验收台阶。

## 0. 相对增量 1 改了什么

| 维度 | 增量 1（已实现） | 增量 2（本计划） |
|---|---|---|
| 计划射程 | 只定 Task 1 | Task 2–5 给文件级草案；Task 6 与 M1–M3 只给验收级 |
| 复用策略 | B1 薄替换（新建 7 文件） | **照机制不照结构**：逐条搬 ARPG 基类的机制，判据只用设计 §4 五状态 + §3 两轴 + §4.1 否决表 |
| 站立 | `useGravity = true`，无人对抗重力 | **一行 `useGravity = false`** 兜底；整套浮空补偿并进推力器 Task |
| 移动参数 | 内联 `[Serializable] MechaMovementData` | 提升为 ScriptableObject，按轴分顶层嵌套字段 |
| 输入 | 直接读 `PlayerInput.PlayerActions` | 新增独立 `Mecha` action map + 结构化意图层；**全键鼠** |
| 状态命名 | `MechaMovingState` | `MechaLocomotionState`（对齐设计 §4 词汇） |
| 物理 | 沿用 r=0.2 m 的胶囊 | 换**专用飞行碰撞体**（r 0.4–0.5 + ContinuousSpeculative），不动 Fixed Timestep |
| 动画 | 无（静止姿势平移） | 不在本增量；排在 M0 收口之后、M1 之前 |

## 1. 验收口径（本计划唯一的通过标准）

1. **每个 Task 的验收 = 用户在 Unity 里打开 `Assets/Scenes/MechaSandbox.unity` 按 Play，亲眼看到效果。** 父代理用 MCP 跑通只算冒烟，不算验收。
2. **MCP 冒烟的硬限制（本轮实测，必须遵守）**：编辑器不在前台时 Unity 的 player loop 不推进 —— 进 Play 后 `isPaused = false`、`Time.timeScale = 1`、编辑器时间照常增长，但 **`Time.frameCount` 恒为 1**，读到的永远是进入 Play 的第一帧。父代理做任何 PlayMode 读数前，必须先确认 `frameCount` 会增长，否则读数无意义。
   - 连带修正：此前「v1 PlayMode 机体悬在 y=2.50 不动，疑似 Rigidbody 休眠」的结论，**应改判为「编辑器没在跑帧」**。
3. 每个 Task 单独可回退（见 §5），不要求一次性全绿。
4. 本增量**不调手感**（M0 的口径）：只要求「跑得起来、看得见、参数能拖」。

## 2. 已核实的事实（只读盘点，2026-09-15）

**场景与对象**
- `MechaSandbox.unity` = `SampleScene.unity` 的副本，只改 2 处：`Player` 组件换成 `MechaPlayer`、删除依赖它的 `PlayerAttackDetectionGizmo`。25 个 GameObject 不变、MonoBehaviour 37→36、`SampleScene.unity` 哈希未变。
- Player 子物体 = `CameraLookAt` / `七实_无装甲`（Transform + Animator + BoneRenderer，6 个子物体）/ `WeaponIdling` / `GroundCheck`（BoxCollider 触发器，local 中心 (0,0.101,0)、尺寸 0.252×0.202×0.252）。Animator 的 `runtimeAnimatorController = null`，靠 Animancer 驱动。

**几何（决定站立成败）**
- 胶囊：r=0.2、h=1.210235、center=(0, 1.009, 0) → 世界包围盒底 **0.403** / 顶 1.614。
- 模型（`Body`）：世界包围盒 **minY −0.043** / maxY 1.571。地面在 **y = 0**。
- → 胶囊浮空 0.4 m、腿伸在碰撞体外触地，**这是 ARPG 的既有设计，不是 bug**。ARPG 的 `PlayerGroundedState.Float()` 用射线把胶囊**中心**恒定压在 `ColliderCenterInLocalSpace.y`（=1.009）上，平衡态 `Player.y = 0`。
- **缺口**：机娘代码无任何垂直速度写入点（`MechaMovementState.cs:58`、`MechaStoppingState.cs:36` 两处 `AddForce` 只给水平方向，`GetHorizontalVelocity()` 把 Y 抹零）→ 重力无人对抗，胶囊会落到贴地（`Player.y ≈ −0.403`）。**未验证**（受 §1.2 限制）。

**复用的机制（搬哪一条、从哪搬）**

| 机制 | 出处 | 归属 Task |
|---|---|---|
| 朝向阻尼 | `PlayerMovementState.RotateTowardTargetRotation()`：`Mathf.SmoothDampAngle` + `Rigidbody.MoveRotation`；参数 `PlayerRotationData.TargetRotationReachTime`（默认 0.14） | Task 3 |
| 浮空力补偿 | `PlayerGroundedState.Float()`：`AddForce(up × StepReachForce × (中心高 − hit.distance) − 当前垂直速度, VelocityChange)`；`SlopeData` = FloatRayDistance 2 / StepReachForce 25 | Task 5 |
| 贴地判定 | `PlayerGroundedState.IsGroundUnderneath()`：`GroundCheck` 的 BoxCollider 做 `OverlapBox` | Task 5 |

**其他现状**
- `.inputactions` 只有 `Player` map（9 actions / 14 bindings），**Gamepad 绑定 0 条**；`Sprint` 带 `Hold(duration=1)`，机娘**不可复用**。
- `Fixed Timestep = 0.02`（设计 §6：30 m/s 时每物理步 0.6 m > 机体半径 0.2 m，高速必穿模）。
- `PlayerSO` 约定 = 一个 SO + 若干 `[Serializable]` 顶层嵌套字段；`[field: SerializeField]` 自动属性的序列化路径是 `<属性名>k__BackingField`。
- 项目**没有运行时 HUD 先例**（`OnGUI` 只出现在编辑器窗口里）。

## 3. Task 2–5 文件级草案

### Task 2：HUD 读数 + `useGravity` 兜底

**目的**：让后面每个 Task 都有数字可看，而不是只能凭感觉说「不对」；顺手止住机体下陷。

**改哪些文件**
1. 改 `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs`：`Awake` 里加 `Rigidbody.useGravity = false;` + 中文注释，说明**为什么**（按设计 D0，这份由 PhysX 施加的重力将来是推力器的一个参数；M0 先用最粗的方式抵消它，见 Task 5）。
2. 新增 `Assets/Scrips/Characters/MechaPlayer/Debug/MechaDebugHud.cs`：`OnGUI` 打印文本行。显示：水平速度 / 垂直速度 / 档位 / 机体 Y / 当前状态名 / 是否贴地（暂恒 true，Task 5 换真实值）。带 `[SerializeField] bool showHud` 与切换键。
   - **为什么用 `OnGUI`**：项目没有运行时 HUD 先例，`OnGUI` 不引入任何 Canvas/字体/预制体资产，一个文件即可，删掉也干净。将来要做正式 HUD 再换 UI Toolkit。
3. 改 `MechaPlayer/Statemachine/MechaMovementStateMachine.cs`：加只读属性 `public string CurrentStateName => currentState == null ? "-" : currentState.GetType().Name;`。`IState` 与共享 `StateMachine` 基类**不动**。

**Play 验收**：左上角出现读数；WASD 走动时速度数字变化、松开归零；机体停在 y≈0，腿不再陷进地面。

**回退**：删 `Debug/MechaDebugHud.cs`（连同目录与 .meta）；去掉那一行 `useGravity = false`。

---

### Task 3：朝向阻尼（搬 ARPG 的 `SmoothDampAngle` 机制）

**目的**：转向从「按固定角速度匀速转到」变成「有重量感」，这是本轮唯一一眼能看出差别的手感项。

**关键设计点**：阻尼的三个状态量（目标角 / 阻尼速度 / 已耗时）**必须跨状态共享**，否则每次状态切换都会丢掉进度、产生抖动。ARPG 把它们放在 `PlayerReusableData`（状态机持有）里；机娘照做，**不放在状态基类的实例字段上**。

**改哪些文件**
1. 新增 `MechaPlayer/Data/MechaRotationData.cs`：`[Serializable]`，字段 `Vector3 TargetRotationReachTime`（默认 0.14）—— 与 `PlayerRotationData` 同形状，便于两边对照。
2. 新增 `MechaPlayer/Statemachine/MechaReusableData.cs`：跨状态共享的运行时状态。首批字段：`CurrentTargetRotation`（float 偏航角）、`DampedRotationVelocity`、`DampedRotationPassedTime`、`TimeToReachTargetRotation`。M1 的档位/油门状态也放这里。
3. 改 `MechaMovementStateMachine.cs`：持有 `MechaReusableData ReusableData`。
4. 改 `MechaPlayer/Data/MechaMovementData.cs`：加 `MechaRotationData rotationData` 顶层嵌套字段。
5. 改 `MechaPlayer/Statemachine/State/MechaMovementState.cs`：
   - 新增 `UpdateTargetRotation(Vector3 direction)`：算目标偏航角，变了就写入 `ReusableData.CurrentTargetRotation` 并把 `DampedRotationPassedTime` 清零。
   - 新增 `RotateTowardTargetRotation()`：`Mathf.SmoothDampAngle(currentY, targetY, ref velocity, TimeToReach − PassedTime)`，累加 `PassedTime`，再 `Rigidbody.MoveRotation`。**读 `Rigidbody.rotation` 而不是 `transform.forward`**（`MoveRotation` 只保证刚体位姿当帧更新，Transform 会滞后 —— 这条注释已在现文件里）。
   - 用上面两者**替换**现有的 `Rotate()`（`Quaternion.RotateTowards` 版本）。
6. 改 `MechaStoppingState.cs`：停止过程中不更新目标朝向（沿用 ARPG：Stop 不接收移动输入，朝向保持）。

**Play 验收**：起步瞬间机体先「转头」再走、不再瞬间对正；急停后朝向不抖。把 Inspector 里的 `TargetRotationReachTime` 从 0.14 拖到 0.5，手感立刻变「重」——**这是参数化被验证的证据**。

**回退**：`Rotate()` 换回 `Quaternion.RotateTowards`；删 `MechaRotationData.cs`、`MechaReusableData.cs` 与 `rotationData` 字段。

---

### Task 4：输入映射（`Mecha` action map + 结构化意图）

**目的**：把「玩家用什么设备」与「机体要做什么」彻底分开，为油门/垂直轴铺路。

**改哪些文件**
1. 改 `Assets/InputActions/Character/Player/PlayerInputAction.inputactions`：**新增一个独立的 `Mecha` action map**（只做键鼠绑定）。actions：`Movement`(Value/Vector2, WASD)、`Look`(Value/Vector2, 鼠标 delta)、`WalkToggle`(Button)、`Throttle`(Button, Shift 按住)、`Ascend`(Button, Space)、`Descend`(Button, LeftCtrl)。
   - **不碰 `Player` map 的任何 action 与绑定**（设计 §8：只增不改）；**不复用**带 `Hold(duration=1)` 的 `Sprint`。
2. 改 `Assets/Scrips/Characters/Player/Utilities/Input/PlayerInput.cs`：**只增**一个 `public PlayerInputAction.MechaActions MechaActions => playerInputAction.Mecha;` 属性。这是本增量唯一需要碰 ARPG 玩家文件的地方（因为「单一输入所有者」要求 Mecha map 也走同一个 `PlayerInput` 实例）。见 §7 待拍板。
3. 新增 `MechaPlayer/Utilities/Input/MechaIntent.cs`：结构化意图。字段 = 水平方向 `Vector2`（已归一）/ 目标档 `SpeedTier`（Idle/Walk/Run/Boost）/ 是否按住油门 `bool` / 垂直意图 `enum{None,Ascend,Descend}` / 视角轴 `Vector2`。
4. 新增 `MechaPlayer/Utilities/Input/MechaInputReader.cs`：**唯一知道设备的一层**。把原始输入归一成 `MechaIntent`：键鼠的 WASD 恒为 ±1，走/跑档由 `WalkToggle` 的开关状态判定（设计 §3.2 的键鼠等价映射）。
5. 改 `MechaPlayer.cs`：持有 `MechaInputReader`，`Update` 里产出 `Intent` 交给状态机。
6. 改 `MechaMovementState.ReadMovementInput()` 与 `MechaIdlingState` / `MechaMovingState`：改读 `Intent`，`SpeedTier` 决定用 `WalkSpeed` 还是 `RunSpeed`。
7. 改名：`MechaMovingState.cs` → `MechaLocomotionState.cs`（类名、文件名、状态机构造处一起改）。

**本 Task 的边界**：`Throttle` / `Ascend` / `Descend` **只进 `Intent`，不产生行为**（分别在 Task 5 / M2 生效）。这是设计 §3.5 要求的输入层形状，不是「建了不用」。

**Play 验收**：WASD 能动；按 `WalkToggle` 后同样的 WASD 变成慢速走，HUD 的档位显示从 Run 变 Walk；Shift/Space/Ctrl 此时无可见效果。

**回退**：`.inputactions` 与 `PlayerInput.cs` 用 `git checkout` 还原；删 `MechaIntent.cs` / `MechaInputReader.cs`；状态改回直接读 `PlayerActions`。

---

### Task 5a：参数 SO 化（行为不变）

**目的**：把移动参数从组件内联提升为可实时拖拽的 SO。本台阶**只搬参数、不改行为**，便于单独回退与单独验收。

**形状（照 `PlayerSO` 实测，不是推测）**
- `PlayerSO` 的菜单是 `[CreateAssetMenu(fileName = "Player", menuName = "Custom/Character/Player")]`（**不是** `ScriptableObject/` 前缀）；`MechaSO` 对称取 `Custom/Character/Mecha`。
- 字段形态是 `[field: SerializeField] public XXData XXData { get; private set; }`：一个 SO 资产 + 若干 `[Serializable]` 顶层嵌套组。
- 类名与资产名取对称的 `MechaSO` / `Mecha.asset`。

**改哪些文件**
1. 新增 `MechaPlayer/Data/ScriptableObject/MechaSO.cs`：顶层嵌套字段 `MechaHorizontalData horizontalData` + `MechaGroundingData groundingData`（后者本台阶**只建档、不使用**，5b 才消费）。
2. 新增 `MechaPlayer/Data/MechaHorizontalData.cs`：把现在内联的 7 个字段原样搬进来 —— walkInputThreshold / walkSpeed / runSpeed / acceleration / deceleration / **targetRotationReachTime** / stopSpeedThreshold。
   - 字段名以代码为准：Task 3 已把 `turnRate` 换成 `targetRotationReachTime`，本计划此前写的 `turnRate` 是旧值。
   - `acceleration` 至今**无消费者**（`MechaMovementState.Move()` 用 `AddForce(target − current, VelocityChange)` 一帧拍到位）。本台阶**只搬不接**，验收项里也不含它；设计 §3.2 的水平加速斜坡并入 M1（M1 的验收语本就是「全程可调、没有切换感」）。
3. 新增 `MechaPlayer/Data/MechaGroundingData.cs`：`GroundFloatHeight` 默认 1.009、`GroundReachForce` 默认 25、`GroundRayDistance` 默认 2、`GroundTolerance`、`LayerMask groundLayer` 默认 `Environment`。
   - **`groundLayer` 的出处（此前缺失）**：`PlayerGroundedState.Float()` 里的 `GroundLayer` 来自内联 `[Serializable] PlayerLayerData`（`Data/Layers/PlayerLayerData.cs`），`MechaSandbox` 里这份数据已随 `Player` 组件一起消失（场景内 `LayerData` 命中 0 次）。故机娘自带一个 `LayerMask` 字段，值取工程实际使用的 `Environment`（layer 6 / mask 64，`SampleScene.unity:1854-1857`，`Ground` 对象就在该层）；**不新建** `MechaLayerData`。
   - **不预造 `MechaVerticalData`**（上升/缓降/巡航高度是 M2 的事）。
4. 改 5 个文件，把 `Player.MovementData.X` 换成 SO 上的水平组：`MechaPlayer.cs`（字段类型 `MechaMovementData` → `MechaSO`）、`Statemachine/Movement/MechaMovementStateMachine.cs`（`IntentReader` 构造参数）、`Utilities/Input/MechaInputReader.cs`（`walkInputThreshold`）、`Statemachine/Movement/State/MechaMovementState.cs`（`TargetRotationReachTime` / `WalkSpeed` / `RunSpeed`）、`Statemachine/Movement/State/MechaStoppingState.cs`（`StopSpeedThreshold` / `Deceleration`）。
5. 新增资产 `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`（与 `Player.asset` 对称），并在 `MechaSandbox.unity` 的 `MechaPlayer` 上赋好引用。
6. 删除 `MechaPlayer/Data/MechaMovementData.cs`（连 `.meta`），并清掉 `MechaIntent.cs` 注释里那处 `MechaMovementData` 提法。

**取值**：SO 资产写 `walkSpeed 2 / runSpeed 5`（用户已调的值）。旧的内联块随字段替换一起消失，场景里那份 `walkSpeed: 3 / runSpeed: 8` 不再生效 —— 本次 SO 化正好让调过的值落地。

**Play 验收**：
- 转向阻尼、停止手感与现在一致。
- 速度表现为 walk 2 / run 5。
- Inspector 里拖 `WalkSpeed` / `RunSpeed`，机体行为**立刻**变化（SO 的实时可调性是设计 §1 判据 1 的硬要求）。

**回退**：恢复内联 `MechaMovementData`；删 `Mecha` 资产 + `MechaHorizontalData` / `MechaGroundingData`；场景里的引用重新指回内联数据。

---

### Task 5b：推力器 + 贴地（含浮空补偿）

**目的**：把垂直速度收归**唯一所有者**，并补上让机体贴地站着的那套机制。

**为什么浮空补偿在这里而不是单独一个 Task**：设计 D0 说「单一连续模型：重力/推力/阻力都是参数」，§3.3 说「推进器关闭 + 贴地 → 贴地吸附生效，重力被抵消（沿用现有浮空力补偿思路）」，§8 把「三维推力积分与悬浮」列为要新建的东西。ARPG 的 `Float()` 本质就是「抵消重力 + 把胶囊中心比例控制到目标高度」的**垂直速度写入者**，与推力积分同源。单独做一遍，等推力器上来还要按「重力是参数、垂直速度归推力器独占」重写，等于白做。

**改哪些文件**
1. 新增 `MechaPlayer/Utilities/Physics/MechaGrounding.cs`：贴地探测 + 浮空力。
   - `Probe()`：从胶囊**世界包围盒中心**向下 `Physics.Raycast`（`groundingData.groundLayer`，`QueryTriggerInteraction.Ignore`），存下 `hit.distance` / `hit.normal`。
   - `IsGrounded`：`hit.distance <= GroundFloatHeight + GroundTolerance`。
   - `ApplyFloatForce()`：`distanceToFloatPoint = GroundFloatHeight − hit.distance`；`AddForce(Vector3.up × GroundReachForce × distanceToFloatPoint − currentVerticalVelocity, VelocityChange)`。
   - **公式与 ARPG 的 `Float()` 同源，但归属不同**：ARPG 放在 `PlayerGroundedState` 里，机娘放在接地工具里由状态机统一调用 —— 因为设计 §4.1 **明确否决了 `Grounded`/`Airborne` 状态二分**，贴地必须是可查询的依赖，不能是状态。
2. 新增 `MechaPlayer/Utilities/Physics/MechaThruster.cs`：**垂直速度的唯一所有者**。M0 阶段只有贴地分支：贴地 → 调 `MechaGrounding.ApplyFloatForce()`；不贴地 → 本阶段无行为（M2 交回真实重力 + 升力/缓降）。
3. 改 `MechaPlayer.cs`：持有 `MechaThruster`；`FixedUpdate` 里**先** `Thruster.PhysicsUpdate()` 再 `StateMachine.PhysicsUpdate()`；`useGravity = false` 保留到 M2（非贴地分支本阶段没有行为，注释里说明这一点）。

**Play 验收**：
- 机体稳定悬在 y≈0，不再靠关重力硬撑。
- 拖 `GroundFloatHeight`，机体平滑升降到新高度并停住。
- 把 `GroundReachForce` 从 25 调到 3，贴地变「软」；调到 50 变「硬」。

**回退**：删两个 Utility 与 `MechaPlayer` 里的推力器接线，回到 `useGravity = false` 兜底。

## 4. Task 6 及 M1–M3（只给验收级，不出文件草案）

| 阶段 | 内容 | 你在 Play 里看到什么 | 备注 |
|---|---|---|---|
| **Task 6** | 动画接线（**速度那半**） | 机娘有 idle/walk/run 动作，不再静止姿势平移 | 排在 M0 收口之后、M1 之前。只接「速度」这一路输入；设计 §5 的另一路「离地高度」要等 M2，届时是**给混合器加一路输入**，不是返工。资产已备：`blackrockshooter_motion_all.fbx` 里有 `fly_*` / `dash_*` / `fall_*` 整套 |
| **M1** | 水平速度轴 | 起步—巡航—停止全程可调，没有「切换感」；Boost 档推进器启动 | 物理方案（专用飞行碰撞体）在本阶段落地 |
| **M2** | 垂直轴与悬浮 | 松手缓降不悬停；上升/下压终端速度符合预期；速度越快悬浮越高 | 推力器补上不贴地分支；`MechaVerticalData` 在此新增 |
| **M3** | 点火脉冲与地面↔空中衔接 | 点按与按住的语义区分明确；高速触地不穿模 | 新增 `Dash` / `Land` 两个状态 |

**设计 §6 点名「M1 前必须拍板」的物理方案**：本计划按已拍板的**专用飞行碰撞体**（半径 0.4–0.5 + ContinuousSpeculative）执行，**不动 Fixed Timestep**（0.02 是全项目设置，会波及 ARPG 的既有手感与 85 条护栏测试）。

## 5. 回退清单（每个 Task 一招）

| Task | 回退动作 |
|---|---|
| 2 | 删 `Debug/` 与 `.meta`；去掉 `useGravity = false` 那一行 |
| 3 | `Rotate()` 换回 `Quaternion.RotateTowards`；删 `MechaRotationData` / `MechaReusableData` |
| 4 | `.inputactions` 与 `PlayerInput.cs` 走 `git checkout`；删 `Input/` 两个新文件；状态改回直接读 `PlayerActions` |
| 5a | 恢复内联 `MechaMovementData`；删 `Mecha` 资产 + `MechaHorizontalData` / `MechaGroundingData` |
| 5b | 删两个 Utility 与推力器接线，回到 `useGravity = false` 兜底 |
| 全局 | 回到已验证的 `8f10c13`（Task 1 的 Play 验收成果） |

## 6. 后置：本增量明确不做

- **完整的「唯一速度写入者」收口**：本增量只做到「水平由状态写、垂直由推力器独占」。把水平也收归一处（`MechaIntent` + 单一移动写入者）留到 M1 之后。
- **斜坡与台阶**：`SlopeSpeedAngle` 曲线、`StepHeightPercentage`、坡面速度修正 —— 等地面交互真的复杂起来再加，现在加也没有东西校准。
- **胶囊几何重标**：现有值（h=1.21 / center=1.009）自洽且是 ARPG 验证过的配平；`CharacterModelSwitcherSettings` 那条 `h=1.6136 / center=0.8068` 与场景不一致的疑点，**记录在案但不动**，等 M1 调手感时一并量。
- **相机**：形态已定（3DOF 相机相对），实施延后；相机回中不搬。
- **HFSM 化**：另一轮分析已答「不整体 HFSM 化」，机娘保持**扁平五状态**；真痛点是转移仲裁，不在本增量。
- **战斗 / 锁定 / 闪避 / 翻滚**：设计 §4.1 与 §10 明确不在范围。

## 7. 状态与待拍板

**状态**：已批准并执行中。Task 2（`4a603d7`）、Task 3（`a18e38a`）、Task 4（`375c0d4` + `dd95d61`）均已由用户在 Play 里验收通过；Task 5 按 **5a → 5b** 两个独立台阶做，每个台阶做完停下来等用户在 Play 里验收。

**已拍板（原三项 + 本轮新增）**
1. `PlayerInput.cs` 只增一个 `MechaActions` 属性 —— 保留单一输入所有者，不在 `MechaPlayer` 侧另 new 一个。**已按此实现（Task 4）。**
2. HUD 用 `OnGUI`（项目无运行时 HUD 先例，不引入 Canvas 资产）。**已按此实现（Task 2）。**
3. SO 内部建两组嵌套数据（`MechaHorizontalData` + `MechaGroundingData`），`MechaVerticalData` 留到 M2；形态是「一个 SO 资产 + 多个 `[Serializable]` 嵌套组」，与 `PlayerSO` 同款。**已按此落入 5a。**
4. **Task 5 拆两个台阶**（5a 参数 SO 化 / 5b 推力器 + 贴地），各自单独验收、单独可回退。
5. **`acceleration` 本阶段不接消费者**：5a 只搬字段，加速斜坡并入 M1；`MechaHorizontalData` 里保留该字段并加注释说明「暂无消费者（M1 接线）」。
6. **`groundLayer` 由机娘自带**：作为 `MechaGroundingData.groundLayer` 一个 `LayerMask` 字段（默认 `Environment`），不新建 `MechaLayerData`。

**不需要拍板的（照 ARPG 现状即可）**：SO 的组织方式本身 = 一个资产 + 若干嵌套组；这条与 ARPG 一致，直接照做。
