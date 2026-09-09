# RunStart 阶段二：八向起步动画（BBB 同构）实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把 RunStart 从单方向 L0 扩展到八向（L0/L45/L90/L135/L180/R45/R90/R135）：起步动画按「输入方向相对当前朝向」45° 扇区量化选择，每方向独立烘焙 SpeedCurve + RotationCurve，曲线段由 MotionDriver 曲线模式复放，交权机制沿用阶段一（T 门控 + ResetRotationForInputTransition + 输入平滑），不改交权语义。

**Architecture:** 数据层 `PlayerRunStartData` 重构为 8 方向容器（新增 `PlayerRunStartDirectionData`，每方向 MotionData + MotionControlEndTime，共享 VelocityBlendDuration）；状态层 Enter 分桶选方向并快照 T；MotionDriver 零改动（曲线模式阶段一已就位）；资产侧把一次性 `RunStartFastL0Bake` 泛化为 8 向烘焙工具（复用既有 Baker 管线：ValidateTarget → Sample → ValidateResult → Write）。

**Tech Stack:** Unity 6000.5.3f1、Animancer 8.2.2、Rigidbody、现有 HFSM、既有烘焙管线。

**前置事实（已核查，勿改动）：**
- 8 个 RunStart_fast FBX 已入库：`Assets/Animations/BBB/Locomotion/Grounded/MoveStart/RunStart_fast/Jog_Start_{L0,L45,L90,L135,L180,R45,R90,R135}_fast.fbx`（只含骨架版，整数帧 1-33，动作名 `root|root|Mvm_Jog_Start_*`）。
- `PlayerRunningStartState` 目前仅由 `PlayerIdlingState` 进入（有移动输入时才进），Enter 时必有输入；输入为零的兜底 = L0（对齐 BBB：DesiredLocalMoveAngle=0 → Fwd）。
- MotionDriver 曲线模式（`Begin(data)`）已提交并被 4 个合成曲线测试钉住：RotationCurve 增量转身 + 速度沿 `rigidbody.rotation` forward，八向直接复用，无需改动。
- 交权语义（2026-09-10 问答定论）：交权点不 snap 到 45° 网格，输入段速度/朝向目标读真实输入，回摆 ≤±22.5° 由交权后平滑吸收——阶段二不改交权代码。
- BBB 实值参照（LocomotionModule.asset）：8 向全 Type=Mixed；RotationFinishedTime Fwd=0、FwdLeft/Right=0.633、Left/Right=0.65、Back/BackLeft/BackRight=0.658（逐方向）；RotationCurve 终点 = 累计转身（±45/±90/±180/±135）；SpeedCurve 首键 v=0（本项目 L0 首键 0.278 不同）。
- 既有八向分桶先例：`PlayerDodgeState.GetDodgeDirectionIndex`（SignedAngle → [0,360) → RoundToInt(angle/45) % 8）+ `PlayerDodgeData.DirectionCount=8` + `GetAnimation(index)` switch + 越界抛 ArgumentOutOfRangeException。
- 资产授权边界：Player.asset 内 RunStartData 段（动画序列化/烘焙曲线/交权点）改动需用户显式授权（本计划 Task 3 / Task 6 为授权检查点）。

---

### Task 1: 数据层——PlayerRunStartDirectionData + PlayerRunStartData 八向化

**Files:**
- Modify: `Assets/Scrips/Characters/Player/Data/States/Grounded/Moving/PlayerRunStartData.cs`（PlayerRunStartDirectionData 同文件声明，不新建脚本）

- [x] **Step 1: 同文件新增 `PlayerRunStartDirectionData`**（写在 PlayerRunStartData.cs 内，不新建脚本）
  - `AnimationMotionData MotionData`（每方向独立烘焙）；`[Min(0)] float MotionControlEndTime`（每方向交权点，对应 BBB RotationFinishedTime 逐 clip）。
  - `Validate()`：MotionData 非空、Clip 非空、BakedDuration > 0、T ∈ [0, BakedDuration)——从既有单方向校验平移。

- [x] **Step 2: `PlayerRunStartData` 重构为 8 方向容器**
  - 保留类名 `PlayerRunStartData`（PlayerGroundedData.RunStartData 引用不变）；保留 `VelocityBlendDuration`。
  - 删除单方向 `MotionData` / `MotionControlEndTime`；新增 `const int DirectionCount = 8` + `[SerializeField] PlayerRunStartDirectionData[] DirectionData`（数组长度必须为 8，声明顺序 = 分桶索引，见 Task 2 映射表）+ `GetDirectionData(int index)`（越界抛 ArgumentOutOfRangeException，对齐 Dodge 先例）。
  - `Validate()`：数组长度必须为 8，遍历 8 向逐项 Validate——配置错误直接抛，不静默回退。

### Task 2: 状态层——分桶选方向 + 每方向 T

**Files:**
- Modify: `Assets/Scrips/Characters/Player/Statemachine/Movement/State/Grounded/PlayerGroundedState.cs`（新增 protected GetDirectionIndex 分桶）
- Modify: `Assets/Scrips/Characters/Player/Statemachine/Movement/State/Grounded/PlayerDodgeState.cs`（删私有 GetDodgeDirectionIndex，改调基类方法）
- Modify: `Assets/Scrips/Characters/Player/Statemachine/Movement/State/Grounded/Moving/PlayerRunningStartState.cs`（Enter 分桶调用基类方法）

- [x] **Step 1: 分桶抽到公共基类 `PlayerGroundedState`**（Dodge 与 RunStart 的共同祖先；挂在数据类上会造成跨状态数据耦合，故归状态基类）
  - `PlayerGroundedState` 新增 protected 方法，公式唯一副本：

```csharp
/// <summary>
/// 八向分桶：把「direction 相对 referenceDirection 的夹角」量化到 8 个 45° 扇区
/// （顺时针为正，索引 0 = 沿参考轴）。Dodge（参考轴=指向目标方向）与 RunStart
/// （参考轴=角色当前前向）共用同一口径；扇区数 8 与各方向数据数组长度保持一致。
/// </summary>
protected int GetDirectionIndex(Vector3 referenceDirection, Vector3 direction)
{
    float angle = Vector3.SignedAngle(referenceDirection, direction, Vector3.up);
    if (angle < 0f) angle += 360f;
    return Mathf.RoundToInt(angle / 45f) % 8;
}
```

  - `PlayerDodgeState`：删除私有 `GetDodgeDirectionIndex`，调用点改调继承的 `GetDirectionIndex(directionToTarget, dodgeDirection)`（保留「参考轴取指向目标方向而非角色前向」的 why 注释，行为零变化）。
  - `PlayerRunningStartState`：不写新公式，Enter 分桶调同一基类方法，零输入先兜底 0（对齐 BBB：DesiredLocalMoveAngle=0 → Fwd）；私有方法命名 `GetStartDirectionIndex`，避免与基类二参方法同名造成遮蔽歧义：

```csharp
private int GetStartDirectionIndex()
{
    Vector3 direction = GetMovementDirection();
    if (direction.sqrMagnitude < 0.0001f)
    {
        return 0; // 无输入兜底正前（对齐 BBB：DesiredLocalMoveAngle=0 → Fwd）
    }

    return GetDirectionIndex(stateMachine.Player.transform.forward, direction);
}
```

- [x] **Step 2: Enter 分桶**
  - `int directionIndex = GetStartDirectionIndex(); directionData = runStartData.GetDirectionData(directionIndex);` 快照到字段；`motionControlEndTime = directionData.MotionControlEndTime`。
  - 播 `directionData.MotionData.Animation`；`motionDriver.Begin(directionData.MotionData)`。
  - `runStartData.Validate()` 保持（8 向全量）。

- [x] **Step 3: T 引用替换**：`runStartData.MotionControlEndTime` → 快照字段（T 门控 / ResetRotationForInputTransition 时机不变）。

- [x] **Step 4: 不改交权/输入相/Update 逻辑**：曲线相完全委托 driver；输入相速度 = 真实 `GetMovementDirection()`（离网格输入由既有平滑吸收，阶段一已验证同构 BBB）。

映射表（角度 = 输入方向相对当前朝向，顺时针为正）：

| index | 扇区 | clip（FBX） |
|---|---|---|
| 0 | (-22.5°, 22.5°] | L0 |
| 1 | (22.5°, 67.5°] | R45 |
| 2 | (67.5°, 112.5°] | R90 |
| 3 | (112.5°, 157.5°] | R135 |
| 4 | (157.5°, 180°] ∪ (-180°, -157.5°] | L180 |
| 5 | (-157.5°, -112.5°] | L135 |
| 6 | (-112.5°, -67.5°] | L90 |
| 7 | (-67.5°, -22.5°] | L45 |

注：RoundToInt 的 .5 精确边界归「偶数」扇区（Dodge 既有行为），精确边界输入为零测度，不单独处理；如需与 BBB 逐分支完全一致可换 8 分支显式比较（约 27 行），默认不换。

### Task 3: 资产侧——8 向烘焙工具（需用户授权后执行）

**Files:**
- ~~Add: `RunStart8WayBake.cs`~~ 一次性迁移工具（物化 DirectionData[8] + 按名换 8 个 fast clip + 烘焙 + 打印转身帧），**已用完删除、未入库**——删除前实证：窗口烘焙器能扫描 DirectionData[8] 并重烘出字节级一致的曲线（见自检记录末条），后续重烘一律走窗口烘焙器。
- Delete: `Assets/Scrips/Characters/Player/Editor/AnimationMotionBaker/RunStartFastL0Bake.cs`（一次性工具，被 8 向版取代；连同其 .meta）
- Modify（授权）: `Assets/ScriptableObjects/Characters/Player/Player.asset`（RunStartData 段：8 向 MotionData + T + 方向数据引用）

- [x] **Step 1: 泛化工具**：L0 版改为 8 向循环（8 个 clip 路径 + 8 条 `RunStartData.<DirectionData>k__BackingField.Array.data[i].<MotionData>k__BackingField` 序列化路径——DirectionData 与既有数据类一致用自动属性，路径须带 k__BackingField，参照 RunStartFastL0Bake 的 `<RunStartData>k__BackingField.<MotionData>k__BackingField`）；每个方向：替换 ClipTransition 引用 → ValidateTarget → Sample → ValidateResult → 批量 Write。

- [x] **Step 2: 输出每方向摘要供手动录入 T**：bakedDuration、键数、尾速包络、RotationCurve 终点（±45/±90/±180/±135 自检）、转身完成时刻与对应采样帧（= RotationCurve 首次到达终值处，对齐 BBB RootMotionExtractor CalculateRotationFinishedTime 语义）。MotionControlEndTime 由用户在 Inspector **按帧数手动计算录入**（工具打印值仅作核对参考，不自动写入）。

- [x] **Step 3: 首次烘焙**：工具一次性烘 8 向；先核对 L0 结果与阶段一一致（bakedDuration≈1.0667、尾速≈2.78 m/s），再逐向核对其余 7 向摘要（转身终点 ±45/±90/±180/±135、速度包络合理）。

- [x] **Step 4: Player.asset 检查**：git diff 确认仅 RunStartData 段变化；其余（Stop/Combo/Run 循环等）不动。

### Task 4: 测试

**Files:**
- Modify: `Assets/Tests/Editor/PlayerRunStartDataTests.cs`（8 向全量 Validate + GetDirectionData 越界 + Player.asset 8 向断言）

- [x] **Step 1: 数据测试重构**：Validate 覆盖 8 向全量（任一方向 clip 空 / BakedDuration 非法 / T 越界均抛）；`GetDirectionData` 越界抛；`PlayerAssetContainsValidBakedRunStartData` 更新为 8 向断言——**索引 i ↔ 期望 clip 名成对断言**（Mvm_Jog_Start_L0 在 0、R45 在 1、…L45 在 7，钉死数组顺序，防 Inspector 拖拽重排静默改扇区）、每向 T < BakedDuration、VelocityBlendDuration 保持 0.15。

- [x] **Step 2: 分桶逻辑不单测**（项目惯例：状态分桶从未单测，Dodge 由实机验证；基类方法仅是 SignedAngle+RoundToInt 纯数学，且需状态机实例才能调用）。各扇区与精确边界由 PlayMode Task 5 #2-#5 覆盖，零输入兜底由 #1 覆盖。

- [x] **Step 3: 编译 + 回归**：`dotnet build Assembly-CSharp.csproj --no-restore` 0 error；EditMode（PlayerRunStartDataTests | MotionDriverTests | CombatArchitectureTests）——已知环境失败忽略（ForwardPlus GPU、BakerSettingsCopiesWindowConfiguration）。

### Task 5: PlayMode 验收（用户手动，最终标准）

**Files:**
- 无（Unity 编辑器 Play 模式）

- [ ] **Step 1: 逐项验证**

| # | 场景 | 预期 |
|---|---|---|
| 1 | W 正前起步 | 与阶段一 L0 手感一致（回归） |
| 2 | W+D 右前起步 | 曲线段沿 R45 转身起步（角色可见向右前方转出），交权后平滑并入输入方向 |
| 3 | 30° 斜向起步（非网格） | 播 R45，起步期间转至 45°，交权后平滑修正到 30°，无突兀 snap（2026-09-10 问答定论的行为） |
| 4 | 各方向逐一（45°/90°/135°/180°/-45°/-90°/-135°） | 转身终点与方向一致（±45/±90/±180/±135），交权连续无跳变 |
| 5 | 扇区边界附近（22° 与 26°） | 分别播 L0 与 R45，均平滑 |
| 6 | 起步中改方向 | 交权前锁定（曲线段），交权后跟随新输入 |
| 7 | 起步中松键/攻击/锁定 | 回 Idle / 进 Attack / 切 AimMove，与阶段一一致 |
| 8 | 连续多次起步 | 各方向转角基线一致，无累积漂移 |
| 9 | 对比阶段一（git stash 可选） | 正前手感无退化 |
| 10 | 锁定闪避回归（Task 2 改过 Dodge 分桶代码） | 各方向闪避动画与改造前一致，分桶行为零变化 |

- [ ] **Step 2: 记录结果**：逐项 通过/不通过 与观感；不通过项反馈本计划。

### Task 6: 提交（需用户显式授权）

**Files:**
- Modify: `PlayerRunStartData.cs`（含 PlayerRunStartDirectionData）、`PlayerGroundedState.cs`（分桶基类方法）、`PlayerDodgeState.cs`（删私有分桶改调基类）、`PlayerRunningStartState.cs`、`PlayerRunStartDataTests.cs`
- Add: `docs/superpowers/plans/2026-09-10-runstart-stage2-8way.md`（`RunStart8WayBake.cs` 为一次性迁移工具，已用完删除、未入库，不在提交内）
- Delete: `RunStartFastL0Bake.cs`（+.meta）
- Modify（授权）: `Assets/ScriptableObjects/Characters/Player/Player.asset`

- [ ] **Step 1: 提交前确认**：列改动文件与提交信息，用户显式同意（含 Player.asset 授权）。
- [ ] **Step 2: 提交**（中文信息、只暂存任务相关文件），建议信息：「RunStart 八向化：分桶选向 + 逐方向烘焙曲线与交权点」。

---

## 自检记录（执行前核对）

- 设计决策均有 BBB 源码/资产实值或既有项目先例支撑（逐方向 T = BBB RotationFinishedTime；分桶 = Dodge GetDodgeDirectionIndex 先例；交权语义 = 2026-09-10 问答定论）。
- MotionDriver 零改动：曲线模式阶段一已就位并被 4 个合成曲线测试钉住，八向只是换数据源。
- 分桶公式唯一副本：抽到 `PlayerGroundedState` protected 方法（Dodge/RunStart 公共基类），Dodge 删私有方法改调基类、RunStart 复用；不挂在数据类上，避免跨状态数据耦合。
- 数据类不新建脚本：`PlayerRunStartDirectionData` 声明在 `PlayerRunStartData.cs` 内。
- 不改交权/输入相/Update：阶段二只改「选哪个方向的数据 + 每方向 T」，最小状态层 diff。
- 执行顺序约束：Task 1 数据布局变更后 Player.asset 旧 RunStartData 序列化字段失效（曲线/T 丢失），Task 3 烘焙完成前禁止 PlayMode（Enter 时 Validate 会抛）——Task 1/2 完成后先烘焙再验收。
- 已拍板取舍（2026-09-10 用户）：MotionControlEndTime 由用户在 Inspector 按帧数手动计算录入（烘焙工具只打印转身完成时刻/帧作核对，不自动写入）；数据布局用 DirectionData[8] 数组 + 索引↔clip 名成对测试钉死顺序（不用 Dodge 式命名字段）。
- Task 3 发现（资产保真核对）：探针采样确认原版≈加速版根旋转（L0 8.3↔8.1、R45 29.7↔29.6、L180 -173.4↔-173.4），加速导出忠实；本资产烘焙终点（R45 29.6/R90 74.9/R135 118.5/L180 -173.4/L135 -129.2/L90 -83.9/L45 -37.1/L0 +8.1）显著小于 BBB 序列化 MoveStart 曲线（±45/±90/±135/±180，LocomotionModule.asset 139 键 t=1.15s 实测），属提取层资产差异（原版动画本身就转不足），非阶段二/加速导出引入；L0 +8.1 为阶段一已验收基线。交权后输入相按真实输入收敛可吸收（≤±15°），PlayMode Task 5 判定手感，不预先加机制。
- 执行偏差（编译强制）：`PlayerRunStartDataTests.cs` 的 8 向重写被提前到与 Task 1-2 同批——旧测试直接引用已删除的 `MotionData`/`MotionControlEndTime`，不重写会令 Assembly-CSharp-Editor 编译失败并连带 Task 3 菜单工具不可用；`PlayerAssetContainsValidBakedRunStartData` 在 Task 3 烘焙前预期红（DirectionData 为 null，GetDirectionData 按契约抛）。
- 已知风险（PlayMode 观察，不预先加机制）：起步→Run 循环（Jog_Rfoot）的脚步相位在八向下无法逐向对齐，交权后到 clip 结束有 ~0.4s 输入相过渡，靠 CrossFade 掩盖；若某方向出现脚步卡顿反馈本计划再议。
- 资产授权检查点：Task 3 / Task 6 明确标注需用户授权。
- 范围控制：不动核心烘焙管线（Scanner/Sampler/Validator/Writer）、不动 PlayerStopData/ComboConfig、不动 Run 循环。
- 烘焙器可行性实证（2026-09-10，用户要求「清空曲线用烘焙器测」）：临时探针清空 8 向曲线（bakedDuration=0、clip 保留）后，窗口烘焙器 BakeAll 同款管线（settings.ScanRoots 2 根 → AnimationMotionTargetScanner.Scan 扫到 16 目标、其中 8 个 propertyPath 为 `DirectionData.Array.data[0..7].<MotionData>k__BackingField` → ValidateConfiguration+ValidateTarget → 共享采样器 → ValidateResult → Writer.Write）重烘成功，Player.asset SHA256 与清空前完全一致（字节级相同）——窗口烘焙器可扫描并重烘 DirectionData[8]，故 RunStart8WayBake 一次性使用后删除，重烘走窗口烘焙器。序列化字段名备忘：AnimationMotionData 内部为 speedCurve/rotationCurve/bakedDuration（无 k__BackingField），外层数据类自动属性才带 k__BackingField。
