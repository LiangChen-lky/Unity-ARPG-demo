# 机娘运动模型（唯一权威）

日期：2026-10-14
状态：待用户批准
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
| `linearVelocity` | `MechaThruster`；`MechaGrounding.ApplyFloatForce` 仅在 GroundFloat 政策下写竖直分量 | 状态只提交候选 |
| 水平速度（载体） | 状态声明 `SetMovementSpeed`：Locomotion 声明档速 / Flight·Fall 声明空速 / Idle 声明 0 | `MechaMovementState.GetMovementSpeed()` 只读，不替状态决定 |
| 旋转 | `MechaMovementState`（`MoveRotation` 唯一调用点） | 状态只提供方向 |
| 贴地 | `MechaGrounding.CheckGround`（每物理步一次 + 构造一次） | Thruster 与状态只读结果 |
| 曲线采样 | `MechaMovementState`（每步一次） | `MechaCurveSampler` 只计算 |
| 曲线段速度 | `MechaCurveSampler` 采样所得直接提交候选，不经载体 | 曲线类只计算，不写刚体 |
| 曲线进度 | 状态在 `Begin` 时一并给起始进度，之后每帧喂入（真烘焙后统一 Animancer `NormalizedTime`，占位期用 timer） | 曲线类不读时间源 |
| 曲线生命周期 | `Begin`/`Stop` 与 `Enter`/`Exit` 同界，同一时刻只被一个状态持有 | 状态不得把曲线留给下一个状态 |
| 油门边沿 | 基类 `HandleInput` 从电平跨帧派生，允许源状态在 `Update` 消费 | `MechaIntent` 只带电平 |

## 4. 状态职责边界与判断口诀

> 差异是**数值 / 时刻** → 放进数据；差异是**行为策略** → 数据字段或最薄子类；差异是**拓扑**（谁能进、进了去哪）→ 才配一个状态。

- **档位不是状态**：Walk / Run / Boost 是速度轴上的值，载体是数据。
- **档位→值的选择住在状态**：唯一知道当前档位的是 `MechaLocomotionState`，所以「档→速度」的选择在那里；数据类只放字段，基类不持有映射。
- **停步不是三个状态**：一个 `MechaStoppingState` + 每档 `MechaStopData`（曲线 / 后摇时刻 / 可取消性）；入口通过 `ReusableData.PendingStopGear` 显式传档，禁止按当前速度反推。
- **Dash 是状态**：拓扑不同——只能从油门上升沿进入、进入后不可打断、结束分流 Sprint / DashStop。
- **介质是状态划分**：Grounded / Flight / Fall；依据是玩法事实（Flight 取代 Jump）。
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
