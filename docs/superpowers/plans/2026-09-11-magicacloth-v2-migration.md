# MagicaCloth v1 → v2 迁移实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把项目布料系统从 MagicaCloth 1.12.13（Assets 插件）整体迁移到 MagicaCloth 2（UPM 包）：删除 v1 插件，SampleScene 中 4 条布料 + 5 个碰撞体用 v2 组件重建并调出等效手感，测试改用 v2 API，EditMode / PlayMode 验证全绿，提交为独立 commit 便于回滚。

**Architecture:** v2 与 v1 的数据/组件体系完全不兼容（官方确认无转换工具），迁移本质是「删除 v1 → 重建 v2」。代码层只有 `Unity6MigrationBehaviorTests.cs` 一个文件受影响；场景层 9 处组件重建；模型、骨骼层级、蒙皮、动画零改动。全局管理器从 v1 的 MonoBehaviour 单例（`MagicaPhysicsManager`）变为 v2 静态类（`MagicaManager`），测试中 v1 专有的 EntityId 网格管理断言整体删除。

**Tech Stack:** Unity 6000.5.3f1（URP 17.5.0）、MagicaCloth2（Asset Store 付费 UPM 包）、Burst 1.8.29、Collections 6.5.0、NUnit EditMode 测试（`Unity6Migration` 类目）、`dotnet build Assembly-CSharp.csproj --no-restore` 编译检查。

**前置事实（已核查，勿改动）：**
- v1.12.13 使用范围：SampleScene.unity 挂载 4 个 `MagicaBoneCloth`（Hair、SideHair、Dress、Belts）+ 5 个碰撞体（`MagicaSphereCollider`：Chest、Head、Right leg×2；`MagicaCapsuleCollider`：Spine）。游戏逻辑代码（`Assets/Scrips`）零引用；唯一代码引用为 `Assets/Tests/Editor/Unity6MigrationBehaviorTests.cs`。
- 官方核实（magicasoft.jp，2026-09-11）：v2 是 v1 后继版本但完全重写（DOTS）；官方「Improvements from Ver1」= 废除预构建 Create、废除 PhysicsManager、废除 RenderDeformer/VirtualDeformer、组件统一为 1 个（`MagicaCloth`）、参数大幅简化、顶点绘制改为纹理支持、不在 prefab 存子资产；官方站内搜索（移行/変換/MagicaCloth1）无任何 v1→v2 转换工具或迁移指南 → **必须手动重建**。
- v2 环境要求（官方）：Unity 2022.3.0f1+、Burst 1.8.1+、Collections 1.4.0+（导入时自动安装）；项目 Unity 6000.5.3f1 / Burst 1.8.29 / Collections 6.5.0 全部满足。安装方式：PackageManager → My Assets → MagicaCloth2 → Import；v2.3.1+ 自动添加 `MAGICACLOTH2` define。
- v2 关键 API（官方 Scripting API 页）：`MagicaCloth.IsValid()` / `Initialize()` / `BuildAndRun()` / `OnBuildComplete`（`Action<bool>`，true=成功）；`MagicaManager` 为静态类（`SetGlobalTimeScale` / `SetSimulationFrequency` 等），不存在 v1 的 `MagicaPhysicsManager.Instance`、`enabled` 开关、`EntityId` / `GetEntityId` / `AddRenderMesh` / `RemoveRenderMesh` / `IsEmptySharedRenderMesh` 网格管理 API。
- 测试中 v1 专有 API 全清单（Task 4 逐项处理）：`BaseCloth`、`cloth.Status.IsInitComplete` / `IsInitSuccess` / `IsActive`、`MagicaPhysicsManager`、`EntityId`、`GetEntityId`、`IsEmptySharedRenderMesh`、`AddRenderMesh`、`RemoveRenderMesh`。
- 授权边界：本计划涉及**场景资产（SampleScene）**与**测试代码**改动，Task 2 / Task 3（场景重建）与 Task 6（提交）为用户授权检查点；MagicaCloth2 为付费资产，需用户自行在 Asset Store 购买（本计划不含获取资产步骤的自动化）。

---

### Task 0: 准备——备份与 v1 配置盘点

**Files:**
- 读：`Assets/Scenes/SampleScene.unity`（导出 v1 配置清单，不修改）
- 读：`Assets/Tests/Editor/Unity6MigrationBehaviorTests.cs`（已核查，Task 4 前保持原样）
- 生成：`docs/superpowers/plans/2026-09-11-magicacloth-v2-migration-assets.md`（v1 配置盘点清单，供 Task 2/3 对照）

- [ ] **Step 1: 确认工作树干净并建迁移分支**
  - 当前分支 `codex/animancer-refactor` 工作树干净（已核查）。
  - Run: `git -C "D:\data\code\Unity\Project\ARPG demo" checkout -b feature/magicacloth-v2-migration`
  - 迁移全程在该分支进行；v1 目录 `Assets/MagicaCloth` 已被 git 跟踪（779 文件），删除后可通过 `git checkout -- Assets/MagicaCloth` 随时恢复，天然回滚点。

- [ ] **Step 2: 导出 v1 每条布料的骨骼绑定清单（重建时对照）**
  - 从 `SampleScene.unity` YAML 中定位 4 个 `MagicaBoneCloth`（脚本 GUID `8b926eb37fed1d748b80e3b4756bc569`），逐个记录：
    - 组件挂载的 GameObject（Hair / SideHair / Dress / Belts）与其 Transform 层级路径；
    - `RootList`（根骨骼数组）中每个引用骨骼的 GameObject 名与 fileID；
    - `ColliderList`（碰撞体引用数组）中的引用对象名；
    - 序列化的主要参数段（重力 gravity、damping、stiffness、mass、radius、worldInfluence 等）——写入资产清单文档，作为 Task 3 调参的起点参照（v2 无一一对应，仅作效果量级参考）。
  - 从 YAML 中定位 5 个碰撞体组件（Sphere GUID `95a15aa59f941764a9ac8c746b2f883b`、Capsule GUID `46ec582e8d6cb504fb1d0160568835a4`），记录每个碰撞体的：
    - GameObject 名（Chest / Head / Spine / Right leg×2）与其 Transform 世界位置、缩放；
    - 半径/长度等参数（v1 序列化字段名以 YAML 实际为准）→ 写入清单。
  - 输出：`docs/superpowers/plans/2026-09-11-magicacloth-v2-migration-assets.md`。

- [x] **Step 3: 记录基线测试结果（2026-09-11 已执行，MCP TestRunner）**
  - 结论：**MagicaCloth 相关断言全部 PASS**（布料生命周期断言 IsInitComplete/IsInitSuccess/IsActive/enabled 切换/EntityId 去重/Add-RemoveRenderMesh 全部通过，TestResults.xml 失败点仅为 line 235 的 W 移动断言，非布料断言）。
  - 环境性失败（与迁移无关，编辑器失焦导致，非代码问题）：
    1. `SampleSceneSupportsPlayerInputPhysicsAndMagicaClothLifecycle` 的 W 移动断言（moved=0.0056<0.01）——编辑器失焦 + InputSystem backgroundBehavior=ResetAndDisableNonBackgroundDevices 导致键盘事件未生效；
    2. `ForwardPlusToonShaderTests`——编辑器失焦时渲染/着色器行为不同；
    3. `PlayerInputActionsFollowComponentLifecycle`——Input System 在失焦编辑器下 Enable 状态断言失败。
  - `SampleSceneMaterialsUseSupportedShadersWithoutCompileErrors` 在失焦编辑器下运行超时（着色器编译等待），不影响迁移判断。
  - 结论：**v1 布料基线绿；上述失败均由编辑器未聚焦环境导致，Task 5 验证时需在聚焦状态下运行（或临时 runInBackground=true）复测。**

- [ ] **Step 4: 用户授权检查点（继续前确认）**
  - 向用户展示 Task 0 生成的资产清单与后续 Task 2/3 的场景改动范围，确认授权后进入 Task 1。

### Task 1: 环境切换——删 v1、装 v2、清理残留

**Files:**
- Delete: `Assets/MagicaCloth/`（v1 插件，git 已跟踪可恢复）
- 生成（Unity 自动）：`MagicaCloth.csproj`、`MagicaCloth.Editor.csproj`、`MagicaClothV2.csproj`、`MagicaClothV2.Editor.csproj`、`MagicaCloth2UPMImporter*.csproj`（根目录生成物，重新生成后旧的消失）

- [ ] **Step 1: 删除 v1 插件目录**
  - 在 Unity 编辑器中通过 Project 窗口删除 `Assets/MagicaCloth`（含 .meta），触发 AssetDatabase 刷新。若用文件系统删除，需在 Unity 中 `Assets → Refresh`。
  - 预期：Console 出现 `MagicaCloth` 命名空间解析错误（`Unity6MigrationBehaviorTests.cs` 引用失效），属预期中间态，Task 4 修复。

- [ ] **Step 2: 导入 MagicaCloth2（用户已购买后）**
  - PackageManager（Window → Package Manager）→ 左上角包来源切到 **My Assets** → 选 MagicaCloth2 → Import。
  - 导入时若提示需要安装 Burst / Collections，点同意（自动安装）；项目已有 Burst 1.8.29 / Collections 6.5.0，实际会跳过或校验通过。
  - 若弹出要求重启编辑器的对话框，导入完成后重启一次 Unity 编辑器。
  - 预期：`Assets/MagicaCloth2/` 出现（含 Scripts/、Example (Can be deleted)/ 等）；ProjectSettings 出现 `MAGICACLOTH2` define（v2.3.1+）；菜单 `Tools → MagicaCloth2` 可用。
  - 注意：v2 的 `MagicaCloth` 组件（命名空间 `MagicaCloth2`）与 v1 命名空间 `MagicaCloth` 不同，两者类名不同（v2 无 `MagicaBoneCloth`），不会混淆。

- [ ] **Step 3: 等待编译并清理残留 csproj**
  - 等 Unity 完成脚本编译（Console 无错误时仅剩测试文件的 MagicaCloth 引用错误，属预期）。
  - 关闭 Unity 后，检查项目根目录：`MagicaCloth.csproj`、`MagicaCloth.Editor.csproj`、`MagicaClothV2*.csproj`、`MagicaCloth2UPMImporter*.csproj` 中指向已删除路径的旧生成物会被 Unity 重新生成时清除；若残留，删除根目录全部 `MagicaCloth*.csproj` + `.csproj.meta`（生成物，git 未跟踪）后重新打开 Unity 再生成。
  - 预期：根目录只剩 v2 相关的 csproj（`MagicaClothV2.csproj` 等），`Assembly-CSharp.csproj` 的 ProjectReference 指向 `MagicaClothV2.csproj`。

- [ ] **Step 4: 编译检查（预期仅剩测试文件报错）**
  - Run: `dotnet build Assembly-CSharp.csproj --no-restore`（工作目录项目根）
  - 预期：除 `Unity6MigrationBehaviorTests.cs` 的 `MagicaCloth` 命名空间/类型缺失错误外无其他错误（游戏逻辑代码 `Assets/Scrips` 零引用，不报错）。

### Task 2: 场景重建 A——5 个碰撞体

**Files:**
- Modify: `Assets/Scenes/SampleScene.unity`（仅碰撞体相关 GameObject，不动布料与角色其他部分）

- [ ] **Step 1: 清理 v1 碰撞体组件**
  - 在 SampleScene 中选中 5 个碰撞体宿主（`Magica Sphere Collider (Chest)`、`Magica Sphere Collider (Head)`、`Magica Sphere Collider (Right leg)`×2、`Magica Capsule Collider (Spine)`），Remove Component 移除 v1 的 `MagicaSphereCollider` / `MagicaCapsuleCollider`（组件在 Inspector 显示为 Missing Script 或正常可移除）。
  - 保留 GameObject 本身与 Transform（位置/缩放是 v1 调好的，按 Task 0 Step 2 清单核对）。

- [ ] **Step 2: 添加 v2 碰撞体并设置参数**
  - 对 5 个 GameObject 逐个 Add Component：`MagicaCloth2` → `MagicaSphereCollider`（Sphere 类）或 `MagicaCapsuleCollider`（Spine）。
  - 设置参数（v2 字段名以安装后的 Inspector 为准，与 v1 语义对照）：
    - 半径：对照 Task 0 清单中 v1 的半径值；Capsule 额外设 `Length`（轴向长度，对齐 Spine 骨骼方向）。
    - 位置/朝向：沿用 GameObject 现有 Transform（v1 已调好），若 v2 gizmo 显示偏移不对，微调组件本地偏移使 gizmo 贴合骨骼。
  - 预期：Scene 视图中 5 个碰撞体 gizmo 贴合 Chest / Head / Spine / 双腿位置，旋转随角色动画正确。

- [ ] **Step 3: 授权检查点并进入布料重建**
  - 向用户确认 5 个碰撞体视觉与位置正确后，进入 Task 3。

### Task 3: 场景重建 B——4 条布料（MagicaCloth BoneCloth 模式）

**Files:**
- Modify: `Assets/Scenes/SampleScene.unity`（4 条布料 GameObject，删除 v1 组件、挂 v2 组件、绑定骨骼、调参）

- [ ] **Step 1: 记录 v1 布料挂载点并移除 v1 组件**
  - 对 Hair / SideHair / Dress / Belts 四个 GameObject：Remove Component 移除 v1 `MagicaBoneCloth`（先记录 Inspector 中 RootList 展开的骨骼引用，对照 Task 0 清单确认根骨骼名）。
  - 保留 GameObject 与 Transform；角色其余组件（Animator、Rigidbody、SkinnedMeshRenderer 等）不动。

- [ ] **Step 2: 添加 v2 MagicaCloth 并切 BoneCloth 模式**
  - 对每个布料 GameObject：Add Component → `MagicaCloth2` → `MagicaCloth`（若 Hierarchy 右键菜单可用：右键 → Create Other → Magica Cloth 2 → Magica Cloth，再把生成的组件挂到布料 GameObject，官方推荐组件直接放在角色根下、作为 Animator 的子级；以挂载后骨骼选择结果为准）。
  - 把 `Cloth Type` 从默认改为 **Bone Cloth**（Inspector 蓝色区块）。
  - 预期：Inspector 切换为 BoneCloth 专用界面（Root Bones 列表出现）。

- [ ] **Step 3: 绑定根骨骼（按 Task 0 清单）**
  - 在 `Root Bones` 列表添加该布料在 v1 中绑定的根骨骼（Task 0 Step 2 清单已记录；只注册层级起点骨骼，不要逐个加子骨骼）。
  - 例：Hair/SideHair 绑头发根部骨骼（如 `J_Head` 下的发丝根节点，以清单实际名为准）；Dress 绑裙摆根部骨骼；Belts 绑腰带根骨骼。
  - 预期：Scene 视图中出现红色（Fixed）与白色/绿色（Move）球体 + 浅蓝连接线，覆盖范围与 v1 时一致；若覆盖范围不符，调整根骨骼选择，必要时用顶点绘制调整属性（红=固定、白/绿=可动、黑=忽略）。

- [ ] **Step 4: 挂碰撞体引用**
  - 在 MagicaCloth 的 Collider 列表中添加 Task 2 重建的 5 个 v2 碰撞体（与 v1 时各布料的 ColliderList 范围一致，对照 Task 0 清单：头发布料挂 Head/Spine 碰撞，Dress 挂 Chest/双腿/Spine 碰撞等）。
  - 预期：运行/预览时布料与碰撞体不穿透。

- [ ] **Step 5: 参数调优（每布料独立，效果对齐 v1）**
  - 在 Inspector 绿色参数区按 v2 参数体系调节（以官方 BoneCloth 指南 [mc2_boneclothstartguide](https://magicasoft.jp/en/mc2_boneclothstartguide/) 与 [参数页](https://magicasoft.jp/en/mc2_parameter/) 为准；v1 参数无一一对应，按效果调）：
    - **Movement**（惯性/运动相关，替代 v1 的 worldInfluence/damping 手感）；
    - **Force**（重力：Hair 轻、Dress 中、Belts 重，参照 v1 表现）；
    - **Angle Restoration / Shape Restoration**（恢复力：决定布料回弹软硬，对照 v1 stiffness）；
    - **Collision**（碰撞距离/硬度）；
    - **Wind**（项目无风场，保持默认即可）。
  - 每调完一条布料，在 PlayMode 中让角色跑/跳/转身观察：头发应自然摆动不穿头、裙子摆动不穿腿、腰带跟随躯干不穿腰。以「观感接近 v1 现状」为验收，不追求参数数值一致。
  - 若单条布料性能开销异常（v2 是 DOTS，正常应更省），检查 `Reduction` 设置与顶点数量。

- [ ] **Step 6: 授权检查点（4 条布料全部挂载并初步调参后）**
  - 向用户展示 4 条布料在 PlayMode 的效果，确认视觉等效后进入 Task 4。

### Task 4: 测试改写——Unity6MigrationBehaviorTests.cs

**Files:**
- Modify: `Assets/Tests/Editor/Unity6MigrationBehaviorTests.cs`（第 4 行 using + `SampleSceneSupportsPlayerInputPhysicsAndMagicaClothLifecycle` 方法体；其余测试不动）
- 前置核实：安装 v2 后先用 Unity MCP `unity_reflect`（get_type: `MagicaCloth2.MagicaCloth`）确认 `IsValid()` / `Initialize()` / `OnBuildComplete` 签名与官方文档一致，再落地下列代码；若签名不同以反射结果为准并调整。

- [ ] **Step 1: 替换命名空间引用**
  - 第 4 行 `using MagicaCloth;` → `using MagicaCloth2;`。

- [ ] **Step 2: 改写布料生命周期断言（替换方法中 `BaseCloth` 段）**
  - 删除 v1 专有段（`BaseCloth[] clothComponents = ...` 至 `foreach (BaseCloth ...) { cloth.enabled = false; }` 之间、以及末尾重复的 `foreach (BaseCloth ...) cloth.enabled = false;`），替换为 v2 等价逻辑：

```csharp
MagicaCloth[] clothComponents = Object.FindObjectsByType<MagicaCloth>(
        FindObjectsInactive.Exclude,
        FindObjectsSortMode.None)
    .Where(cloth => cloth.isActiveAndEnabled)
    .ToArray();
Assert.That(clothComponents, Is.Not.Empty);

for (int i = 0; i < 60 && clothComponents.Any(cloth => !cloth.IsValid()); i++)
{
    yield return null;
}

foreach (MagicaCloth cloth in clothComponents)
{
    Assert.That(cloth.IsValid(), Is.True, cloth.name);
    cloth.enabled = false;
}

yield return null;

foreach (MagicaCloth cloth in clothComponents)
{
    Assert.That(cloth.enabled, Is.False, cloth.name);
    cloth.enabled = true;
}

yield return null;
yield return null;

foreach (MagicaCloth cloth in clothComponents)
{
    Assert.That(cloth.IsValid(), Is.True, cloth.name);
}
```

  - 若反射核实发现 `IsValid()` 在未构建时也为 true（无法区分初始化状态），改用 `OnBuildComplete` 事件或 `BuildAndRun()` 返回值做初始化成功断言（此时在遍历中订阅 `cloth.OnBuildComplete += success => ...` 并断言收到 true）。

- [ ] **Step 3: 删除 v1 专有的 PhysicsManager / EntityId 段**
  - 删除方法中 `MagicaPhysicsManager manager = MagicaPhysicsManager.Instance;` 至 `VerifyDistinctEntityIdsRemainDistinct(manager);` 整段（v2 无对应物：`MagicaManager` 是静态类，没有 `enabled` 开关与 EntityId 网格管理）。
  - 删除私有方法 `VerifyDistinctEntityIdsRemainDistinct(MagicaPhysicsManager manager)`（含 `EntityId`、`GetEntityId`、`IsEmptySharedRenderMesh`、`AddRenderMesh`、`RemoveRenderMesh` 引用，全部为 v1 API）。
  - 可选替代（保持「全局管理器可用」覆盖）：在布料断言后追加一行静态调用验证：
    ```csharp
    MagicaManager.SetGlobalTimeScale(1f);
    Assert.That(MagicaManager.GetGlobalTimeScale(), Is.EqualTo(1f));
    ```
  - 预期：方法内不再出现 `BaseCloth` / `MagicaPhysicsManager` / `EntityId` 标识符；玩家运动断言（W 移动、Shift 冲刺、Space 跳跃）与键盘设备清理逻辑原样保留。

- [ ] **Step 4: 编译检查**
  - Run: `dotnet build Assembly-CSharp.csproj --no-restore`
  - 预期：0 error（若报错，多为 v2 API 名不符，回到 Step 1 前置核实修正）。

### Task 5: 验证

- [ ] **Step 1: EditMode 测试全绿**
  - Run（注意备份/恢复 `Library/LastSceneManagerSetup.txt`）：
    ```powershell
    & "D:\data\code\Unity\Editor\6000.5.3f1\Editor\Unity.exe" -batchmode -runTests -projectPath "D:\data\code\Unity\Project\ARPG demo" -testPlatform EditMode -testFilter Unity6MigrationBehaviorTests -logFile -
    ```
  - 预期：该测试类全部 PASS，特别是改写后的 `SampleSceneSupportsPlayerInputPhysicsAndMagicaClothLifecycle`（布料初始化 + 玩家运动断言）。

- [ ] **Step 2: 全量 EditMode 回归**
  - Run: 同上命令，`-testFilter` 去掉或改为 `-testCategory Unity6Migration`，再跑一遍无 Category 的既有测试（CombatArchitectureTests / AnimationMotionDataTests / MotionDriverTests 等全类）。
  - 预期：全部 PASS（迁移不应影响战斗/运动/烘焙测试）。

- [ ] **Step 3: PlayMode 人工验收（用户）**
  - 打开 SampleScene 进入 PlayMode，验证：
    - 4 条布料初始化无 Console 报错（无 MagicaCloth2 异常/警告）；
    - 头发/裙子/腰带跟随角色跑跳转身自然摆动，与 v1 现状观感等效；
    - 5 个碰撞体正确阻挡布料（头发不穿头、裙子不穿腿）；
    - 角色移动/冲刺/跳跃手感不变（布料不影响 Rigidbody 运动）。
  - 若某条布料效果不达标，回到 Task 3 Step 5 调参。

- [ ] **Step 4: 构建检查（可选，含 Unity6MigrationBuild 类目）**
  - 在 Test Runner 运行 `WindowsPlayerBuildSucceeds`（`[Explicit]` 需手动触发）或 CLI 加 `-testCategory Unity6MigrationBuild`，确认 Windows 构建通过。

### Task 6: 提交与回滚预案（用户授权检查点）

- [ ] **Step 1: 复查改动清单**
  - `git status --short` 应包含：
    - 删除：`Assets/MagicaCloth/`（v1 全部 779 文件）；
    - 新增：`Assets/MagicaCloth2/`（v2 包，含 .meta）；
    - 修改：`Assets/Scenes/SampleScene.unity`（碰撞体与布料组件）；
    - 修改：`Assets/Tests/Editor/Unity6MigrationBehaviorTests.cs`；
    - 新增：`docs/superpowers/plans/2026-09-11-magicacloth-v2-migration-assets.md`（若保留）；
    - 不包含：根目录 `*.csproj`（Unity 生成物，未跟踪）。
  - 确认 v1 的 .meta 与 v2 的 .meta 都已入库（Unity 资产引用依赖 GUID）。

- [ ] **Step 2: 分两次提交（场景与测试分离，便于回滚）**
  - 提交 1（场景/资产）：`git add Assets/MagicaCloth Assets/MagicaCloth2 Assets/Scenes/SampleScene.unity*` → `git commit -m "迁移 MagicaCloth 至 v2：删除 v1 插件并重建场景布料与碰撞体"`
  - 提交 2（代码）：`git add Assets/Tests/Editor/Unity6MigrationBehaviorTests.cs` → `git commit -m "适配 MagicaCloth2 API 改写布料生命周期测试"`
  - 提交信息遵循项目中文约定。

- [ ] **Step 3: 回滚预案（写在提交说明或分支说明中）**
  - 分支 `feature/magicacloth-v2-migration` 独立提交，回滚 = `git checkout codex/animancer-refactor`（v1 目录在旧分支完整保留）。
  - 若迁移中途需要临时回退：`git checkout -- Assets/MagicaCloth` 可恢复 v1 目录；场景/测试改动用 `git checkout -- Assets/Scenes/SampleScene.unity Assets/Tests/Editor/Unity6MigrationBehaviorTests.cs` 还原。

- [ ] **Step 4: 用户确认后推送**
  - 向用户展示最终 `git log --oneline` 与测试结果，确认后推送远端（如需要）。
