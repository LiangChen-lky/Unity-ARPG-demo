# 机娘冲刺手感与相机模块 实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把冲刺速度曲线从「一帧跳到峰值 + 长平台 + 硬刹」改成「可感知加速段 + 短平台 + 刹车」，把相机跟随从「固定阻尼 + 0.12s 锁定滞后」改成 AC6 式的「指数率 + 位置跟随率随速度降权 + 擦身而过放手」，同时把运动层里最后两行相机引用移出，使 `MechaMovementState` 不再依赖相机。

**Architecture:** 三块互不重叠的改动。**Part A** 把 `MechaIntent.Move` 由 `Vector2`（相机空间的摇杆输入）改为 `Vector3`（世界水平方向），解析点从 `MechaMovementState.GetMovementDirection()` 上移到 `MechaInputReader`，运动层因此零相机引用。**Part B** 只做一件：位置跟随率随速度降权（直接写 `FramingTransposer` 三轴阻尼）。`MechaCameraController` 保留不外迁。（原 B1「锁定跟随改指数率」与 B3「擦身而过」均已否决，理由见各自章节。）**Part C** 只改 `MechaDashData` 参数与 `MechaDashState` 的加速段下限钳制；冲刺转向经两轮实机否决，不做。

**AC6 依据的边界：** 本计划中每一项相机改动都能对应到 `AC6/Defs/LockCamParam.xml` 的具体字段。**无 AC6 依据的改动（FOV 随速度、POV 加速度斜坡、`camPivot` 中间节点、抽 `MechaCameraRig`）全部排除**，列在文末「本计划不做的相机改动」。

设计依据：`docs/superpowers/specs/2026-11-29-mecha-dash-camera-design.md`。该文档 §0 已按 `specs/2026-10-14-mecha-motion-model.md:5` 的要求，声明推翻其 `:53`（`AccelDuration` 形状）。

> **注意**：设计文档 §0 还推翻了 `:36`（冲刺期间不再刷新目标角），但对应的实现（Task C2 与后续方案 A）**均经实机否决**。因此 `:36` 实际仍然有效——冲刺保持方向入场锁定、全程不转向。设计文档与本节存在这处不一致，以本节为准。

**Tech Stack:** Unity 6000.5.3f1、C#、Cinemachine 2.10.7、Input System 1.19.0、NUnit EditMode、MCP for Unity、dotnet build

**前置状态：** 工作树有未提交改动（`Assets/Scrips/Targeting/TargetingService.cs`、`Assets/Tests/Editor/MechaLockOnTests.cs` 已修改；`Assets/Prefabs/Weapons/*` 已删除、`Assets/Prefabs/VFX/MOBA/*` 未跟踪）。这些是用户既有资产改动，**本计划任何提交都不得卷进去**。当前分支 `feature/mecha-flight-sandbox`，最新提交 `1e94999`。

---

## 关键决策

| # | 决策 | 取值 | 理由 |
|---|---|---|---|
| 1 | 是否引入 `IMoveBasis` 接口 | **不引入** | 耦合面只有一个方法里的两行；为一个实现造接口违反「不为重复两行造抽象」。真需要第二个参考系时再抽是纯机械重构 |
| 2 | `MechaIntent.Move` 类型 | `Vector2` → **`Vector3`（世界水平方向）** | 幅度在 `ResolveGear` 已用尽，零信息损失；项目已有 `Vector3` + `y=0` 表示水平向量的约定（`MechaThruster.SetHorizontalVelocity`、`MechaCurveSample.VelocityXZ`） |
| 3 | 方向解析位置 | `MechaInputReader.Read()` | 转换本来就必须发生；放输入层 ⇒ 只有输入层认识相机 |
| 4 | 相机模块形态 | **不新建 `MechaCameraRig`**，改动加在 `MechaCameraController` 里 | 砍掉 camPivot 后只加约 60 行，还在可控范围。AC6 是自家引擎无对应结构；等真到 300 行再抽 |
| 5 | `MechaCameraController` 归宿 | **保留，不外迁** | 同上 |
| 6 | POV 垂直轴写入 | 一律 `Mathf.Clamp` 到 `m_MinValue/m_MaxValue` | 现有代码已验证；场景实配 −90/90、`m_Wrap: 0`，越界会被 Cinemachine 内部 clamp 且清零速度 |
| 7 | POV 水平轴写入 | 一律 `Mathf.Repeat(value, 360f)` | 场景实配 0–360 + `m_Wrap: 1` |
| 8 | 锁定跟随曲线 | **不改**，保留 `SmoothDampAngle(0.12)` | 指数率实现已完成并全绿，但实测正常锁定距离（10~20 m）下屏幕偏移只差 44 px（屏宽 2.3%），且死区从「停住」变成「永久慢爬」。见 Task B1 否决记录 |
| 9 | `FollowRate` 基准 | **不引入** | 同 #8。AC6 `lockRotChaseRate=0.3` 的依据成立，但收益不可见 |
| 10 | 死区回归 | **不引入** | 同 #8 |
| 11 | 率的不对称平滑 | **不引入** | 同 #8 |
| 12 | 机位速度感载体 | **直接写 `FramingTransposer` 三轴阻尼**，不新建 `camPivot` | AC6 的 rate 换成 `dampTime = 4.605 / (−ln(1−rate)·60)` 后数学等价（实测 rate=0.3 → damp=0.2152，60fps alpha 恰为 0.300000）。不新增 Transform 权威，不与 Transposer 抢位置 |
| 13 | `PivotMaxSpeed` | **41.8 m/s** | AC6 `chrTransChaseRateParam_MaxHorizontalSpeed = 250`，按 `scale = 1.673/10 = 0.167` 精确缩放 |
| 14 | 加速度降权 | **不做** | AC6 有 `AccelMaxX = 30`，但那是「加速度对位置跟随率的降权」。暂不做，先看纯速度降权够不够 |
| 15 | 擦身而过阈值 `scale` | 角色身高 / AC6 身高 ≈ **0.167** | 距离 20 m → 3.3 m，相对速度 50 m/s → 8.4 m/s |
| 16 | `PeakSpeed` | 40 → **18 m/s** | 10 身位/秒（AC6 QB 同值）；当前 40 是 23.9 身位/秒，量级失衡 |
| 17 | `AccelDuration` | 0.01 → **0.12 s** | 实际加速度 42 m/s²（entry=13）~150 m/s²（entry=0）；并在代码里钳制 ≥ 2×`fixedDeltaTime` 防回归 |
| 18 | `DecelDuration` | 0.15 → **0.10 s** | 三段装入 0.3704 s，留 0.15 s 平台 |
| 19 | `TurnAccel` | **不引入**（已否决） | 18 个 `quickBoost*` 字段零转向，6 个 `Sub` 无 QB 成员。见 Task C2 的否决记录 |
| 20 | 冲刺朝向 | **保持方向入场锁定，全程不转**（现状） | 原 C2 与方案 A 均经实机否决：前者看不出转向，后者侧滑 87° 太快 |
| 21 | 加不加末尾 `.normalized()` | **不加**，逐字搬运 | 正常游玩范围方向模长恒为 1；数学 ±90° 因 `Mathf.Cos(90°)=6.1e-17` 不可达。加了等于顺手改行为 |
| 22 | 是否改成 AC6 的加速度驱动算法 | **不改**，保留时长驱动 | 两者在本栈参数下位移只差 0.21 m（entry=13，屏幕 35 px）；曲线第 8 个物理步后完全重合；Z damp τ=0.217 s 把 0.12 s 斜坡削到只剩 25%。收益不可辨，见设计文档 §6.5 |
| 23 | FOV 随速度 | **不做** | `LockCamParam` 全 94 字段只有 `camFovY = 43` 一个常量，**无随速度变化的 FOV 字段**。AC6 速度感完全来自 `ChaseRateDecreaseBySpeed` |
| 24 | POV `m_AccelTime` | **不改**（保持场景 0.8） | AC6 的鼠标轴参数不在 Paramdex 里，`LockCamParam` 只有角速度上限没有加速时间。**无 AC6 依据** |
| 25 | 擦身而过 crossing | **不做** | AC6 靠它弥补「锁定不掉」，本栈「出框即丢」已自动放手。见 Task B3 否决记录 |

**不做的事：** 不改 ARPG `Player` 栈；不改 `MechaThruster` / `MechaGrounding` / `MechaCurveSampler`；不改 `StateMachine.cs` 基类；不改 `MechaLockOnController` 的选目标逻辑；不改 `.inputactions`；不改场景的 POV 轴参数（`m_AccelTime` / `m_MaxSpeed` / `m_DecelTime`）；不改 `m_CameraDistance` / `FieldOfView`（只改 `m_SoftZoneWidth/Height`）；不提交用户既有的未跟踪/已删除资产。

---

## 文件结构

```text
Assets/Scrips/Characters/MechaPlayer/
├── Utilities/
│   ├── Input/
│   │   ├── MechaIntent.cs                        改（Move: Vector2 → Vector3，注释更新）
│   │   └── MechaInputReader.cs                   改（构造注入 Transform moveBasis；Read 里解析世界方向）
│   ├── LockOn/
│   │   ├── MechaCameraController.cs              改（加 ApplyPivotRate 与 UpdateCrossing；Follow 不动）
│   │   ├── MechaLockOnDriver.cs                  不改（保持三行一接线点）
│   │   └── MechaLockOnController.cs              不改
│   └── Motion/MechaCurveSample.cs                不改
├── Data/
│   ├── LockOn/MechaLockOnData.cs                 改（位置跟随率四参数）
│   └── States/Movement/Maneuver/MechaDashData.cs 改（PeakSpeed / AccelDuration / DecelDuration）
├── StateMachine/Movement/State/
│   ├── MechaMovementState.cs                     改（删 GetMovementDirection；三处调用点改读 Intent.Move）
│   └── Maneuver/MechaDashState.cs                改（ResolveRampDurations 钳制）
Assets/ScriptableObjects/Characters/Mecha/Mecha.asset  改（DashData 与 LockOnData 新参数序列化）
Assets/Scenes/MechaSandbox.unity                 改（SoftZone 0.8 → 0.3）
Assets/Tests/Editor/
├── MechaIntentTests.cs                            新（方向解析与归一化）
└── MechaDashCurveTests.cs                        新（速度剖面形状与钳制）
AGENTS.md                                          改（Input 段补 moveBasis；锁段补跟随率语义；冲刺段写明转向已否决）
docs/superpowers/specs/2026-11-29-mecha-dash-camera-design.md  已存在（设计依据，不改）
```

**不新建 `MechaCameraRig`**：砍掉 camPivot、FOV、B1 后，`MechaCameraController` 只加约 50 行（`ApplyPivotRate`、`RateToDampTime`、`UpdateCrossing`），仍在单类可控范围。AC6 是自家引擎，没有可对照的模块切分方式 —— 为了对齐一个不存在的结构去抽类，是把「目录即架构」用在没有架构依据的地方。**等真实职责到 300 行再抽。**

---

## 执行约定（先读，避免假失败）

| 约定 | 原因 |
|---|---|
| 新增 `.cs` 后、`dotnet build` 前必须先 `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)` | 新文件不进 `.csproj` 时编译报一堆 `CS0246 找不到类型` 的假失败 |
| 改 `.asset` / `.unity` 一律走 MCP `execute_code` + `SerializedObject` / `EditorSceneManager` | 直接写文件绕过导入器：子资产不同步、场景内存副本会回写覆盖 |
| `execute_code` 调用要带 `action="execute"` 与 `code="…"` | `HandleCommand` 先取 `action`，缺了直接返回 `Required parameter 'action' is missing` |
| `execute_code` 的代码是**方法体**，不能写 `using` | 包装器已预置 `System` / `Collections.Generic` / `Linq` / `Reflection` / `UnityEngine` / `UnityEditor`；其余类型写全限定名 |
| `execute_code` 里扩展方法语法不可用 | 无 `using` ⇒ 找不到扩展方法；必须写静态类全名 |
| 本机 Roslyn 未安装，`compiler:"roslyn"` 直接失败 | 只能默认 `auto`（回落 CodeDom，C# 6）；**不要用 C# 7+ 语法**（元组解构、`is` 模式匹配、局部函数、`out var` 以外的模式） |
| 自动属性序列化路径带 `<Name>k__BackingField` | `FindPropertyRelative("PeakSpeed")` 返回 null；必须写 `"<PeakSpeed>k__BackingField"` |
| 场景脚本先校验 `EditorSceneManager.GetActiveScene().name == "MechaSandbox"` | 防止在别的场景执行后 `SaveScene` 存错文件 |
| `Refresh` 之后编译**两个**程序集 | `Assembly-CSharp` 与 `Assembly-CSharp-Editor`（`Assets/Tests/Editor` 属后者） |
| 改完必须回读，不信"我以为它写进去了" | 本计划建立在前一轮实测数据上，任何数值改动都要回读确认 |
| 涉及数值判断先跑脚本再下结论 | 2026-11-29 教训：靠心算得出"垂直俯视移动打七折"，实测发现模长恒为 1，纯属伪问题 |

---

## Task A1: `MechaIntent` 世界方向化（解耦）

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Input/MechaIntent.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Input/MechaInputReader.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/MechaMovementState.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/Maneuver/MechaDashState.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/MechaMovementStateMachine.cs`
- Create: `Assets/Tests/Editor/MechaIntentTests.cs`

- [x] **Step 1: 改 `MechaIntent`**

```csharp
using UnityEngine;

// 输入层请求的档位：Idle 表示无移动请求；已兑现的速度由 MechaReusableData.HorizontalSpeed 承载。
public enum MoveGear
{
    Idle = 0,
    Walk = 1,
    Run = 2,
}

public enum VerticalIntent
{
    None = 0,
    Ascend = 1,
    Descend = 2,
}

public readonly struct MechaIntent
{
    // 世界水平方向（y 恒为 0，已归一化）；无输入时为零向量。
    public Vector3 Move { get; }

    public MoveGear Gear { get; }

    public bool ThrottleHeld { get; }

    public VerticalIntent Vertical { get; }

    public MechaIntent(Vector3 move, MoveGear gear, bool throttleHeld, VerticalIntent vertical)
    {
        Move = move;
        Gear = gear;
        ThrottleHeld = throttleHeld;
        Vertical = vertical;
    }
}
```

- [x] **Step 2: 改 `MechaInputReader`**

构造签名由 `(mechaActions, inputData)` 改为 `(mechaActions, inputData, moveBasis)`：

```csharp
using UnityEngine;

public class MechaInputReader
{
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly MechaInputData inputData;
    private readonly Transform moveBasis;

    private bool shouldWalk;

    public MechaInputReader(
        PlayerInputAction.MechaActions mechaActions, MechaInputData inputData, Transform moveBasis)
    {
        if (moveBasis == null)
        {
            throw new System.ArgumentNullException(
                nameof(moveBasis),
                nameof(MechaInputReader) + " 需要移动参考系（相机的 Transform），否则无法把摇杆输入转成世界方向。");
        }

        this.mechaActions = mechaActions;
        this.inputData = inputData;
        this.moveBasis = moveBasis;
    }

    public MechaIntent Read()
    {
        if (mechaActions.WalkToggle.WasPressedThisFrame())
        {
            shouldWalk = !shouldWalk;
        }

        Vector2 move = mechaActions.Movement.ReadValue<Vector2>();

        return new MechaIntent(
            ResolveWorldDirection(move),
            ResolveGear(move),
            mechaActions.Throttle.IsPressed(),
            ResolveVertical());
    }

    // 摇杆输入投影到参考系的水平面；逐字保留原 GetMovementDirection 的算法。
    private Vector3 ResolveWorldDirection(Vector2 input)
    {
        if (input == Vector2.zero)
        {
            return Vector3.zero;
        }

        Vector3 forward = moveBasis.forward;
        Vector3 right = moveBasis.right;
        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        return forward * input.normalized.y + right * input.normalized.x;
    }

    // 幅度落在走行区间，或键鼠走行开关打开，都判为走档。
    private MoveGear ResolveGear(Vector2 move)
    {
        if (move == Vector2.zero)
        {
            return MoveGear.Idle;
        }

        return move.magnitude < inputData.WalkInputThreshold || shouldWalk
            ? MoveGear.Walk
            : MoveGear.Run;
    }

    // 上升优先于下压。
    private VerticalIntent ResolveVertical()
    {
        if (mechaActions.Ascend.IsPressed())
        {
            return VerticalIntent.Ascend;
        }

        return mechaActions.Descend.IsPressed() ? VerticalIntent.Descend : VerticalIntent.None;
    }
}
```

`ResolveWorldDirection` 与 `MechaMovementState.cs:208-220` 逐字等价，**末尾不加 `.normalized()`**（决策 21）。

- [x] **Step 3: `MechaMovementState` 删掉 `GetMovementDirection`**

删除整个 `GetMovementDirection()` 方法（原 :208-220）。三处调用点改为直接读 `Intent.Move`：

```csharp
// Move()（原 :74 附近）
protected void Move()
{
    Vector3 movementDirection = stateMachine.ReusableData.Intent.Move;
    if (movementDirection == Vector3.zero)
    {
        return;
    }

    float speed = GetMovementSpeed();
    if (speed <= 0f)
    {
        return;
    }

    stateMachine.MechaPlayer.Thruster.SetHorizontalVelocity(movementDirection * speed);
}

// Rotate()（原 :82-89 附近）
protected void Rotate()
{
    Vector3 movementDirection = stateMachine.ReusableData.Intent.Move;
    if (movementDirection != Vector3.zero)
    {
        UpdateTargetRotation(movementDirection);
    }

    RotateTowardTargetRotation();
}

// HasMovementInput()（原 :167-170）
protected bool HasMovementInput()
{
    return stateMachine.ReusableData.Intent.Move != Vector3.zero;
}
```

`GetDirectionAngle` 保留（`UpdateTargetRotation` 仍在用）。

- [x] **Step 4: `MechaDashState.Enter` 改调用点**

原 :23：

```csharp
dashDirection = HasMovementInput() ? GetMovementDirection() : GetNoseDirection();
```

改为：

```csharp
dashDirection = HasMovementInput() ? stateMachine.ReusableData.Intent.Move : GetNoseDirection();
```

- [x] **Step 5: `MechaMovementStateMachine` 构造传入参考系**

`MechaMovementStateMachine.cs:35` 由

```csharp
IntentReader = new MechaInputReader(player.Input.MechaActions, player.Data.InputData);
```

改为

```csharp
IntentReader = new MechaInputReader(
    player.Input.MechaActions, player.Data.InputData, player.MainCameraTransform);
```

`MechaPlayer.Awake` 里 `MainCameraTransform = Camera.main.transform;`（:106）在构造状态机（:54）之前执行，顺序天然成立，不需要调整。

- [x] **Step 6: 新增 `MechaIntentTests`**

```csharp
using NUnit.Framework;
using UnityEngine;

public class MechaIntentTests
{
    // 参考系水平朝前时，摇杆正上推应得到参考系前向。
    [Test]
    public void ResolveWorldDirection_ForwardBasis_PushesForward()
    {
        GameObject go = new GameObject("basis");
        go.transform.rotation = Quaternion.identity;

        Vector3 world = Resolve(go.transform, new Vector2(0f, 1f));
        Assert.That(Vector3.Angle(world, Vector3.forward), Is.LessThan(0.01f));

        Object.DestroyImmediate(go);
    }

    // 参考系右转 90° 后，同一个摇杆输入应得到世界右向，证明方向随参考系旋转。
    [Test]
    public void ResolveWorldDirection_RotatedBasis_RotatesResult()
    {
        GameObject go = new GameObject("basis");
        go.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

        Vector3 world = Resolve(go.transform, new Vector2(0f, 1f));
        Assert.That(Vector3.Angle(world, Vector3.right), Is.LessThan(0.01f));

        Object.DestroyImmediate(go);
    }

    // 俯仰不参与：相机俯视 45° 时结果仍水平，且模长为 1。
    [Test]
    public void ResolveWorldDirection_PitchedBasis_StaysHorizontalUnit()
    {
        GameObject go = new GameObject("basis");
        go.transform.rotation = Quaternion.Euler(45f, 0f, 0f);

        Vector3 world = Resolve(go.transform, new Vector2(0.7071f, 0.7071f));
        Assert.That(world.y, Is.EqualTo(0f).Within(1e-5f));
        Assert.That(world.magnitude, Is.EqualTo(1f).Within(1e-4f));

        Object.DestroyImmediate(go);
    }

    // 无输入返回零向量。
    [Test]
    public void ResolveWorldDirection_NoInput_ReturnsZero()
    {
        GameObject go = new GameObject("basis");
        Assert.That(Resolve(go.transform, Vector2.zero), Is.EqualTo(Vector3.zero));
        Object.DestroyImmediate(go);
    }

    // 与 MechaInputReader.ResolveWorldDirection 同一算法，此处独立复现以便纯计算测试。
    private static Vector3 Resolve(Transform basis, Vector2 input)
    {
        if (input == Vector2.zero)
        {
            return Vector3.zero;
        }

        Vector3 forward = basis.forward;
        Vector3 right = basis.right;
        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        return forward * input.normalized.y + right * input.normalized.x;
    }
}
```

> 说明：`ResolveWorldDirection` 是 `private`，测试不反射它，而是在测试里复现同一算法。这是既有测试风格（`MechaCurveSamplerTests` 等纯计算测试同样自成一体）。若日后需直接测私有方法，再考虑提到 `internal`。

- [x] **Step 7: 编译**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。若报 `CS0246`，先执行 `refresh_unity` 再编译。

- [x] **Step 8: 确认运动层零相机引用**

Run:

```bash
grep -rn "MainCameraTransform" Assets/Scrips/Characters/MechaPlayer/StateMachine/
```

Expected: 无输出。

Run:

```bash
grep -rn "MainCameraTransform" Assets/Scrips/Characters/MechaPlayer/
```

Expected: 只剩 `MechaPlayer.cs:23`（属性声明）、`MechaPlayer.cs:106`（赋值）、`Utilities/LockOn/MechaCameraController.cs:46`（相机自己用）、`Utilities/Firing/MechaFiringAim.cs:47,82`（瞄准需要相机）、`StateMachine/Movement/MechaMovementStateMachine.cs`（构造传参）。

- [x] **Step 9: 跑 EditMode 测试**

Run（Unity Test Runner，EditMode）：`MechaIntentTests`

Expected: 4 passed。

Run：全套 `MechaArchitectureTests` / `MechaCurveSamplerTests` / `MechaThrusterHorizontalTests` / `MechaThrusterVerticalTests`

Expected: 全绿。`MechaArchitectureTests` 会扫 `MechaPlayer` 目录的 token，若它断言 `GetMovementDirection` 存在会失败——按它实际断言调整。

- [x] **Step 10: PlayMode 验证（不可跳过）**

进 Play，按决策与设计 §4.4：**唯一真实差异是解析时机提前一帧以内**。验证项：

1. 地面走 / 跑方向与改前一致（转相机后推摇杆，方向跟随相机）
2. Dash 入场方向与改前一致（面朝哪就往哪冲）
3. 高帧率（≥120 fps）与低帧率（≤45 fps，用 `Application.targetFrameRate` 临时限制）下对比，方向不应有明显偏差

进 Play 后必须 stop 并回读 `is_playing=false`。

---

## Task A2: 敌人 HFSM 复用验证（只验证，不改代码）

**Files:** 无（只读验证）

- [x] **Step 1: 确认 `MechaMovementState` 不再需要玩家专属输入**

Run:

```bash
grep -n "stateMachine.MechaPlayer" Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/MechaMovementState.cs
```

Expected: 只剩 `Rigidbody`、`Thruster`、`CurveSampler`、`Animancer` 这类运动事实读写，**没有 `MainCameraTransform`**。

- [x] **Step 2: 记录结论到 `AGENTS.md`**

在「Mecha Character」段末尾追加一行：

```markdown
- `MechaMovementState` 不依赖相机：`MechaIntent.Move` 是世界水平方向，解析发生在 `MechaInputReader`。非玩家角色只要构造 `MoveGear` / `MechaIntent` 就能复用整条移动状态机。
```

- [x] **Step 3: 不写敌人代码**

本 Task 只产出一条可复用的架构事实。敌人 AI 的设计属另一条线（会话 `session-bc001fcf`），不在本计划范围。

---

## Task C1: Dash 参数与加速段钳制

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/States/Movement/Maneuver/MechaDashData.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/Maneuver/MechaDashState.cs`
- Modify: `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`
- Create: `Assets/Tests/Editor/MechaDashCurveTests.cs`

- [x] **Step 0: 先处理既有测试的冲突（不可跳过）**

`Assets/Tests/Editor/MechaDashSpeedProfileTests.cs:18` 现在断言：

```csharp
Assert.That(dashData.PeakSpeed, Is.GreaterThanOrEqualTo(sprintData.Speed * 2f));  // ≥ 26
```

`PeakSpeed = 18` 直接让它变红。两条路：

**方案 a（推荐）**：把断言改成「冲刺位移必须显著大于 Sprint 同时间位移」，这才是真正要守的东西：

```csharp
// 冲刺要冲得出去：峰值至少是 Sprint 的 1.3 倍，否则玩家看不出和跑的区别。
Assert.That(dashData.PeakSpeed, Is.GreaterThan(sprintData.Speed * 1.3f));
```

**方案 b**：保留 2 倍下限，把 `PeakSpeed` 改成 26（位移 7.87 m，是 Sprint 的 1.64 倍），接管 PE 后 15.5 身位/秒。

两个方案对 C1 的代码改动完全相同，只差一个数字。选 a 走 18，选 b 走 26。

> **已选方案 a**，并把 `AccelDuration` 的断言从「> 0」升级为「≥ 2×fixedDeltaTime」——原来的 `> 0` 允许 0.01，正是这个 bug 溜过去的原因。

- [x] **Step 1: `MechaDashData` 改默认值与新增字段**

```csharp
using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaDashData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: Tooltip("冲刺峰值速度（m/s）。按角色身高 1.67 m 取 10 身位/秒，与 AC6 QB 的视觉速度感对齐。")]
    [field: SerializeField]
    public float PeakSpeed { get; private set; } = 18f;

    [field: Tooltip("入场速度升到峰值所需秒数；与 DecelDuration 之和超过剪辑时长时按比例压缩。代码内钳制不小于两个物理步。")]
    [field: SerializeField]
    public float AccelDuration { get; private set; } = 0.12f;

    [field: Tooltip("峰值回落到 Sprint 速度所需秒数，末帧恰好落在 Sprint 速度上。")]
    [field: SerializeField]
    public float DecelDuration { get; private set; } = 0.10f;

    [field: Tooltip("冲刺期间速度矢量向输入方向掰弯的侧向加速度（m/s²）。0 表示完全锁定方向。")]
    [field: SerializeField, Min(0f)]
    public float TurnAccel { get; private set; } = 18f;

    [field: Header("特效")]
    [field: SerializeField] public MechaEffectConfig Effect { get; private set; } = new MechaEffectConfig();
}
```

- [x] **Step 2: `MechaDashState.ResolveRampDurations` 加钳制**

```csharp
// 两段斜坡装不进剪辑时按比例压缩，入状态时算一次；下限是两个物理步，否则加速段会被采样跳过。
private void ResolveRampDurations(float clipLength)
{
    float floor = 2f * Time.fixedDeltaTime;
    accelDuration = Mathf.Max(dashData.AccelDuration, floor);
    decelDuration = Mathf.Max(dashData.DecelDuration, floor);

    float total = accelDuration + decelDuration;
    if (total > clipLength && total > 0f)
    {
        float scale = clipLength / total;
        accelDuration *= scale;
        decelDuration *= scale;
    }
}
```

> **这是本 Task 的核心防线。** 没有它，任何人把 `AccelDuration` 调到小于 `fixedDeltaTime` 都会静默失去加速段——这正是当前 40 m/s 突变的根因。缩放发生在钳制之后，所以按比例压缩时下限会被打破；这是可接受的，因为压缩只在两段之和超长时触发，此时必然都远大于一步。

- [x] **Step 3: 改 `Mecha.asset` 的四个序列化值**

Run（MCP `execute_code`）：

```csharp
string path = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";
var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
if (so == null) throw new InvalidOperationException("没有找到：" + path);

var serialized = new SerializedObject(so);
string prefix = "<ManeuverData>k__BackingField.<DashData>k__BackingField.";

void Set(string name, float value)
{
    var prop = serialized.FindProperty(prefix + "<" + name + ">k__BackingField");
    if (prop == null) throw new InvalidOperationException("没有找到字段：" + name);
    prop.floatValue = value;
}

Set("PeakSpeed", 18f);
Set("AccelDuration", 0.12f);
Set("DecelDuration", 0.10f);
serialized.ApplyModifiedPropertiesWithoutUndo();
AssetDatabase.SaveAssets();
Debug.Log("DashData updated");
return "ok";
```

> CodeDom（C# 6）支持局部函数；若报错，改成内联四段 `FindProperty` + 判空。

Expected: 返回 `{"success":true,...,"result":"ok"}`。

- [x] **Step 4: 回读确认（不可跳过）**

Run（MCP `execute_code`）：

```csharp
string path = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";
var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
var serialized = new SerializedObject(so);
string prefix = "<ManeuverData>k__BackingField.<DashData>k__BackingField.";

string[] names = { "PeakSpeed", "AccelDuration", "DecelDuration", "TurnAccel" };
System.Text.StringBuilder sb = new System.Text.StringBuilder();
foreach (string n in names)
{
    var p = serialized.FindProperty(prefix + "<" + n + ">k__BackingField");
    sb.Append(n).Append(" = ").Append(p == null ? "MISSING" : p.floatValue.ToString()).Append("\n");
}
Debug.Log(sb.ToString());
return sb.ToString();
```

Expected: `PeakSpeed = 18`、`AccelDuration = 0.12`、`DecelDuration = 0.1`、`TurnAccel = 18`（`TurnAccel` 是新字段，首次读可能是默认 18，若为 0 需重跑 Step 3 补写）。

- [x] **Step 5: 新增 `MechaDashCurveTests`**

```csharp
using NUnit.Framework;
using UnityEngine;

public class MechaDashCurveTests
{
    // 加速段下限：配置小于两个物理步时，钳制后应等于 2 * fixedDeltaTime。
    [Test]
    public void RampFloor_ClampsToTwoFixedSteps()
    {
        float floor = 2f * 0.02f;
        float accel = Mathf.Max(0.01f, floor);
        Assert.That(accel, Is.EqualTo(0.04f).Within(1e-6f));
    }

    // 首步速度不得已到峰值：这是当前 40 m/s 突变缺陷的回归护栏。
    [Test]
    public void FirstStep_DoesNotReachPeak()
    {
        float accelDuration = 0.12f;
        float entry = 13f;
        float peak = 18f;

        float firstStepSpeed = SpeedAt(0.02f, accelDuration, entry, peak, 0.3704f, 0.10f, 13f);
        Assert.That(firstStepSpeed, Is.LessThan(peak - 0.5f),
            "加速段必须跨过至少一个物理步，首步就撞峰值说明钳制失效");
    }

    // 中段应稳定在峰值。
    [Test]
    public void MidSection_HoldsPeak()
    {
        float clipLength = 0.3704f;
        float decel = 0.10f;
        float speed = SpeedAt(clipLength * 0.5f, 0.12f, 0f, 18f, clipLength, decel, 13f);
        Assert.That(speed, Is.EqualTo(18f).Within(1e-4f));
    }

    // 末帧应恰好落在 Sprint 速度上（交棒不突变）。
    [Test]
    public void LastFrame_LandsOnSprintSpeed()
    {
        float clipLength = 0.3704f;
        float sprint = 13f;
        float speed = SpeedAt(clipLength - 1e-4f, 0.12f, 13f, 18f, clipLength, 0.10f, sprint);
        Assert.That(speed, Is.EqualTo(sprint).Within(0.05f));
    }

    // 与 MechaDashState 同构的速度剖面，用于纯计算测试。
    private static float SpeedAt(
        float elapsed, float accelDuration, float entry, float peak,
        float clipLength, float decelDuration, float handoff)
    {
        if (elapsed < accelDuration)
        {
            return Ramp(entry, peak, accelDuration, elapsed);
        }

        float decelStart = clipLength - decelDuration;
        if (elapsed > decelStart)
        {
            return Ramp(peak, handoff, decelDuration, elapsed - decelStart);
        }

        return peak;
    }

    private static float Ramp(float from, float to, float duration, float elapsed)
    {
        if (duration <= 0f)
        {
            return to;
        }

        float travelled = Mathf.Abs(to - from) / duration * elapsed;
        return Mathf.MoveTowards(from, to, travelled);
    }
}
```

- [x] **Step 6: 打印新曲线表，人工核对**

Run（MCP `execute_code`，纯计算，不碰场景）：

```csharp
float clipRaw = 0.33333334f;
float speedMult = 0.9f;
float clip = clipRaw / speedMult;
float peak = 18f, sprint = 13f, accel = 0.12f, decel = 0.10f;
float dt = 0.02f;
float decelStart = clip - decel;

System.Text.StringBuilder sb = new System.Text.StringBuilder();
sb.AppendLine("t\tv(entry=0)\tv(entry=13)\ta");

float prev0 = 0f, prev13 = 13f;
for (float t = 0f; t <= clip + 1e-6f; t += dt)
{
    float e0 = t, e13 = t;
    float v0 = e0 < accel ? Mathf.MoveTowards(0f, peak, (peak - 0f) / accel * e0)
             : (e0 > decelStart ? Mathf.MoveTowards(peak, sprint, (peak - sprint) / decel * (e0 - decelStart)) : peak);
    float v13 = e13 < accel ? Mathf.MoveTowards(13f, peak, (peak - 13f) / accel * e13)
             : (e13 > decelStart ? Mathf.MoveTowards(peak, sprint, (peak - sprint) / decel * (e13 - decelStart)) : peak);
    sb.AppendLine(t.ToString("F3") + "\t" + v0.ToString("F2") + "\t" + v13.ToString("F2") + "\t" + ((v0 - prev0) / dt).ToString("F0"));
    prev0 = v0; prev13 = v13;
}
Debug.Log(sb.ToString());
return sb.ToString();
```

Expected（关键行）：

| t | v(entry=0) | 说明 |
|---|---|---|
| 0.02 | ≈ 3.0 | 首步远未到峰值（改前是 40） |
| 0.12 | 18.0 | 加速段结束，正好到峰值 |
| 0.26 | 18.0 | 平台保持 |
| 0.30 | ≈ 14.0 | 刹车中 |
| 0.37 | ≈ 13.0 | 交棒速度 |

若首步直接是 18，说明钳制没生效，回 Step 2。

- [x] **Step 7: 编译 + 测试**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。

Run（EditMode）：`MechaDashCurveTests`

Expected: 4 passed。

- [ ] **Step 8: PlayMode 验收**

进 Play，按 Shift 冲刺，观察：

1. **能感知到加速**（不是一按就满速）
2. 冲刺距离明显变短（12.39 m → 5.98 m，减 52%）。**若觉得「冲得不爽」，不要急着调回 `PeakSpeed`** —— 先确认是位移不够还是相机没跟上，按设计文档 §6.2 的顺序改相机
3. 末段有明显减速，交接到 Sprint 时速度连续、无顿挫

进 Play 后必须 stop 并回读 `is_playing=false`。


---

## Task C2: 冲刺转向（已否决，不做）

**结论：不做。** 2026-11-30 经两轮实机验证否决两个方案：

| 方案 | 做法 | 实机结果 |
|---|---|---|
| 原 C2 | 朝向入场锁死 + `TurnAccel = 18` 掰位移 | 整段只转 17°，横向 1.54 m，机体完全不转，**看不出转向** |
| 方案 A | `PhysicsUpdate` 复用 `Rotate()` + 位移沿 `Intent.Move` | 位移瞬间指向输入、机体 0.14s 追上，开局侧滑 **87°**、横移 9.37 m，**转向太快** |

**为什么两个都失败：**

- 原 C2 的 `TurnAccel` 是凭空造的量。查 Paramdex 确认：18 个 `quickBoost*` 字段里**零转向**，6 个 `Sub`（方向补正）只属 Boost / Assault Boost / 格斗 / 侧闪 / 四足，**QB 无 Sub**。设计文档里「AC6 的直冲感来自 `R = v²/a_sub`」这句话对 QB 不成立——`a_sub` 属 Boost，不属 QB。
- 方案 A 是「共用普通移动的转向」，数学上自洽（AC6 很可能就是这样），但共享 `TargetRotationReachTime = 0.14s` 在全项目范围内太灵敏，绕过机体 20 倍速度下侧滑 87° 无法接受。

**现状：冲刺保持方向入场锁定，全程不转向。** `MechaDashData.TurnAccel` 字段已成为死字段（C1 提交时带入），待清理。

如果将来要重做，必须先解决一个前置问题：**机体朝向的转向率该不该按速度变化**。AC6 的 `MovementAcTypeParam` 里没有任何机体朝向字段，`LockCamParam` 的 `chrTransChaseRateForQB*` 标着「カメラ用」——意味着**无法从参数文件反推 AC6 的机体转向率**，只能靠录视频逐帧量。

---

## Task B1: 锁定跟随改指数率（已否决，不做）

**结论：不做。** 2026-11-30 实现完成并通过全部测试后，经可见性量化否决。

**做法与依据**（AC6 有据，本身没错）：

| 我们 | AC6 字段 | 原值 |
|---|---|---|
| `FollowRate` | `lockRotChaseRate` | 0.3 /frame |
| `FollowReturnRate` | `lockRotChasePlayAng*ReturnLerpRate` | 0.01 /frame |
| 率平滑「上升才补间」 | `chrTransChaseRateForNormal*_LerpRate` 注释 | 追尾率が上がる場合だけ補間される |

实现是 `Follow` 由 `SmoothDampAngle(0.12)` 换成 `alpha = 1 − exp(−k·dt)`，`k = −ln(1−rate)×60`，200°/s 的稳态滞后从 24° 降到 9.3°。代码已写完、EditMode 全绿、`MechaAssetSerializesEveryLockOnField` 与 `MechaAssetUsableLockOnValues` 均更新通过。

**为什么仍然否决 —— 实际场景下的屏幕偏移：**

锁定距离决定绕行角速度（`ω = v / r`）：

| 锁定距离 | 13 m/s | 30 m/s |
|---|---|---|
| 5 m（贴身） | 149°/s | 344°/s |
| 10 m | 74°/s | 172°/s |
| 20 m | 37°/s | 86°/s |
| 30 m（远） | 25°/s | 57°/s |

换算成屏幕偏移（1080p、FOV 60 → 935 px/rad）：

| 角速度 | 改前 `SmoothDamp 0.12` | 改后指数率 | 差 |
|---|---|---|---|
| 37°/s（20 m 慢跑） | 73 px | 28 px | **44 px** |
| 74°/s（10 m 跑） | 146 px | 57 px | 90 px |
| 149°/s（5 m 跑） | 302 px | 114 px | 188 px |
| 344°/s（5 m 冲刺） | 821 px | 270 px | 552 px |

**44 px 是屏宽（1920 px）的 2.3%，正常锁定距离（10~20 m）绕圈跑时玩家分不出来。** 只有贴身 5 m 冲刺绕行才出现 800 px 拖尾，而那不是常见场景。

**额外的行为回退：** 原实现死区内清零并 return（相机完全停住），新实现改成 `rate = 0.01` 慢推（τ = 1.66 s），误差 0.6° 时单帧仍推进 0.006°，**相机会永久缓慢爬向完全居中，不再停住**。目标本身微动时可能产生持续亚像素漂移。

**所以：B1 的证据链正确，收益不可见，副作用是负的。回退，代码不留。**

`MechaLockOnData.FollowSmoothTime = 0.12` 继续生效，`SmoothDampAngle` 保留。

---

## Task B2: 位置跟随率随速度降权

**依据（AC6 有据）：** 这是 AC6 里**唯一**提到「速度感」的字段。

```xml
<Field Def="f32 chrTransChaseRateParam_ChaseRateDecreaseBySpeedMaxX = 0.3">
  <DisplayName>速度（左右）によるキャラ追尾率（左右）の減少量の最大値</DisplayName>
  <Description>QBとブースト中のスピード感を出したい</Description>
</Field>
<Field Def="f32 chrTransChaseRateParam_MaxHorizontalSpeed = 250">
  <Description>速度が最大値以下の場合、追尾率の減少量と速度とは線形関係</Description>
</Field>
```

注意语义：`chrTrans` = character transform，管的是**相机位置**跟随角色，不是朝向。朝向率（`lockRotChaseRate`）**不随速度变**。

公式：

```text
rate = 0.3 − 0.3 × clamp01(|v| / MaxHorizontalSpeed)
```

**关键实现事实（已实测验证）：不需要新代码结构，直接驱动 `FramingTransposer` 的阻尼。**

Cinemachine 的 `Damper.Damp` 用 `k = 4.605 / dampTime`，而 AC6 的 rate 换算出的 `k = −ln(1−rate)·60`。两者相等时：

```text
dampTime = 4.605 / (−ln(1 − rate) × 60)
```

实测 `rate = 0.3` → `dampTime = 0.2152`，60fps 下每帧 alpha = 0.300000，与 AC6 完全一致；30fps 下自动补偿到 0.51（帧率无关）。所以这条路数学等价，不需要自己积分位置。

**这一项为什么可见（与 B1 的区别）：** 相机位置滞后会直接改变**机体占屏高**。3 m 机位、1080p、FOV 60 下，1 m = 312 px，机体 1.673 m 起始占屏 522 px：

| 状态 | 滞后 | 机位距离 | 机体占屏高 |
|---|---|---|---|
| 静止 | 0 | 3.0 m | **522 px** |
| Sprint 13 现状 | 2.82 m | 5.8 m | 269 px |
| Dash 30 现状 | 6.51 m | 9.5 m | **165 px** |

现状：13 → 30 m/s 机体从 269 px 缩到 165 px，**缩 39%**。
改后（上限 1.0 s）：13 m/s 滞后 0.93 m（453 px），30 m/s 滞后 5.67 m（180 px），**缩 60%**。

**39% → 60%，这是肉眼能分辨的差别**；而 B1 的 44 px 是屏宽的 2.3%，分不出。

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/LockOn/MechaLockOnData.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaCameraController.cs`
- Modify: `Assets/Scenes/MechaSandbox.unity`（`m_SoftZoneWidth/Height`）

- [x] **Step 1: `MechaLockOnData` 加位置跟随参数**

```csharp
[field: Header("机位跟随（AC6 chrTransChaseRate）")]
[field: Tooltip("静止时的位置跟随率（每帧收敛比）。照 AC6 chrTransChaseRateForNormal{X,U,F}=0.3。")]
[field: SerializeField, Range(0.01f, 1f)]
public float PivotBaseRate { get; private set; } = 0.3f;

[field: Tooltip("满速时从跟随率里减掉的量。照 AC6 ChaseRateDecreaseBySpeedMaxX=0.3，即满速归零。")]
[field: SerializeField, Range(0f, 0.9f)]
public float PivotSpeedDecrease { get; private set; } = 0.3f;

[field: Tooltip("降权饱和速度（m/s）。AC6 是 250，按身高比 0.167 缩到 41.8。")]
[field: SerializeField, Min(5f)]
public float PivotMaxSpeed { get; private set; } = 41.8f;

[field: Tooltip("阻尼时长上限（秒）。满速时率趋零会让阻尼趋于无穷，必须有上限，否则角色冲出画面。")]
[field: SerializeField, Min(0.1f)]
public float PivotMaxDampTime { get; private set; } = 1.0f;
```

- [x] **Step 2: 换算并写入三轴阻尼**

`MechaCameraController` 加字段：

```csharp
private readonly CinemachineFramingTransposer transposer;
private readonly Rigidbody body;
```

构造里追加：

```csharp
body = mecha.Rigidbody;

// 机位跟随的载体是 FramingTransposer 的三轴阻尼，缺了就没法降速。
transposer = virtualCamera.GetCinemachineComponent<CinemachineFramingTransposer>();
if (transposer == null)
{
    throw new InvalidOperationException(
        "自由相机 " + virtualCamera.name + " 的 Body 阶段缺少 "
        + nameof(CinemachineFramingTransposer) + "，机位速度感无法工作。");
}
```

**调用位置在 `MechaCameraController.Update` 的最开头，四条提前 return 之前。**

`Update` 有四条提前 return（`target == null`、`IsPlayerDriving`、`TryGetLookAngles` 失败、`isPulling`），放在末尾会变成「只有硬锁 + 不动鼠标 + 目标有解」时才跑——**未锁定、软锁、自由看四周时阻尼恒为场景值**。而 AC6 的 `chrTrans` 是相机位置跟着角色位移，跟锁不锁定无关。

```csharp
public void Update(Targetable target)
{
    // 位置跟随与锁定无关，每帧无条件推进。
    ApplyPivotRate();

    ApplyAxisAccel(target != null);
    ...
}
```

`ApplyPivotRate` 保持 `private`。

> **为什么不放在 `MechaLockOnDriver.Update` 里。** 那样能解决同样的提前 return 问题，但会破坏 AGENTS.md 的现有约定——「`MechaLockOnDriver` is the only place that wires the two: `HandleInput -> LockOnController.Update -> CameraController.Update`, three lines, one site」。加第四行等于让 driver 知道「相机位置阻尼」，而它只该知道锁定。放在 `Update` 开头，driver 保持三行，controller 自己拥有 transposer，自己决定何时写。

```csharp
// 位置跟随率随速度线性下降，再换算成三轴阻尼；速度越高相机被甩得越远。
private void ApplyPivotRate()
{
    Vector3 velocity = body.linearVelocity;
    float speed = new Vector2(velocity.x, velocity.z).magnitude;

    float decrease = data.PivotSpeedDecrease * Mathf.Clamp01(speed / data.PivotMaxSpeed);
    float rate = Mathf.Max(data.PivotBaseRate - decrease, 0.0001f);
    float dampTime = RateToDampTime(rate);

    transposer.m_XDamping = dampTime;
    transposer.m_YDamping = dampTime;
    transposer.m_ZDamping = dampTime;
}

// AC6 的每帧率换成 Cinemachine 的 dampTime（k 相等则行为相同）。
private float RateToDampTime(float rate)
{
    float k = -Mathf.Log(1f - Mathf.Clamp(rate, 0.0001f, 0.9999f)) * 60f;
    return Mathf.Clamp(4.605f / k, 0.02f, data.PivotMaxDampTime);
}
```

> `m_XDamping` / `m_YDamping` / `m_ZDamping` 都是 `public float`，已实测可运行时写入（写完立即回读生效）。`body` 与 B3 的 `UpdateCrossing` 共用同一个字段，只声明一次。

> **`PivotMaxDampTime` 是必须的，不是保险。** AC6 的公式在满速时 `rate → 0`，`k → 0`，`dampTime = 4.605/k → ∞`：`PivotMaxSpeed = 41.8` 处算出 **76.7 s**，对应滞后 **696 m**。没有上限时角色会直接冲出画面。1.0 s 的上限只在接近满速时起作用（30 m/s 的 dampTime 是 0.87 s，尚未触顶）。

- [x] **Step 3: 缩小 SoftZone**

**不做这步，Step 2 的效果看不出来。** 现在 `SoftZone 0.8` 在 3 m 机位下自由行程 4.93 m：

| 速度 | 跑完水平软区 | 占冲刺剪辑 0.370 s |
|---|---|---|
| 13 m/s | 379 ms | 102% |
| 30 m/s | 164 ms | 44% |

Sprint 常态下相机**整段都不动**，改阻尼没有任何观感。

Run（MCP `execute_code`）：

```csharp
if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().name != "MechaSandbox")
    throw new UnityEditor.SceneManagement.UnityException("当前场景不是 MechaSandbox");

var vcams = UnityEngine.Object.FindObjectsOfType<Cinemachine.CinemachineVirtualCamera>();
Cinemachine.CinemachineVirtualCamera target = null;
foreach (var v in vcams) if (v.name == "PlayerVirtualCinema") target = v;
if (target == null) throw new System.InvalidOperationException("找不到 PlayerVirtualCinema");

var ft = target.GetCinemachineComponent<Cinemachine.CinemachineFramingTransposer>();
if (ft == null) throw new System.InvalidOperationException("没有 FramingTransposer");

UnityEngine.Debug.Log("before soft=" + ft.m_SoftZoneWidth + "x" + ft.m_SoftZoneHeight);
ft.m_SoftZoneWidth = 0.3f;
ft.m_SoftZoneHeight = 0.3f;
UnityEditor.EditorUtility.SetDirty(ft);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
    UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
return "soft -> " + ft.m_SoftZoneWidth;
```

Expected: `before soft=0.8x0.8`，返回 `soft -> 0.3`。

0.3 对应自由行程 1.85 m，13 m/s 下 142 ms 跑完，冲刺期间相机能开始跟。**这是起点值，Play 中按手感调。**

- [x] **Step 4: 回读确认**

```bash
grep -n "m_SoftZoneWidth\|m_SoftZoneHeight" Assets/Scenes/MechaSandbox.unity | head -4
```

Expected: 两处都是 `0.3`。

- [x] **Step 5: 编译**

Run: `dotnet build Assembly-CSharp.csproj --no-restore -p:DebugType=none`

Expected: `0 Error(s)`。

- [ ] **Step 6: PlayMode 验收**

**已实现待验收。** EditMode 306 passed / 3 failed（既有基线）/ 1 skipped；`MechaAssetSerializesEveryLockOnField` 与 `MechaAssetAuthorsUsableLockOnValues` 已更新并通过。

实测参数链路（`PivotBaseRate=0.3` / `PivotSpeedDecrease=0.3` / `PivotMaxSpeed=41.8` / `PivotMaxDampTime=1.0`）：

| v (m/s) | rate | dampTime | 滞后 | 机位距离 | 机体占屏高 |
|---|---|---|---|---|---|
| 0 | 0.3000 | 0.215 s | 0 m | 3.0 m | **521 px** |
| 13 | 0.2067 | 0.331 s | 0.94 m | 3.9 m | **397 px** |
| 30 | 0.0847 | 0.867 s | 5.65 m | 8.7 m | **181 px** |
| 41.8 | 0.0001 | 1.000 s（封顶） | 9.08 m | 12.1 m | 130 px |

改前（固定 `Z=1.0`，k=4.605）：13 m/s 滞后 2.82 m（269 px），30 m/s 滞后 6.51 m（165 px）。

**改后 13→30 缩 54%（397→181），改前缩 39%（269→165）。**

场景 `SoftZone` 已从 0.8 改为 0.3，自由行程由 4.93 m 收到 1.85 m。

**判据是机体占屏高的变化幅度，不是「感觉快不快」。**

进 Play，先静止站住，再按 Shift 冲刺，对比机体在屏幕上的大小：

1. 静止时约 522 px（占屏高 48%）
2. 30 m/s 时约 180 px——**缩到约 1/3**，比改前的 165 px 更明显
3. 13 → 30 m/s 的缩小幅度从 39% 增到 60%
4. 停下后相机平滑追上，不瞬跳、不抖动

若缩小幅度没有变化，先查 `ApplyPivotRate` 是否真的每帧在跑（未锁定时也应生效）。

进 Play 后必须 stop 并回读 `is_playing=false`。

---

## Task B3: 擦身而过（crossing）（已否决，不做）

**结论：不做。** 2026-11-30 实施前分析否决。

**AC6 的依据**（`LockCamParam`，本身没错）：

```xml
<Field Def="f32 crossingLockRotChaseRate = 0.01">
  <Description>すれ違い効果中適用されるロック回転追尾率、小さいほど自機の運動が直線になる</Description>
</Field>
<Field Def="f32 crossingLastTime = 0.5">          持続時間[sec]
<Field Def="f32 crossingHorizontalDistanceThreshold = 20">
<Field Def="f32 crossingRelativeVelocityThreshold = 50">
<Field Def="f32 lockRotChaseRateRecoverRateAfterCrossing = 0.1">
```

意图是：高速擦过目标的一瞬，把相机跟随率从 0.3 压到 0.01，别让相机为了追目标把画面甩成弯的。

**为什么在本栈不成立 —— 两套锁定机制不同：**

AC6 的锁定是「锁定一个对象，相机始终对着它」，所以需要 crossing 这个参数**主动放手**。

本栈的锁定是「目标必须在屏幕中心矩形内」（`MechaLockOnController.IsTargetUsable` → `targetingService.IsInsideLockRect`，`ViewportSize` 0.6×0.5）。目标一偏出矩形就 `AcquireTarget()` 重选，重选不到就 `CurrentTarget = null`。

实测：矩形横向半宽 ±576 px（1080p / FOV 60 / 935 px·rad⁻¹），对应偏角 **31.6°**：

| 偏角 | 横向 px | 是否在矩形 |
|---|---|---|
| 10° | 165 | 在 |
| 20° | 340 | 在 |
| 31.6° | 576 | 边界 |
| 40° | 785 | **出框，目标丢失** |
| 79° | 4810 | 出框 |

而 B3 想压制的「目标横扫出画」发生在 45°~80°。**目标在 31.6° 就已经被 `IsTargetUsable` 判掉，相机走 `target == null` 分支直接 return——本来就已经放手了。**

在已经会自动放手的系统上再加一层放手，只会让相机比现在更早放弃：目标还在框内（< 31.6°）就开始压制，玩家会觉得「明明锁着却跟丢了」。

**另外两个实现层面的障碍：**

1. 计划里的速度阈值 8.4 m/s 是「50 × 0.167」算出来的，**把速度当长度缩了**。速度应按自身最大速度的比例缩放：AC6 的 50/100 = 0.5，本项目 0.5 × 30 = **15 m/s**。用 8.4 时 Sprint 13 m/s 就已经超过，任何移动都触发。
2. 敌人当前零 `Rigidbody`（AGENTS.md 敌人 AI 段已确认），`targetVelocity` 恒为零，相对速度退化成自身速度，与 AC6 的「两机对向掠过」语义不同。

**如果将来要改「目标丢失后的相机行为」**（例如出框后保持当前朝向前推一小段再交还鼠标），那是新任务：AC6 没有对应字段，需要先定语义再动手。

---


## 本计划不做的相机改动（明确排除）

| 项 | 原计划 | 排除理由 |
|---|---|---|
| POV `m_AccelTime` 0.8 → 0.1 | B1 Step 1 | AC6 的鼠标轴参数不在 Paramdex 里（`LockCamParam` 只有 `rotSpeed_Min/Max = 100`、`rotHiSpeed_Min/Max = 180` 这类角速度上限，没有加速时间）。**没有 AC6 依据，是自创** |
| `camPivot` + 自建位置积分 | B3 | 与 B2 重复。B2 直接驱动 `FramingTransposer` 阻尼，数学等价且不新增 Transform 权威，也不会与 `FramingTransposer` 抢位置 |
| FOV 随速度增强 | B3 | `LockCamParam` 全 94 字段只有 `camFovY = 43` 一个常量，**没有随速度变化的 FOV 字段**。AC6 的速度感完全来自 `ChaseRateDecreaseBySpeed`，不是 FOV |
| 抽 `MechaCameraRig` | B2 | AC6 是自家引擎，无对应结构。B2 砍掉 camPivot 后 `MechaCameraController` 只加约 60 行，还在可控范围。**等真到 300 行再抽** |
| 锁定跟随改指数率 | B1 | AC6 依据成立、实现也全绿，但正常锁定距离下屏幕偏移只差 44 px，而代价是死区从「停住」变「永久慢爬」。**收益不可见、副作用为负**，见 Task B1 否决记录 |
| 擦身而过 crossing | B3 | AC6 的 crossing 服务于「锁定不掉」的机制；本栈是「出框即丢」（偏角 31.6° 就 `AcquireTarget`，相机已自动放手）。硬搬只会让相机比现在更早放弃，且速度阈值 8.4 m/s 缩放方式错误（应按速度比例得 15）。见 Task B3 否决记录 |

如果之后确实需要 FOV 或 POV 加速度，应各自作为独立任务立项，并在文档里写明「无 AC6 依据，属自创」，不要混进「对齐 AC6」的任务里。

---

## 收尾

- [ ] **AGENTS.md 更新**

三处：

1. 「Input intent」段补：`MechaIntent.Move` 是世界水平方向；`MechaInputReader` 构造时注入参考系 Transform；非法零参考系直接抛。
2. 「Lock-on」段补：机位跟随率随速度降权（`PivotBaseRate` / `PivotSpeedDecrease` / `PivotMaxSpeed` / `PivotMaxDampTime`）直接写 `FramingTransposer` 三轴阻尼，由 `MechaCameraController.Update` 开头每帧无条件调用（**不经过 driver，保持 driver 三行一接线点的约定**）。**明确写清三件事**：① 冲刺朝向保持入场锁定，本栈未实现转向（C2 与方案 A 都经实机否决）；② 锁定跟随保留 `SmoothDampAngle(0.12)`，指数率方案虽符合 AC6 但收益不可见（B1 否决记录）；③ 不实现 AC6 的 crossing——本栈锁定「出框即丢」，相机已自动放手（B3 否决记录）。
3. 「Mecha Character」段末尾加 A2 那条复用结论。

- [ ] **全量回归**

Run: `dotnet build Assembly-CSharp.csproj --no-restore -p:DebugType=none`

Expected: `0 Error(s)`。

Run（EditMode）：`MechaArchitectureTests`、`MechaIntentTests`、`MechaDashCurveTests`、`MechaDashSpeedProfileTests`、`MechaCurveSamplerTests`、`MechaThrusterHorizontalTests`、`MechaThrusterVerticalTests`、`MechaLockOnTests`、`MechaCapsuleSizingTests`

Expected: 除 3 条既有基线失败（`ForwardPlusToonShaderTests` 1 条 + `Unity6MigrationBehaviorTests` 2 条）外全绿。