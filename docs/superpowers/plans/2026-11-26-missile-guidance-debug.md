# 导弹预测拦截与轨迹调试实施计划

> **For agentic workers:** 按 Task 1–4 顺序执行；所有生产改动先取得对应 RED。未经用户明确授权不提交。

**状态：用户复测后修正完成；新增 98/98 定向回归与背向目标 Play 量测通过，未授权不提交。**

**追加修正：** `Gizmos` 改为运行时 `LineRenderer`；用户指出“相机锁着目标、身体背对”后撤销全向目标搜索，恢复 `CurrentTarget`。根因是严格反向时叉积为零导致轴角退化，改为大角度减速 + 显式侧向轴掉头。最终回归72/72，背向20m目标最小距离1.752m、71帧停推、LineRenderer 71点。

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

- [ ] **Step 1: 五类定向回归 70/70，两程序集 0 错误；但 Play 运行产生 4 条 `MechaPlayer 未指定 Data`，因此 Console 无 Error 这一项未达成。**
- [x] **Step 2: 三场景量测：正前静止最小距离 1.200m / 第47帧停推；侧方静止 1.256m / 第48帧停推 / 首帧转向 0.14°；横向移动 1.968m / 第47帧停推。**
- [ ] **Step 3: 已保存并读取 `Temp/MissileTelemetry.csv`，已停止 Play 并确认 `is_playing=false`；尚未做引擎内截图。**
- [ ] **Step 4: `git diff --check` 通过，遥测位于 `Temp/`；尚有 Play Console 错误与截图验收未完成，未提交。**
