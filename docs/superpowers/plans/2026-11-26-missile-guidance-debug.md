# 导弹预测拦截与轨迹调试实施计划

> **For agentic workers:** 按 Task 1–4 顺序执行；所有生产改动先取得对应 RED。未经用户明确授权不提交。

**状态：2026-11-29 全部 Task 1–12 已完成并提交。导弹制导收敛为「出膛 → 恢复弧 → 三维制导 → 直飞」四段，两程序集 0 error，用户 PlayMode 实测认可。**

**旧方案记录（已由下方连续制导修订废止）：** `Gizmos` 改为运行时 `LineRenderer`；用户指出“相机锁着目标、身体背对”后撤销全向目标搜索，恢复 `CurrentTarget`。根因是严格反向时叉积为零导致轴角退化，改为大角度减速 + 显式侧向轴掉头。最终回归72/72，背向20m目标最小距离1.752m、71帧停推、LineRenderer 71点。

**Goal:** 消除出膛盲飞，使用匀速预测拦截与平滑转向，并提供真实轨迹和遥测量测。

**Architecture:** 只改 `Missile` 内部制导、调试记录与 Mk12 prefab。目标速度由导弹采样 `LockPoint` 帧间位移得到；发射器、Mount、Targetable 和命中契约不变。

**Tech Stack:** Unity 6000.5.3f1、C#、NUnit EditMode、Gizmos。

---

### Task 1: 出膛制导与预测拦截

**Files:** `Assets/Tests/Editor/MissileTests.cs`、`Assets/Scrips/Weapons/Missiles/Missile.cs`

- [x] **Step 1: 写失败测试**

```csharp
[Test]
public void EjectionSteersTowardSideTargetFromFirstFrame()
{
    Targetable target = CreateTarget(new Vector3(5f, IsolationHeight, 0f));
    Missile missile = CreateMissile();
    missile.Initialize(target, null, Vector3.zero, Vector3.forward);
    Advance(missile, 0.02f);
    Assert.That(missile.Velocity.x, Is.GreaterThan(0f));
}

[Test]
public void MovingTargetAimsAtInterceptInsteadOfCurrentPosition()
{
    Vector3 position = new Vector3(0f, 0f, 20f);
    Vector3 targetVelocity = Vector3.right * 5f;
    float t = Missile.CalculateInterceptTime(position, Vector3.zero, targetVelocity, 35f);
    Assert.That(t, Is.GreaterThan(0f));
    Assert.That(position.z + targetVelocity.z * t, Is.GreaterThan(position.z));
}
```

- [x] **Step 2: 运行 `MissileTests`，确认前者没有侧向速度、后者编译缺少 `CalculateInterceptTime`。**
- [x] **Step 3: 实现 `CalculateInterceptTime(relativePosition, missileVelocity, targetVelocity, cruiseSpeed)`；判别式或速率条件无正解时返回当前位置所需的 0，让调用点退回当前位置。每次制导先采样 LockPoint 速度，再瞄准 `targetPosition + targetVelocity * interceptTime`。**
- [x] **Step 4: 用 `SmoothStep` 在 `EjectionBlendDuration` 内把出膛权重从零升至一；首帧就允许非零转向。**
- [x] **Step 5: 复跑 `MissileTests`，确认新用例及旧目标失效用例通过。**

### Task 2: 平滑转向

**Files:** 同 Task 1

- [x] **Step 1: 写失败测试：默认参数下 0.02s 后转向角必须小于 `TurnRate * dt`，且实际转向角速度不超过 `TurnAcceleration * dt`。**
- [x] **Step 2: 确认 RED 后增加 `TurnAcceleration`、`TurnResponseTime` 与实际角速度字段。**
- [x] **Step 3: 以 `min(TurnRate, error / TurnResponseTime)` 计算期望角速度，`MoveTowards` 限制实际角速度变化；`RotateTowards` 同时用本帧角度与误差取最小值，零速度保持不旋转。**
- [x] **Step 4: 无目标、失效转 Ballistic 时清零角速度；复跑全部 `MissileTests`。**

### Task 3: 真实轨迹与遥测

**Files:** `Missile.cs`、`MissileTests.cs`、`Assets/Prefabs/Weapons/Missiles/Missile_Mk12.prefab`

- [x] **Step 1: 写失败测试：默认无采样；开启后每次 Advance 增加一个样本，超过 512 仍只保留 512，首点是最新窗口内最旧样本。**
- [x] **Step 2: 确认 RED 后用固定数组 + 环形索引保存位置、阶段、时间、目标点、预测点、速度、夹角、角速度；`OnDrawGizmos` 按阶段连线，目标白色、预测点品红、速度绿色。**
- [x] **Step 3: `WriteTelemetry` 开启时首次创建 `Temp/MissileTelemetry.csv` 表头，每 0.1s 写一行；默认全部关闭，测试不写用户文件。**
- [x] **Step 4: 用 `PrefabUtility.LoadPrefabContents → SerializedObject → SaveAsPrefabAsset` 写入新参数与开发期显示开关，保留原 prefab GUID。**
- [x] **Step 5: 复跑 `MissileTests` 与 `MissileAssetTests`。**

### Task 4: 回归与实测

**Files:** `docs/superpowers/specs/2026-11-25-mecha-missile-system-design.md`

> **已废止：** 本节以「最小距离 + 停推」为判据，不是命中证据，由下方 Task 5 起的连续制导修订取代。剩余未勾选项不再作为待办。

- [ ] **Step 1: 五类定向回归 70/70，两程序集 0 错误；但 Play 运行产生 4 条 `MechaPlayer 未指定 Data`，因此 Console 无 Error 这一项未达成。**
- [x] **Step 2: 三场景量测：正前静止最小距离 1.200m / 第47帧停推；侧方静止 1.256m / 第48帧停推 / 首帧转向 0.14°；横向移动 1.968m / 第47帧停推。**
- [ ] **Step 3: 已保存并读取 `Temp/MissileTelemetry.csv`，已停止 Play 并确认 `is_playing=false`；尚未做引擎内截图。**
- [ ] **Step 4: `git diff --check` 通过，遥测位于 `Temp/`；尚有 Play Console 错误与截图验收未完成，未提交。**

---

## 2026-11-29 连续制导修订

原 Task 1–4 的“最小距离 + 停推”不是命中证据，状态不作为验收依据。以下修改只涉及 `Missile.cs`、`MissileTests.cs`、`MissileAssetTests.cs`、`Missile_Mk12.prefab`、本计划与设计规格；发射器、挂载、目标服务和命中扫掠保持不变。

### Task 5: 修正预测并统一所有角度的转向

**Files:** `Assets/Tests/Editor/MissileTests.cs`、`Assets/Scrips/Weapons/Missiles/Missile.cs`

- [x] **Step 1: 写 RED：非零导弹速度下已知拦截时间为 `0.577350`，背向首帧角速度不超过 `TurnAcceleration × dt`，且不再按 90° 误差刹车。**
- [x] **Step 2: 刷新 Unity 并运行 `MissileTests`，确认预测值和连续转向断言在旧实现上失败。**
- [x] **Step 3: `CalculateInterceptTime` 移除 `missileVelocity`，求解 `|relativePosition + targetVelocity × t| = cruiseSpeed × t`；`CalculateGuidedVelocity` 对所有误差共用 `MoveTowards` 速率与角加速度，严格反向只选择确定性备用轴。**
- [x] **Step 4: 复跑 `MissileTests`，确认新用例及既有寿命、失效、直射用例通过。**

### Task 6: 出膛抬升与末段真实命中

**Files:** 同 Task 5，另改 `Assets/Prefabs/Weapons/Missiles/Missile_Mk12.prefab`

- [x] **Step 1: 写 RED：低目标出膛的初始期望方向带正 Y；正前、侧方、背向静止目标与横向移动目标均在寿命内对带 Collider 的目标结算一次命中。**
- [x] **Step 2: 运行测试确认旧实现分别出现向下方向或未命中。**
- [x] **Step 3: `Initialize` 保存归一化发射方向；Ejection 用 `EjectionPitch=15°` 上仰方向与预测方向按现有 SmoothStep 连续混合；Homing 在 `distance<=CaptureRadius && error<=CaptureAngle` 时直接对准预测点，初始试验参数 1.5m / 45° 经 RED 量测不足，最终采用 3m / 90°。**
- [x] **Step 4: 通过 `LoadPrefabContents → SerializedObject → SaveAsPrefabAsset → UnloadPrefabContents` 写入新参数，复跑全部命中用例。**

### Task 7: 让遥测能区分每枚导弹和真实碰撞

**Files:** `Missile.cs`、`MissileTests.cs`

- [x] **Step 1: 写 RED：CSV 必须包含 missileId、目标点、预测点、目标速度、距离和 hitCollider；LineRenderer 当帧包含最新样本。**
- [x] **Step 2: 确认旧实现缺少字段且末点滞后。**
- [x] **Step 3: 初始化生成导弹 ID，命中时写碰撞对象，轨迹计数先于渲染器刷新；测试遥测写入独立临时文件并在 TearDown 清理。**
- [x] **Step 4: 复跑 `MissileTests`，确认轨迹与遥测用例通过。**

### Task 8: 回归与实机验收

**Files:** 本计划、`docs/superpowers/specs/2026-11-25-mecha-missile-system-design.md`

- [x] **Step 1: 运行 `MissileTests`、`MissileAssetTests`、`MissileLauncherTests`、`ProjectileTests`、`MechaArchitectureTests`、`CombatArchitectureTests`、`MechaLockOnTests`，两程序集 0 error，`git diff --check` 通过。**
- [x] **Step 2: Play 分别验收正前/侧方/背向/移动/遮挡，记录目标命中或环境碰撞对象；停止 Play 并回读 `is_playing=false`。**
- [x] **Step 3: 规格删除 90° 减速描述，补出膛上仰、末段捕获和遮挡不穿透规则；计划只勾选已有证据的步骤。**
- [x] **Step 4: 用户验收后按指令提交；不自行提交。**

---

### Task 9: 目标失效后继续最后锁定位置

**Files:** `Assets/Scrips/Weapons/Missiles/Missile.cs`、`Assets/Tests/Editor/MissileTests.cs`、本计划与 `docs/superpowers/specs/2026-11-25-mecha-missile-system-design.md`

- [x] **Step 1: 写 RED：目标失效/销毁后，后续导弹继续接近最后位置；目标恢复可用或移动时不重新捕获；无初始目标仍直飞；越过固定位置后直飞。**
- [x] **Step 2: 运行 `MissileTests`，确认旧实现因目标失效后立即 `Ballistic` 而失败。**
- [x] **Step 3: 初始化保存是否有目标；失效时冻结 `sampledTargetPosition`、清零目标速度并进入固定位置制导；`UpdateGuidance` 不读取新目标；位置越过固定点后保持速度转 `Ballistic`。**
- [x] **Step 4: 复跑 `MissileTests` 与七组定向回归，双程序集 0 error，`git diff --check` 通过。**
- [x] **Step 5: Play 验证首枚使命中目标失效、第二枚继续到最后位置，停止 Play 并回读 `is_playing=false`；当前任务不自行提交。**

---

### Task 10: 角色垂直速度与导弹出膛脱钩

**Files:** `Assets/Scrips/Weapons/Missiles/Missile.cs`、`Assets/Tests/Editor/MissileTests.cs`、`Assets/Tests/Editor/MissileLauncherTests.cs`、本计划与设计规格

- [x] **Step 1: 写 RED：角色上升 `8m/s`、主动下降 `10m/s`、自由下落 `30m/s` 时，水平发射的导弹初始 `Velocity.y` 均为 0；既有水平继承测试继续覆盖 X/Z。**
- [x] **Step 2: 运行新增测试，确认旧实现分别把上升/下落速度写入导弹。**
- [x] **Step 3: `Initialize` 在合成速度前执行 `inheritedVelocity.y = 0f`，不改变 Launcher 的读取时机或水平分量。**
- [x] **Step 4: 复跑七组定向回归与双程序集构建，Play 验证近地下落发射不撞地并命中目标；当前任务不自行提交。**

---

### Task 11: 背向目标侧向绕飞

**Files:** `Assets/Scrips/Weapons/Missiles/Missile.cs`、`Assets/Tests/Editor/MissileTests.cs`、`Assets/Tests/Editor/MissileAssetTests.cs`、`Assets/Prefabs/Weapons/Missiles/Missile_Mk12.prefab`、本计划与设计规格

**背景验证：** 现行三维短弧在背向时短弧角 153°–176° 且经过天顶，形成垂直环。原地掉头观感否掉。速度扫描：6–16m/s 对低/同高/高目标均命中，20m/s 低目标撞地；取 `RearArcSpeed=12m/s`（名义半径 1.91m、实际侧向偏移约 5m、1.44s 命中）。

- [x] **Step 1: 写 RED：背向目标时限速 ≤RearArcSpeed、绕飞段 |Velocity.y| 近零不翻越天顶、带地面背向低目标在寿命内命中目标而非地面。**
- [x] **Step 2: 运行 `MissileTests` 确认旧实现撞地/垂直环/超速，取得 RED。**
- [x] **Step 3: 新增 `RearArcSpeed=12`、`RearArcAngle=45`；偏航误差>RearArcAngle 时期望方向取水平目标方向、期望速率取 RearArcSpeed、转向轴只取世界Y分量（完全反向时固定一侧）；捕获半径外期望方向 Y 钳到 ≥0；正向不进入绕飞分支。**
- [x] **Step 4: SerializedObject 写入 Mk12 新参数，MissileAssetTests 加护栏；复跑七组回归与双程序集构建。**
- [x] **Step 5: Play 验证背向低/同高/高目标与近地背向绕飞不撞地，停止 Play 回读 is_playing=false；当前任务不自行提交。**

---

### Task 12: 恢复弧加三维制导的两段式

**Files:** `Assets/Scrips/Weapons/Missiles/Missile.cs`、`Assets/Tests/Editor/MissileTests.cs`、`Assets/Tests/Editor/MissileAssetTests.cs`、本计划与设计规格

**背景验证：** 实机遥测末组六枚导弹固定高度、`12m/s`、约 `360°/s`、目标角稳定 `88–90°`，水平半径约 `1.9m`，与 `r=v/ω` 一致。注入该状态推进 120 帧仍绕圈；同高度 A/B 七帧命中，垂直差 `3.191m` 不命中。根因是 RearArc 每帧按水平偏航误差重算、捕获半径外禁下压、`CaptureRadius` 用三维距离三者在高度差下锁死。AC6 的 `BulletParam` 用 `homingBeginDist/homingBeginTime`、`traceLimitAngle`、`hormingStopRange` 证明其允许脱靶而非必中。

- [x] **Step 1: 写 RED：`MissileFlightPhase.RearArc`、`RearArcExitAngle`、`RearArcMaxTime`、`TraceLimitAngle` 均不存在，编译期失败。**
- [x] **Step 2: 运行确认 `CS0117`/`CS1061` RED。**
- [x] **Step 3: 枚举加 `RearArc`；删 `CaptureRadius`/`CaptureAngle`，加三个新参数；`Advance` 在 `Ejection` 结束时一次性判定进入；`UpdateGuidance` 先做超时放弃与追踪限界放弃，RearArc 只水平化期望方向，转向后判定收敛交接。**
- [x] **Step 4: 修复直飞段仍制导、收敛判定晚一帧两个问题；侧向用例拆出「允许脱靶但不许绕圈」。**
- [x] **Step 5: 双程序集 0 error、`git diff --check` 通过；用户 PlayMode 实测认可后提交 `7f497cf`。**

**遗留：** 6 个 `[UnityTest]` 销毁类用例需在编辑器 Test Runner 中确认（临时反射 harness 无法驱动协程与 `Destroy` 时序，会误报失败；单独验证无目标导弹仍在第 400 帧按 `8s` 寿命销毁）。