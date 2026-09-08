# 设计：RunStart 八向起步推广（BBB 同构曲线控制，分两阶段）

日期：2026-09-10
状态：待用户审阅（Q1-Q6 已逐项确认）

## 背景

RunStart 起步动画已完成 L0 单方向验证并提交（0fd6c03）：单时间点交权——`MotionControlEndTime`（0.75s）前位移完全由烘焙 SpeedCurve 接管（方向锁定进入瞬间输入方向），之后 SmoothDamp 收敛到 Run 速度。用户实机确认 L0_fast 手感无问题。

当前目标：把该方案推广到八向（L0/L45/L90/L135/L180/R45/R90/R135），参考 BBB（BBBNexus v3.4 解包源码）的 `MotionType.Mixed` + `RotationFinishedTime` 同构。用户明确要求分两阶段推进：**阶段 1 先在单方向 L0 上验证 BBB 式曲线控制机制（不引入八向结构），阶段 2 再八向化**。

## 事实基线（已核查，源码/资产实值）

| 事实 | 证据 |
|---|---|
| BBB 起步为 8 个独立 clip，按 `DesiredLocalMoveAngle`（`SignedAngle(forward, worldMoveDir)`）45° 扇区量化选择，非混合器 | `PlayerMoveStartState.SelectDirectionClip` |
| BBB 曲线段：RotationCurve 按 delta 增量推进 `_transform.Rotate`，速度 = SpeedCurve × 角色当前 forward | `MotionDriver.CalculateCurveVelocity` |
| BBB 交权：`RotationFinishedTime` 后 `AlignAndResetForInputTransition`（清旋转平滑、CurrentYaw 同步）→ 输入驱动 | `MotionDriver` Mixed 分支 |
| BBB Exit：`InterruptClipDrivenMotion` 清曲线增量缓存，防下次进入瞬回 | `MotionDriver` |
| BBB 各向 RotationFinishedTime 实值：Fwd=0（正前全程输入）；FwdLeft/Right=0.633s；Left/Right=0.65s；Back/BackLeft/Right=0.658s（转身完成时刻） | `LocomotionModule.asset` |
| 本项目 Player Animator `m_ApplyRootMotion = 0`（场景 override）→ 动画 root rotation 不写 transform，曲线转身无 Animator 竞争 | `SampleScene.unity` override |
| 本项目 Dodge 已有八向模式：`DirectionCount=8` + 语义名字段 + `GetAnimation(index)` switch；分桶数学 `GetDodgeDirectionIndex`（SignedAngle→[0,360)→RoundToInt/45%8） | `PlayerDodgeData.cs` / `PlayerDodgeState.cs` |
| 烘焙器只保留本地 Z 分量；Dodge 注释明确"纯左右的 Right/Left 会烘出全零曲线"。RunStart 八向动画自带转身（root 位移先沿前向、转身中渐变为侧向），SpeedCurve 预期为"转身段非零→转身完成前归零"，交权点=转身完成时刻 | `PlayerDodgeData.cs` 注释 |

## 决策记录（Q1-Q6，用户已确认）

| 问题 | 结论 |
|---|---|
| Q1 八向数据类 | 轻量类 `PlayerRunStartDirectionData { MotionData, MotionControlEndTime }`，父类持 8 个 + 公共 `VelocityBlendDuration` |
| Q2 曲线段转身归属 | 完全曲线控制：RotationCurve 增量驱动转身 + SpeedCurve 沿当前 forward；交权后交还代码预测转向 |
| Q3 交权时间粒度 | 每向独立 MotionControlEndTime；L0 保持已验证 0.75s，7 向按各自烘焙曲线转身完成时刻定初值（BBB 参考 0.633-0.658s） |
| Q4 字段组织/命名 | 复用 Dodge 语义名/索引协议：0=L0/前、1=R45/前右、2=R90/右、3=R135/后右、4=L180/后、5=L135/后左、6=L90/左、7=L45/前左，`GetDirection(int)` switch，注释钉死 clip 映射 |
| Q5 烘焙路径 | 一次性 8 向烘焙脚本（扩展 `RunStartFastL0Bake` 先例），批量烘焙 → Console 摘要 → 验证后删除；`Player.asset` RunStartData 段 8 向化授权（7 个 FBX 只引用、不改导入配置） |
| Q6 推进阶段 | 两阶段：阶段 1 L0-only 机制验证（数据不动），阶段 2 八向化 |

## 阶段 1（本分支）：L0 机制验证

范围：只改 `PlayerRunningStartState` 行为，`PlayerRunStartData` 结构不动（仍单 MotionData）。

1. **曲线段暂停代码转向**：`UpdateTargetRotation`/`RotateTowardTargetRotation` 从"每物理帧无条件执行"改为"仅过渡段（animationTime ≥ MotionControlEndTime）执行"。曲线段朝向锁定（L0 RotationCurve≈0，无转身）。
2. **速度方向改当前 forward**：曲线段 `curveVelocity = curveDirection * curveSpeed` → `transform.forward * curveSpeed`（跟随动画朝向；L0 无转身时与锁定输入方向等价，仅当进入瞬间朝向≠输入方向时有差异）。
3. **RotationCurve 增量转身代码就位**：状态持 `lastCurveYaw` 缓存，曲线段 `deltaYaw = RotationCurve.Evaluate(sampleTime) - lastCurveYaw` → `Rigidbody.MoveRotation` 增量写 yaw（BBB `CalculateCurveVelocity` 同构）。L0 曲线恒 0、零副作用，但机制就位后阶段 2 不再动交权逻辑。
4. **交权衔接**：首个越过交权点的物理帧重置 `DampedTargetRotationVelocity` 并把 `CurrentTargetRotation.y` 同步为当前 yaw（BBB `AlignAndResetForInputTransition` 同构），再恢复代码转向；速度平滑沿用现有 `inputBlendStarted` 逻辑。
5. **Exit 清理**：清 `lastCurveYaw`（BBB `InterruptClipDrivenMotion` 同构），防下次进入曲线增量继承旧角度瞬回。

验证：PlayMode 复验 L0_fast 手感（重点观察交权前朝向锁定 vs 现状全程转向的差异感）；EditMode 回归 `RunStartStateTests` + `MotionDriverTests` + `CombatArchitectureTests`（此前 78/78、84/84 通过记录）。

## 阶段 2：八向化

1. **数据**：`PlayerRunStartDirectionData { MotionData, MotionControlEndTime }`（与 `PlayerRunStartData` 同文件、非嵌套类型）；父类 8 字段 + 公共 `VelocityBlendDuration`；`GetDirection(int)` switch（Q4 协议）；`Validate` 遍历 8 向（非空 Clip、BakedDuration>0、MotionControlEndTime ∈ [0, BakedDuration)）。
2. **分桶**：Dodge 分桶数学上移为 `PlayerMovementState.GetDirectionIndex(referenceDirection, targetDirection)` 返回 0-7；RunStart 参考轴 = 进入瞬间 Rigidbody forward，Dodge 参考轴 = 指向锁定目标方向（既有语义不变）。`Enter` 按分桶结果选向播放。
3. **烘焙**：一次性脚本批量烘焙 8 向 MotionData（复用 Baker 管线）→ Console 摘要（bakedDuration / 曲线包络 / 转身完成时刻）→ 据此定 7 向 MotionControlEndTime 初值；L0 保持 0.75。脚本验证后删除。
4. **资产（需授权）**：`Player.asset` RunStartData 段 8 向化（结构 + 7 个 `Jog_Start_*_fast` clip 引用 + 8 条烘焙曲线）；7 个 FBX 与 .meta 不改导入配置。
5. **测试**：`PlayerRunStartDataTests` 8 向化（每向 Validate 覆盖）；新增方向分桶索引测试（0-7 与 clip 映射）。
6. **PlayMode 八向实测**：各向起步转身衔接、交权点手感；用户实机验收为最终标准。

## 风险与对策

| 风险 | 对策 |
|---|---|
| 纯侧向（L90/R90）SpeedCurve 可能烘出近零曲线（Dodge 先例） | 阶段 2 烘焙后先核对曲线；若近零，交权点前移或该向改用"交权后纯输入驱动"（L0 式），逐向处理 |
| 阶段 1 改变 L0 交权前朝向行为，可能影响已验证手感 | 阶段 1 PlayMode 复验，若手感退化则回退改动重新讨论 |
| `Player.asset` 序列化大改风险 | 一次性脚本 + 备份确认 + 验证后删除；提交前用户显式授权 |
| 七向转身完成时刻未知（BBB 0.633-0.658 为参考非本项目实测） | 以烘焙后实际 RotationCurve 到达终值的时刻为准，不照抄 BBB |
