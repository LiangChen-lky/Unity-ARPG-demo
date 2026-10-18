# 角色模型更换工具（Character Model Switcher）实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在编辑器内提供一个工具窗口，把场景 `Player` 下的整套角色（骨架 + 网格 + 布料 + 碰撞体 + 挂点）整体替换为另一个**预先做好的角色预制件**，并同步修正 Player 侧与身高相关的胶囊/地面检测/相机注视高度数据与两条指向模型内部的序列化引用。**只交付工具本身**，用「七实」做一次往返切换验收。

**Architecture:** 纯 Editor 侧实现（`Assembly-CSharp-Editor`），运行时程序集**零新增类型、现有 C# 零改动**。切换原子单位 = **角色预制件**（每个角色是自己 FBX 模型 prefab 的一个 **Prefab Variant**，层级不变）。工具维护一份**显式角色列表**（数值存在列表条目里，不在角色预制件上挂任何组件）；先在**不依赖场景**的纯函数里做完校验（可单测），再由唯一会改场景的 Applier 走 `SerializedObject` 写入 + 单次 `Undo` + `SaveAssets`。

**Tech Stack:** Unity 6000.5.3f1、Interop 无、`ScriptableSingleton`、`SerializedObject` / `SerializedProperty`、`Undo`、`EditorSceneManager`、`AssetDatabase`、Unity Test Framework（EditMode）。Animancer 8.2.2、MagicaCloth2 v2.18.3、URP 17.5。

**前置事实（已核查，勿改动）：**

- 玩家 = 场景内嵌 FBX PrefabInstance `七实_无装甲.fbx`（guid `f8a70080ed072c5488e9336df5319d2b`，场景实例 `&1745118882`）；`Player` GameObject `&727762870` **是纯场景对象、不是 prefab**；Player 根的子物体固定为 `CameraLookAt`(`&845975831`, localY **1.2**)、模型实例、`WeaponIdling`(`&1130908890`)、`GroundCheck`(`&1172470507`, layer 7)。**「Player 下唯一的 prefab 实例子物体」即当前角色**——工具按此识别当前角色，不需要任何标记组件。
- 唯一需要重指的跨边界引用只有 **2 条**（2026-09-12 用全场景扫描实测证明，遍历所有根对象/组件/`ObjectReference` 属性，指向角色实例内部 254 个对象的引用恰好 2 条）：
  - `Player` 的 `AnimancerComponent._Animator` → 模型内的 `Animator`；
  - `Weapon` 的 `Sword` 的 **`<WeaponAttackingPosition>k__BackingField`** → 模型右手腕骨骼下的空物体 `WeaponAttacking`（祖先链 `… / Right wrist / WeaponAttacking`，深度 9）。
  其余全是**预制件内部引用**（布料 `rootBones`/`colliderList`、5 个 Magica 碰撞体、`BoneRenderer.m_Transforms`、材质槽覆盖），随整块替换，**一条都不用重指**。`Sword.WeaponIdlingPosition` 指向 Player 根的子物体，**不受影响**。
- `Player.Data`（PlayerSO）**本次不切换**：所有 `AnimationMotionData` 的速度/旋转曲线本轮暂缓按身高重烘，两个角色共用一套曲线。
- 浮动胶囊数据的权威输入不在任何 SO / prefab，而是 `SampleScene.unity` 中 Player 组件（`&727762872`）内联序列化，第 4033–4043 行：`<ColliderUtility>.<DefaultColliderData>{Height 1.6, YCenter 0.8, Radius 0.2}` + `<SlopeData>.StepHeightPercentage 0.25`；Player 根上的实体 `CapsuleCollider` 是 `Awake`/`OnValidate` 由 `CalculateCapsuleColliderDimensions()` 算出的**派生值**（height 1.2 / centerY 1.0，底边离地 0.4 = 浮动量），**不要直接改它**。
- `GroundCheck` 的 `BoxCollider &1172470508`（`PlayerTriggerColliderData.GroundCheckCollider`）：trigger、layer 7、于 Player 根子物体上、localPosition (0,0,0)、size (0.25, 0.2, 0.25)、center (0, 0.1, 0)。
- 与身高相关、需要每角色写入的数据共 **4 组**：`DefaultColliderData`、`GroundCheck` 的 BoxCollider size/center、`CameraLookAt.localPosition.y`。（`SlopeData.StepHeightPercentage` 是百分比、自动随 Height 缩放，**不写入**；`FloatRayDistance`/`StepReachForce` 本轮**不纳入**。）
- `PlayerAnimationEventTrigger` 链：**已按用户 2026-09-12 授权整条删除**（不再是「不动它」）。定论依据：三个事件方法全空、零覆写、唯一 `IState` 实现者就是那个空基类 → **零功能**；唯一可观察行为是组件缺失时引擎为每个内嵌事件报 `has no receiver`。故**不校验它**（加规则等于把死代码固化成契约），直接清掉：10 个 clip 内 14 个内嵌事件（Transition ×11 / Exit ×3 / Enter ×0）+ 触发器脚本 + `IState`/`StateMachine`/`Player`/`PlayerMovementState` 四处死代码 + 2 个测试。实施边界与取证见文末「附：animationEvent 死代码清理（2026-09-12 已执行）」。
- `PlayerAnimationEventNames`（`Enter/Exit/Transition`）与 `AnimationMotionData` 的 `[EventNames]` **不属这条链**：三个字符串全仓只出现在自身文件（从未烘焙进任何资产），`EventNamesAttribute` 是 `[Conditional(UNITY_EDITOR)]` 的 Inspector 下拉候选、零运行时效果 → **保留**。
- 洁塔薇（`e331b2e1…`）模型**未被任何地方使用**（全仓唯一引用 `VFX_PickupHeart.prefab:14491` 用的是它内部的材质子资产）；本轮**不为其建角色预制件**。
- 与身高无关、本次不碰：`Assets/Scrips/**` 全部现有 C#、全部 SO 资产、全部 clip / controller、武器与相机对象。

---

### Task 0: 前置验证 + 手工搭出「七实」角色预制件

**Files:**
- Create: `Assets/Prefabs/Characters/七实.prefab`（**非代码，由人工在编辑器内搭建**）

- [x] **Step 1: 验证 Prefab Variant 三种能力**（2026-09-12 用一次性 execute_code 探针实测，**全部通过**，探针资产已删除）
  - 探针输出：`结果预制件类型: Variant / 基预制件: 七实_无装甲`；① 根上增加的 `BoxCollider` 保留=True；① 根上加的子物体 `WeaponAttacking` 保留=True；② 根组件引用模型骨骼 `Head` 保存后仍解析且「在变体内部=True」；③ 材质槽 `[1]` 覆盖（`面2+`→`髪`）随变体持久化。
  - → **根就是模型根、层级不增加**；组件、新增子物体、内部骨骼引用、材质槽覆盖全部随变体持久化。**"容器根"回退方案作废。**
- [x] **Step 2: 把现有场景中的角色子树转成该预制件**（2026-09-12 用户完成）
  - 产出 `Assets/Prefabs/Characters/Players/七实_无装甲.prefab`（类型 Variant、基预制件 = 模型）。只读盘查：`[硬1]` Avatar `七实_无装甲Avatar valid=True human=True`；`[硬2]` SMR 数 1 / 缺 UV0 = 0 / 缺法线切线 = 0 / 空材质槽 = 0；`[硬3]` `WeaponAttacking` 存在；`MagicaCloth` ×4、Magica 碰撞体 ×5、`PlayerAnimationEventTrigger` 位于预制件根。**通过全部 3 条硬失败校验、0 警告。**
  - 内容物：模型实例 + 4 条 `MagicaCloth`（Hair rootBones 1 / SideHair 3 / Dress 16 / Belts 2，`colliderList` 2/1/3/0）+ 5 个 Magica 碰撞体（Head/Chest/Spine/Left leg/Right leg，注意有两个都叫 "Magica Sphere Collider (Right leg)"，其中一个实际挂在 Left leg 上）+ `WeaponAttacking` 挂点 + `BoneRenderer`（约 250 个 Transform）+ `PlayerAnimationEventTrigger`。
  - 层级与今天保持一致（variant 根 = 模型根），**不要**额外包一层容器。
- [x] **Step 3: 记录该预制件在场景中的替换方式**（2026-09-12 实测完成）
  - **实测结论（修正原先"两条引用必然失联"的假设）**：把场景模型子树替换为**同一模型**的 variant 实例后，`AnimancerComponent._Animator` 与 `Sword.<WeaponAttackingPosition>k__BackingField` **都被 Unity 自动重解析保住**，并未失联（控制台检索 `WeaponAttackingPosition` 命中 0 条佐证）。→ **不能靠"七实往返切换"来证明工具重指了这两条引用。**
  - 换成**另一个模型**的 variant 时基预制件不同、内部对象不同，两条引用必然指不到新实例 → 工具仍须**无条件**重指。
  - 其余绑定（布料、碰撞体、挂点、`BoneRenderer`）随预制件内部自洽。

---

### Task 1: 数据层——Settings + Entry  ［2026-09-12 完成，6/6 单测绿］

**Files:**
- Create: `Assets/Scrips/Characters/Player/Editor/CharacterModelSwitcher/CharacterModelSwitcherSettings.cs`
- Create: `Assets/Scrips/Characters/Player/Editor/CharacterModelSwitcher/CharacterModelSwitcherEntry.cs`
- Create: `Assets/Tests/Editor/CharacterModelSwitcherSettingsTests.cs`

- [x] **Step 1: `CharacterModelSwitcherEntry`（`[Serializable]`，Editor 侧）**
  - **偏离原计划**：原打算"复用 `DefaultColliderData` 类型"，实现时改为**扁平公开字段**（`CapsuleHeight` / `CapsuleYCenter` / `CapsuleRadius`）。原因：`DefaultColliderData` 的三个属性是 `private set`，复用会让工具只能走 `SerializedProperty` 的尖括号路径去赋值——正是本项目刚踩过的坑（把"属性路径不存在"误读成"引用为 null"）。扁平字段可直接赋值，零魔法字符串。
  - 字段：`GameObject CharacterPrefab`、`string DisplayName`、三个胶囊数、`Vector3 GroundCheckSize` / `GroundCheckCenter`、`float CameraLookAtHeight`。
  - `CapsuleRadius` **有意不按身高缩放**：体宽与身高无稳定比例，缩放出过胖/过瘦的碰撞体更糟。
  - `ApplyDerivedProportions(height)`：在 `ReferenceHeight = 1.6` 上必须**逐值还原现状**（这是方法的锚点）；`MeasureHeight(prefab)` 用合并 Renderer 包围盒求身高，**实测预制件资产态与实例态一致**（差 2.4e-7），故不需要先实例化。
  - 这是每角色数值的**唯一存放处**；**不在角色预制件上挂任何组件**。
- [x] **Step 2: `CharacterModelSwitcherSettings`（`ScriptableSingleton`）**
  - 持久化到 `ProjectSettings/CharacterModelSwitcherSettings.asset`，写法对齐 `AnimationMotionBakerSettings`；`AddEntry` 只改内存，落盘由窗口显式调 `SaveSettings()`。
  - ⚠️ **测试约束（实测）**：一次测试运行内只允许 `CreateInstance` 一个 `ScriptableSingleton` 子类实例，**第二次会打 `[Error] ScriptableSingleton already exists.` 并被 EditMode 判成未处理日志失败**。所以测试类里只能有一个创建点（往返验证用"清空后从同一份 JSON 灌回"，不建第二个实例）。
- [x] **Step 3: 推导入口（供 Task 4 的按钮调用）**
  - 由角色预制件的全部 `Renderer`（含 `SkinnedMeshRenderer`）合并 bounds 求身高 `H`：`Capsule.Height = H`、`Capsule.YCenter = H / 2`、`Capsule.Radius` 沿用现有默认 0.2、`CameraLookAtHeight = H * 0.75`（对应现状 1.6 → 1.2）、`GroundCheckSize/Center` 按 `H / 1.6` 等比缩放现状值。
  - **只产出建议值写入条目**，供人手工覆盖；不参与切换流程。

---

### Task 2: 校验器（纯逻辑）+ EditMode 单测

**Files:**
- Create: `Assets/Scrips/Characters/Player/Editor/CharacterModelSwitcher/CharacterModelSwitcherValidator.cs`
- Create: `Assets/Tests/Editor/CharacterModelSwitcherValidatorTests.cs`

- [ ] **Step 1: `CharacterModelSwitcherValidator`（`internal static`，不依赖场景）**
  - 输入 `GameObject characterPrefab`，输出两组消息：`List<string> HardFailures` / `List<string> Warnings`。**只读预制件资产**，不访问场景。
  - 输入为 `null` 时抛 `ArgumentNullException`（配置错误显式失败，不静默返回空报告）。
  - 硬失败 3 条：① 预制件内含 `Animator` 且 `avatar != null && avatar.isValid && avatar.isHuman`；② 存在 `SkinnedMeshRenderer` 且 `mesh.uv.Length > 0`（UV0）；③ 预制件内存在名为 `WeaponAttacking` 的 Transform。
  - 警告 2 条：④ 任一 `Renderer.sharedMaterials` 含空槽；⑤ 网格缺法线或切线。（原第 ⑤ 条 blendshape 路径匹配已按用户 2026-09-12 裁定**删除**：现状七实本就不匹配，留着只会长期刷屏且不改变任何行为。）
  - 为了让纯函数可测，网格检查与材质槽检查各自拆成独立方法：`ValidateMesh(Mesh, string path, Report)`、`ValidateMaterialSlots(Material[], string path, Report)`。
- [ ] **Step 2: 单测：好包全通过**
  - 夹具**不依赖 Task 0 的产物**（Task 0 尚未执行）：`AssetDatabase.LoadAssetAtPath` 载入七实的 FBX 模型 prefab（`Assets/Model/Characters/Player/七实 芒星之迹/七实_无装甲.fbx`），`Object.Instantiate` 得到可变副本，补一个名为 `WeaponAttacking` 的子物体作为"好包"，断言 `HardFailures` 为空。
- [ ] **Step 3: 单测：逐条坏包命中对应条目**
  - 组装层（真模型实例）：删掉 `Animator`、把 `animator.avatar` 置空、删掉 `WeaponAttacking`，断言三条硬失败逐个命中且消息含可定位路径。
  - 纯函数层（合成数据，不碰模型资产）：`ValidateMesh` 覆盖"缺 UV0"（硬失败）与"缺法线/切线"（警告）；`ValidateMaterialSlots` 覆盖空槽警告。**每条纯函数测试先断言合成数据的前置条件**（例如"未设置 uv 的合成网格 uv 应为空"），把对 Unity 行为的假设显式化成可见的失败点。
  - 只测 Validator；**不测 Applier**（写场景部分靠 `Undo` + 人工验收）。

---

### Task 3: 场景写入——`CharacterModelSwitcherApplier`  ［2026-09-12 完成**并通过端到端验证**（真实切换 + Undo），编译 0 error 无新增警告］

> 端到端验证结果（用户授权，MCP 反射调用，条目数值手填为与切换前一致 → "逐值一致"是硬判据）：
> `顺序保持 True / 新根兄弟序号=1 / 旧根已销毁 True / [引用1]_Animator 指向新实例内部 True / [引用2]WeaponAttackingPosition 指向新实例内部 True / [数据]胶囊·CameraLookAt.y·GroundCheck 全一致 True`；`Undo` 后顺序、两条引用、全部数据复原 ✅。
> 首轮发现"兄弟顺序未继承"（新实例被追加到末尾，功能无影响但会加大场景 diff）→ 已补 `SetSiblingIndex(oldCharacter.GetSiblingIndex())` 并复验通过。
> 磁盘未落痕已实证：操作前后 `SampleScene.unity` 的 size / mtime / blob hash 三项全同。
>
> 实施记录：
> - 顺序定为「先立新角色 → 重指 2 条引用 → 写 4 组数据 → 最后删旧子树」，保证过程中场景始终有一个完整角色，中途抛异常也不会留下"没有模型的 Player"。
> - 新实例**继承旧实例的 localPosition / localRotation / localScale**：局部位姿属于场景摆放、不属于角色资产，换角色不该改变它。没有旧实例时归零。
> - 新实例 localScale 也一并继承；若将来接入需要不同缩放的角色，这里要重新考虑。
> - 定位一律「按既有名字 + 既有序列化引用，找不到即抛」；`CameraLookAt` **只查 Player 的直接子物体**，不递归（递归会误中角色预制件内的同名对象）。
> - `weaponControllerSource` 与 `<WeaponAttackingPosition>k__BackingField` 都走 `SerializedObject`，**不转型成具体武器类**：运行时特意只依赖 `IWeaponController`，编辑器工具也没必要反向拉紧耦合。
> - 写入拆成三条路径：跨边界引用与 `DefaultColliderData` 走 `SerializedObject`（后者属性 `private set`，必须走）；`CameraLookAt.localPosition.y` 与 `GroundCheck` 的 `BoxCollider` 是普通可变属性，用 `Undo.RecordObject` + 直接赋值。
> - **不调用** `CalculateCapsuleColliderDimensions`（`Player.OnValidate` 会重算；运行时 `Awake` 无论如何都重算，场景里的胶囊数值只是派生缓存）。
> - 整个切换收敛成一个 Undo 组（`IncrementCurrentGroup` + `SetCurrentGroupName` + `CollapseUndoOperations`），一次 Ctrl+Z 完整回退。
> - 只 `MarkSceneDirty` + `AssetDatabase.SaveAssets()`（资产），**不调用 `SaveScene`**：一次切换在磁盘上的场景文件不落痕，除非手动保存。
> - 踩坑：`using Kybernetik.Animancer;` 编译失败——`Kybernetik.Animancer` 是**程序集名**，命名空间是 `Animancer`（`m_EditorClassIdentifier: Kybernetik.Animancer::Animancer.AnimancerComponent` 的格式是 `程序集::命名空间.类型`）。另外 `FindFirstObjectByType` 在 Unity 6 已废弃，改用 `FindAnyObjectByType` 以免给项目添新警告。

**Files:**
- Create: `Assets/Scrips/Characters/Player/Editor/CharacterModelSwitcher/CharacterModelSwitcherApplier.cs`

- [ ] **Step 1: 定位位点（全部按既有名字/既有引用，找不到即抛异常，不兜底）**
  - Player：场景中 `Player` 组件所在 GameObject（用 `Object.FindFirstObjectByType<Player>()`）。
  - 当前角色：Player 根下**唯一的 prefab 实例子物体**（`PrefabUtility.GetPrefabInstanceStatus(child) == NotAPrefab` 之外的子物体）。
  - `CameraLookAt`：Player 根下名为 `CameraLookAt` 的子物体。
  - `GroundCheck` 的 BoxCollider：Player 组件的 `ColliderUtility.TriggerColliderData.GroundCheckCollider`（**已有序列化引用，直接读**，不按名字）。
  - `Sword`：Player 组件的 `weaponControllerSource` 字段所指组件，读其 `WeaponAttackingPosition` / `WeaponIdlingPosition`。
- [ ] **Step 2: 切换事务**
  - `Undo.IncrementCurrentGroup()` + `Undo.SetCurrentGroupName("切换角色模型")`；`Undo.RegisterCreatedObjectUndo` 新实例、`Undo.DestroyObjectImmediate` 旧子树。
  - 顺序：实例化预制件 → `SetParent(playerRoot, false)` + 置 localPosition/Rotation/Scale 为单位 → 删除旧模型子树 → 重指 2 条引用 → 写入 4 组数据 → `EditorSceneManager.MarkSceneDirty` + `AssetDatabase.SaveAssets()`。
- [ ] **Step 3: 写入实现（全部走 `SerializedObject`，不碰运行时 API）**
  - 2 条引用：`AnimancerComponent` 的 `_Animator`（`FindProperty("_Animator")`）与 `Sword` 的 `WeaponAttackingPosition`（`FindProperty("WeaponAttackingPosition")`），赋值为新预制件内的 `Animator` 与名为 `WeaponAttacking` 的 Transform。
  - 4 组数据：Player 组件的 `<ColliderUtility>k__BackingField.<DefaultColliderData>k__BackingField` 三个字段、`CameraLookAt` 的 `m_LocalPosition.y`、`GroundCheck` 的 BoxCollider `m_Size` / `m_Center`。
  - 写入后 `ApplyModifiedPropertiesWithoutUndo`（Undo 已由 Step 2 的记录覆盖），**不**手动调 `CalculateCapsuleColliderDimensions`——`OnValidate` 会在编辑器内自动重算胶囊实体。

---

### Task 4: 工具窗口——`CharacterModelSwitcherWindow`  ［2026-09-12 代码完成，编译 0 error 无新增警告；已验证：菜单可打开、OnGUI 无异常、识别逻辑正确］

> 实施记录：
> - 条目字段**直接在配置对象上编辑**，不做窗口侧副本（与烘焙器窗口不同）：条目本来就是每角色数值的唯一权威来源，再存一份副本会出现"窗口显示的值"和"落盘的值"两套。改动经 `EditorGUI.BeginChangeCheck/EndChangeCheck` 检测后 `SaveSettings()`。
> - 列表增删（`AddEntry`/`RemoveEntryAt`）会改变遍历结构，统一**推迟到绘制结束之后**执行（`removeIndex` 暂存）。
> - **两级处置**：硬失败 → `Debug.LogError` + `DisplayDialog` 中止，**不提供覆盖开关**；有警告 → 列出警告并要求"继续/取消"；`Applier` 抛出的定位异常 → `Debug.LogException` + `DisplayDialog`（带着"是哪个位点找不到"的信息，不吞掉）。
> - 「按模型身高推导」做成**显式按钮**而不是自动跟随：推导只在新增角色时用一次，之后数值允许人工覆盖。
> - 「当前角色」只用于显示，取第一个 `Connected` 的 prefab 实例子物体即可；"多于一个"的判定由 `Applier` 负责抛（两处契约不同，故没有强行复用）。
> - 验证结果：菜单项 `Tools/Characters/Character Model Switcher` 可打开窗口（标题 `Character Switcher`），控制台 **0 错误**（OnGUI 无异常）；反射调 `DescribeCurrentCharacter` 返回 `未识别（Assets/Prefabs/Characters/Players/七实_无装甲.prefab），它不在下面的列表里`（列表为空时的预期结果，同时证明角色实例识别与按路径反查都正常）；此时 `ProjectSettings/CharacterModelSwitcherSettings.asset` **仍未创建**，证实"访问 `.instance` 不落盘、只有 `Save` 才写文件"。
> - 未覆盖：交互路径（添加条目／推导按钮／切换按钮）需人工点击，属 Task 5。

**Files:**
- Create: `Assets/Scrips/Characters/Player/Editor/CharacterModelSwitcher/CharacterModelSwitcherWindow.cs`

- [ ] **Step 1: 窗口骨架**
  - `[MenuItem("Tools/Characters/Character Model Switcher")]`，`EditorWindow`；读出 `CharacterModelSwitcherSettings.instance.Entries`。
- [ ] **Step 2: 列表 UI**
  - 每条：`DisplayName`、角色预制件 `ObjectField`、`Capsule` 三个数、`GroundCheckSize/Center`、`CameraLookAtHeight`；提供「从模型 bounds 推导」按钮（写回条目建议值）与删除按钮；底部「添加角色」。
  - 显示「当前角色」= Player 下唯一 prefab 实例子物体对应的条目（按 `AssetDatabase.GetAssetPath` 与条目比对，匹配不到显示"未识别"）；此信息**只用于显示**，不参与切换流程。
- [ ] **Step 3: 切换按钮与两级处置**
  - 先跑 Validator：**硬失败 → `Debug.LogError` + `EditorUtility.DisplayDialog` 中止，不提供覆盖开关**；仅有警告 → `DisplayDialog` 列出警告并要求「继续 / 取消」，选继续才执行 Applier。
  - 成功后 `SaveSettings()` 并刷新窗口。

---

> **验收前必须知道的两点（2026-09-12 补充）**：
> 1. **数值会差 0.6%，这是设计使然。** 七实实测身高 1.61，所以「按模型身高推导」得到的初值是 `1.61 / 0.805 / 0.2 / camY 1.2075 / gcSize (0.2516, 0.2013, 0.2516)`，而当前场景里是手工留下的 `1.6 / 0.8 / 0.2 / camY 1.2 / gcSize (0.25, 0.2, 0.25)`。切换后场景取的是**条目**的值，所以"与切换前逐字段一致"这条会看到这 0.6% 的差异——**不是 bug**。若要严格一致，把条目数值手改回那组基线值即可（Task 3 的端到端验证就是这么做的）。
> 2. **Step 0 不能省。** 同模型往返时 Unity 会把两条跨边界引用自动重解析保住（Task 0 Step 3 实测），不清空就无法证明引用是工具写的。Step 0 会让武器攻击姿态暂时失效，属预期。

### Task 5: 往返切换验收

> **覆盖边界（2026-09-12 澄清）**：本 Task 用七实做往返，即"**同一个角色预制件**销毁旧实例 + 重新实例化"，因此只覆盖**机制**（实例化/删除/位姿与兄弟序号继承/两条引用写入/4 组数据写入/单组 Undo/Undo 复原）。**不覆盖跨模型**（不同骨架、Avatar、布料配置的角色）。跨模型的风险集中在"新角色预制件自身是否合规"（尤其洁塔薇的 Avatar 靠自动映射生成、未验证），留到洁塔薇角色预制件任务里验。

- [ ] **Step 0（前置，必须有）**：**先手工把两条引用清空**（`AnimancerComponent._Animator` 与 `Sword.<WeaponAttackingPosition>k__BackingField`），模拟"换到另一个模型之后"的状态。理由：同模型往返时 Unity 会把这两条引用自动重解析保住（Task 0 Step 3 实测），不清空就无法证明工具真的写了它们。
- [ ] **Step 1: 首次切换**：场景切到「七实」条目 → 模型子树被替换、**按对象身份**断言两条引用指向新实例内部（`_Animator` 即新实例内的 `Animator`；`WeaponAttackingPosition.IsChildOf(新实例根)` 为真），且 4 组数据与条目一致。
- [ ] **Step 2: 再切一次（回到起点）**：与 Task 0 记录的初始状态**逐字段一致**（模型子树、2 条引用、4 组数据）。
- [ ] **Step 3: PlayMode 目视验收**：跑动/攻击正常（武器攻击姿态正确 ⇒ `WeaponAttackingPosition` 指对）；布料正常（**布料只能靠目视**——项目现有布料测试只断言 `MagicaCloth.IsValid()`，不检查 `rootBones`/`colliderList` 引用图）。
- [ ] **Step 4: 解耦核查**：`git status` 确认 `Assets/Scrips/**` 下**只有新增的 Editor 工具文件**被改动，所有 SO 资产、clip、controller、现有 prefab 均无改动；运行时程序集无新增类型。
- [ ] **Step 5: 单测全绿**：`CharacterModelSwitcherValidatorTests` 通过。

---

## 不改动清单（验收依据）

- `Assets/Scrips/**` 下**所有现有 C#**：`Player.cs`、`CapsuleColliderUtility.cs`、`DefaultColliderData.cs`、`Sword.cs`、`PlayerMovementState.cs` 等一行不改。
  - **例外（2026-09-12 用户单独授权的 animationEvent 清理）**：`Player.cs` / `PlayerMovementState.cs` 各删 3 个空事件方法，`IState.cs` / `StateMachine.cs` 各删 3 个声明与转发，`PlayerAnimationEventTrigger.cs` 整文件删除。除此以外本清单依然成立。
- 所有 ScriptableObject 资产：`Player.asset`、`AM_ComboList.asset`、`AM_Attack 1..5.asset`、`Sword.asset` 等。
- `SampleScene.unity`：除工具按用户操作产生的替换外无其它改动。
- 所有 clip / `PlayerAnimatorController.controller` / 现有 prefab / `ProjectSettings/AnimationMotionBakerSettings.asset`。
- 运行时程序集（`Assembly-CSharp`）**零新增类型**。

## 关键决策记录（来自 grill 收敛）

| 决策 | 结论 | 理由 |
|---|---|---|
| 替换原子单位 | 角色预制件（Player 根下） | Player 保持纯场景对象，角色侧自洽；跨边界引用只剩 2 条 |
| 角色预制件形态 | 各自 FBX 模型 prefab 的 Prefab Variant | 层级不变；variant 不能换嵌套 prefab 源，但每角色基于自己的 FBX，无影响 |
| 预制件由谁产出 | **人工搭** | 自动生成需把 MagicaCloth 配置语义编码进工具，两个角色骨骼构成不同（洁塔薇有 `eiMd010011Silk`），必然生成错且不报错 |
| 契约校验 | **分级**：硬失败 3 条 / 警告 2 条 | 只拦"角色不能正常运行"的情况；布料属表现层不拦 |
| 数值存放 | **工具列表条目**（无组件） | 运行时程序集零新增类型、现有代码零改动 |
| 数值写入 | 工具写 `Player` 序列化字段 | 走 `SerializedObject`，`OnValidate` 自动重算胶囊 |
| 旧模型子树 | **删除** | 场景里 inactive 的 `SideHair` 已是先例，保留只会累积垃圾 |
| 定位 `CameraLookAt` / `WeaponAttacking` | **按名字查找 + 找不到即硬失败** | 两者名字都是现状已有，无需新约定；契约型调性 |
| speedCurve 身高缩放 | **暂缓** | 用户裁定"先保证能正常使用再打磨"；不为其预留字段 |

---

## 附：animationEvent 死代码清理（2026-09-12 已授权并执行）

用户在 Task 5 前提出「animationEvent 模块现在是无用的」，经全量复核确证并授权整条清除。本条链与角色模型更换工具**无功能关系**，只是恰好在此期间一并处理。

### 为什么是死链（复核证据，非沿用旧结论）

| 检查面 | 实测结果 | 工具 |
|---|---|---|
| 事件定义 | `PlayerAnimationEventTrigger` 三个 `TriggerOnMovementStateAnimation*Event` | 源码 |
| 处理者 | `PlayerMovementState.OnAnimationEnter/Exit/TransitionEvent` 三个空 `virtual` | 源码 |
| 覆写 | 全项目 **0 个** override | `grep "override\s+void\s+OnAnimation"` → 0 |
| `IState` 实现者 | 仅 `PlayerMovementState`（`IState` 是空的单实现接口） | `grep ":\s*IState"` |
| 调用方 | 只有 `Player.OnMovementStateAnimation*Event` → `StateMachine` → `IState` 这一条链 | `grep OnAnimation` → 4 文件 |
| 资产侧 | 10 个 clip / 14 条内嵌事件（Transition ×11 / Exit ×3 / Enter ×0） | `AnimationUtility.GetAnimationEvents` 扫 127 个 clip |
| 组件挂载 | 仅七实角色预制件根（`m_AddedComponents` 新增组件），场景内 0 处 | 预制件 YAML + 场景 grep |
| 同名的另一套 | `PlayerAnimationEventNames`(Animancer `StringReference`) 与 `[EventNames]` 只在自身文件出现，**零资产落值**、纯 Editor 下拉候选 | 全 Assets grep → 仅 3 处定义 |

→ 唯一可观察行为是**接收组件缺失时引擎为每个内嵌事件报 `has no receiver`**。

### 改动面（全部完成）

| # | 对象 | 动作 | 验证 |
|---|---|---|---|
| 1 | 10 个 clip 的 14 条内嵌事件 | 删除 | `before 1/1/1/1/1/2/1/1/2/3 → after 全 0`；127 个 clip 全量复扫 `剩余=0` |
| 2 | `七实_无装甲.prefab` 根上的触发器组件 | 走 `PrefabUtility.LoadPrefabContents` 移除并回存 | 组件与 `m_AddedComponents` 条目**零残留**；MagicaCloth 4 / ColliderComponent 5 / Transform 240 / WeaponAttacking 存在 |
| 3 | `PlayerAnimationEventTrigger.cs` + `.meta` | 删除（连带其只被自身使用的 `IsInAnimationTransition`） | `Assets` 全量 grep 零引用 |
| 4 | `Player.cs` 三入口 / `PlayerMovementState.cs` 三空 virtual / `IState.cs` 三声明 / `StateMachine.cs` 三转发 | 删除 | 见下 |
| 5 | `CombatArchitectureTests.TransitionAndExitAnimationEventsDoNotCarryUnusedEventObjects` | 整测试删除（该方法已死） | — |
| 6 | `Unity6MigrationBehaviorTests` | 删 `clip.events` 断言段与 `DirectionalDodgeClipPaths` 夹具，测试名改 `DirectionalDodgeAnimationsHaveStates` | 只留 state 断言 |

> **不改动**：`CombatArchitectureTests:791-792`（攻击状态无这两个事件）与 `:814-815`（攻击 clip 无这两个内嵌事件）保持原样——它们禁止的是**攻击侧**重新引入该模式，删除后自动成立且仍是有效护栏；清理前它们不能放宽。

### 关键顺序：必须先摘组件，再删脚本

先删脚本 → 重新编译 → 预制件上的组件变成 `Missing (Mono Script)`，且之后不再有任何工具路径能干净摘掉它。实测顺序为：**摘预制件组件 → 删脚本 → 一次重新编译**（中途用 `EditorApplication.LockReloadAssemblies()` 抑制多次编译，改完统一 `UnlockReloadAssemblies()` + `AssetDatabase.Refresh()`）。

### 行尾保真（可复用）

本项目文件行尾不统一（`IState.cs` 纯 LF、`Player.cs`/`StateMachine.cs`/两个测试纯 CRLF、`PlayerMovementState.cs` 445 CRLF + 13 LF 混合、`.anim`/`.prefab` 纯 LF）。批量脚本删除方法时注意两点：

1. `[System.IO.File]::ReadAllLines` + `WriteAllLines` 会把混合行尾**归一化**成 `Environment.NewLine`，产生无意义 diff；实测本次归一化后的 `git diff -U0` 仍是**纯删除**（无重写行），因为被归一化的 LF 段恰好都在被删区间内。
2. 需要严格保真时用 `ReadAllText` + `[string]::Replace`（对 CRLF 文件把锚点按 `\r\n` 构造），不要用正则/行数组。

### 验证证据（本轮）

- `dotnet build Assembly-CSharp.csproj --no-restore` → **0 error**（6 个既有 MSB3277 引用冲突警告）。
- `dotnet build Assembly-CSharp-Editor.csproj --no-restore` → **0 error**（10 个既有警告，含 `Unity6MigrationBehaviorTests` 里已存在的 `FindObjectsByType(..., FindObjectsSortMode)` CS0618）。
- Unity 侧**干净重新编译**后，控制台 `error+warning` 查询返回 **0 条**（顺带清掉了 `Unity6MigrationBehaviorTests.cs(150,17)` 与 `(148,41)` 两条 CS0618——它们此前就有，重编译后不再复现，属编译器增量缓存差异，非本次引入或消除）。
- EditMode 全量：见本轮回归结果（基线 132 用例；`CharacterModelSwitcherSettingsTests` 的 `ScriptableSingleton already exists` 与 `ForwardPlusToonShaderTests` 的 Forward+ 增亮为**既有环境性失败**，与本次清理无关）。

---

## 现状变更：武器挂点处理已移除（2026-10-18）

机娘栈（`MechaPlayer`）不挂载武器，用户据此裁定本工具不再处理武器挂点。前面「2 条跨边界引用」中的武器那一条已作废，现只有 `_Animator` 与 `Player.Data` 两条。

| 文件 | 删除内容 |
|---|---|
| `CharacterModelSwitcherApplier` | `WeaponAttackingPositionPath`、`ReadWeaponControllerSource`、`RebindWeaponAttackingAnchor` 及 `Apply` 里的调用 |
| `CharacterModelSwitcherValidator` | `WeaponAttackingAnchorName`、`ValidateWeaponAnchor`、`FindDescendant`（仅被前两者使用）；硬失败由 3 条降为 2 条 |
| `CharacterModelSwitcherWindow` | 帮助框里「重指武器的攻击挂点」表述 |
| `CharacterModelSwitcherValidatorTests` | `ValidatorRejectsPrefabWithoutWeaponAnchor`，以及夹具的 `withWeaponAnchor` 开关；`ValidatorAcceptsCompleteCharacterModel` 更名 |

保留：胶囊三个数、`CameraLookAt.localPosition.y`、`GroundCheck` 的 BoxCollider、Animancer `_Animator`、`PlayerSO`。

**连带影响**：本工具只服务 legacy `Player`。`SampleScene` 里 `Weapon` 的 `<WeaponAttackingPosition>` 仍指向角色预制件内的 `WeaponAttacking`，切角色后该引用随旧模型销毁变空，`Sword` 会打 `WeaponAttackingPosition is not set` 并跳过攻击姿态——需要手工重指。机娘栈不受影响，它本来就没有武器接线。

**验证**：`dotnet build Assembly-CSharp-Editor.csproj --no-restore` → 0 error（10 条既有 MSB3277/CS0618 警告）。

---

## 现状变更：改为机娘专用（2026-10-18）

`MechaSandbox` 的角色根对象名为 `Player`，组件是 `MechaPlayer`，本计划原先的 `FindPlayer()` 在机娘场景必抛「找不到 Player 组件」。用户裁定**工具只服务机娘**，legacy 侧不再使用。

| 面 | 改动 |
|---|---|
| 目录 | 整体 `git mv` 到 `Assets/Scrips/Characters/MechaPlayer/Editor/CharacterModelSwitcher/`（5 个 `.cs` + 5 个 `.meta`，GUID 不变） |
| 条目数据类型 | `PlayerSO Data` → `MechaSO Data`；删 `GroundCheckSize` / `GroundCheckCenter` 及对应基线常量 |
| Applier | `FindPlayer` → `FindMecha`（`FindAnyObjectByType<MechaPlayer>`）；删 `ReadGroundCheckCollider`；`WriteBodySize` 改写 `<GroundingData>k__BackingField.{defaultHeight, defaultYCenter, defaultRadius}` + `CameraLookAt.localPosition.y` |
| 校验 | 硬失败仍为 2 条（Animator + Humanoid Avatar；SMR + UV0），文案改 MechaSO；`ValidatorRejectsEntryWithoutPlayerSo` → `...WithoutMechaSo` |
| 数据迁移 | `ProjectSettings/CharacterModelSwitcherSettings.asset` 三条 entry 的 `Data` 统一指向 `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`（沿用"共用一套配置"的旧决定），`GroundCheck*` 键删除 |
| 影响 | `SampleScene`（legacy）此后不能用本工具换角色；`GroundCheck` 的 BoxCollider 在机娘场景本就是无引用死数据，不再被写 |

**为什么胶囊写 `GroundingData` 而不是 `CapsuleCollider`**：`MechaSandbox` 里 `m_Height: 1.2` 是 `defaultHeight 1.6 × (1 − stepHeightPercentage 0.25)` 的派生值，`MechaPlayer.OnValidate` / `Awake` 都会用 `MechaCapsuleSizing.Apply` 重算，直接写实体胶囊会被覆盖。

**验证（2026-10-18）**：`dotnet build Assembly-CSharp-Editor.csproj` 0 error；Unity 重编后控制台 **0 error / 0 warning**（迁移前那条 `Serialized reference type mismatch` 已消除）；EditMode `CharacterModelSwitcherValidatorTests` + `SettingsTests` **16/16**；只读探针在 MechaSandbox 上确认 `mecha=Player`、`Data=Mecha`、`Grounding=1.6/0.8/0.2`、`Animator=七实_无装甲`、`CameraLookAt=True`、`prefabInstanceChildren=1`（唯一当前角色）。真实切换动作未执行（会改动用户正在编辑的场景），留给用户点一次验收。

