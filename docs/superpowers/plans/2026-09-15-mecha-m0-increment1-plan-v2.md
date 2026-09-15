# 机娘 M0 增量 1 实施计划 v2（可验证优先 / 改造优先）

> 本版取代 `2026-09-14-mecha-m0-increment1-plan.md`（v1）。v1 的两处形态已被用户否决，改动见 §0。
> 状态：**待用户审批**。未获批不开工。

## 0. 相对 v1 改了什么

| | v1 | v2 | 为什么 |
|---|---|---|---|
| 任务顺序 | 按**依赖序**：参数 → 探测 → 推力器 → 状态机 → 输入 → 场景 → 验收（Task 7 才有第一个可见节点） | 按**可验证序**：每个 Task 自带「你在 Unity 里看到什么」 | v1 等于把已否决的「数学先行」搬进增量内部；Task 1 只是写两个数据类 |
| 验收人 | 父代理用 MCP 进 Play + 注入按键，自己读数值下结论 | **用户**在 Unity 里按 Play 看到效果 | 验收口径被用户明确纠正 |
| 场景 | 从零 `NewScene(Empty)` + 生成器 | **复制 SampleScene**，只换 Player | 空场景丢 Global Volume/光照；生成器每次覆盖冲掉手调；布局变成代码 |
| 运动逻辑来源 | 从零手写 `MechaPlayer/` 一整套 | **先照抄既有实现**，抽象后置 | 骨架细节不必是最终代码 |
| 架构不变量 | 当骨架的**前提**（唯一写入者/非 virtual…） | 当**后置产物**（§6） | 用最终架构决定第一步怎么写，正是 v1 跑偏的根因 |

## 1. 验收口径（本计划唯一的通过标准）

- 每个 Task 的最后一步都是「**你在 Unity 里按 Play 看到 X**」。看不到 = 没做完。
- 父代理**不代为验收**。MCP 进 Play、注入按键、读数值，最多作为「没有抛异常」的冒烟，不作为通过依据。
- 每个 Task 独立可回退；Task 之间不依赖未验证的中间态。

## 2. 已核实的事实（只读盘点，2026-09-15）

- `SampleScene.unity` 共 69 个命名对象。
- **Player 对象 `&727762870`**（tag `Player`、layer 0）只有 7 个组件：

  | 组件 | 处置（Task 1） |
  |---|---|
  | Transform | 保留 |
  | `Player.cs`（guid 4e65483b…） | **替换**为机娘组合根 |
  | `PlayerInput.cs`（guid cacbcf31…） | **保留**——输入所有者继续复用，Task 1 不碰 `.inputactions` |
  | `PlayerAttackDetectionGizmo.cs`（guid b618d8cd…） | 保留（仅编辑器 Gizmo） |
  | `AnimancerComponent`（guid 0ad50f81…） | 保留（动画后置，Task 1 不接动画） |
  | Rigidbody `&727762874` | 保留参数：mass 1、linear damping 0、angular damping 0.05、Interpolate、constraints 112（全冻结旋转）、CollisionDetection Continuous、**useGravity 1** |
  | CapsuleCollider `&727762875` | 保留：radius 0.2、height 1.21、direction Y、带物理材质 |

- **结论：武器 / 战斗 / 受击都不在 Player 对象上**（在子对象），所以「只换 `Player.cs`」在组件层面成立。
- `Player.cs` 引用 `Data`（guid 17b5273a… = `Player.asset`）与 `ColliderUtility`（DefaultCollider height 1.61 / YCenter 0.807 / radius 0.2、FloatRayDistance 2）——机娘骨架可先沿用这套数值。
- 相机：`CameraLookAt` / `LockPoint` 是 Player 的子对象；Cinemachine 机位（`cm` / `PlayerVirtualCinema` / `PlayerLockOnVirtualCinema`）在场景里 → 副本里相机链路直接可用。
- **待核实**（Task 1 第一步做）：换掉 `Player.cs` 后，谁在引用它（`PlayerInput.cs`、子对象上的武器/战斗、Animancer 是否有交叉引用）；`AnimancerComponent` 在没有 AnimatorController 时是否报错。

## 3. Task 1：把 Player 换成机娘，Play 能看见

**替换成的组件 =** `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs`（机娘组合根，`MonoBehaviour`）。挂在 Player 对象上替代原 `Player` 组件；其余 6 个组件与全部子对象不动。

**「照抄状态机」为什么接不上原状态机（实测，2026-09-15）：**

- `PlayerMovementStateMachine` 构造签名是 `(Player player)`，它一次 new 出 **18 个状态 + CombatExecutor + ActionBuffer**，状态一律通过 `stateMachine.Player`（具体类型 `Player`）取用；
- 状态基类 `PlayerMovementState` **443 行**：输入回调（WalkToggle/Look/Movement/Attack）、相机相对方向、朝向阻尼、相机回中、Animancer 播片，并依赖 `Player.Data`（GroundedData/AirborneData）整棵数据树；
- Player 目录共 **75 个脚本**。

结论：「照抄」在这里 = fork 整个 Player 子系统，不是搭骨架。所以 Task 1 Step 4 有三条落地路径，**待拍板**：

| | 做法 | 规模 | 你在 Play 里看到 |
|---|---|---|---|
| **B1** | `MechaPlayer` 照抄 `Player.cs` 的**形状**（RequireComponent、字段分组、Awake 取组件、Start 进 Idle、Update/FixedUpdate 转发），状态机用机娘自己的最小三态 Idle/Moving/Stopping。照抄的是**状态划分与调用形态**，砍掉相机/锁定/动画依赖 | 约 8-10 文件 | 机娘能动，且 Task 2 可直接在里面改参数 |
| B2 | fork：`Player.cs` + `PlayerMovementStateMachine` + 移动链状态与数据树整体复制、改类型名 | 50+ 脚本 + 数据资产 + 动画 | 机娘运动与 ARPG 同源 |
| B3 | `MechaPlayer : Player` 空继承（5 行），先当换组件链路的探针 | 1 文件 | 行为与现在完全一致，无新东西 |

**换组件的操作要点：** B1 的字段与 `Player` 无重名，直接摘掉 `Player`、挂上 `MechaPlayer` 即可，没有要抢救的序列化值。（若将来某版沿用 `Data` / `ColliderUtility` 等同名字段，才需要用「改 Inspector 上的脚本引用」来保留它们。）

**已定（2026-09-15 用户拍板）：B1。** 下面是文件级草案。

**新增文件（7 个全新建，不改动 ARPG 任何文件）：**

| 文件 | 职责 | 为什么 |
|---|---|---|
| `MechaPlayer.cs` | 机娘组合根：`[RequireComponent]` 取 Rigidbody / PlayerInput，Awake 构造状态机，Start 进 Idle，Update/FixedUpdate 转发 | 照抄 `Player.cs` 的形状，只保留移动所需的部分 |
| `Data/MechaMovementData.cs` | `[Serializable]` 参数：走/跑输入阈值、走/跑速度、加减速、转向速率 | 命名沿用 `Player[Feature]Data` 约定；先内联在组件上，不建 SO 资产 |
| `Statemachine/MechaMovementStateMachine.cs` | `: StateMachine`，持有三态与当前输入 | 复用共享基类（`protected IState currentState` + `ChangeState`） |
| `Statemachine/State/MechaMovementState.cs` | 状态基类：读输入、解算相机相对方向、朝向、写速度 | 照抄 ARPG 的状态划分，但**不含**早退门 |
| `Statemachine/State/MechaIdlingState.cs` | 无输入；有输入 → Moving | |
| `Statemachine/State/MechaMovingState.cs` | 按走/跑档水平推进 + 转向；输入归零 → Stopping | |
| `Statemachine/State/MechaStoppingState.cs` | 比例减速；水平速度低于阈值 → Idle | |

**场景改动（只在副本上，共 2 处）：**
1. Player 对象：`Player` 组件 → `MechaPlayer`。B1 的字段与 `Player` 没有重名，序列化值带不过来，也不需要带——机娘参数从组件上的默认值起步。
2. Player 对象：**移除 `PlayerAttackDetectionGizmo`** —— 它 `GetComponent<Player>()`，换掉后拿到 null。已核实这是**唯一**一处反向引用：场景子物体上的武器/相机没有任何 `GetComponentInParent<Player>()`；`CharacterModelSwitcher` 那几处是编辑器工具，运行时不参与。

**关键决定：**
- 重力交给 PhysX：Rigidbody 的 `useGravity` 保持 1，Task 1 **不写贴地探测**，因此不存在 ARPG 那个「无输入把重力和位移一起早退」的门。
- 水平位移与旋转沿用 ARPG 现状做法（`AddForce(..., ForceMode.VelocityChange)` / `MoveRotation`），不引入 MotionDriver。
- 移动方向按相机偏航解算，主相机取 `Camera.main`；取不到则**抛异常**，不静默兜底。
- 参数用 `[Serializable]` 内联在组件上，不新建 SO 资产（少一个资产、少一次引用丢失风险；后续可提升为 SO）。

**已知观感（不是 bug）：** Task 1 的机娘会以静止姿势平移——Animancer 不再被驱动，动画在后续 Task 接上。

**不在 Task 1：** `.inputactions`、动画接线、HUD、场景生成器、意图/唯一速度写入者等抽象（§6）、`Enemy`/`Environment` 清理。

**验收（你来做，我不代验）：**
> 打开 `Assets/Scenes/MechaSandbox.unity` → 按 Play → 用 WASD 把机娘推动起来 → 相机正常跟随 → Console 干净。

## 4. Task 2 及以后（待定）

按要求本版**只定 Task 1**。Task 2 起在 Task 1 通过你的 Play 验收后单独出计划，避免提前为还没跑通的闭环设计后续。

仅备忘（非承诺）：机娘自己的移动参数（走/跑/加减速）→ 转向与姿态 → 运行时读数 HUD → 垂直高度轴（缓降/上升）→ 点火脉冲与落地衔接。

## 5. 回退清单（「从头再来」的第一步）

> 2026-09-15 已执行完毕：机娘 14 文件、护栏测试、`Mecha.cs` 数据资产、`MechaSandbox.unity` 均已删除；两个输入资产已 `git checkout` 回退；Unity 刷新后 Console 无错。v1 计划按约定保留作素材。

| 对象 | 处置 |
|---|---|
| `Assets/Scrips/Characters/MechaPlayer/`（14 文件 + .meta） | 删除 |
| `Assets/Scrips/Characters/MechaPlayer.meta` | 删除 |
| `Assets/Tests/Editor/MechaArchitectureTests.cs`（+.meta） | 删除 |
| `Assets/ScriptableObjects/Characters/Mecha/`（+.meta） | 删除 |
| `Assets/Scenes/MechaSandbox.unity`（+.meta） | 删除，改由 SampleScene 副本产生 |
| `Assets/InputActions/Character/Player/PlayerInputAction.inputactions` | `git checkout` 回退（Mecha map 本版不需要） |
| `Assets/InputActions/Character/Player/PlayerInputAction.cs` | `git checkout` 回退 |
| `2026-09-14-mecha-m0-increment1-plan.md`（v1） | **保留**作素材（`Solve` / 贴地探测 / HUD 的代码草稿后续 Task 4-6 还要用），Task 6 之后再删 |

不动：`SampleScene.unity`、`Assets/Scrips/Characters/Player/**`、`Assets/Scrips/StateMachine/**`。

## 6. 后置：最终架构抽象（不在增量 1）

以下不变量在**闭环跑通、机娘手感开始与 ARPG 分叉**时再引入，而不是当作骨架前提：

- 状态产出 `MechaIntent`，`MechaThruster` 是唯一速度写入者（`useGravity=false` 也属于这一步）
- 基类 `PhysicsUpdate` 非 virtual、无共享早退门
- 状态构造期实例化、与场景解耦
- 把上述三条钉成 EditMode 护栏测试

## 7. 状态与待拍板

已定（2026-09-15 用户拍板）：换法走 **B**；已按 §5 **完成回退**；场景保留 `Enemy`/`Environment`；本版**只定 Task 1**。

**已定：B1（薄替换），且已执行。** 证据：7 个新增文件落盘并进入 `Assembly-CSharp.csproj`；Unity 编译 Console 无错误；`dotnet build Assembly-CSharp.csproj --no-restore` 0 错误；`Assets/Scenes/MechaSandbox.unity` 中 `Player.cs` 的 guid 出现 0 次、`MechaPlayer.cs` 出现 1 次、`PlayerAttackDetectionGizmo` 出现 0 次；`SampleScene.unity` 的 SHA256 前后一致（2C800345…97F7），未被改动。

**待用户按 Play 验收**（父代理不代验）。

**实施记录（踩到的坑）：** `PlayerAttackDetectionGizmo` 带 `RequireComponent(Player)`，**必须先删它再删 `Player`**；顺序反了 Unity 会拒绝删除该组件，只在 Console 留一行 `Can't remove Player (Script) because PlayerAttackDetectionGizmo (Script) depends on it`，而代码不抛异常、报告里仍显示 `Player=True`。
