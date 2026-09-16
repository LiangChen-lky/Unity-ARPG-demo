# 机娘 StepHeightPercent：编辑器调 percent 自动缩放胶囊

> **状态：已批准并落地（A1+B1+C1）。** `dotnet build` 两程序集 0 error；EditMode `MechaCapsuleSizingTests` 已写，待 Unity 跑测 + 用户拧 percent / Play 验收。未提交。

**Goal:** 在 Inspector 拧一个 `StepHeightPercentage`，场景里 `CapsuleCollider` 的 height/center 自动重算（与 ARPG `CapsuleColliderUtility.CalculateCapsuleColliderDimensions` 同机制），并让贴地目标高度与算完后的胶囊中心保持一致，避免两套手调漂掉。

**Architecture:** 抄 ARPG **机制**，不整包搬 `PlayerCapsuleColliderUtility` / `ColliderUtility` 组件树。在 `MechaGroundingData`（或同文件旁路的小嵌套组）增加「默认胶囊尺寸 + percent」；`MechaPlayer.OnValidate` / `Awake` 调一次重算，写回本物体上的 `CapsuleCollider`。浮空力目标高度改为读重算后的 `capsule.center.y`（或同步写回 SO 字段），与 ARPG `Float()` 读 `ColliderCenterInLocalSpace.y` 对齐。

**Tech stack:** 现有 `MechaPlayer` + `MechaGrounding` + `Mecha.asset`；公式照抄 `CapsuleColliderUtility`（已在工程内，可直接调用或抽 1 个静态纯函数避免机娘依赖 Player 专用 Utility 类型）。

---

## 0. 背景与现状

| 项 | ARPG | 机娘现在 |
|---|---|---|
| 默认全身尺寸 | `DefaultColliderData`（h/YCenter/radius） | 无；场景手调胶囊 |
| 浮空间隙旋钮 | `StepHeightPercentage`（0–1） | 无 |
| 重算时机 | `Player.Awake` + `OnValidate` | 无 |
| 浮空目标高度 | 重算后的 `center.y` | 独立 `GroundFloatHeight`（SO） |
| 场景实测（MechaSandbox Player） | — | h=`1.2102354`，center.y=`1.0085294`，r=`0.2` |

反推：若 `percent=0.25`，则默认 h≈`1.6136`、YCenter≈`0.8068`（与 CharacterModelSwitcher 条目一致）。说明当前场景胶囊**已经是**「默认身高 × (1−0.25)」的结果，只是缺编辑器旋钮。

---

## 1. 待你拍板（3 项）

### A. 浮空目标高度谁说了算

| 选项 | 做法 | 推荐 |
|---|---|---|
| **A1** | 删除（或废弃）`GroundFloatHeight` 序列化字段；`ApplyFloatForce` 每帧读 `capsule.center.y`（× scale.y） | **推荐**：与 ARPG 同构，percent 一改中心与吸附目标一起变 |
| A2 | 保留 `GroundFloatHeight`；`OnValidate` 重算胶囊后把 `center.y` 写回 SO | 可调「吸附目标 ≠ 碰撞中心」，但两字段易再漂 |
| A3 | 两者都保留且互不覆盖 | **否决**：正是现在的问题 |

### B. 代码落点

| 选项 | 做法 | 推荐 |
|---|---|---|
| **B1** | 新增小类 `MechaCapsuleSizing`（或静态方法）放在 `Utilities/Physics/`，公式复制自 `CapsuleColliderUtility`；`MechaGroundingData` 增加 `DefaultHeight/YCenter/Radius` + `StepHeightPercentage` | **推荐**：机娘不引用 Player 的 ColliderUtility 序列化树 |
| B2 | `MechaPlayer` 挂一份 `CapsuleColliderUtility`（复用现类） | 少写公式，但组合根多一块 ARPG 碰撞管线，和「薄 MechaPlayer」不一致 |
| B3 | 直接 `MechaPlayer` 调已有 `CapsuleColliderUtility` 实例字段 | 同 B2 |

### C. 默认值种子

| 选项 | 做法 | 推荐 |
|---|---|---|
| **C1** | `Mecha.asset` / 类默认：`Height=1.6`，`YCenter=0.8`，`Radius=0.2`，`StepHeightPercentage=0.25` → 重算后 h=1.2 / center.y=1.0（一位小数） | **已落地**（由反推精确值改为易读默认） |
| C2 | 以当前场景 h/center 当「默认全身」，percent 默认 `0`（不缩） | 改变「浮空」语义，和 ARPG 不一致 |

**草案默认按 A1 + B1 + C1。** 你改口再动。

---

## 2. 文件级变更（按 A1+B1+C1）

| 文件 | 动作 |
|---|---|
| `MechaPlayer/Data/MechaGroundingData.cs` | 增 `defaultHeight/YCenter/Radius`、`stepHeightPercentage`（`[Range(0,1)]`）；**删** `groundFloatHeight` 字段与属性；保留 layer / ray / reachForce |
| `MechaPlayer/Utilities/Physics/MechaCapsuleSizing.cs`（新） | `Apply(CapsuleCollider, defaults, percent)`：height=`(1-p)*H`，center.y=`YCenter+(H-height)/2`，radius 钳制；中文注释说明与 ARPG 公式同源 |
| `MechaPlayer/MechaPlayer.cs` | `OnValidate` + `Awake`（构造 Thruster 前）调用 `MechaCapsuleSizing.Apply`；缺胶囊抛既有风格异常 |
| `MechaPlayer/Utilities/Physics/MechaGrounding.cs` | `ApplyFloatForce` 目标高度改为 `capsule.center.y * lossyScale.y`（或缓存 center）；构造函数校验改为「center.y < GroundRayDistance」 |
| `ScriptableObjects/.../Mecha.asset` | 写入默认尺寸 + percent=0.25；去掉 `groundFloatHeight` 键 |
| `Scenes/MechaSandbox.unity` | **不手改胶囊 YAML**；进编辑器后 OnValidate / 保存一次让数值与公式对齐（应与现网一致） |
| `docs/superpowers/plans/2026-09-15-mecha-m0-increment2-plan.md` | 一行备注：贴地目标高度改由胶囊 center 驱动（可选，审批后） |

**不改：** `SlopeSpeedAngle`、GroundCheck、`useGravity`、状态机、动画（Task 6）。

---

## 3. 实施台阶

### Task 1：数据与纯函数

1. 写 `MechaCapsuleSizing.Apply`（可先 EditMode 单测：percent=0.25、H=1.6136471 → height≈1.210、center≈1.0085）。
2. 改 `MechaGroundingData` 字段（A1）。
3. 更新 `Mecha.asset` YAML。

### Task 2：接线

1. `MechaPlayer.OnValidate` / `Awake` 调 Apply。
2. `MechaGrounding` 改读 `capsule.center.y`；更新构造校验与注释。
3. Unity 编译 0 error；打开 MechaSandbox，拧 percent 看 Scene 视图胶囊 Gizmo 变矮/中心上移。

### Task 3：验收与提交（需你授权）

见 §4。单独 commit，中文说明。

---

## 4. 你在 Play / 编辑器里看到什么

| # | 操作 | 期望 |
|---|---|---|
| 1 | 选中 Player，`StepHeightPercentage` 从 0.25 → 0 | 胶囊变高到默认全身，中心下移；脚底间隙消失（底≈0） |
| 2 | 调回 0.25 | 恢复约 h=1.21 / center.y=1.009 |
| 3 | Play，站立 | HUD 高度稳定；贴地=是；与改前观感一致（C1） |
| 4 | Play 中改 percent（若 SO 热改） | 胶囊与吸附目标一起变；不飞走、不陷地（误差由 ReachForce 收敛） |

---

## 5. 回退

- 删 `MechaCapsuleSizing`；恢复 `GroundFloatHeight`；`MechaPlayer` 去掉 Apply 调用；`Mecha.asset` / 场景胶囊 checkout 回 `6a4cde0` 一带。

---

## 6. 明确不做

- 不搬 `SlopeSpeedAngle` / 台阶逻辑 / GroundCheck。
- 不接飞行专用碰撞体（M1）。
- 不改 Fixed Timestep。
- 不把水平速度写入也收进推力器。

---

## 7. 风险

- **Play 中改 DefaultHeight**：会改碰撞体，可能与动画根位移视觉错位——可接受，与 ARPG 相同。
- **SO 被多个预制件共享**：改 percent 影响所有引用 `Mecha.asset` 的实例——与现 Horizontal 参数同模型；若以后要分身再拆资产。
- **`OnValidate` 在进 Play 时触发**：与 Player 相同，需保证 Apply 幂等、不分配。
