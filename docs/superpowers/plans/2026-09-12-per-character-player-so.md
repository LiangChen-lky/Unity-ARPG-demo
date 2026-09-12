# 每角色 PlayerSO（方案甲）实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 让每个角色可以带自己的一份 `PlayerSO`（想共用就让两个条目指向同一份），从而消除换到不同身高角色时的**脚步打滑**——曲线是在七实上按 m/s 烘焙的绝对值，Y Bot 的 humanScale 大 13.81%，共用一套曲线会让它每步比动画少走 13.81%。

**Architecture:** 完全复用现有工具链，只在三个位置加东西：条目多一个 `PlayerSO` 字段、`Applier` 多写一条跨边界引用（`Player.<Data>k__BackingField`，路径已实测）、`Validator` 多一条检查。曲线的"按角色正确"不靠手算系数，而是**用该角色自己的模型重烘一遍**——因为烘焙采样本来就按 humanScale 等比缩放（实测 1.13806）。重烘**直接调用烘焙管线并传显式参数**，不碰 `AnimationMotionBakerSettings` 的全局 `samplePrefab`。

**Tech Stack:** Unity 6000.5.3f1、`SerializedObject`、既有 `CharacterModelSwitcher*` 工具链与 `AnimationMotionBaker` 五阶段管线（同属 `Assembly-CSharp-Editor`，可直接调用）。

**前置事实（已实测，勿改动）：**

- `Player.<Data>k__BackingField` 序列化路径存在，值为 `Assets/ScriptableObjects/Characters/Player/Player.asset`。
- `PlayerSO` 内嵌 **12 处** `AnimationMotionData`（3 个 `StopData` + 8 个 `RunStartData.DirectionData[]` + 1 个 `DodgeData`），已按各自的 `_Clip` 逐一点名证实。
- **攻击位移的 4 处曲线不在 PlayerSO 里**，在 `AM_Attack 1..4.asset`（`ComboConfig`）。本方案**不动 Combo 链**——`PlayerSO.AttackData.CurrentComboList` → `ComboList` → `ComboConfig[]` 是一条链，换 SO 会连带切；想独立时再单独建 ComboList/ComboConfig 即可，工具无需任何改动。
- 同一 clip 在两模型上的位移比 = humanScale 比 = **1.13806**（七实 0.9095893 / Y Bot 1.03516579）→ 按角色自己的模型重烘即得正确比例，**不需要手工乘系数**。
- 重烘管线可直接按显式参数调用：`AnimationMotionTargetScanner.Scan(roots)`、`new AnimationMotionSampler(samplePrefab)`、`sampler.Sample(clip, rateMode)`、`AnimationMotionBakeValidator.ValidateConfiguration/ValidateTarget/ValidateResult`、`AnimationMotionBakeWriter.Write(entries)`。**没有必要改全局 `samplePrefab`**（那是烘焙器窗口自己的配置入口）。
- `Animator.humanScale` 只在**实例**上可靠（预制件资产上读需实例化）——本方案不需要读它，重烘自然得出正确比例。

---

### Task 1: 条目加 `PlayerSO` 字段 + 必填校验

**Files:**
- Modify: `Assets/Scrips/Characters/Player/Editor/CharacterModelSwitcher/CharacterModelSwitcherEntry.cs`
- Modify: `Assets/Scrips/Characters/Player/Editor/CharacterModelSwitcher/CharacterModelSwitcherValidator.cs`
- Modify: `Assets/Tests/Editor/CharacterModelSwitcherValidatorTests.cs`

- [ ] **Step 1: 字段**
  - `public PlayerSO Data;`（`PlayerSO` 是运行时类型，工具在 Editor 程序集里引用它没有额外代价）。
  - **必填**：两个条目填同一个 SO 即表示"共用"；留空会让"切到没填 SO 的角色"时无法确定 `Player.Data` 该回落到哪，产生歧义。
- [ ] **Step 2: 校验（硬失败）**
  - Validator 增加一条硬失败：`Data == null` → "该条目没有指定 PlayerSO"。放进 `Validate`（现在 `Validate(GameObject characterPrefab)` 只收预制件，需把签名扩成同时收条目，或改成 `Validate(CharacterModelSwitcherEntry entry)` 内部再取 `entry.CharacterPrefab`）；**后者更干净**，但会改动现有 9 个单测的调用方式——按"契约型、显式失败"的原则接受这次改动。
  - 保留原有的三条硬失败与两条警告不变。
- [ ] **Step 3: 单测**
  - 更新既有 9 个用例以适配新签名；新增 1 个用例：`Data == null` 时命中该条硬失败。

### Task 2: `Applier` 写第 3 条跨边界引用

**Files:**
- Modify: `Assets/Scrips/Characters/Player/Editor/CharacterModelSwitcher/CharacterModelSwitcherApplier.cs`

- [ ] **Step 1: 写入**
  - 在 `RebindAnimator` 之后加 `RebindPlayerData(player, entry)`：走 `WriteObjectReference(player, "<Data>k__BackingField", entry.Data)`（复用现有的"找不到路径就抛"的统一写入方法）。
  - 与另两条引用一样**无条件写入**（不做"值相同就跳过"的优化）。
- [ ] **Step 2: 空值处理**
  - `entry.Data == null` 时抛 `InvalidOperationException`（与 `CharacterPrefab == null` 同样的显式失败；Validator 已硬失败，这里是第二道闸）。
- [ ] **Step 3: 更新工具触碰面说明**
  - `Apply` 的类注释与窗口底部的 HelpBox 文案里，"重指两条引用"改为"三条"，并补上 `Player.Data` 一句。

### Task 3: 窗口 UI

**Files:**
- Modify: `Assets/Scrips/Characters/Player/Editor/CharacterModelSwitcher/CharacterModelSwitcherWindow.cs`

- [ ] **Step 1: 字段**
  - 每个条目加一个 `PlayerSO` 的 `ObjectField`（标签"角色配置 SO"），与现有字段一起参与 `BeginChangeCheck` → `SaveSettings`。
- [ ] **Step 2: 显示**
  - 「当前角色」那一行后面补一句当前 `Player.Data` 的名字（只读显示，便于确认切换后 SO 也换了）。
- [ ] **Step 3: 添加角色时的默认值**
  - 新增条目时 `Data` 默认填**基准 SO**（`Player.asset`）还是留空？→ **留空**，由人显式指定；这样"忘了填"会在校验阶段被挡下，而不是静默共用。

### Task 4: 「按角色自己的模型重烘运动曲线」按钮

**Files:**
- Create: `Assets/Scrips/Characters/Player/Editor/CharacterModelSwitcher/CharacterModelSwitcherMotionBaker.cs`
- Modify: `Assets/Scrips/Characters/Player/Editor/CharacterModelSwitcher/CharacterModelSwitcherWindow.cs`

- [ ] **Step 1: 重烘入口（纯逻辑，可单测的部分与不可单测的分开）**
  - `CharacterModelSwitcherMotionBaker.Rebake(CharacterModelSwitcherEntry entry)`：
    1. 校验 `entry.CharacterPrefab` 与 `entry.Data` 非空；
    2. `AnimationMotionTargetScanner.Scan(new List<ScriptableObject>{ entry.Data })` 取该 SO 内的全部 `AnimationMotionData`；
    3. **用 `entry.CharacterPrefab` 作为采样模型**（关键：换角色后比例才对）——`using (AnimationMotionSampler sampler = new AnimationMotionSampler(entry.CharacterPrefab))`；
    4. 逐个 `ValidateTarget` / `Sample` / `ValidateResult`，错误累积后**一次性抛**（与烘焙器窗口同样的"全列出再失败"策略）；
    5. 全通过才 `AnimationMotionBakeWriter.Write(entries)`（该方法自带单次 Undo + `SaveAssets`）。
  - 采样率取 `AnimationMotionBakerSettings.instance.SampleRateMode`（**只读**，不写）。
- [ ] **Step 2: 按钮**
  - 条目上加重烘按钮：`按 <角色模型> 重烘运动曲线`，`DisabledScope` 覆盖 `Data == null || CharacterPrefab == null || Application.isPlaying`。
  - 成功后 `ShowNotification`，失败走与切换一致的 `LogException` + 对话框。
- [ ] **Step 3: 测试能测的部分**
  - `Rebake` 依赖真实资产与管线，不做单测；但把"组装要烘的目标列表"这一步拆成纯函数（输入 SO，输出目标列表），配一个 EditMode 用例（用真实的 `Player.asset` 断言扫到 12 个目标）。
  - **不测**：采样与写回（靠用户验收 + 烘焙器自身既有测试覆盖管线）。

### Task 5: 漂移护栏

**Files:**
- Create: `Assets/Tests/Editor/CharacterPlayerSOIntegrityTests.cs`

- [ ] **Step 1: clip 引用集合一致性**
  - 以 `Player.asset` 为基准，遍历所有角色 SO（从 `CharacterModelSwitcherSettings` 的条目里取 `Data`，去重），断言**每个 SO 的 clip 引用集合与基准完全一致**（用 `SerializedObject` 下钻收集所有 `ObjectReference` 里类型为 `AnimationClip` 的资产路径，排序后比对）。
  - 这条能挡住"改共享配置时漏改一份"的漂移。
- [ ] **Step 2: 唯一性说明**
  - 断言失败信息要能直接指出是哪份 SO 缺/多了哪些 clip。

### Task 6: 为 Y Bot 生成 SO 并重烘（一次性资产操作，**需用户授权**）

- [ ] **Step 1: 复制 SO**
  - 复制 `Assets/ScriptableObjects/Characters/Player/Player.asset` → `.../Player YBot.asset`（`AssetDatabase.CopyAsset`，保 GUID 之外的字段）。
  - **不动原 `Player.asset`**（七实继续用）。
- [ ] **Step 2: 注册到工具**
  - 在窗口里把 Y Bot 条目的"角色配置 SO"指向新资产；七实的条目指向原 `Player.asset`。
- [ ] **Step 3: 用工具按钮重烘**
  - 点 Y Bot 条目的重烘按钮（用 Y Bot 模型采样）→ 该 SO 的 12 处曲线变成 Y Bot 比例（应为七实值的 1.13806 倍）。
  - 验收数据：新 SO 里 `AM_Attack?` 不对——是 `StopData.lightMotionData.speedCurve` 的键值应整体约为原 SO 的 1.13806 倍；`rotationCurve` 与 `bakedDuration` 应与原 SO **逐值相同**。

### Task 7: 验收

- [ ] **Step 1: 数值**：Y Bot 的 SO 与七实的 SO 的 `speedCurve` 比值 ≈ 1.13806；`rotationCurve` / `bakedDuration` 逐值相同。
- [ ] **Step 2: 切换**：窗口切到 Y Bot → `Player.Data` 换到 Y Bot 的 SO、模型换成 Y Bot 实例、两条旧引用重指；切回七实 → `Player.Data` 回到原 SO、一切逐值复原（含 Undo）。
- [ ] **Step 3: PlayMode 目视**：Y Bot 跑动/起步/刹车**不再打滑**（对比切换前的观感）。
- [ ] **Step 4: 解耦核查**：`git status` 确认运行时程序集零新增类型、`Assets/Scrips/**` 下**除 Editor 目录外**零改动。

---

## 不改动清单（验收依据）

- `Assets/Scripts/**` 下的运行时 C#（`Player.cs`、`MotionDriver.cs`、`AnimationMotionData.cs` 等）**一行不改**。
- 既有 `Player.asset` 原样保留（不修改、不重烘）。
- `ComboConfig` / `ComboList` 与攻击位移曲线**本轮不动**。
- `AnimationMotionBakerSettings` 的 `samplePrefab` / `scanRoots` **不被工具修改**（重烘走显式参数）。
- 烘焙器自身的五个阶段与窗口**不改**。

## 关键决策记录

| 决策 | 结论 | 理由 |
|---|---|---|
| 隔离层次 | **(甲)**：每角色 1 份 PlayerSO，Combo 链共用 | 用户拍板；`PlayerSO` 持有 ComboList 引用，"换 SO"这一条机制**既能表达共用也能表达独立**，要独立时再单独建 ComboList 即可，工具无需感知 → (甲) 是通用机制而非折中 |
| `PlayerSO` 字段是否必填 | **必填**（两条目填同一 SO = 共用） | 留空会让"切到无 SO 的角色"时回落目标不确定，属歧义 |
| 曲线怎么变正确 | **用角色自己的模型重烘** | 烘焙采样按 humanScale 等比缩放（实测 1.13806），重烘天然得出正确比例，无需手工乘系数 |
| 重烘怎么触发 | 工具按钮，**显式参数直调管线** | 避免临时改写全局 `samplePrefab` 造成"给七实烘成 Y Bot 比例"的静默错误 |
| 攻击位移 | 本轮不隔离 | 攻击位移是短促突进，14% 偏差的观感影响远小于跑动/起步；要修时再建 ComboList 即可 |
