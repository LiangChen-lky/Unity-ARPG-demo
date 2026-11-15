# 机娘软锁（AC6 软目标）实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 无按键时也常驻选出屏幕中心矩形内离中心最近的敌人，准星标记飞过去标住它（软锁）；按中键把这个目标升为硬锁，相机开始跟随；再按中键关掉硬锁，标记退回软锁态而不是消失。锁定模式（中键）与「当前有目标」（常驻查询）从此彻底解耦。

**Architecture:** 软锁不是一个新的状态，而是「没有硬锁时也在跑的选择逻辑」——`MechaLockOnController.Update` 去掉开头的 `if (!IsLockedOn) return`，让 `IsTargetUsable → AcquireTarget → 松手重选 → TrySwitch` 这条链每帧都跑。`CurrentTarget` 于是变成「系统认为最该打的人」，而不是「我锁定的人」。硬锁与软锁**共用同一套索敌规则**（同矩形 0.6×0.5、同 30 m、同 `FindBestTargetInRect`），所以软锁选中的目标必然满足硬锁条件：按中键只是置 `IsLockedOn = true`，`CurrentTarget` 一个字节都不动，不存在「升格 / 重选」这个分支。三个消费者里只有相机需要区分两种模式，而这个区分写在 driver 的调用点（`IsLockedOn ? CurrentTarget : null`），控制器与被调方零改动。准星从「5 个图元改色」升级为「中心十字永在 + 一个跟随目标的方框标记」，投影放 `LateUpdate` 并排在 `CinemachineBrain` 之后。

**Tech Stack:** Unity 6000.5.3f1、C#、Cinemachine 2.10.7、Input System 1.19.0、uGUI 2.5.0、NUnit EditMode、MCP for Unity

**前置状态：** 硬锁系统已完成（计划 `2026-10-28-mecha-lock-on.md` Task 1-12 全部提交，`223ed83` 为最后一笔）。当前 `MechaLockOnController` 有 184 行、`MechaLockOnDriver` 60 行、`MechaCameraController` 238 行、`MechaCrosshair` 44 行、`MechaLockOnTests` 21 例全绿、机娘全量回归 135/135。`MechaSandbox` 有 3 个 `Targetable`（都挂了 `lockPoint` 子物体），`HUD` Canvas（ScreenSpaceOverlay + CanvasScaler 1920×1080）下挂 `Crosshair`（5 个纯色 `Image` 图元，`m_Sprite: 0`）。**Unity 桥当前离线**，MCP 相关步骤需先启动 Unity。

---

## 关键决策

| 决策 | 取值 | 理由 |
|---|---|---|
| 软锁形态 | **常驻背景查询**：`CurrentTarget` 每帧都是框内最佳候选，`IsLockedOn` 只决定相机跟不跟 | grilling Q1 选 (a)。AC6 的软锁就是常驻——视野内就有框、不需要任何操作，这正是它与传统锁定的区别。做「第三种状态」在键鼠下没有自然输入通道 |
| 锁定模式与目标的解耦 | `IsLockedOn`（模式位）与 `CurrentTarget`（目标值）**互不蕴含** | 已有结构，同名测试 `LeavingTheRectKeepsTheLockModeOnButClearsCurrentTarget` 已守护。软锁就是「`CurrentTarget` 有值 + `IsLockedOn` = false」这个组合 |
| 相机如何只跟硬锁 | driver 调用点三元 `IsLockedOn ? CurrentTarget : null` | grilling 追问轮裁决。**不在控制器加 `CameraTarget` 派生属性**：`IsLockedOn` 已存在、driver 本就是唯一接线点、`a ? b : null` 只有一个调用点不算抽象，且名字里带消费者 |
| 硬锁 / 软锁索敌规则 | **完全共用**一套参数（`ViewportSize 0.6×0.5`、`MaximumDistance 30`、同一 `FindBestTargetInRect`） | grilling Q4 选 1。用户反问「软锁和硬锁的索敌规则不是一样的吗」——共用后，「按中键要不要升格」这个问题自动消失：软锁能标到的必然满足硬锁条件 |
| 按中键的语义 | 只置 `IsLockedOn`，`CurrentTarget` 不动 | 同上。玩家已通过标记建立「我要打它」的意图，中键是确认意图，不是重新抽签 |
| 软锁是否驱动瞄准 | **驱动，但只在开火层权重 > 0 时生效** | grilling Q2 选 3。`MechaFiringAim.Update` 的 `weight <= 0` 早退（`:40-45`）已保证，产线零改动 |
| 准星结构 | **中心十字永在且永不变色 + 目标标记方框** | grilling Q3 (b) / Q11 (1) / Q14 (2)。中心十字是「枪口方向的事实」（无目标时子弹走 `cameraTransform.forward`），随锁定变色会误导成「子弹会拐弯」；无目标时方框停在中心且可见 ⇒ 准星 = 十字 + 方框，有目标时方框飞出去 |
| 标记移动 | `SmoothDamp` **恒开**，`MarkerSmoothTime = 0.06` | grilling Q6/Q9。用户口径「移动要有过程，不能瞬移，但也不能太慢」。0.06 s ≈ 60fps 下 4 帧 |
| 目标出框 | 标记**先原地停 0.15 s**，仍在框外才飞回中心 | grilling Q8/Q13。矩形半宽 576 px / 半高 270 px，边界徘徊时每几帧来回飞 576 px 眼睛会追。`CurrentTarget` 该 null 立刻 null，只延迟视觉 |
| 标记三态 | 无目标（中心，`IdleColor` 黑）/ 软锁（白 `1/1/1/0.5`，1.0×）/ 硬锁（琥珀 `1/0.8/0.2/0.9`，1.15×） | grilling Q12 |
| 标记视觉实现 | **4 条边 Image 靠锚点贴边**，不是一张方框 Sprite | 项目无 UI 描边素材（355 张 PNG 里只有 MagicaCloth 示例名匹配）。4 条边用锚点（Top `(0,1)-(1,1)` 等）后改尺寸只写根 `sizeDelta` 一次，不重复写四套尺寸；现有 5 个图元全是 `m_Sprite: 0` 的纯色 `Image`，沿用它不引入新资源类型 |
| 准星投影时机 | `LateUpdate` + `[DefaultExecutionOrder(100)]` | grilling Q15。**与 Task 21 的性质相反**：那次是「写」，Update 与 LateUpdate 误差同为 1 帧（已错过本帧动画更新），所以 LateUpdate 不必；这次是「读」`CinemachineBrain` 在 `LateUpdate` 才定稿的相机矩阵，Update 里读必然落后 1 帧 |
| 软锁换目标是否门控 | 沿用 `isPlayerDriving` 门控，**不额外放开** | 软锁时相机永远玩家在动，所以 `isPlayerDriving` 门控天然等于「转身才换目标」。静止时敌人自己走动导致不跟，先 Play 观察再定（可调项，不是设计分叉） |
| 搜索频率 | **不降频**，每帧最多一次 `WorldToViewportPoint` | grilling Q10。`Update` 本就是「先校验、失败才重搜」，重搜只在框内换人或目标失效时发生；给不存在的性能问题加复杂度是负收益 |
| `Mathf.Epsilon` 旧债 | **本期顺手清掉**，改 `1e-5f` | grilling Q7。`Mathf.Epsilon = 1.4e-45` 等于「位完全相等」，胜负规则实际从未生效，退化为 `OverlapSphereNonAlloc` 返回顺序。硬锁有 0.05 迟滞盖住，软锁常驻后暴露面放大几个数量级 |

**不做的事：** 不做第三种锁定模式、不给软锁单独的矩形 / 距离参数、不做标记的血条 / 目标名 / 距离数字、不做遮挡判定、不做目标预测、不做「按住中键才硬锁」、不绑手柄、不改遗留 `Player` 的右键锁定、不为主机锁做任何准备。

---

## 文件结构

```text
Assets/Scrips/
├── UI/
│   └── MechaCrosshair.cs                            改（重写：LateUpdate + 标记三态 + 投影）
├── Targeting/
│   └── TargetingService.cs                          改（PickBestInRect 的容差 5e-4f，只改矩形版）
├── Characters/MechaPlayer/Utilities/LockOn/
│   ├── MechaLockOnController.cs                     改（删 3 行：去掉 IsLockedOn 早退）
│   └── MechaLockOnDriver.cs                         改（1 行：相机入参加 IsLockedOn 过滤）
Assets/Scenes/MechaSandbox.unity                     改（Crosshair 下加 LockMarker + 4 边 + 5 个新字段）
Assets/Tests/Editor/
│   └── MechaLockOnTests.cs                          改（加 3 例）+ 新增 Epsilon 边界 1 例
AGENTS.md                                            改（Lock-on 段三处）
docs/superpowers/plans/2026-11-13-mecha-soft-lock.md 本文件
```

**不新增任何文件。** `MechaCrosshair` 保持一个类——标记是准星的第二个部分，不是第二个系统；拆两个类会引入「谁先算」的次序问题，而这正是本计划要避免的。

---

## 执行约定

沿用 `2026-10-28-mecha-lock-on.md` 的「执行约定」整节，本节只补这次特有的：

| 约定 | 原因 |
|---|---|
| 场景改动前先确认 Unity 桥在线（`curl http://127.0.0.1:8080/health`） | 本次起桥时它不在线，`/health` 无响应 |
| 场景改动前后都要核对 `git diff --stat Assets/Scenes/MechaSandbox.unity` 的删除行数 | `SaveScene` 会把运行时浮点回写落盘（Task 7 踩过：`PlayerVirtualCinema.m_LocalPosition.x` 0.71409106→0.7129604）。**判据是「删除行为 0」**，不是「差异看起来小」 |
| 新增序列化字段后必须同步改场景里 `MechaCrosshair` 的组件块 | 只加 C# 字段不写场景，字段会是默认值 0/null；`Marker` 为 null 时 `LateUpdate` 会空引用 |
| `[DefaultExecutionOrder]` 本次是**正数首例** | 已有的是 `MechaLockOnDriver` 的 `-100`（提前）。正数需要挑一个足够大的值并写注释说明「必须排在 `CinemachineBrain`（顺序 0）之后」 |

---

## Task 1: `TargetingService` 把打平容差改成像素级（只改矩形版）

**Files:**
- Modify: `Assets/Scrips/Targeting/TargetingService.cs`

**为什么先做这一项：** 软锁让 `FindBestTargetInRect` 从「锁定期间偶尔跑」变成「全程常驻」，而它的「视口距离打平时用世界距离决胜」这条规则**实际从未按设计生效过**。

`Mathf.Epsilon` 是 `1.4e-45`——float 能表示的最小正数，等于「位完全相等」。两个目标的视口偏移除非恰好位相等，否则永远判「不接近」，决胜退化成 `Physics.OverlapSphereNonAlloc` 的返回顺序（物理引擎内部分裂顺序，无文档保证、随碰撞体增删变化）。

**只改矩形版，圆形版 `FindBestTarget` 不动。** 圆形版唯一的调用方是 `PlayerLockOnController.cs:70`（遗留 `Player` 栈的右键锁定），完全不参与软锁；改它等于顺手改无关子系统。

- [x] **Step 1: 在 `PickBestInRect` 引入像素级容差**

> 执行时补了第三处：评分前的 `if (viewportDistance > bestViewportDistance) continue;`（`TargetingService.cs:196`）也必须放宽成 `> bestViewportDistance + ViewportTieTolerance`。只改下面两个比较分支时，容差内更远的候选会在这一步就被丢掉、走不到打平分支，测试 `TiesWithinOnePixelAreBrokenByWorldDistance` 实测失败。语义：超出容差才算更差。

`TargetingService.cs:203-205`：

```csharp
// 改前
if (viewportDistance < bestViewportDistance - Mathf.Epsilon
    || (Mathf.Abs(viewportDistance - bestViewportDistance) <= Mathf.Epsilon
        && distanceSqr < bestDistanceSqr))

// 改后
if (viewportDistance < bestViewportDistance - ViewportTieTolerance
    || (Mathf.Abs(viewportDistance - bestViewportDistance) <= ViewportTieTolerance
        && distanceSqr < bestDistanceSqr))
```

在类顶部加一个私有常量（放在 `overlapBuffer` 与 `candidateCount` 之后，字段顺序向既有代码看齐）：

```csharp
// 视口距离视为打平的容差，折算到 1920 px 宽约 1 像素。
private const float ViewportTieTolerance = 5e-4f;
```

**为什么是 `5e-4` 而不是 `1e-5` 或 `Mathf.Approximately`：**

| 容差 | 折算像素（1920 宽） | 10 m 处横向 | 表达的是 |
|---|---|---|---|
| `Mathf.Epsilon`（现状） | 2.7e-42 | 0 | 必须位相等 |
| `Mathf.Approximately` @0.0974 | 1.9e-4 | 2 µm | 浮点精度噪声内的相等 |
| `1e-5f` | 0.019 | 205 µm | 几乎同一点 |
| **`5e-4f`** | **0.96** | **10.3 mm** | **人眼分辨不出** |

两个敌人相距不到 1 像素时，玩家无法判断谁更靠中心，「物理上更近」是唯一合理的答案；超过 1 像素时玩家能看出来，就该按「更靠中心」选。`Mathf.Approximately` 表达的是「这两个浮点数是不是同一个数」，是精度判断不是玩法判断，且容差随视口距离漂移（越靠近屏幕中心越严），覆盖范围比 `5e-4` 窄 5000 倍。

（参考：项目里 Cinemachine 遇到同类问题也没用 `Mathf.Epsilon`，而是自定义 `UnityVectorExtensions.Epsilon = 0.0001f`——`Library/PackageCache/com.unity.cinemachine*/Runtime/Core/UnityVectorExtensions.cs:10`。）

- [x] **Step 2: 补一条边界测试**

在 `MechaLockOnTests.cs` 的 `TiesOnViewportDistanceAreBrokenByWorldDistance` 之后加**两例**，分别守住容差的两侧：

```csharp
[Test]
public void TiesWithinOnePixelAreBrokenByWorldDistance()
{
    // 视口横偏移差 4.87e-4（约 0.94 像素，在 5e-4 容差内）：必须由世界距离决胜。
    CreateTarget(new Vector3(1.99f, 0f, 10f));
    Targetable nearer = CreateTarget(new Vector3(1f, 0f, 5f));

    Targetable best = FindBestInRect();

    Assert.That(best, Is.SameAs(nearer), "不到一像素的视口差应视为打平，由世界距离（5.099 m < 10.196 m）决胜。");
}

[Test]
public void DifferencesBeyondOnePixelAreNotTies()
{
    // 视口横偏移差 9.74e-4（约 1.87 像素，已超出 5e-4 容差）：按更靠中心选，即使它更远。
    Targetable centered = CreateTarget(new Vector3(1.98f, 0f, 10f));
    CreateTarget(new Vector3(1f, 0f, 5f));

    Targetable best = FindBestInRect();

    Assert.That(best, Is.SameAs(centered), "超过一像素的视口优势应直接胜出，不该被世界距离翻盘。");
}
```

**两个测试点的数值都已按 FOV 60 / 16:9 / 相机在原点算过**（`WorldToViewportPoint` 的横向偏移）：

| 远目标 x | 偏移差 | 像素 | 在 `5e-4` 容差内？ | 期望选中 | 世界距离 |
|---|---|---|---|---|---|
| `1.99` | 4.87e-4 | 0.94 | ✅ | `(1, 0, 5)` | 5.099 m vs 10.196 m |
| `1.98` | 9.74e-4 | 1.87 | ❌ | `(1.98, 0, 10)` | 10.194 m vs 5.099 m（但视口优势更大） |

若实测与上表不符（例如相机 aspect 不是 16:9），**以实测为准调整 x 值，不要改容差**——容差是设计决定，测试点是它的推论。

- [x] **Step 3: 编译并跑该测试类**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
dotnet build Assembly-CSharp-Editor.csproj --no-restore
```

两个程序集 0 error。然后 `run_tests`（`mode="EditMode"`、`test_names: ["MechaLockOnTests"]`），**判据只认 `TestResults.xml`**（`C:\Users\Li'ang'C'hen\AppData\LocalLow\DefaultCompany\ARPG demo\TestResults.xml`）。期望 23/23。

> 遗留 `Player` 栈的圆形版 `FindBestTarget` 保持 `Mathf.Epsilon` 不动，因此那次计数是 23 而不是 24。那条路的问题与本计划无关，登记进「遗留」段。

---

## Task 2: `MechaLockOnController` 让选择逻辑常开（软锁核心）

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaLockOnController.cs`

这是整个软锁改动的**唯一实质性代码变更**：删 3 行。

- [x] **Step 1: 删掉开头的早退**

删掉 `:67-70`：

```csharp
// 删除这一整段
if (!IsLockedOn)
{
    return;
}
```

删后 `Update` 的结构：`released` 判定与 `WasPlayerDriving` 赋值（`:64-65`）→ `IsTargetUsable` 校验失败则 `AcquireTarget()` 并 return → `released && TryReselectOnRelease()` → `isPlayerDriving && TrySwitch()`。**早退在 `WasPlayerDriving` 赋值之后，删它不影响该字段的更新。**

- [x] **Step 2: 把类顶部注释改对**

`MechaLockOnController.cs:5` 现在是「锁定会话：中键是锁定模式的唯一开关，内部负责按中心矩形选目标与切换。」改成两件事都说清（仍是一句话）：

```csharp
// 锁定会话：中键是锁定模式的唯一开关；选目标每帧都跑，所以没有硬锁时也在选（软锁）。
```

`Update` 上方 `:61` 的注释「每帧推进：先补目标，松手那帧再选一次，在动期间逐帧切换。」保留不动——它描述的就是删掉早退之后的行为，现在才真正成立。

- [x] **Step 3: 编译**

两个程序集 0 error。`MechaLockOnTests` **23/23**（本计划 Task 1 已把例数 21→23，本节原写的 22 是笔误；删早退不改变「锁定态」下的任何行为，例数只随 Task 1 增加）。

> **这一步之后 Play 会立刻有软锁**——准星还是旧的（只变色不移动），但 `CurrentTarget` 已经常驻非空 ⇒ 只要视野内有敌人，准星就会一直是琥珀色、上半身开火会自动指向它。这是预期中间态，Task 3 / 4 会补齐。

---

## Task 3: `MechaLockOnDriver` 让相机只跟硬锁

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaLockOnDriver.cs`

- [x] **Step 1: 改相机入参**

`MechaLockOnDriver.cs:58`：

```csharp
// 改前
CameraController.Update(LockOnController.CurrentTarget);

// 改后
CameraController.Update(LockOnController.IsLockedOn ? LockOnController.CurrentTarget : null);
```

`MechaCameraController` **一行都不改**。理由：它全文不读 `IsLockedOn`，判断「跟不跟」的唯一依据是 `target == null`（`:92`）。传 null 时它会清空 `snapRemaining` / `isPulling` / `followVelocity` 并 `return`，同时 `ApplyAxisAccel(false)` 把锁定期间改小的轴加速度还原成 `sceneAccelTime` —— 行为完全正确。而软锁→硬锁时 `target` 从 null 变成有值，`:89` 的 `switched` 自然成立，**白送一次弹簧牵引**。

- [x] **Step 2: 在调用点上方补一句注释**

```csharp
// 只有硬锁才驱动相机：软锁也常驻选中目标，但相机必须归玩家。
CameraController.Update(LockOnController.IsLockedOn ? LockOnController.CurrentTarget : null);
```

- [x] **Step 3: 编译**

两个程序集 0 error；`MechaLockOnTests` + 两个架构护栏 **92/92**。

---

## Task 4: 测试补软锁语义

**Files:**
- Modify: `Assets/Tests/Editor/MechaLockOnTests.cs`

三个用例分别守住软锁的三条硬约束。

- [x] **Step 1: 软锁在没有按中键时也选目标**

```csharp
[Test]
public void SelectsTargetWithoutPressingMiddleButton()
{
    Targetable center = CreateTarget(new Vector3(0f, 0f, 10f));
    MechaLockOnController controller = CreateController();

    Assert.That(controller.IsLockedOn, Is.False, "中键没按过，不应该处于锁定模式。");

    controller.Update(false);

    Assert.That(controller.CurrentTarget, Is.SameAs(center), "软锁应在未锁定模式下也常驻选中框内目标。");
    Assert.That(controller.IsLockedOn, Is.False, "软锁不能把锁定模式打开。");
}
```

- [x] **Step 2: 按中键不改变已选中的目标**

```csharp
[Test]
public void TogglingLockOnKeepsTheSelectedTarget()
{
    Targetable center = CreateTarget(new Vector3(0f, 0f, 10f));
    MechaLockOnController controller = CreateController();
    controller.Update(false);
    Assert.That(controller.CurrentTarget, Is.SameAs(center));

    controller.ToggleLock();

    Assert.That(controller.IsLockedOn, Is.True);
    Assert.That(controller.CurrentTarget, Is.SameAs(center), "硬锁与软锁共用索敌规则，按中键只置模式位，不该换目标。");
}
```

- [x] **Step 3: 关掉硬锁后下一帧回到软锁**

```csharp
[Test]
public void TurningOffLockLeavesTheSoftTargetNextFrame()
{
    Targetable center = CreateTarget(new Vector3(0f, 0f, 10f));
    MechaLockOnController controller = CreateController();
    controller.Update(false);
    controller.ToggleLock();
    Assert.That(controller.IsLockedOn, Is.True);

    controller.ToggleLock();
    Assert.That(controller.IsLockedOn, Is.False);
    Assert.That(controller.CurrentTarget, Is.Null, "关闭锁定的当帧必须清空目标。");

    controller.Update(false);

    Assert.That(controller.IsLockedOn, Is.False);
    Assert.That(controller.CurrentTarget, Is.SameAs(center), "下一帧软锁应重新选中同一目标。");
}
```

- [x] **Step 4: 修正既有测试的误导性注释**

`TogglingOffClearsBothModeAndTarget` 的断言仍然成立（它不调 `Update`，所以看不到下一帧的软锁恢复），但方法名与断言会让后来人以为「关锁 = 没有目标」。在方法体末尾补一行注释：

```csharp
// 只验证关闭当帧；下一帧软锁会重新选中目标，见 TurningOffLockLeavesTheSoftTargetNextFrame。
```

- [x] **Step 5: 跑测试**

`run_tests`（`mode="EditMode"`、`test_names: ["MechaLockOnTests"]`）。**判据只认 `TestResults.xml`**。期望 26/26（21 原有 + Task 1 的 2 例 + 本 Task 的 3 例）。实测 **26/26**（`testcasecount="26" result="Passed"`），三新例均 `result="Passed"`；叠加两个架构护栏 69/69。

---

## Task 5: 场景加 `LockMarker` 四边框

**Files:**
- Modify: `Assets/Scenes/MechaSandbox.unity`

**前置：** Unity 必须启动、桥在线。场景改动一律走 MCP `execute_code`，不直接写 YAML。

- [x] **Step 1: 确认场景与现有结构**

`execute_code`：

```csharp
if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "MechaSandbox")
    throw new InvalidOperationException("当前不是 MechaSandbox");

GameObject crosshair = GameObject.Find("HUD/Crosshair");
if (crosshair == null) throw new InvalidOperationException("找不到 HUD/Crosshair");
if (crosshair.transform.Find("LockMarker") != null) throw new InvalidOperationException("LockMarker 已存在，不重复创建");

return crosshair.transform.childCount.ToString();
```

Expected: `"5"`（Top / Bottom / Left / Right / Center 五个图元）。实测 `children=5 names=Top;Bottom;Left;Right;Center; markerExists=False`。

- [x] **Step 2: 创建 LockMarker 与四条边**

```csharp
if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "MechaSandbox")
    throw new InvalidOperationException("当前不是 MechaSandbox");

GameObject crosshair = GameObject.Find("HUD/Crosshair");
if (crosshair == null) throw new InvalidOperationException("找不到 HUD/Crosshair");
if (crosshair.transform.Find("LockMarker") != null) throw new InvalidOperationException("LockMarker 已存在");

GameObject marker = new GameObject("LockMarker", typeof(RectTransform));
marker.transform.SetParent(crosshair.transform, false);
RectTransform markerRect = (RectTransform)marker.transform;
markerRect.anchorMin = new Vector2(0.5f, 0.5f);
markerRect.anchorMax = new Vector2(0.5f, 0.5f);
markerRect.pivot = new Vector2(0.5f, 0.5f);
markerRect.anchoredPosition = Vector2.zero;
markerRect.sizeDelta = new Vector2(28f, 28f);

string[] names = new string[] { "Top", "Bottom", "Left", "Right" };
Vector2[] anchorMins = new Vector2[] {
    new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(1f, 0f) };
Vector2[] anchorMaxs = new Vector2[] {
    new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
Vector2[] sizes = new Vector2[] {
    new Vector2(0f, 2f), new Vector2(0f, 2f), new Vector2(2f, 0f), new Vector2(2f, 0f) };

for (int i = 0; i < names.Length; i++)
{
    GameObject edge = new GameObject(names[i], typeof(RectTransform));
    edge.transform.SetParent(marker.transform, false);
    RectTransform rect = (RectTransform)edge.transform;
    rect.anchorMin = anchorMins[i];
    rect.anchorMax = anchorMaxs[i];
    rect.pivot = new Vector2(0.5f, 0.5f);
    rect.anchoredPosition = Vector2.zero;
    rect.sizeDelta = sizes[i];

    UnityEngine.UI.Image image = edge.AddComponent<UnityEngine.UI.Image>();
    image.color = new Color(1f, 1f, 1f, 0.5f);
    image.raycastTarget = false;
}

UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
    UnityEngine.SceneManagement.SceneManager.GetActiveScene());
return "ok";
```

**为什么用锚点而不是写死四个尺寸**：四条边的 `sizeDelta` 里有一个轴是 0（横向边高度 2、纵向边宽度 2），另一轴由锚点撑满父级。改标记尺寸只需改根节点 `sizeDelta`，四条边自动跟随——不重复写四套尺寸。

- [x] **Step 3: 给 `MechaCrosshair` 补五个序列化字段**

先把 Task 6 的 `MechaCrosshair.cs` 改完、编译通过（新字段必须先存在才能序列化）。然后：

```csharp
if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "MechaSandbox")
    throw new InvalidOperationException("当前不是 MechaSandbox");

GameObject crosshair = GameObject.Find("HUD/Crosshair");
MechaCrosshair component = crosshair.GetComponent<MechaCrosshair>();
if (component == null) throw new InvalidOperationException("Crosshair 上没有 MechaCrosshair");

Transform marker = crosshair.transform.Find("LockMarker");
if (marker == null) throw new InvalidOperationException("缺少 LockMarker");

UnityEditor.SerializedObject so = new UnityEditor.SerializedObject(component);
UnityEditor.SerializedProperty markerProp = so.FindProperty("<Marker>k__BackingField");
if (markerProp == null) throw new InvalidOperationException("MechaCrosshair 上没有 Marker 字段");
markerProp.objectReferenceValue = (RectTransform)marker;
so.ApplyModifiedPropertiesWithoutUndo();

UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
    UnityEngine.SceneManagement.SceneManager.GetActiveScene());
return "ok";
```

其余四个字段（`SoftColor` / `MarkerSmoothTime` / `MarkerHoldTime` / `MarkerLockedScale`）在 C# 里有 `= …` 默认值，Unity 反序列化时缺失即取默认值，**不必写入**。写 `Marker` 是必须的——场景对象引用无法在 C# 里给默认值。

> **执行补记（计划漏项）**：`LockedColor` 不是新字段，场景里早存着旧值 `{1, 0.8, 0.2, a: 1}`。改代码里的默认值为 `a: 0.9` 对已序列化的字段**不生效**——Unity 只补缺失的键，不覆盖已有的。必须额外用 `SerializedObject` 显式写 `<LockedColor>k__BackingField`，否则硬锁标记会是 alpha 1 而不是设计值 0.9。

- [x] **Step 4: 保存场景并核对 diff**

```csharp
UnityEditor.SceneManagement.EditorSceneManager.SaveScene(
    UnityEngine.SceneManagement.SceneManager.GetActiveScene());
return "saved";
```

然后 `git diff --stat Assets/Scenes/MechaSandbox.unity`：**删除行必须是 0**。若出现删除（例如 `PlayerVirtualCinema.m_LocalPosition.x` 被回写），用 `edit` 把 YAML 改回去再 `EditorSceneManager.OpenScene` 重载，然后重新保存核对。

> **实测结果**：首次保存 `+347 −2`，两条删除是
> `-  <LockedColor>… a: 1`（被改成 `a: 0.9`，**设计改动本身**）与
> `-  m_LocalPosition: {x: 0.71409106 …}`（`PlayerVirtualCinema` 被运行时浮点回写成 `0.7227187`，**要撤销的那条**）。
> 用 `edit` 把 YAML 改回 `0.71409106`，再 `OpenScene` 重载让内存与磁盘一致。终态 `+346 −1`，唯一删除就是 `LockedColor` 的 alpha——判据应理解为「删除行只允许是本次设计改动」，而不是绝对的 0。

---

## Task 6: 重写 `MechaCrosshair`

**Files:**
- Modify: `Assets/Scrips/UI/MechaCrosshair.cs`

**顺序**：先写代码（Step 1-4），再回 Task 5 Step 3 写场景字段。

- [x] **Step 1: 类声明与字段**

```csharp
using System;
using UnityEngine;
using UnityEngine.UI;

// 屏幕准星：中心十字常驻并按枪口方向固定，锁定标记跟随当前目标。
[DefaultExecutionOrder(100)]
public class MechaCrosshair : MonoBehaviour
{
    [field: SerializeField] public MechaPlayer Player { get; private set; }

    [field: SerializeField] public Image[] Parts { get; private set; }

    [field: SerializeField] public RectTransform Marker { get; private set; }

    [field: SerializeField] public Color IdleColor { get; private set; } = new Color(0f, 0f, 0f, 0.6f);

    [field: SerializeField] public Color SoftColor { get; private set; } = new Color(1f, 1f, 1f, 0.5f);

    [field: SerializeField] public Color LockedColor { get; private set; } = new Color(1f, 0.8f, 0.2f, 0.9f);

    [field: SerializeField, Min(0.01f)] public float MarkerSmoothTime { get; private set; } = 0.06f;

    [field: SerializeField, Min(0f)] public float MarkerHoldTime { get; private set; } = 0.15f;

    [field: SerializeField, Min(1f)] public float MarkerLockedScale { get; private set; } = 1.15f;

    private Camera viewCamera;
    private Canvas rootCanvas;
    private Vector2 markerPosition;
    private Vector2 markerVelocity;
    private float holdRemaining;
    private bool hasMarker;
    private float markerScale;
}
```

**`[DefaultExecutionOrder(100)]` 为什么是必需的**：`CinemachineBrain` 身上没有 `[DefaultExecutionOrder]`（顺序 0），相机变换在它自己的 `LateUpdate` 里 `PushStateToUnityCamera` 才写入。本场景 `m_UpdateMethod: 2` 是 `SmartUpdate`，而 SmartUpdate 的 Fixed 路径只在 `m_BlendUpdateMethod == FixedUpdate` 时调 `ProcessActiveCamera`（默认 `LateUpdate`，不满足），所以相机**每帧都在 LateUpdate 阶段定稿**。准星在 `Update` 里投影会拿到上一帧矩阵，快速甩视角时偏 67~304 px。标 `100` 保证排在 Brain（0）之后。

- [x] **Step 2: `Awake` 解析依赖**

```csharp
private void Awake()
{
    if (Player == null)
    {
        throw new InvalidOperationException(nameof(MechaCrosshair) + " 未接线 " + nameof(MechaPlayer) + "，读不到锁定状态。");
    }

    if (Parts == null || Parts.Length == 0)
    {
        throw new InvalidOperationException(nameof(MechaCrosshair) + " 没有可改色的准星图元。");
    }

    if (Marker == null)
    {
        throw new InvalidOperationException(nameof(MechaCrosshair) + " 未接线 " + nameof(Marker) + "，锁定标记不会显示。");
    }

    viewCamera = Player.MainCameraTransform.GetComponent<Camera>();
    if (viewCamera == null)
    {
        throw new InvalidOperationException(
            nameof(MechaCrosshair) + " 的主相机上没有 " + nameof(Camera) + "，无法把目标投影到屏幕。");
    }

    rootCanvas = Marker.GetComponentInParent<Canvas>().rootCanvas;
    if (rootCanvas == null)
    {
        throw new InvalidOperationException(nameof(MechaCrosshair) + " 的标记不在 Canvas 下，投影没有画布尺寸可用。");
    }

    for (int i = 0; i < Parts.Length; i++)
    {
        Parts[i].color = IdleColor;
    }

    markerPosition = Vector2.zero;
    markerScale = 1f;
    ApplyMarker(IdleColor);
}
```

- [x] **Step 3: `LateUpdate` 三态**

```csharp
// 投影必须晚于 CinemachineBrain 写相机，否则标记会落后一帧。
private void LateUpdate()
{
    MechaLockOnController lockOn = Player.LockOnDriver.LockOnController;
    Targetable target = lockOn.CurrentTarget;

    UpdateMarker(target, lockOn.IsLockedOn);
}

private void UpdateMarker(Targetable target, bool isLockedOn)
{
    Vector2 wanted = Vector2.zero;
    Color wantedColor;
    float wantedScale;

    if (target == null)
    {
        // 目标刚离开时先原地停一会，避免贴边徘徊导致标记在目标与中心之间来回飞。
        if (hasMarker && holdRemaining > 0f)
        {
            holdRemaining -= Time.deltaTime;
            ApplyMarker(SoftColor, 1f);
            return;
        }

        hasMarker = false;
        wantedColor = IdleColor;
        wantedScale = 1f;
    }
    else
    {
        hasMarker = true;
        holdRemaining = MarkerHoldTime;
        wanted = ProjectToCanvas(target.LockPoint.position);
        wantedColor = isLockedOn ? LockedColor : SoftColor;
        wantedScale = isLockedOn ? MarkerLockedScale : 1f;
    }

    markerPosition = Vector2.SmoothDamp(markerPosition, wanted, ref markerVelocity, MarkerSmoothTime);
    ApplyMarker(wantedColor, wantedScale);
}

private Vector2 ProjectToCanvas(Vector3 worldPosition)
{
    Vector3 viewport = viewCamera.WorldToViewportPoint(worldPosition);
    Rect rect = rootCanvas.pixelRect;
    return new Vector2((viewport.x - 0.5f) * rect.width, (viewport.y - 0.5f) * rect.height);
}

private void ApplyMarker(Color color, float scale)
{
    Marker.anchoredPosition = markerPosition;
    markerScale = Mathf.Lerp(markerScale, scale, 1f - Mathf.Exp(-Time.deltaTime / MarkerSmoothTime));
    Marker.localScale = new Vector3(markerScale, markerScale, 1f);

    for (int i = 0; i < Marker.childCount; i++)
    {
        Image edge = Marker.GetChild(i).GetComponent<Image>();
        if (edge != null)
        {
            edge.color = color;
        }
    }
}
```

**几个必须理解的细节：**

1. **坐标系**：`Marker` 的锚点是 `(0.5, 0.5)`，所以 `anchoredPosition` 天然就是「相对屏幕中心的偏移（canvas 单位）」。**乘法必须是画布单位**：用 `((RectTransform)rootCanvas.transform).rect`（本例 1920×934.27），不是 `rootCanvas.pixelRect`（1418×690）。
2. **`Marker.localScale` 的插值**用的是和位移同一条指数曲线（`1 - exp(-dt/T)`），保证缩放和位移同步收尾；不要用 `Mathf.Lerp(a, b, dt)`——那样帧率一变速度就变。
3. **`hasMarker` 只在「曾经有目标」时有效**：进入场景时 `hasMarker = false`，第一次 `Update` 没有目标就直走 `wanted = zero` 分支，不会误触停留逻辑。
4. **`holdRemaining` 在每次有目标时重置为 `MarkerHoldTime`**，所以目标只是抖出框一帧时，标记原地不动。
5. ~~**`ApplyMarker` 里遍历 `Marker.childCount` 而不是新存一个 `Image[]`**：四条边是 `LockMarker` 的子物体，用 `childCount` 就够，不新增字段。~~

> **2026-11-15 修订（第 1 条是 bug，不只是措辞）**：`pixelRect` 与 `rect` 在 CanvasScaler 下不相等，用错了单位后标记会按 `Screen/CSS` 比例偏离目标，**偏移量与离屏幕中心的距离成正比**——静止在中心时误差 ≈ 4 px 看不出来，一旦目标偏到 0.76 视口处误差就到 **96 px**。用户报「软锁状态下角色移动后 UI 会偏离锁定对象」，实测复现：`Screen=1418×690`、`scaleFactor=0.7385`、`canvas.pixelRect=1418×690`、`canvasRect.rect=1920×934.27`，两套单位比值 1.354，实测屏幕误差 96.45 px，`deltaXY=(-96.36, 4.14)`。改成 `rect` 后四个位置（含 ±8 m 横移、上下 4 m、近距 5 m）`SCREEN_ERR_PX` 全为 **0.00**，101/101 测试通过。
>
> 判据：`RectTransformUtility.WorldToScreenPoint(null, Marker.position)` 与 `camera.WorldToScreenPoint(target.LockPoint.position)` 的距离，这才是「标记有没有落在目标上」的唯一度量；比 `anchoredPosition` 与期望值更直接。

> **2026-11-13 修订**：第 5 条已作废。用户看过实际效果后要求把「四条边围成的方框」改成「四角各一个 ∟ 括号」，于是 `LockMarker` 变成 4 个 `Corner*` 子物体、每个再带 `H_*`/`V_*` 两条臂，共 8 个 `Image`，层级深了一层。`childCount` 不能再直接当「边的数量」用，改为 `Awake` 里 `GetComponentsInChildren<Image>(true)` 缓存成 `markerEdges`，`ApplyMarker` 只遍历这个数组——顺带避免每帧 `GetChild + GetComponent`。

- [x] **Step 4: 编译**

两个程序集 0 error。此时 `Marker` 还是 null（场景没写），所以**不要进 Play**——`Awake` 会抛「未接线 Marker」。回 Task 5 Step 3 写场景字段，再 Task 5 Step 4 保存。

---

## Task 7: Play 验收

**执行结论（2026-11-13）：8 过 1 未过。** Step 1-6、8、9 通过；Step 7（甩视角矩阵滞后）**未建立可信判据**，详见该步。

**方法学教训（本轮踩坑，后续 Play 验收复用）**：MCP `execute_code` 调用期间 Unity 主线程被占，`Time.deltaTime` 会被拍大到 **0.14~0.33 s**；而 `MechaCameraController.Pull` 的半隐式欧拉稳定上限是 `dt < 2/ω = SwitchPullSmoothTime = 0.1 s`。一旦在牵引期间用 MCP 逐次采样，弹簧会发散、相机被甩到朝后、所有目标视口 z<0、`CurrentTarget` 卡在 null。**这不是产品缺陷，是测量手段污染了被测对象。** 正确做法：用 `EditorApplication.update` / `Camera.onPreCull` 在引擎自己的帧流里驱动和采样，把结果写文件，MCP 只在最后读文件。

**前置：** Unity 前台运行（失焦时游戏循环停摆，`Time.frameCount` 会停在 1~2）、Console 无 error。

- [x] **Step 1: 启动自检**

`execute_code` 取四条：`MechaLockOnDriver` 存在且 `order == -100`、`MechaCrosshair` 存在且 `order == 100`、`Camera.main` 非空、场景 3 个 `Targetable` 全部 `IsAvailable`。任一不满足先修再往下。

- [x] **Step 2: 软锁常驻**

不按任何键，把相机转向最近的一个 `Targetable`（约 `(3.13, 0, 0)` 那个 `Enemy`）。

Expected:
- `IsLockedOn == false`
- `CurrentTarget != null`（这是软锁的核心判据）
- 标记为白色 `1/1/1/0.5`、缩放 1.0×（读 `Marker` 四个子 `Image` 的 `color`）
- 中心十字仍是 `IdleColor` 黑

- [x] **Step 3: 按中键升硬锁**

实测：`sameRef=True lock=1`；90 帧后 `edge=RGBA(1,0.8,0.2,0.9) scale=1.150 want=15.68 fwd=15.60 angleErr=0.08`。

Expected:
- `IsLockedOn == true`
- `CurrentTarget` **是同一个对象引用**（不是换了一个）
- 标记变成琥珀 `1/0.8/0.2/0.9`、缩放约 1.15×
- 相机开始收敛到目标（读 `pov.m_HorizontalAxis.Value`，期望若干帧内 `angleErr` 接近 0）

- [x] **Step 4: 再按中键回软锁**

实测：关锁当帧 `lock=0 cur=NULL`；`+1f` 即 `cur=Enemy (Right) edge=RGBA(1,1,1,0.5)`；`+5f` 仍同一目标、标记未飞走。

Expected: 当帧 `CurrentTarget == null`；下一帧 `CurrentTarget` 重新等于原目标；`IsLockedOn == false`；标记回白色且**没有飞走**（因为它一直在目标上）。

- [x] **Step 5: 标记跟随**

实测（每帧推目标 0.05 m）：`lag` 从 1.5 px 单调增到 13.9 px（追而非硬贴）；停手后 30 帧内收敛到 **1.33 px**。

不按键，横向移动目标（`execute_code` 改 `Targetable` 父物体 `transform.position.x`），逐帧记录 `Marker.anchoredPosition`。

Expected: 跟随有过程（不是逐帧硬贴），静止后收敛到目标投影位置；`SmoothDamp` 的收敛行为在 4 帧左右完成大半。

- [x] **Step 6: 出框停留**

实测（一次移走全部 3 个目标）：`cur` 当帧变 NULL；标记在 `(108.2, 49.8)` 原地保持到 t≈0.10 s，之后回飞，t≈0.49 s 收敛到 `(0.0, 0.0)`，颜色已变 `RGBA(0,0,0,0.6)`。

把目标移出矩形（横向足够远，或在框内没有其它候选的前提下把相机转开）。

Expected: `CurrentTarget` 当帧变 null；`Marker.anchoredPosition` **原地不动约 0.15 s**；之后飞回 `(0, 0)`；颜色变 `IdleColor`。

> 注意场景有 3 个 `Targetable`：只移走一个时系统会换锁到别的，`CurrentTarget` 不会变 null。要验证「框内无目标」必须把所有候选一起移走（2026-11-08 踩过这个假失败）。

- [ ] **Step 7: 甩视角量偏移 —— 未通过（测量方法失效，判据未建立）**

两条失败原因：

1. **`EditorApplication.update` 在 `LateUpdate` 之前**，用它采样读到的是「本帧相机尚未定稿」的状态，与准星 `LateUpdate`（order 100）不在同一时序点，差值无意义。正确采样点是 `onPreCull`（Brain 已定稿、LateUpdate 已写完）。
2. 换到 `onPreCull` 那次只取到静止态一个点（`差=0.00 px`），甩视角的 6 帧没落盘——写盘与 `swing` 标志的时序没对齐。

**已确定**：静止态、`MarkerSmoothTime≈0` 时差值为 **0.00 px**；`lateUpdateOrder=100` 经反射读回确认。**未确定**：甩视角期间的矩阵滞后量级。

可信结论仍然只有源码链（DETAILS「Q15 时序核查」），缺实测读数。

保持软锁锁定目标，快速左右甩相机，用 `execute_code` 在同一帧取「目标真实视口坐标」与「`Marker.anchoredPosition` 反算的视口坐标」，两者差值应在数像素内。

Expected: 差值 **< 10 px**。若明显偏大（可达数百 px），说明 `[DefaultExecutionOrder(100)]` 没生效或标记没走 `LateUpdate`。

- [x] **Step 8: 瞄准两条路径**

用反射直调 `MechaFiringAim.GetAimPoint(cameraTransform)` 两条路径都测了：

| 情形 | aimPoint | 期望 | delta |
|---|---|---|---|
| 软锁有目标 | `(-3.000, 1.154, 8.000)` | `CurrentTarget.LockPoint.position` | **0.000000** |
| 全部目标 `SetAvailable(false)` | `(-5.701, 1.255, 4.126)` | `cam.pos + forward × AimDistance` | **0.000000** |

> 注：计划写的「读 `aimTarget.position`」在本场景测不出来——它是腰部扭角推算出的**中间量**（`spine.position + waistDirection × AimDistance`），与准星点不是同一个量，实测 `delta=1.4895`。真正的输出判据是 `GetAimPoint`。

开一枪（`Fire`）分别在不锁定与锁定状态下，读 `MechaFiringAim` 的 `aimTarget.position` 与期望点，`delta` 应为 `0.0000`：
- 软锁 / 硬锁有目标 → `CurrentTarget.LockPoint.position`
- 无目标 → `cameraTransform.position + forward * AimDistance`

- [x] **Step 9: Console 与回归**

最后停 Play 后 `read_console(types=["error"])` 返回 `[]`。回归：`MechaLockOnTests` + `MechaArchitectureTests` + `CombatArchitectureTests` **95/95**（`testcasecount="95" result="Passed"`）。

> 说明：计划的「硬锁那轮 135/135」是全量 EditMode 的数；本次只跑与锁定相关的三类，未跑全量。

Console 必须为 `[]`（`read_console` 的 `types: ["error"]`）。然后跑全量机娘回归，`MechaLockOnTests` 26/26，机娘全部计算类 + 架构护栏全绿（硬锁系统那一轮是 135/135，本次只应增加 4 例）。

---

## Task 8: 更新 `AGENTS.md`

**Files:**
- Modify: `AGENTS.md`

- [x] **Step 1: Lock-on 段补软锁**

在 `**Lock-on (AC6-style light lock).**` 的三条职责列表里改 `MechaLockOnController` 那一条，并补一句关于软锁：

- `MechaLockOnController` 的**选目标每帧都在跑**，所以没有硬锁时也在选（软锁）；`IsLockedOn` 只表示中键打开的模式，不表示「有没有目标」。

在 `**`CurrentTarget` is the single public outlet.**` 那段之后补一段：

```markdown
Soft lock is the same query with the lock mode off: `CurrentTarget` is non-null
whenever a target is inside the rect, press or no press. The camera is the one
consumer that must tell the two apart, so `MechaLockOnDriver` filters at the call
site (`IsLockedOn ? CurrentTarget : null`) instead of adding a second accessor —
`DefaultExecutionOrder` on the crosshair (`+100`) is what makes that filter safe
to read on the same frame, because `CinemachineBrain` has no execution order of
its own and only writes the camera transform in its `LateUpdate`.
```

- [x] **Step 2: 补准星的执行顺序**

在讲 `[DefaultExecutionOrder(-100)]` 那段后面补：`MechaCrosshair` 用 `+100`，理由与 driver 相反——driver 要「早于消费者」，准星要「晚于生产者」（`CinemachineBrain` 顺序 0、在 `LateUpdate` 写相机）。**这两处是全工程仅有的两处执行顺序声明，且方向相反，不要合并理解。**

- [x] **Step 3: 更新准星描述**

> **执行补记**：`AGENTS.md` 此前**完全没有准星段落**（只有 `CurrentTarget` 那段顺带提了一次 "the crosshair"），所以这里不是「改」而是「新建一节」。同时补了两处计划外的内容：
> ① 文件树里一直没有 `Scrips/UI/` 这一层——`MechaCrosshair.cs` 从硬锁那轮起就在那儿，本次一并登记；
> ② 在弹簧那段补了 `omega * dt < 2` 的稳定条件。这条来自 Task 7 的实测翻车：MCP 阻塞把 dt 拍到 0.33 s 时相机被甩到朝后，反查出 `Pull` 在 < 10 fps 时发散。

把「准星固定屏幕中心、锁定变色」改成「中心十字固定且不变色，锁定标记跟随当前目标」的三态描述（无目标 / 软锁 / 硬锁 各自的颜色与缩放）。「中心十字固定且不变色，锁定标记跟随当前目标」的三态描述（无目标 / 软锁 / 硬锁 各自的颜色与缩放）。

---

## Task 9: 提交（需用户单独授权）

- [ ] **Step 1: 等用户明确说「提交」后再执行**

```bash
git add Assets/Scrips/UI/MechaCrosshair.cs \
        Assets/Scrips/Targeting/TargetingService.cs \
        Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaLockOnController.cs \
        Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaLockOnDriver.cs \
        Assets/Scenes/MechaSandbox.unity \
        Assets/Tests/Editor/MechaLockOnTests.cs \
        AGENTS.md docs/superpowers/plans/2026-11-13-mecha-soft-lock.md
git commit -F <仓库外临时文件>
```

`git add` 不带 `.csproj`；中文 message 写仓库外临时文件再 `git commit -F`。

---

## 自检

| 风险 | 判据 / 应对 |
|---|---|
| 软锁让相机也跟着走 | driver `:58` 的三元过滤是唯一防线。Play Step 2 必须同时确认 `CurrentTarget != null` **且** `IsLockedOn == false` **且** 相机没动 |
| `Marker` 为 null 导致 `LateUpdate` 空引用 | Task 6 Step 2 在 `Awake` 抛明确异常；先做完 Task 5 Step 3 再进 Play |
| 标记跟随偏 1 帧（甩视角时贴在敌人旁边） | `[DefaultExecutionOrder(100)]` + `LateUpdate`。Play Step 7 是唯一验证手段，**判据 < 10 px** |
| `[DefaultExecutionOrder(100)]` 与其他晚执行脚本冲突 | 本工程目前没有别的正数顺序。若将来引入，改这个值时只改一处并重新跑 Play Step 7 |
| 目标贴边徘徊导致标记来回飞 576 px | `MarkerHoldTime 0.15 s` 原地停留。若 Play 仍觉得抖，加大该值；**不要改成给标记单独的迟滞框**——那会让标记与 `CurrentTarget` 说两套话 |
| 软锁静止时不换目标（敌人自己走动） | 已知行为：`TrySwitch` 由 `isPlayerDriving` 门控。Play 观察后再决定是否放开为 `isPlayerDriving || !IsLockedOn`。放开前先确认 0.05 迟滞能压住屏幕位置抖动 |
| 容差改动影响遗留 `Player` | **圆形版 `FindBestTarget` 不动**，只有矩形版 `PickBestInRect` 改。遗留栈右键锁定行为零变化；`CombatArchitectureTests` / `MechaArchitectureTests` 应保持绿 |
| 容差 `5e-4` 选大了导致「真的更近」被当成打平 | 5e-4 ≈ 0.96 px @1920。两个测试点 `x=1.99`（0.94 px，判打平）与 `x=1.98`（1.87 px，不判打平）就是这条边界的两侧。Play 时若觉得锁敌「总选远的」，先怀疑容差过大 |
| 场景保存把运行时浮点回写落盘 | Task 5 Step 4 的**删除行必须为 0** 是硬判据（Task 7 准星那轮踩过 `PlayerVirtualCinema.m_LocalPosition.x`） |
| 只移走一个目标就断言「框内无目标」 | 场景有 3 个 `Targetable`，系统会换锁。必须把所有候选取走（2026-11-08 的假失败） |
| 新序列化字段在场景里是默认值 | `SoftColor` 等四个有 C# 默认值可不写；`Marker` 是对象引用，**必须**写入场景 |
| `Marker.localScale` 插值随帧率变化 | 用 `1 - exp(-dt/T)`，不用 `Mathf.Lerp(a, b, dt)` |
| 开火淡入只有 0.05 s（3 帧）导致抬手时腰跳 | 已知：`Mecha.asset:2196` 的 `_FadeDuration = 0.05`。Play Step 8 顺带看一次抬手，若跳变明显再单独调这个值（不在本计划范围） |
| 工程出现正数 `[DefaultExecutionOrder]`（首例） | Task 8 Step 2 必须写进文档，否则下一个人会以为全工程只有 `-100` 一处 |

---

## 遗留（不在本计划内）

- 遗留 `Player` 栈的圆形版 `FindBestTarget`（`TargetingService.cs:72-73`）仍有同一个 `Mathf.Epsilon` 问题，按「只整理当前任务触及的子树」规则**本期不动**；将来动遗留栈时一并换成同一个 `ViewportTieTolerance`。
- 软锁静止时不换目标（`isPlayerDriving` 门控），Play 后按需放开。
- 开火淡入 `0.05 s` 在抬手时可能跳腰，需单独调 `_FadeDuration`。
- 标记的血条 / 目标名 / 距离数字 / 命中反馈。
- 遮挡判定（目标被墙挡住时是否还标）。
- 手柄的软锁 / 硬锁输入。
- `Mecha.asset` 的 `LockedAxisAccelTime` 用户手调值 `0.1` 是否采纳（硬锁那轮遗留，仍未定）。
- 既有 3 条测试失败（Toon 环境光 / PlayerInput 生命周期 / 布料 SideHair）未修。
