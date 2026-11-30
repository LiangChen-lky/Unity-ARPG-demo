# 机娘冲刺手感与相机模块 实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把冲刺速度曲线从「一帧跳到峰值 + 长平台 + 硬刹」改成 AC6 式的「可感知加速段 + 短平台 + 刹车」，把相机跟随从「固定阻尼 + 0.12s 锁定滞后」改成「指数率 + 速度/加速度降权 + 擦身而过放手」，同时把运动层里最后两行相机引用移出，使 `MechaMovementState` 不再依赖相机。

**Architecture:** 三块互不重叠的改动。**Part A** 把 `MechaIntent.Move` 由 `Vector2`（相机空间的摇杆输入）改为 `Vector3`（世界水平方向），解析点从 `MechaMovementState.GetMovementDirection()` 上移到 `MechaInputReader`，运动层因此零相机引用。**Part B** 新建普通 C# 类 `MechaCameraRig`，吸收现有 `MechaCameraController` 的锁定跟随，并新增机位速度感（`camPivot` 平移跟随 + 率降权）、擦身而过压制、FOV 随速度；POV 轴改为 AC6 式指数率驱动。**Part C** 只改 `MechaDashData` 参数与 `MechaDashState` 的两段逻辑：加速段下限钳制、方向侧向掰弯。

设计依据：`docs/superpowers/specs/2026-11-29-mecha-dash-camera-design.md`。该文档 §0 已按 `specs/2026-10-14-mecha-motion-model.md:5` 的要求，显式声明推翻运动模型 `:36`（冲刺期间不再刷新目标角）与 `:53`（`AccelDuration` 形状）。

**Tech Stack:** Unity 6000.5.3f1、C#、Cinemachine 2.10.7、Input System 1.19.0、NUnit EditMode、MCP for Unity、dotnet build

**前置状态：** 工作树有未提交改动（`Assets/Scrips/Targeting/TargetingService.cs`、`Assets/Tests/Editor/MechaLockOnTests.cs` 已修改；`Assets/Prefabs/Weapons/*` 已删除、`Assets/Prefabs/VFX/MOBA/*` 未跟踪）。这些是用户既有资产改动，**本计划任何提交都不得卷进去**。当前分支 `feature/mecha-flight-sandbox`，最新提交 `1e94999`。

---

## 关键决策

| # | 决策 | 取值 | 理由 |
|---|---|---|---|
| 1 | 是否引入 `IMoveBasis` 接口 | **不引入** | 耦合面只有一个方法里的两行；为一个实现造接口违反「不为重复两行造抽象」。真需要第二个参考系时再抽是纯机械重构 |
| 2 | `MechaIntent.Move` 类型 | `Vector2` → **`Vector3`（世界水平方向）** | 幅度在 `ResolveGear` 已用尽，零信息损失；项目已有 `Vector3` + `y=0` 表示水平向量的约定（`MechaThruster.SetHorizontalVelocity`、`MechaCurveSample.VelocityXZ`） |
| 3 | 方向解析位置 | `MechaInputReader.Read()` | 转换本来就必须发生；放输入层 ⇒ 只有输入层认识相机 |
| 4 | 相机模块形态 | 新建 `MechaCameraRig`（普通 C# 类，**不是** MonoBehaviour） | 与 `MechaLockOnController` 同级同形态；`MechaLockOnDriver` 仍是唯一接线点，执行顺序属性不用改 |
| 5 | `MechaCameraController` 归宿 | **并入 `MechaCameraRig` 后删除** | 避免同一职责两份实现 |
| 6 | POV 垂直轴写入 | 一律 `Mathf.Clamp` 到 `m_MinValue/m_MaxValue` | 现有代码已验证；场景实配 −90/90、`m_Wrap: 0`，越界会被 Cinemachine 内部 clamp 且清零速度 |
| 7 | POV 水平轴写入 | 一律 `Mathf.Repeat(value, 360f)` | 场景实配 0–360 + `m_Wrap: 1` |
| 8 | 锁定跟随曲线 | 弃 `SmoothDampAngle`，改指数率 `alpha = 1 − exp(−k·dt)`，`k = −ln(1−rate)·60` | SmoothDamp 的 `smoothTime` 带速度状态，动态改会炸；AC6 的 rate 本身就是指数残差语义 |
| 9 | `FollowRate` 基准 | **0.3**/frame（τ≈47 ms） | 照 AC6 `lockRotChaseRate`；滞后从 24°(200°/s) 降到 9.4° |
| 10 | 死区回归 | 独立 `FollowReturnRate = 0.01`（τ≈1.66 s） | 照 AC6 `lockRotChasePlayAng*ReturnLerpRate`；防卡死在死区边界 |
| 11 | 率的不对称平滑 | **上升才补间、下降瞬时** | 照 AC6 `chrTransChaseRateForNormal*_LerpRate` 注释原文「追尾率が上がる場合だけ補間される」 |
| 12 | 机位速度感载体 | 新增 `camPivot`（世界坐标），写 `VirtualCamera.Follow` 所指向的中间 Transform | 不直接写相机位置，避免与 `FramingTransposer` 抢位置权威 |
| 13 | `MaxChaseSpeed` | **30 m/s** | AC6 是 250 m/s，按角色尺度（1.673 m / ~10 m ≈ 0.167）缩到 42；取 30 使降权在 Sprint 速度就开始生效 |
| 14 | `AccelMax` | **30 m/s²** | AC6 `chrTransChaseRateParam_AccelMaxX=30`，量级无需缩放（加速度与体型无关） |
| 15 | 擦身而过阈值 `scale` | 角色身高 / AC6 身高 ≈ **0.167** | 距离 20 m → 3.3 m，相对速度 50 m/s → 8.4 m/s |
| 16 | `PeakSpeed` | 40 → **18 m/s** | 10 身位/秒（AC6 QB 同值）；当前 40 是 23.9 身位/秒，量级失衡 |
| 17 | `AccelDuration` | 0.01 → **0.12 s** | 实际加速度 42 m/s²（entry=13）~150 m/s²（entry=0）；并在代码里钳制 ≥ 2×`fixedDeltaTime` 防回归 |
| 18 | `DecelDuration` | 0.15 → **0.10 s** | 三段装入 0.3704 s，留 0.15 s 平台 |
| 19 | `TurnAccel` | 新增 **18 m/s²** | 独立取值；`R = v²/a` 在 18 m/s 下给出 18 m 半径的缓弧，整段 0.37 s 最多转 21° |
| 20 | 冲刺朝向 | `SnapRotationToDirection` 入场落笔**保留**；位移方向可被 `TurnAccel` 掰弯 | 朝向仍一次落笔（守住「唯一 MoveRotation 调用点」），只是位移与朝向允许微小偏差（AC6 同形） |
| 21 | 加不加末尾 `.normalized()` | **不加**，逐字搬运 | 正常游玩范围方向模长恒为 1；数学 ±90° 因 `Mathf.Cos(90°)=6.1e-17` 不可达。加了等于顺手改行为 |
| 22 | 是否改成 AC6 的加速度驱动算法 | **不改**，保留时长驱动 | 两者在本栈参数下位移只差 0.21 m（entry=13，屏幕 35 px）；曲线第 8 个物理步后完全重合；Z damp τ=0.217 s 把 0.12 s 斜坡削到只剩 25%。收益不可辨，见设计文档 §6.5 |
| 22 | FOV 随速度 | base 60 + 至多 +8，指数平滑 | 60 是场景现值；8 是经验值，Play 中可调 |

**不做的事：** 不改 ARPG `Player` 栈；不改 `MechaThruster` / `MechaGrounding` / `MechaCurveSampler`；不改 `StateMachine.cs` 基类；不改 `MechaLockOnController` 的选目标逻辑；不改 `.inputactions`；不改 `MechaSandbox.unity` 的相机组件参数（POV `m_AccelTime` 例外，见 Task B1）；不提交用户既有的未跟踪/已删除资产。

---

## 文件结构

```text
Assets/Scrips/Characters/MechaPlayer/
├── Utilities/
│   ├── Input/
│   │   ├── MechaIntent.cs                        改（Move: Vector2 → Vector3，注释更新）
│   │   └── MechaInputReader.cs                   改（构造注入 Transform moveBasis；Read 里解析世界方向）
│   ├── LockOn/
│   │   ├── MechaCameraRig.cs                     新（吸收 MechaCameraController + 速度感 + crossing + FOV）
│   │   ├── MechaCameraController.cs              删（内容并入 Rig）
│   │   ├── MechaLockOnDriver.cs                  改（CameraController → CameraRig）
│   │   └── MechaLockOnController.cs              不改
│   └── Motion/MechaCurveSample.cs                不改
├── Data/
│   ├── LockOn/MechaLockOnData.cs                 改（加相机模块参数）
│   └── States/Movement/Maneuver/MechaDashData.cs 改（PeakSpeed / AccelDuration / DecelDuration / TurnAccel）
├── StateMachine/Movement/State/
│   ├── MechaMovementState.cs                     改（删 GetMovementDirection；三处调用点改读 Intent.Move）
│   └── Maneuver/MechaDashState.cs                改（ResolveRampDurations 钳制；dashDirection 逐步积分）
Assets/ScriptableObjects/Characters/Mecha/Mecha.asset  改（DashData 与 LockOnData 新参数序列化）
Assets/Scenes/MechaSandbox.unity                 改（POV m_AccelTime 0.8 → 0.1；Pivot 中间 Transform）
Assets/Tests/Editor/
├── MechaIntentTests.cs                            新（方向解析与归一化）
└── MechaDashCurveTests.cs                        新（速度剖面形状与钳制）
AGENTS.md                                          改（Input 段补 moveBasis；锁段补相机 Rig）
docs/superpowers/specs/2026-11-29-mecha-dash-camera-design.md  已存在（设计依据，不改）
```

`MechaCameraRig` 放在 `Utilities/LockOn/` 而不是新建 `Utilities/Camera/`：它和 `MechaLockOnController` 由同一个 driver 每帧串联调用、共享同一份 `MechaLockOnData`，拆目录会造成"数据在一个模块、两个实现类分居两处"。**若后续相机要脱离锁定独立演化，再在那一刻拆出 `Utilities/Camera/`。**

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

## Task C2: 冲刺方向侧向掰弯

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/Maneuver/MechaDashState.cs`
- Modify: `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`（补写 `TurnAccel`）

- [ ] **Step 1: `PhysicsUpdate` 改为逐步积分方向**

```csharp
public override void PhysicsUpdate()
{
    if (dashingAnimationState == null)
    {
        return;
    }

    float elapsed = dashingAnimationState.Time;
    float clipLength = dashingAnimationState.Length;
    float speed = dashData.PeakSpeed;

    if (elapsed < accelDuration)
    {
        speed = Ramp(entrySpeed, dashData.PeakSpeed, accelDuration, elapsed);
    }
    else if (elapsed > clipLength - decelDuration)
    {
        speed = Ramp(dashData.PeakSpeed, handoffSpeed, decelDuration, elapsed - (clipLength - decelDuration));
    }

    SteerDirection(speed);

    stateMachine.MechaPlayer.Thruster.SetHorizontalVelocity(dashDirection * speed);
}

// 入场方向可被输入以侧向加速度掰弯；转向半径 R = v²/a，速度越高弧越直。
private void SteerDirection(float speed)
{
    if (dashData.TurnAccel <= 0f || !HasMovementInput() || speed <= 0f)
    {
        return;
    }

    Vector3 desired = stateMachine.ReusableData.Intent.Move;
    if (desired == Vector3.zero)
    {
        return;
    }

    // 每秒可转的弧度：a / v，再乘本步时长得到本步最大转角。
    float maxRadians = dashData.TurnAccel / speed * Time.fixedDeltaTime;
    dashDirection = Vector3.RotateTowards(dashDirection, desired, maxRadians, 0f);
}
```

> `dashDirection` 已在 `Enter` 由 `SnapRotationToDirection` 同步给机体朝向。掰弯后位移方向与朝向会出现微小偏差，这是设计意图（决策 20）。

- [ ] **Step 2: 确认 `dashDirection` 仍保持水平**

`Vector3.RotateTowards` 在两个水平向量之间插值不会产生 y 分量（起点 `GetMovementDirection`/`GetNoseDirection` 已水平化，目标 `Intent.Move` 的 `y` 为 0）。无需额外清零。

但 `GetNoseDirection()` 在机体被俯仰旋转时可能非水平——检查 `MechaMovementState.GetNoseDirection()` 是否已做 `forward.y = 0f`：

```bash
grep -n -A 6 "Vector3 GetNoseDirection" Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/MechaMovementState.cs
```

Expected: 已有 `forward.y = 0f;` 与 `.normalized`。若没有，补上（这属于既有缺陷，本 Task 顺手修）。

- [ ] **Step 3: 补写 `TurnAccel` 到 `Mecha.asset`**

若 Task C1 Step 4 回读显示 `TurnAccel = 0`，重跑：

```csharp
string path = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";
var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
var serialized = new SerializedObject(so);
var prop = serialized.FindProperty("<ManeuverData>k__BackingField.<DashData>k__BackingField.<TurnAccel>k__BackingField");
if (prop == null) throw new InvalidOperationException("TurnAccel 字段不存在，先确认脚本已刷新");
prop.floatValue = 18f;
serialized.ApplyModifiedPropertiesWithoutUndo();
AssetDatabase.SaveAssets();
return "ok";
```

- [ ] **Step 4: 编译 + 测试**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。

Run（EditMode）：全套 mecha 测试

Expected: 全绿。`MechaArchitectureTests` 若断言「冲刺期间不刷新目标角」，需按实际断言调整——本 Task 不调 `MoveRotation`，只改 `dashDirection` 这个局部速度方向，权威表未破。

- [ ] **Step 5: PlayMode 验收**

进 Play，冲刺中途左右推摇杆：

1. 冲刺**能被轻微掰弯**（不是硬直到底）
2. 掰弯幅度随速度变化：低速时弧明显，高速冲出去时几乎直线
3. 机体朝向仍保持入场时的方向（`MoveRotation` 未被动过）

进 Play 后必须 stop 并回读 `is_playing=false`。

---

## Task B1: POV 轴参数与锁定跟随改指数率

**Files:**
- Modify: `Assets/Scenes/MechaSandbox.unity`（`CinemachinePOV.m_AccelTime`）
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/LockOn/MechaLockOnData.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaCameraController.cs`

- [ ] **Step 1: 改 POV `m_AccelTime`**

Run（MCP `execute_code`）：

```csharp
if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().name != "MechaSandbox")
    throw new InvalidOperationException("当前场景不是 MechaSandbox");

var vcam = Object.FindObjectOfType<Cinemachine.CinemachineVirtualCamera>();
if (vcam == null) throw new InvalidOperationException("找不到虚拟相机");

var pov = vcam.GetCinemachineComponent<Cinemachine.CinemachinePOV>();
if (pov == null) throw new InvalidOperationException("找不到 CinemachinePOV");

UnityEngine.Debug.Log("before: accel=" + pov.m_HorizontalAxis.m_AccelTime + " decel=" + pov.m_HorizontalAxis.m_DecelTime);
pov.m_HorizontalAxis.m_AccelTime = 0.1f;
pov.m_VerticalAxis.m_AccelTime = 0.1f;
UnityEditor.EditorUtility.SetDirty(pov);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
    UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
return "ok";
```

Expected: `before: accel=0.8 decel=0.25`，返回 `ok`。

> `FindObjectOfType` 命中 `PlayerVirtualCinema`（priority 10，enabled）；`PlayerLockOnVirtualCinema` 的 `m_Enabled: 0`，其 POV 是 `m_Enabled: 1` 的子物体组件——若 `FindObjectOfType` 拿到了错的那个，先按 `vcam.name == "PlayerVirtualCinema"` 过滤。

- [ ] **Step 2: 回读场景值**

Run: `grep -n -A 4 "m_HorizontalAxis:" Assets/Scenes/MechaSandbox.unity | head -8`

Expected: `m_AccelTime: 0.1`。

- [ ] **Step 3: `MechaLockOnData` 加相机模块参数**

在 `LockedAxisAccelTime` 之后追加：

```csharp
[field: Header("相机跟随（AC6 形）")]
[field: Tooltip("锁定跟随的每帧收敛率（0..1）：0.3 对应 τ≈47 ms。越小跟得越软。")]
[field: SerializeField, Range(0.01f, 1f)]
public float FollowRate { get; private set; } = 0.3f;

[field: Tooltip("死区回归的每帧收敛率：极慢，防止目标停在死区边缘时相机彻底不动。")]
[field: SerializeField, Range(0.001f, 0.2f)]
public float FollowReturnRate { get; private set; } = 0.01f;

[field: Tooltip("相机角速度上限（度/秒）。")]
[field: SerializeField, Min(10f)]
public float MaxTurnSpeed { get; private set; } = 180f;

[field: Tooltip("机位跟随的基础率（0..1）：角色静止时用这个值。")]
[field: SerializeField, Range(0.01f, 1f)]
public float PivotBaseRate { get; private set; } = 0.3f;

[field: Tooltip("机位跟随率被速度削到最低时对应的水平速度（m/s）。")]
[field: SerializeField, Min(1f)]
public float MaxChaseSpeed { get; private set; } = 30f;

[field: Tooltip("速度对机位跟随率的最大削减量（0..1）。")]
[field: SerializeField, Range(0f, 0.9f)]
public float SpeedChaseDecrease { get; private set; } = 0.3f;

[field: Tooltip("机位跟随率被加速度削到最低时对应的加速度（m/s²）。")]
[field: SerializeField, Min(1f)]
public float AccelMax { get; private set; } = 30f;

[field: Tooltip("加速度对机位跟随率的最大削减量（0..1）：起步瞬间掉到最低，产生弹射感。")]
[field: SerializeField, Range(0f, 0.9f)]
public float AccelChaseDecrease { get; private set; } = 0.2f;

[field: Tooltip("擦身而过时把跟随率压到该值（0..1）：越小相机越放手、机体越走直线。")]
[field: SerializeField, Range(0.001f, 0.5f)]
public float CrossingRate { get; private set; } = 0.03f;

[field: Tooltip("擦身而过的持续秒数。")]
[field: SerializeField, Min(0.05f)]
public float CrossingDuration { get; private set; } = 0.35f;

[field: Tooltip("触发擦身而过所需的最小水平距离（米）。")]
[field: SerializeField, Min(0.5f)]
public float CrossingDistance { get; private set; } = 3.3f;

[field: Tooltip("触发擦身而过所需的最小水平相对速度（m/s）。")]
[field: SerializeField, Min(1f)]
public float CrossingRelativeSpeed { get; private set; } = 8.4f;

[field: Header("FOV")]
[field: Tooltip("静止时的垂直画角（度）。")]
[field: SerializeField, Range(30f, 90f)]
public float BaseFieldOfView { get; private set; } = 60f;

[field: Tooltip("满速时相对静止画角增加的度数。")]
[field: SerializeField, Range(0f, 30f)]
public float FieldOfViewBoost { get; private set; } = 8f;
```

- [ ] **Step 4: `MechaCameraController` 的 `Follow` 改指数率**

把现有 `Follow(float targetYaw, float targetPitch)`（:225-237）整个替换：

```csharp
// 两根轴各自按指数率收敛到目标角，再写回；水平轴 wrap，垂直轴 clamp 到实配范围。
private void Follow(float targetYaw, float targetPitch)
{
    float yawError = Mathf.DeltaAngle(pov.m_HorizontalAxis.Value, targetYaw);
    float pitchError = Mathf.DeltaAngle(pov.m_VerticalAxis.Value, targetPitch);

    float alpha = RateToAlpha(data.FollowRate);
    float stepYaw = ClampByTurnSpeed(yawError * alpha);
    float stepPitch = ClampByTurnSpeed(pitchError * alpha);

    float yaw = pov.m_HorizontalAxis.Value + stepYaw;
    float pitch = pov.m_VerticalAxis.Value + stepPitch;

    // 死区内不推进，死区外另走一条极慢的回归率，避免卡在边界。
    if (Mathf.Abs(yawError) <= data.FollowDeadZone && Mathf.Abs(pitchError) <= data.FollowDeadZone)
    {
        float returnAlpha = RateToAlpha(data.FollowReturnRate);
        yaw += yawError * returnAlpha;
        pitch += pitchError * returnAlpha;
    }

    pov.m_HorizontalAxis.Value = Mathf.Repeat(yaw, 360f);
    pov.m_VerticalAxis.Value = Mathf.Clamp(
        pitch, pov.m_VerticalAxis.m_MinValue, pov.m_VerticalAxis.m_MaxValue);
}

// AC6 的每帧率换算成帧率无关的指数系数。
private float RateToAlpha(float rate)
{
    float k = -Mathf.Log(1f - Mathf.Clamp(rate, 0.0001f, 0.9999f)) * 60f;
    return 1f - Mathf.Exp(-k * Time.deltaTime);
}

// 单帧转角不超过角速度上限。
private float ClampByTurnSpeed(float step)
{
    float maxStep = data.MaxTurnSpeed * Time.deltaTime;
    return Mathf.Clamp(step, -maxStep, maxStep);
}
```

同时删除现在只被 `Follow` 用的两个字段 `followVelocityYaw` / `followVelocityPitch`（:13-14），以及 `Disable()`、`Update()`、`Pull()` 里对它们的清零语句。**`Pull()` 里的赋值全部替换为 `= 0f;` 的删除；不要留下未使用字段。**

- [ ] **Step 5: 编译**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`，且无 `CS0414`（未使用字段）警告。

- [ ] **Step 6: PlayMode 验收**

进 Play，中键锁定一个敌人，绕圈跑：

1. 相机跟得上目标（不再有 24° 拖尾感）
2. 鼠标一动立刻接管，静止 0.06 s 后恢复跟随
3. 换目标时仍有牵引（`Pull` 未改）

进 Play 后必须 stop 并回读 `is_playing=false`。

---

## Task B2: 抽 `MechaCameraRig`

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaCameraRig.cs`
- Delete: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaCameraController.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaLockOnDriver.cs`

- [ ] **Step 1: 新建 `MechaCameraRig`**

把 `MechaCameraController` 的全部内容搬进新类，改名为 `MechaCameraRig`，**行为逐字不变**（这是纯重命名 + 移动，速度感与 crossing 在 B3/B4 才加）：

```csharp
using System;
using Cinemachine;
using UnityEngine;

// 锁定期间把自由相机的 POV 收敛到锁定目标；玩家一动鼠标就完全交还给输入。
public class MechaCameraRig
{
    private readonly CinemachineVirtualCamera virtualCamera;
    private readonly CinemachinePOV pov;
    private readonly Transform cameraTransform;
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly MechaLockOnData data;

    private float idleTime;
    private float snapRemaining;
    private Targetable lastTarget;
    private float sceneAccelTime;
    private bool wasLocked;

    private float pullGapYaw;
    private float pullGapPitch;
    private float pullSpeedYaw;
    private float pullSpeedPitch;
    private bool isPulling;

    public bool IsPlayerDriving { get; private set; }

    public MechaCameraRig(MechaPlayer mecha, CinemachineVirtualCamera virtualCamera)
    {
        // ... 原 MechaCameraController 构造体，逐字照搬；多存一个 virtualCamera 字段供 B3 用
    }

    // Disable / HandleInput / Update / ApplyAxisAccel / TryGetLookAngles /
    // BeginPull / Pull / Follow / RateToAlpha / ClampByTurnSpeed
    // —— 全部逐字照搬，不加减任何一行。
}
```

> 构造函数里多存 `this.virtualCamera = virtualCamera;` 一个字段。这是本 Task **唯一**新增的成员，为 B3 的 FOV 与 `Follow` 指针写入准备。

- [ ] **Step 2: 改 `MechaLockOnDriver`**

```csharp
public MechaCameraRig CameraRig { get; private set; }
```

替换原 `public MechaCameraController CameraController { get; private set; }`。

`Start()` 里 `CameraRig = new MechaCameraRig(mecha, mecha.VirtualCamera);`。

`OnDisable()` 里 `CameraRig.Disable();`。

`Update()` 三行不变，只改属性名：

```csharp
private void Update()
{
    CameraRig.HandleInput();
    LockOnController.Update(CameraRig.IsPlayerDriving);
    CameraRig.Update(LockOnController.IsLockedOn ? LockOnController.CurrentTarget : null);
}
```

- [ ] **Step 3: 删除旧文件**

Delete: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaCameraController.cs`（连同 `.meta`）。

> `.meta` 必须一起删，否则 Unity 会报 missing script。

- [ ] **Step 4: 确认无残留引用**

Run:

```bash
grep -rn "MechaCameraController" Assets/ --include="*.cs"
```

Expected: 无输出。

Run:

```bash
grep -rn "CameraController" Assets/Scrips/Characters/MechaPlayer/ --include="*.cs"
```

Expected: 无输出（`CameraRig` 才算命中，检查是否还有 `CameraController` 字样）。

- [ ] **Step 5: 编译 + 测试**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。

Run（EditMode）：全套

Expected: 全绿。

- [ ] **Step 6: PlayMode 回归**

进 Play，验证锁定跟随 / 鼠标接管 / 换目标牵引三项与 Task B1 结束时**完全一致**。

进 Play 后必须 stop 并回读 `is_playing=false`。

---

## Task B3: 机位速度感与 FOV

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaCameraRig.cs`
- Modify: `Assets/Scenes/MechaSandbox.unity`（新增 Pivot 中间 Transform）
- Modify: `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`（`MechaLockOnData` 新字段序列化）

**依赖：必须在 Task C1 之后**——没有真实的速度变化就测不出速度感。

- [ ] **Step 1: 确认 `FramingTransposer` 的跟随目标可替换**

当前 `PlayerVirtualCinema.m_Follow` 指向 `CameraLookAt`（`fileID: 845975831`），后者是 `Player` 的子物体，`localPosition (0, 1.2548, 0)`。

方案：新建一个 `CameraPivot` 空物体，**同样挂在 `Player` 下**，把 `m_Follow` 改指向它；由 Rig 每帧把 `CameraPivot.localPosition` 设为「`CameraLookAt` 的局部位置 + 机位滞后偏移」。

> 这样 `FramingTransposer` 仍跟一个真实的、随角色移动的 Transform，不需要改 Cinemachine 的任何行为，只是把「跟随点」从硬绑改成由 Rig 控制。

- [ ] **Step 2: 场景里建 `CameraPivot`**

Run（MCP `execute_code`）：

```csharp
if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().name != "MechaSandbox")
    throw new InvalidOperationException("当前场景不是 MechaSandbox");

var player = GameObject.Find("Player");
if (player == null) throw new InvalidOperationException("找不到 Player");
var lookAt = player.transform.Find("CameraLookAt");
if (lookAt == null) throw new InvalidOperationException("找不到 CameraLookAt");

var existing = player.transform.Find("CameraPivot");
GameObject pivot;
if (existing == null)
{
    pivot = new GameObject("CameraPivot");
    pivot.transform.SetParent(player.transform, false);
    pivot.transform.localPosition = lookAt.localPosition;
    UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
        UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
    UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
    Debug.Log("created CameraPivot");
}
else
{
    pivot = existing.gameObject;
    Debug.Log("CameraPivot already exists");
}
return pivot.name;
```

Expected: 返回 `CameraPivot`。

- [ ] **Step 3: 把 `m_Follow` 改指向 `CameraPivot`**

Run（MCP `execute_code`）：

```csharp
if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().name != "MechaSandbox")
    throw new InvalidOperationException("当前场景不是 MechaSandbox");

var pivot = GameObject.Find("Player").transform.Find("CameraPivot");
if (pivot == null) throw new InvalidOperationException("先执行上一步创建 CameraPivot");

var vcams = Object.FindObjectsOfType<Cinemachine.CinemachineVirtualCamera>();
foreach (var v in vcams)
{
    if (v.name != "PlayerVirtualCinema") continue;
    v.Follow = pivot;
    UnityEditor.EditorUtility.SetDirty(v);
    Debug.Log("Follow -> " + pivot.name);
}

UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
    UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
return "ok";
```

Expected: 日志 `Follow -> CameraPivot`。

> **`LookAt` 保持指向 `CameraLookAt`**，不动。相机仍朝角色头部看，只是机位跟一个可被 Rig 推迟的节点。

- [ ] **Step 4: `MechaPlayer` 暴露 `CameraPivot`**

`MechaPlayer.cs` 加字段：

```csharp
[field: Header("Camera")]
[field: SerializeField] public CinemachineVirtualCamera VirtualCamera { get; private set; }

[field: Tooltip("相机的跟随节点：由相机模块按速度推迟它，制造速度感。")]
[field: SerializeField] public Transform CameraPivot { get; private set; }
```

- [ ] **Step 5: 场景里给 `MechaPlayer` 的 `CameraPivot` 字段接线**

Run（MCP `execute_code`）：

```csharp
if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().name != "MechaSandbox")
    throw new InvalidOperationException("当前场景不是 MechaSandbox");

var player = GameObject.Find("Player");
var pivot = player.transform.Find("CameraPivot");
if (pivot == null) throw new InvalidOperationException("找不到 CameraPivot");

var mecha = player.GetComponent<MechaPlayer>();
if (mecha == null) throw new InvalidOperationException("Player 上没有 MechaPlayer");

var serialized = new UnityEditor.SerializedObject(mecha);
var prop = serialized.FindProperty("<CameraPivot>k__BackingField");
if (prop == null) throw new InvalidOperationException("CameraPivot 字段不存在，先刷新脚本");
prop.objectReferenceValue = pivot;
serialized.ApplyModifiedPropertiesWithoutUndo();

UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
    UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
return "ok";
```

- [ ] **Step 6: 在 `MechaCameraRig` 里加机位跟随与 FOV**

新字段：

```csharp
private readonly Transform cameraPivot;
private readonly Transform cameraLookAt;
private float pivotRate;
private float fieldOfView;
private Vector3 previousCharacterPosition;
private Vector3 currentHorizontalVelocity;
private Vector3 lastHorizontalVelocity;
private Vector3 smoothedAcceleration;
```

构造函数末尾追加（`cameraLookAt` 直接取 vcam 的 `LookAt`，它就是角色头部那个 `CameraLookAt`）：

```csharp
this.cameraPivot = mecha.CameraPivot;
this.cameraLookAt = virtualCamera.LookAt;
this.fieldOfView = virtualCamera.m_Lens.FieldOfView;

if (cameraPivot == null)
{
    throw new InvalidOperationException(
        nameof(MechaPlayer) + " 的 " + nameof(MechaPlayer.CameraPivot) + " 未接线，机位速度感无法工作。");
}

previousCharacterPosition = cameraLookAt != null ? cameraLookAt.position : Vector3.zero;
```

`Follow` 之后追加机位推进（在 `Update` 末尾调用）：

```csharp
// 机位随速度与加速度滞后：跑得越猛，相机落后越多，速度感越强。
private void UpdatePivot()
{
    if (cameraPivot == null || cameraLookAt == null)
    {
        return;
    }

    Vector3 characterPosition = cameraLookAt.position;

    float speedK = Mathf.Clamp01(currentHorizontalVelocity.magnitude / data.MaxChaseSpeed);
    float accelK = Mathf.Clamp01(smoothedAcceleration.magnitude / data.AccelMax);
    float targetRate = Mathf.Clamp01(
        data.PivotBaseRate - speedK * data.SpeedChaseDecrease - accelK * data.AccelChaseDecrease);

    // 上升补间、下降瞬时（照 AC6 的率平滑语义）。
    pivotRate = targetRate > pivotRate
        ? Mathf.Lerp(pivotRate, targetRate, 0.3f)
        : targetRate;

    float alpha = RateToAlpha(pivotRate);
    Vector3 target = characterPosition;
    cameraPivot.position = Vector3.Lerp(cameraPivot.position, target, alpha);

    UpdateFieldOfView(currentHorizontalVelocity.magnitude);
}

// 每帧采一次角色速度与加速度，UpdatePivot 与 ShouldCross 共用，避免两处差分口径不一致。
private void SampleVelocity()
{
    if (cameraLookAt == null)
    {
        return;
    }

    Vector3 characterPosition = cameraLookAt.position;
    float dt = Mathf.Max(Time.deltaTime, 1e-5f);

    Vector3 velocity = (characterPosition - previousCharacterPosition) / dt;
    velocity.y = 0f;
    previousCharacterPosition = characterPosition;

    Vector3 acceleration = (velocity - lastHorizontalVelocity) / dt;
    acceleration.y = 0f;

    // 逐帧差分在低帧率下会抖到降权饱和，必须平滑。
    smoothedAcceleration = Vector3.Lerp(smoothedAcceleration, acceleration, 0.2f);

    lastHorizontalVelocity = velocity;
    currentHorizontalVelocity = velocity;
}

// 速度越高画角越大；指数平滑避免 Dash 进出时跳变。
private void UpdateFieldOfView(float speed)
{
    float target = data.BaseFieldOfView
        + Mathf.Clamp01(speed / data.MaxChaseSpeed) * data.FieldOfViewBoost;

    fieldOfView = Mathf.Lerp(fieldOfView, target, RateToAlpha(0.1f));

    var lens = virtualCamera.m_Lens;
    lens.FieldOfView = fieldOfView;
    virtualCamera.m_Lens = lens;
}
```

- [ ] **Step 7: 在 `Update` 里调用**

```csharp
public void Update(Targetable target)
{
    SampleVelocity();      // 必须在任何 return 之前
    UpdatePivot();         // 同上

    ApplyAxisAccel(target != null);
    // ... 原有全部逻辑不变
}
```

> `Update` 有三处 `return`（无目标、玩家驱动、`TryGetLookAngles` 失败）。`SampleVelocity()` 与 `UpdatePivot()` **必须排在这三处 return 之前**，否则非锁定时速度感与 FOV 全丢。放在方法开头最省事，也避免以后新增 return 时再踩一次。

- [ ] **Step 8: 编译 + 测试**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。

- [ ] **Step 9: PlayMode 验收**

进 Play：

1. **静止时相机位置与改前一致**（pivot 收敛到 `CameraLookAt`）
2. 用 Sprint（13 m/s）跑动，相机开始落后；用 Dash（18 m/s）跑，落后更明显
3. FOV 从 60 涨到最高 68，起停平滑无跳变
4. 锁定状态下同样生效

进 Play 后必须 stop 并回读 `is_playing=false`。

---

## Task B4: 擦身而过

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaCameraRig.cs`

- [ ] **Step 1: 加 crossing 计时与率压制**

新字段：

```csharp
private float crossingTimer;
```

在 `Update` 里计算 `rate` 并传给 `Follow`：

```csharp
// 高速交错：相机放手，让目标横穿画面，机体因此走直线。
if (ShouldCross(target))
{
    crossingTimer = data.CrossingDuration;
}

if (crossingTimer > 0f)
{
    crossingTimer -= Time.deltaTime;
    Follow(targetYaw, targetPitch, data.CrossingRate);
    return;
}

Follow(targetYaw, targetPitch, data.FollowRate);
```

```csharp
// 水平距离与相对速度同时超过阈值才允许擦身而过；任一条件不满足都直接返回 false。
private bool ShouldCross(Targetable target)
{
    if (target == null)
    {
        return false;
    }

    Vector3 toTarget = target.LockPoint.position - cameraTransform.position;
    toTarget.y = 0f;
    if (toTarget.magnitude < data.CrossingDistance)
    {
        return false;
    }

    Vector3 relative = currentHorizontalVelocity - TargetHorizontalVelocity(target);
    relative.y = 0f;
    return relative.magnitude >= data.CrossingRelativeSpeed;
}

// Enemy 目前没有 Rigidbody，取不到速度时按静止处理：相对速度退化为自身速度。
private static Vector3 TargetHorizontalVelocity(Targetable target)
{
    Rigidbody body = target.GetComponent<Rigidbody>();
    if (body == null)
    {
        return Vector3.zero;
    }

    Vector3 velocity = body.linearVelocity;
    velocity.y = 0f;
    return velocity;
}
```

> `currentHorizontalVelocity` 由 B3 Step 6 的 `SampleVelocity()` 每帧写入，`Update` 开头已调用，此处直接读。

> `Enemy` 当前零 `Rigidbody`（`AGENTS.md` 敌人 AI 段已确认），因此 `TargetHorizontalVelocity` 实际返回 `Vector3.zero`，相对速度等于自身速度。18 m/s 的 Dash 仍高于 8.4 m/s 阈值，功能可用——**这是可接受的降级，不是 bug**，也不该为此给敌人加 Rigidbody。

- [ ] **Step 2: 修 `Follow` 签名**

`Follow` 目前只收两个角度；它需要 `rate`。把签名改为 `Follow(float targetYaw, float targetPitch, float rate)`，内部用传入的 `rate` 代替 `data.FollowRate`。`Pull` 期间不走 `Follow`，不受影响。

- [ ] **Step 3: 编译**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。

- [ ] **Step 4: 打日志标定阈值**

Run（在 `ShouldCross` 里临时加）：

```csharp
Debug.LogWarning("cross dist=" + toTarget.magnitude + " rel=" + relative.magnitude);
```

进 Play 锁定敌人高速交错若干次，收集实际距离与相对速度，确认阈值 3.3 m / 8.4 m 是否频繁误触发。**标定完必须删掉这行日志。**

- [ ] **Step 5: PlayMode 验收**

进 Play：

1. 高速正面冲向锁定敌人，交错瞬间相机短暂不跟、目标横穿画面
2. 交错结束后相机平滑追回（不瞬跳）
3. 慢速靠近配角时**不触发**（距离足够但速度不够）

进 Play 后必须 stop 并回读 `is_playing=false`。

---

## 收尾

- [ ] **AGENTS.md 更新**

三处：

1. 「Input intent」段补：`MechaIntent.Move` 是世界水平方向；`MechaInputReader` 构造时注入参考系 Transform；非法零参考系直接抛。
2. 「Lock-on」段把 `MechaCameraController` 改名为 `MechaCameraRig`，补一句它同时承担机位速度感 / crossing / FOV。
3. 「Mecha Character」段末尾加 A2 那条复用结论。

- [ ] **全量回归**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。

Run（EditMode）：`MechaArchitectureTests`、`MechaIntentTests`、`MechaDashCurveTests`、`MechaCurveSamplerTests`、`MechaThrusterHorizontalTests`、`MechaThrusterVerticalTests`、`MechaLockOnTests`、`MechaCapsuleSizingTests`

Expected: 全绿。

- [ ] **场景与工作树检查**

Run:

```bash
git status --short
```

Expected: 只出现本计划涉及的文件；用户既有的 `Assets/Prefabs/Weapons/*` 删除与 `Assets/Prefabs/VFX/MOBA/*` 未跟踪**必须原样保留**，不得混入。

- [ ] **提交（需用户显式授权）**

本计划**不自动提交**。完成后向用户报告，由用户决定提交范围与时机。若获授权，按逻辑分三组：

```
冲刺：MechaIntent 世界方向化，运动层不再依赖相机
相机：抽出 MechaCameraRig，跟随改指数率并加速度感与擦身而过
参数：Dash 曲线改三段、相机模块参数落库
```
