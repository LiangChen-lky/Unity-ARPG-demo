# 机娘空战机动全向化实施计划（8 向 Dash / 4 向 Sprint / 4 向 Brake）

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 导入 Charakuru 导出的 16 条纯骨骼空战动画（8 Dash + 4 Sprint + 4 Brake），通过 `MechaIntent.Facing` 与纯函数 `MechaDirectionalResolver` 将机娘运动状态机升级为硬锁全向机动、软锁/无锁自由顺向机动，并保持 `AGENTS.md` 中的架构不变量与全量回归测试通过。

**Architecture:** `MechaIntent` 末尾追加可选世界水平朝向 `Facing`（默认 `Vector3.zero`）；`MechaInputReader` 在构造时注入 `selfTransform` 与 `MechaLockOnDriver`，保持 `Read()` 无参并统一负责玩家侧 `MechaIntent` 的一次性组装与硬锁水平朝向投影，`MechaPlayer.Update()` 保持零改动。`MechaMovementState` 抽出 `ResolveRotationDirection()` 维持单一 `MoveRotation` 写入权威；`MechaDashState` 按 8 扇区选播、`MechaSprintState` 驱动 Animancer `MixerTransition2D`（`Directional` 模式）并覆写朝向、`MechaManeuverStoppingState` 按 4 扇区选播并沿滑行方向减速。

**Tech Stack:** Unity 6000.5.3f1、C#、Animancer 8 (`ClipTransition` / `MixerTransition2D` / `Vector2MixerState`)、NUnit EditMode Tests、Unity MCP。

---

## 文件清单与职责边界

- **Create**:
  - `Assets/Scrips/Characters/MechaPlayer/Utilities/Motion/MechaDirectionalResolver.cs` — `MechaOctant` / `MechaQuadrant` 枚举与无状态纯函数（8 向扇区、4 向扇区、局部 2D 投影）
  - `Assets/Scrips/Characters/MechaPlayer/Editor/MechaDirectionalAnimationImporter.cs` — 批量配置 16 条 FBX 为 Humanoid + loopTime、按平面位移模长烘焙 4 条 Brake `AnimationMotionData` 并写入 `Mecha.asset`
  - `Assets/Animations/Characters/Mecha/Dash/Mecha_Dash_{F,FL,L,BL,B,BR,R,FR}.fbx` — 8 条 Dash 动画
  - `Assets/Animations/Characters/Mecha/Sprint/Mecha_Sprint_{F,B,L,R}.fbx` — 4 条 Sprint 循环动画
  - `Assets/Animations/Characters/Mecha/Brake/Mecha_Brake_{F,B,L,R}.fbx` — 4 条 Brake 刹停动画
  - `Assets/Tests/Editor/MechaDirectionalResolverTests.cs` — 方向解析纯逻辑单测
  - `Assets/Tests/Editor/MechaDirectionalAnimationAssetTests.cs` — 16 条动画与 `Mecha.asset` 资产护栏测试
- **Modify**:
  - `Assets/Scrips/Characters/MechaPlayer/Utilities/Input/MechaIntent.cs` — 末尾追加 `Vector3 Facing { get; }`（默认 `default`）
  - `Assets/Scrips/Characters/MechaPlayer/Utilities/Input/MechaInputReader.cs` — 新增 `selfTransform` 与 `lockOnDriver` 构造依赖，保持 `Read()` 无参，内部判断硬锁并通过 `ResolveFacing` 投影并一次性构造 `MechaIntent`
  - `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs` — 仅 `Awake()` 构造 `MechaInputReader` 时多传入 `transform` 与 `LockOnDriver`，`Update()` 零改动
  - `Assets/Scrips/Characters/MechaPlayer/Data/States/Movement/Maneuver/MechaDashData.cs` — 新增 7 向 `ClipTransition` 与 `GetAnimation(MechaOctant)`
  - `Assets/Scrips/Characters/MechaPlayer/Data/States/Movement/Maneuver/MechaSprintData.cs` — 新增 `MixerTransition2D DirectionalMixer` 与 `BlendSmoothTime`
  - `Assets/Scrips/Characters/MechaPlayer/Data/States/Movement/Stopping/MechaStopData.cs` — 新增 `ManeuverMotionBack/Left/Right` 与 `GetManeuverMotion(MechaQuadrant)`
  - `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/MechaMovementState.cs` — 抽出 `ResolveRotationDirection()`
  - `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/Maneuver/MechaDashState.cs` — 8 向离散 Dash 选择与朝向处理
  - `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/Maneuver/MechaSprintState.cs` — 4 向 `MixerTransition2D` 参数平滑与朝向覆写
  - `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/Stopping/MechaStoppingState.cs` — 抽出 `ResolveStopMotion(Vector3 entryDirection)` 避免重复采样
  - `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/Stopping/MechaManeuverStoppingState.cs` — 4 向离散 Brake 选择
  - `Assets/Tests/Editor/MechaIntentTests.cs` — 补充 `Facing` 字段与默认值单测
  - `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset` — 通过 Editor 工具写入 16 条动画与 4 份烘焙曲线

**代码规范提醒（强制）**：
1. `Assets/Scrips/Characters/MechaPlayer/` 下所有 `.cs` 文件（含 `Editor/`）的 `//` 注释**严禁出现中文冒号 `：`**，否则 `MechaArchitectureTests.MechaCommentsOnlyLabelCodeBlocks` 失败。
2. 所有新建/编辑的 `.cs` 和 `.md` 文件必须保持纯 LF (`\n`) 换行符。
3. 未经用户明确许可不得执行 `git commit`。

---

### Task 1: 纯函数方向解析 `MechaDirectionalResolver`（TDD）

**Files:**
- Create: `Assets/Tests/Editor/MechaDirectionalResolverTests.cs`
- Create: `Assets/Scrips/Characters/MechaPlayer/Utilities/Motion/MechaDirectionalResolver.cs`

- [ ] **Step 1: 编写失败单测 `MechaDirectionalResolverTests.cs`**

创建 `Assets/Tests/Editor/MechaDirectionalResolverTests.cs`：

```csharp
using NUnit.Framework;
using UnityEngine;

public class MechaDirectionalResolverTests
{
    [TestCase(0f, MechaOctant.F)]
    [TestCase(45f, MechaOctant.FR)]
    [TestCase(90f, MechaOctant.R)]
    [TestCase(135f, MechaOctant.BR)]
    [TestCase(180f, MechaOctant.B)]
    [TestCase(-180f, MechaOctant.B)]
    [TestCase(-135f, MechaOctant.BL)]
    [TestCase(-90f, MechaOctant.L)]
    [TestCase(-45f, MechaOctant.FL)]
    public void ResolveOctant_SectorCenters_MapToExpectedOctant(float angleDeg, MechaOctant expected)
    {
        Vector3 facing = Vector3.forward;
        Vector3 move = Quaternion.Euler(0f, angleDeg, 0f) * facing;

        Assert.That(MechaDirectionalResolver.ResolveOctant(facing, move), Is.EqualTo(expected));
    }

    [TestCase(-22.5f, MechaOctant.F)]
    [TestCase(22.49f, MechaOctant.F)]
    [TestCase(22.5f, MechaOctant.FR)]
    [TestCase(67.49f, MechaOctant.FR)]
    [TestCase(67.5f, MechaOctant.R)]
    [TestCase(112.5f, MechaOctant.BR)]
    [TestCase(157.5f, MechaOctant.B)]
    [TestCase(-157.51f, MechaOctant.B)]
    [TestCase(-157.5f, MechaOctant.BL)]
    [TestCase(-112.5f, MechaOctant.L)]
    [TestCase(-67.5f, MechaOctant.FL)]
    public void ResolveOctant_SectorBoundaries_AreDeterministic(float angleDeg, MechaOctant expected)
    {
        Vector3 facing = Vector3.forward;
        Vector3 move = Quaternion.Euler(0f, angleDeg, 0f) * facing;

        Assert.That(MechaDirectionalResolver.ResolveOctant(facing, move), Is.EqualTo(expected));
    }

    [Test]
    public void ResolveOctant_ZeroVectors_FallbackToForward()
    {
        Assert.That(MechaDirectionalResolver.ResolveOctant(Vector3.zero, Vector3.right), Is.EqualTo(MechaOctant.F));
        Assert.That(MechaDirectionalResolver.ResolveOctant(Vector3.forward, Vector3.zero), Is.EqualTo(MechaOctant.F));
    }

    [TestCase(0f, MechaQuadrant.F)]
    [TestCase(90f, MechaQuadrant.R)]
    [TestCase(180f, MechaQuadrant.B)]
    [TestCase(-90f, MechaQuadrant.L)]
    [TestCase(-45f, MechaQuadrant.F)]
    [TestCase(44.99f, MechaQuadrant.F)]
    [TestCase(45f, MechaQuadrant.R)]
    [TestCase(134.99f, MechaQuadrant.R)]
    [TestCase(135f, MechaQuadrant.B)]
    [TestCase(-135.01f, MechaQuadrant.B)]
    [TestCase(-135f, MechaQuadrant.L)]
    [TestCase(-45.01f, MechaQuadrant.L)]
    public void ResolveQuadrant_CentersAndBoundaries_MapCorrectly(float angleDeg, MechaQuadrant expected)
    {
        Vector3 facing = Vector3.forward;
        Vector3 move = Quaternion.Euler(0f, angleDeg, 0f) * facing;

        Assert.That(MechaDirectionalResolver.ResolveQuadrant(facing, move), Is.EqualTo(expected));
    }

    [Test]
    public void ResolveQuadrant_ZeroVectors_FallbackToForward()
    {
        Assert.That(MechaDirectionalResolver.ResolveQuadrant(Vector3.zero, Vector3.left), Is.EqualTo(MechaQuadrant.F));
        Assert.That(MechaDirectionalResolver.ResolveQuadrant(Vector3.forward, Vector3.zero), Is.EqualTo(MechaQuadrant.F));
    }

    [Test]
    public void ResolveLocalPlanarDirection_ProjectsOntoFacingBasis()
    {
        Vector3 facing = Vector3.right;

        Vector2 forward = MechaDirectionalResolver.ResolveLocalPlanarDirection(facing, Vector3.right);
        Vector2 right = MechaDirectionalResolver.ResolveLocalPlanarDirection(facing, Vector3.back);
        Vector2 left = MechaDirectionalResolver.ResolveLocalPlanarDirection(facing, Vector3.forward);
        Vector2 back = MechaDirectionalResolver.ResolveLocalPlanarDirection(facing, Vector3.left);

        Assert.That(Vector2.Distance(forward, Vector2.up), Is.LessThan(1e-4f));
        Assert.That(Vector2.Distance(right, Vector2.right), Is.LessThan(1e-4f));
        Assert.That(Vector2.Distance(left, Vector2.left), Is.LessThan(1e-4f));
        Assert.That(Vector2.Distance(back, Vector2.down), Is.LessThan(1e-4f));
    }

    [Test]
    public void ResolveLocalPlanarDirection_ZeroVectors_FallbackToForward()
    {
        Assert.That(MechaDirectionalResolver.ResolveLocalPlanarDirection(Vector3.zero, Vector3.right), Is.EqualTo(Vector2.up));
        Assert.That(MechaDirectionalResolver.ResolveLocalPlanarDirection(Vector3.forward, Vector3.zero), Is.EqualTo(Vector2.up));
    }
}
```

- [ ] **Step 2: 确认编译失败（红灯）**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none -m:1`（或在 Unity MCP `refresh_unity` 后查看 Console）。
Expected: FAIL，提示 `MechaOctant` / `MechaQuadrant` / `MechaDirectionalResolver` 未定义。

- [ ] **Step 3: 实现 `MechaDirectionalResolver.cs`**

创建 `Assets/Scrips/Characters/MechaPlayer/Utilities/Motion/MechaDirectionalResolver.cs`：

```csharp
using UnityEngine;

public enum MechaOctant
{
    F = 0,
    FR = 1,
    R = 2,
    BR = 3,
    B = 4,
    BL = 5,
    L = 6,
    FL = 7,
}

public enum MechaQuadrant
{
    F = 0,
    R = 1,
    B = 2,
    L = 3,
}

public static class MechaDirectionalResolver
{
    private const float PlanarEpsilonSqr = 1e-6f;

    public static MechaOctant ResolveOctant(Vector3 facing, Vector3 moveDir)
    {
        if (!TryProjectPlanar(facing, out Vector3 flatFacing)
            || !TryProjectPlanar(moveDir, out Vector3 flatMove))
        {
            return MechaOctant.F;
        }

        // 将水平夹角映射到八个 45 度扇区。
        float angle = Vector3.SignedAngle(flatFacing, flatMove, Vector3.up);
        float shifted = Mathf.Repeat(angle + 22.5f, 360f);
        int sector = Mathf.FloorToInt(shifted / 45f) % 8;
        return (MechaOctant)sector;
    }

    public static MechaQuadrant ResolveQuadrant(Vector3 facing, Vector3 moveDir)
    {
        if (!TryProjectPlanar(facing, out Vector3 flatFacing)
            || !TryProjectPlanar(moveDir, out Vector3 flatMove))
        {
            return MechaQuadrant.F;
        }

        // 将水平夹角映射到四个 90 度扇区。
        float angle = Vector3.SignedAngle(flatFacing, flatMove, Vector3.up);
        float shifted = Mathf.Repeat(angle + 45f, 360f);
        int sector = Mathf.FloorToInt(shifted / 90f) % 4;
        return (MechaQuadrant)sector;
    }

    public static Vector2 ResolveLocalPlanarDirection(Vector3 facing, Vector3 moveDir)
    {
        if (!TryProjectPlanar(facing, out Vector3 flatFacing)
            || !TryProjectPlanar(moveDir, out Vector3 flatMove))
        {
            return Vector2.up;
        }

        // 投影到机头右侧与前向构成的局部水平基。
        Vector3 flatRight = Vector3.Cross(Vector3.up, flatFacing);
        return new Vector2(Vector3.Dot(flatRight, flatMove), Vector3.Dot(flatFacing, flatMove));
    }

    private static bool TryProjectPlanar(Vector3 vector, out Vector3 normalized)
    {
        vector.y = 0f;
        float sqrMagnitude = vector.sqrMagnitude;
        if (sqrMagnitude <= PlanarEpsilonSqr)
        {
            normalized = Vector3.zero;
            return false;
        }

        normalized = vector / Mathf.Sqrt(sqrMagnitude);
        return true;
    }
}
```

- [ ] **Step 4: 刷新程序集并跑通 `MechaDirectionalResolverTests`**

通过 Unity MCP `refresh_unity` + `run_tests({mode: "EditMode"})`，确认 `MechaDirectionalResolverTests` 全部用例绿灯，且 `MechaArchitectureTests.MechaCommentsOnlyLabelCodeBlocks` 绿灯。

---

### Task 2: `MechaIntent.Facing` 扩展与 `MechaInputReader` 硬锁朝向解析

**Files:**
- Modify: `Assets/Tests/Editor/MechaIntentTests.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Input/MechaIntent.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Input/MechaInputReader.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs:85`

- [ ] **Step 1: 在 `MechaIntentTests.cs` 补充 `Facing` 测试（红灯）**

在 `Assets/Tests/Editor/MechaIntentTests.cs` 的 `MissileRequest_ExpressesBothSides` 之后新增：

```csharp
    [Test]
    public void Intent_DefaultsFacingToZeroWhenOmitted()
    {
        MechaIntent intent = new MechaIntent(
            Vector3.forward, MoveGear.Run, false, VerticalIntent.None, false, MissileRequest.None);

        Assert.That(intent.Facing, Is.EqualTo(Vector3.zero));
    }

    [Test]
    public void Intent_CarriesExplicitFacingIndependentlyOfMove()
    {
        MechaIntent intent = new MechaIntent(
            Vector3.left, MoveGear.Run, false, VerticalIntent.None, false, MissileRequest.None, Vector3.forward);

        Assert.That(intent.Facing, Is.EqualTo(Vector3.forward));
        Assert.That(intent.Move, Is.EqualTo(Vector3.left));
    }
```

- [ ] **Step 2: 扩展 `MechaIntent.cs`**

修改 `Assets/Scrips/Characters/MechaPlayer/Utilities/Input/MechaIntent.cs`，在 `Missile` 后新增 `Facing` 属性与可选参数 `Vector3 facing = default`：

```csharp
    public MissileRequest Missile { get; }

    public Vector3 Facing { get; }

    public MechaIntent(
        Vector3 move,
        MoveGear gear,
        bool throttleHeld,
        VerticalIntent vertical,
        bool fireHeld,
        MissileRequest missile,
        Vector3 facing = default)
    {
        Move = move;
        Gear = gear;
        ThrottleHeld = throttleHeld;
        Vertical = vertical;
        FireHeld = fireHeld;
        Missile = missile;
        Facing = facing;
    }
```

- [ ] **Step 3: 扩展 `MechaInputReader.cs` 统一解析 `Facing` 并一次性构造 `MechaIntent`**

在 `MechaInputReader` 中新增 `private readonly Transform selfTransform;` 与 `private readonly MechaLockOnDriver lockOnDriver;`，构造函数校验非空，`Read()` 保持无参并在内部解析硬锁目标与水平朝向：

```csharp
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly MechaInputData inputData;
    private readonly Transform moveBasis;
    private readonly Transform selfTransform;
    private readonly MechaLockOnDriver lockOnDriver;

    private bool shouldWalk;

    public MechaInputReader(
        PlayerInputAction.MechaActions mechaActions,
        MechaInputData inputData,
        Transform moveBasis,
        Transform selfTransform,
        MechaLockOnDriver lockOnDriver)
    {
        if (moveBasis == null)
        {
            throw new ArgumentNullException(
                nameof(moveBasis),
                nameof(MechaInputReader) + " 需要移动参考系（相机的 Transform），否则无法把摇杆输入转成世界方向。");
        }

        if (selfTransform == null)
        {
            throw new ArgumentNullException(
                nameof(selfTransform),
                nameof(MechaInputReader) + " 需要机体 Transform，否则无法计算相对锁定目标的水平朝向。");
        }

        if (lockOnDriver == null)
        {
            throw new ArgumentNullException(
                nameof(lockOnDriver),
                nameof(MechaInputReader) + " 需要锁定驱动组件，否则无法判断硬锁朝向。");
        }

        this.mechaActions = mechaActions;
        this.inputData = inputData;
        this.moveBasis = moveBasis;
        this.selfTransform = selfTransform;
        this.lockOnDriver = lockOnDriver;
    }

    public MechaIntent Read()
    {
        if (mechaActions.WalkToggle.WasPressedThisFrame())
        {
            shouldWalk = !shouldWalk;
        }

        Vector2 move = mechaActions.Movement.ReadValue<Vector2>();
        MechaLockOnController lockOnController = lockOnDriver.LockOnController;
        Targetable hardLockTarget = lockOnController != null && lockOnController.IsLockedOn
            ? lockOnController.CurrentTarget
            : null;

        // 组合本帧的移动、朝向与战斗意图。
        return new MechaIntent(
            ResolveWorldDirection(move),
            ResolveGear(move),
            mechaActions.Throttle.IsPressed(),
            ResolveVertical(),
            mechaActions.Fire.IsPressed(),
            ResolveMissile(),
            ResolveFacing(selfTransform.position, hardLockTarget));
    }

    // 硬锁目标投影到水平面，得到世界期望朝向。
    internal static Vector3 ResolveFacing(Vector3 selfPosition, Targetable hardLockTarget)
    {
        if (hardLockTarget == null)
        {
            return Vector3.zero;
        }

        Vector3 toTarget = hardLockTarget.LockPoint.position - selfPosition;
        toTarget.y = 0f;
        return toTarget.sqrMagnitude > 1e-6f ? toTarget.normalized : Vector3.zero;
    }
```

- [ ] **Step 4: 在 `MechaPlayer.cs` 仅更新 `Awake()` 构造注入（`Update()` 零改动）**

`Awake()` 第 85 行传入 `transform` 与 `LockOnDriver`：
```csharp
        intentReader = new MechaInputReader(
            Input.MechaActions, Data.InputData, MainCameraTransform, transform, LockOnDriver);
```

- [ ] **Step 5: 编译并运行 `MechaIntentTests`**

通过 Unity MCP `refresh_unity` + `run_tests({mode: "EditMode"})`，确认 `MechaIntentTests` 全部通过且无编译错误。

---

### Task 3: 扩展机动数据结构（`MechaDashData` / `MechaSprintData` / `MechaStopData`）

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/States/Movement/Maneuver/MechaDashData.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/States/Movement/Maneuver/MechaSprintData.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/States/Movement/Stopping/MechaStopData.cs`

- [ ] **Step 1: 扩展 `MechaDashData.cs` 支持 8 向 `ClipTransition`**

保留原有 `Animation` 作为 `F` 方向，新增 7 个方向字段与 `GetAnimation(MechaOctant octant)`：

```csharp
using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaDashData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: Header("多向冲刺动画")]
    [field: SerializeField] public ClipTransition ForwardRightAnimation { get; private set; } = new ClipTransition();
    [field: SerializeField] public ClipTransition RightAnimation { get; private set; } = new ClipTransition();
    [field: SerializeField] public ClipTransition BackRightAnimation { get; private set; } = new ClipTransition();
    [field: SerializeField] public ClipTransition BackAnimation { get; private set; } = new ClipTransition();
    [field: SerializeField] public ClipTransition BackLeftAnimation { get; private set; } = new ClipTransition();
    [field: SerializeField] public ClipTransition LeftAnimation { get; private set; } = new ClipTransition();
    [field: SerializeField] public ClipTransition ForwardLeftAnimation { get; private set; } = new ClipTransition();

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

    public ClipTransition GetAnimation(MechaOctant octant)
    {
        switch (octant)
        {
            case MechaOctant.F: return Animation;
            case MechaOctant.FR: return ForwardRightAnimation;
            case MechaOctant.R: return RightAnimation;
            case MechaOctant.BR: return BackRightAnimation;
            case MechaOctant.B: return BackAnimation;
            case MechaOctant.BL: return BackLeftAnimation;
            case MechaOctant.L: return LeftAnimation;
            case MechaOctant.FL: return ForwardLeftAnimation;
            default:
                throw new ArgumentOutOfRangeException(nameof(octant), octant, null);
        }
    }
}
```

- [ ] **Step 2: 扩展 `MechaSprintData.cs` 支持 4 向 2D 混合树**

```csharp
using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaSprintData
{
    [field: SerializeField] public float Speed { get; private set; } = 8.5f;

    [field: SerializeField, Min(0f)] public float ExitInputGrace { get; private set; } = 0.12f;

    [field: SerializeField, Min(0.01f)] public float BlendSmoothTime { get; private set; } = 0.1f;

    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: SerializeField] public MixerTransition2D DirectionalMixer { get; private set; } = new MixerTransition2D();
}
```

- [ ] **Step 3: 扩展 `MechaStopData.cs` 支持 4 向 Brake**

```csharp
using System;
using UnityEngine;

[Serializable]
public class MechaStopData
{
    [field: SerializeField] public AnimationMotionData WalkMotion { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData RunMotion { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData ManeuverMotion { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData ManeuverMotionBack { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData ManeuverMotionLeft { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData ManeuverMotionRight { get; private set; } = new AnimationMotionData();

    public AnimationMotionData GetManeuverMotion(MechaQuadrant quadrant)
    {
        switch (quadrant)
        {
            case MechaQuadrant.F: return ManeuverMotion;
            case MechaQuadrant.R: return ManeuverMotionRight;
            case MechaQuadrant.B: return ManeuverMotionBack;
            case MechaQuadrant.L: return ManeuverMotionLeft;
            default:
                throw new ArgumentOutOfRangeException(nameof(quadrant), quadrant, null);
        }
    }
}
```

- [ ] **Step 4: 编译确认无语法错误**

Run: `dotnet build Assembly-CSharp.csproj --no-restore -p:DebugType=none -m:1`。
Expected: 0 error。

---

### Task 4: 运动状态机全向化改造

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/MechaMovementState.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/Maneuver/MechaDashState.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/Maneuver/MechaSprintState.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/Stopping/MechaStoppingState.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Movement/State/Stopping/MechaManeuverStoppingState.cs`

- [ ] **Step 1: 改造 `MechaMovementState.cs`**

将 `Rotate()` 改为调用 `protected virtual Vector3 ResolveRotationDirection()`：

```csharp
    // 有目标朝向才刷新目标角，阻尼推进无条件执行。
    protected void Rotate()
    {
        Vector3 rotationDirection = ResolveRotationDirection();
        if (rotationDirection != Vector3.zero)
        {
            UpdateTargetRotation(rotationDirection);
        }

        RotateTowardTargetRotation();
    }

    protected virtual Vector3 ResolveRotationDirection()
    {
        return stateMachine.ReusableData.Intent.Move;
    }
```

- [ ] **Step 2: 改造 `MechaDashState.cs`（离散 8 向 Dash）**

修改 `Enter()` 中的朝向与动画选择逻辑（其余速度剖面与 `Exit()` / `PhysicsUpdate()` / `FinishDash()` 保持不变）：

```csharp
        dashData = Data.ManeuverData.DashData;
        dashDirection = HasMovementInput() ? stateMachine.ReusableData.Intent.Move : GetNoseDirection();

        // 硬锁时面向锁定目标并按相对八向选播，否则顺向对齐位移方向播前冲。
        Vector3 facing = stateMachine.ReusableData.Intent.Facing;
        ClipTransition dashAnimation;
        if (facing != Vector3.zero)
        {
            SnapRotationToDirection(facing);
            MechaOctant octant = MechaDirectionalResolver.ResolveOctant(facing, dashDirection);
            dashAnimation = dashData.GetAnimation(octant);
        }
        else
        {
            SnapRotationToDirection(dashDirection);
            dashAnimation = dashData.Animation;
        }

        entrySpeed = GetHorizontalVelocity().magnitude;
        handoffSpeed = Data.ManeuverData.SprintData.Speed;

        dashingAnimationState = PlayAnimationFromStart(dashAnimation);
        dashingAnimationState.Events(this).OnEnd = FinishDash;
        ResolveRampDurations(dashingAnimationState.Length);
```

- [ ] **Step 3: 改造 `MechaSprintState.cs`（4 向 2D 混合树 + 硬锁朝向覆写）**

```csharp
using System;
using Animancer;
using UnityEngine;

public class MechaSprintState : MechaMovementState
{
    // 连续无移动输入的累计时长，用于区分「换向空档」与「松手」。
    private float inputClearedDuration;
    private Vector2MixerState directionalMixerState;
    private Vector2 mixerParameterVelocity;

    public MechaSprintState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        inputClearedDuration = 0f;
        mixerParameterVelocity = Vector2.zero;
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.DashGate;
        stateMachine.Agent.Thruster.ClearVerticalVelocity();
        SetMovementSpeed(Data.ManeuverData.SprintData.Speed);

        // 播放四向冲刺混合树并初始化参数。
        MixerTransition2D mixer = Data.ManeuverData.SprintData.DirectionalMixer;
        if (mixer == null || mixer.Animations == null || mixer.Animations.Length == 0)
        {
            throw new InvalidOperationException(
                nameof(MechaSprintState) + " 未配置 " + nameof(MechaSprintData.DirectionalMixer) + "。");
        }

        directionalMixerState = (Vector2MixerState)stateMachine.Agent.Animancer.Play(mixer);
        directionalMixerState.Parameter = ResolveTargetMixerParameter();
    }

    public override void Exit()
    {
        directionalMixerState = null;
        base.Exit();
    }

    public override void Update()
    {
        base.Update();

        if (TryEnterDash())
        {
            return;
        }

        // Space 优先于停步判定，与 GroundedState 同序。
        if (TrySwitchToFlightFromAscend())
        {
            return;
        }

        UpdateDirectionalMixerParameter();
        TryExitOnInputCleared();
    }

    protected override Vector3 ResolveRotationDirection()
    {
        Vector3 facing = stateMachine.ReusableData.Intent.Facing;
        return facing != Vector3.zero ? facing : base.ResolveRotationDirection();
    }

    private void UpdateDirectionalMixerParameter()
    {
        if (directionalMixerState == null)
        {
            return;
        }

        Vector2 targetParameter = ResolveTargetMixerParameter();
        directionalMixerState.Parameter = Vector2.SmoothDamp(
            directionalMixerState.Parameter,
            targetParameter,
            ref mixerParameterVelocity,
            Data.ManeuverData.SprintData.BlendSmoothTime,
            Mathf.Infinity,
            Time.deltaTime);
    }

    private Vector2 ResolveTargetMixerParameter()
    {
        if (stateMachine.ReusableData.Intent.Facing == Vector3.zero)
        {
            return Vector2.up;
        }

        return MechaDirectionalResolver.ResolveLocalPlanarDirection(
            GetNoseDirection(),
            stateMachine.ReusableData.Intent.Move);
    }

    // 换向时按键有先后，连续清零超宽限才算松手。
    private void TryExitOnInputCleared()
    {
        if (HasMovementInput())
        {
            inputClearedDuration = 0f;
            return;
        }

        inputClearedDuration += Time.deltaTime;
        if (inputClearedDuration < Data.ManeuverData.SprintData.ExitInputGrace)
        {
            return;
        }

        stateMachine.ChangeState(stateMachine.ManeuverStoppingState);
    }
}
```

- [ ] **Step 4: 改造 `MechaStoppingState.cs` 与 `MechaManeuverStoppingState.cs`（4 向离散 Brake）**

修改 `MechaStoppingState.cs` 的 `Enter()`，抽出 `protected virtual AnimationMotionData ResolveStopMotion(Vector3 entryDirection) => StopMotion;`：

```csharp
    protected virtual AnimationMotionData ResolveStopMotion(Vector3 entryDirection)
    {
        return StopMotion;
    }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = StopPolicy;

        Vector3 entryDirection = GetEntryDirection();
        AnimationMotionData stopMotion = ResolveStopMotion(entryDirection);

        // 播放停步动画。
        stoppingAnimationState = PlayAnimation(stopMotion.Animation);
        stoppingAnimationState.Events(this).OnEnd = FinishStop;

        stateMachine.Agent.CurveSampler.Begin(
            stopMotion, entryDirection, stoppingAnimationState.NormalizedTime);
    }
```

修改 `MechaManeuverStoppingState.cs`：

```csharp
using UnityEngine;

public class MechaManeuverStoppingState : MechaStoppingState
{
    public MechaManeuverStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override AnimationMotionData StopMotion => StopData.ManeuverMotion;

    protected override MechaVerticalPolicy StopPolicy => MechaVerticalPolicy.DashGate;

    protected override AnimationMotionData ResolveStopMotion(Vector3 entryDirection)
    {
        Vector3 facing = stateMachine.ReusableData.Intent.Facing;
        if (facing == Vector3.zero)
        {
            return StopData.ManeuverMotion;
        }

        // 硬锁刹停时按机头朝向与滑行方向夹角选四向刹停。
        SnapRotationToDirection(facing);
        MechaQuadrant quadrant = MechaDirectionalResolver.ResolveQuadrant(facing, entryDirection);
        return StopData.GetManeuverMotion(quadrant);
    }
}
```

- [ ] **Step 5: 编译并跑 `MechaArchitectureTests` 与 `MechaDashCurveTests`**

确认无编译错误，`MechaArchitectureTests`（含注释规范与唯一速度/旋转写入护栏）全部通过。

---

### Task 5: 导入 16 条 FBX 动画与 Editor 烘焙接线工具

**Files:**
- Copy: `D:\data\code\Projects\Github\charakuru-1.1.1-2026-11-02T09-36-05-842Z\projects\8b5154f8-7de4-4fb6-a22c-37d0cc677d35\work\animations\exports\Mecha_*.fbx` → `Assets/Animations/Characters/Mecha/{Dash,Sprint,Brake}/`
- Create: `Assets/Scrips/Characters/MechaPlayer/Editor/MechaDirectionalAnimationImporter.cs`
- Modify: `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`（由工具写入）

**关键技术点**：冻结目录 `Characters/Player/` 下的 `AnimationMotionSampler` 仅采样本地 Z 轴位移，直接烘焙 `Brake_B` 会得负速度、烘焙 `Brake_L/R` 会得 0 速度。因此 `MechaDirectionalAnimationImporter` 使用**水平位移模长** `new Vector2(localDelta.x, localDelta.z).magnitude / deltaTime` 离线采样 4 条 Brake 的非负标量减速曲线，与 `MechaCurveSampler.Begin(data, entryDirection, t)` 的锁定方向模式完全匹配。

- [ ] **Step 1: 复制 16 条 FBX 到目标目录**

```powershell
$src = 'D:\data\code\Projects\Github\charakuru-1.1.1-2026-11-02T09-36-05-842Z\projects\8b5154f8-7de4-4fb6-a22c-37d0cc677d35\work\animations\exports'
New-Item -ItemType Directory -Force 'Assets/Animations/Characters/Mecha/Dash','Assets/Animations/Characters/Mecha/Sprint','Assets/Animations/Characters/Mecha/Brake' | Out-Null
Copy-Item "$src\Mecha_Dash_*.fbx" 'Assets/Animations/Characters/Mecha/Dash/'
Copy-Item "$src\Mecha_Sprint_*.fbx" 'Assets/Animations/Characters/Mecha/Sprint/'
Copy-Item "$src\Mecha_Brake_*.fbx" 'Assets/Animations/Characters/Mecha/Brake/'
```

- [ ] **Step 2: 编写 `MechaDirectionalAnimationImporter.cs`**

创建 `Assets/Scrips/Characters/MechaPlayer/Editor/MechaDirectionalAnimationImporter.cs`（菜单 `Tools/Mecha/Import Directional Maneuver Animations`）：
- 将 16 个 FBX 的 `ModelImporter` 设为 `ModelImporterAnimationType.Human`、`ModelImporterAvatarSetup.CreateFromThisModel`，Sprint 4 条设 `loopTime = true`，Dash 8 条与 Brake 4 条设 `loopTime = false`，并 `SaveAndReimport()`；
- 从每个 FBX 加载主 `AnimationClip`（过滤 `__preview__`）；
- 使用 `Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab` 实例化临时采样体（`HideFlags.HideAndDontSave`、`applyRootMotion = true`），逐帧采样 4 条 Brake 的水平位移模长，生成单调非负 `speedCurve`、零偏航 `rotationCurve` 与 `bakedDuration`；
- 通过 `SerializedObject` 写入 `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`：
  - `DashData` 8 条 `ClipTransition`（`Speed = 1.0f`，`FadeDuration = 0.08f`）；
  - `SprintData.Animation`（`Sprint_F`）与 `SprintData.DirectionalMixer`（`Type = Directional`，4 条 clip 对应阈值 `(0,1) / (0,-1) / (-1,0) / (1,0)`，`DefaultParameter = (0,1)`，`FadeDuration = 0.15f`）；
  - `StopData.ManeuverMotion` / `ManeuverMotionBack` / `ManeuverMotionLeft` / `ManeuverMotionRight`（clip + 烘焙曲线）。
- 全部注释遵守单句无 `：` 规范。

- [ ] **Step 3: 在 Unity Editor 中刷新并执行工具**

通过 Unity MCP `refresh_unity` + `execute_menu_item("Tools/Mecha/Import Directional Maneuver Animations")`，打印 16 条 clip 时长与 4 条 Brake 烘焙积分位移（预期约 2.5–3.5 m，首帧速度 > 0，末帧接近 0）。

---

### Task 6: 资产护栏测试、全量回归与 PlayMode 实机验收

**Files:**
- Create: `Assets/Tests/Editor/MechaDirectionalAnimationAssetTests.cs`

- [ ] **Step 1: 编写 `MechaDirectionalAnimationAssetTests.cs`**

验证 `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`：
1. 8 条 Dash `ClipTransition` 均非空、clip 均非空且非循环、`AccelDuration + DecelDuration <= clip.length`；
2. `SprintData.DirectionalMixer` 为 `MixerType.Directional`，含 4 条非空循环 clip（`F/B/L/R`）且阈值长度一致；
3. `StopData` 4 条 Brake `AnimationMotionData` 均非空、`Animation.Clip` 非空且非循环、`BakedDuration > 0f`、`SpeedCurve.length >= 2`、首帧速度 > 0。

- [ ] **Step 2: 运行全量 EditMode 测试**

先检查可用内存（`wmic OS get FreePhysicalMemory`），再通过 Unity MCP `refresh_unity` → `run_tests({mode: "EditMode"})` → `get_test_job`。
Expected: 所有新增测试（`MechaDirectionalResolverTests`、`MechaDirectionalAnimationAssetTests`、`MechaIntentTests`）以及回归集（`MechaDashCurveTests`、`MechaDashSpeedProfileTests`、`MechaArchitectureTests`、`RinneCharacterAssetTests`、`MissileAssetTests`）全绿。

- [ ] **Step 3: Unity PlayMode 实机验收**

在 `Assets/Scenes/MechaSandbox.unity` 进入 PlayMode，通过 Unity MCP `execute_code` 注入/读取状态并截屏验证：
1. **无锁 & 软锁**：模拟输入向后/向左 Dash 与 Sprint，`Intent.Facing == Vector3.zero`，机身转向位移方向并播放 `Dash_F` / `Sprint_F` / `Brake_F`；
2. **硬锁**：开启硬锁锁定敌人，依次触发 8 向 Dash（验证 `MechaOctant` 与实际播放的 clip 名称一一对应，机身保持面向目标）、4 向 Sprint（验证 `Vector2MixerState.Parameter` 随方向平滑过渡到 `(0,1)/(0,-1)/(-1,0)/(1,0)`）、4 向 Brake（验证按 `MechaQuadrant` 播放对应 `Brake_F/B/L/R` 且沿惯性滑行减速）；
3. 检查 Console 零报错；
4. **退出 PlayMode 并回读 `is_playing=false`**。

- [ ] **Step 4: LF 与 Diff 卫生检查**

检查所有改动文件无 CRLF（`CR == 0`），`git status` 确认未混入无关文件；汇总测试与实机验收证据汇报用户，等待用户明确授权后再执行中文提交。
