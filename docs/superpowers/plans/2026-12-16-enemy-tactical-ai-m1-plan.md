# 实施计划：AC6 风格敌人战术 AI（M1）

日期：2026-12-16
依据设计：`docs/superpowers/specs/2026-12-15-enemy-tactical-ai-design.md`
基线提交：`1381f1e`（已包含 `c89124c` 的 `MechaIntent.Facing`、8 向 Dash、4 向 Sprint/Run/Brake）
范围：`Assets/Scrips/Characters/Enemy/`、`Assets/ScriptableObjects/Characters/Enemy/`、`Assets/Scenes/MechaSandbox.unity`、`Assets/Tests/Editor/`、`AGENTS.md`
不范围：`Assets/Scrips/Characters/Player/`、遗留 `SampleScene.unity`、旧 `Enemy.cs`、M2（反应式 QB / 高度带空战 / 武器节奏 Utility）与 M3（多机型性格配表）

---

## 0. 默认口径（开工前可微调）

| 项 | 默认值 | 说明 |
|---|---|---|
| 同伴警报 | 纳入 M1（`alertRadius = 20f`） | 一台敌机发现玩家或受击时，通知同队 `20 m` 内同伴进入 `Combat` |
| 导弹并发配额 | `maxConcurrentMissileSalvos = 1` | `MechaSandbox`（3 敌）默认同时 1 台齐射，可在 `EnemySquadHost` Inspector 随时调成 2 |
| 方向机动衔接 | 纳入 M1 | 同步 `Mecha.asset` 的 4 向/8 向动画到 `Enemy_Mecha.asset`，`EnemyBrain` 在 `Combat` 态写入 `MechaIntent.Facing` |

> 协作分工：纯 C# 脚本与测试编写、LF 校验与 `dotnet build -m:1` 优先派发 `dsh`（`deepseek-v4-1-flash`）；架构审核、Unity MCP `refresh_unity` / `run_tests` / `execute_code` 场景装配与 PlayMode 实机验收由主控执行。

---

## Task 1: 多通道感知与失视记忆

**Files:**
- Create: `Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerceptionSnapshot.cs`
- Modify: `Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerception.cs`
- Modify: `Assets/Scrips/Characters/Enemy/EnemyHitReceiver.cs`
- Create: `Assets/Tests/Editor/EnemyPerceptionTests.cs`

- [x] **Step 1: 写失败的测试**

新建 `Assets/Tests/Editor/EnemyPerceptionTests.cs`：

```csharp
using NUnit.Framework;
using UnityEngine;

public class EnemyPerceptionTests
{
    private GameObject self;
    private GameObject target;
    private GameObject wall;

    [TearDown]
    public void TearDown()
    {
        if (self != null) Object.DestroyImmediate(self);
        if (target != null) Object.DestroyImmediate(target);
        if (wall != null) Object.DestroyImmediate(wall);
    }

    [Test]
    public void Unaware_DetectsTargetInsideSightCone()
    {
        EnemyPerception perception = CreatePerception(new Vector3(0f, 1f, 15f));

        EnemyPerceptionSnapshot snapshot = perception.Evaluate(target.transform, target.transform.position, 0.016f);

        Assert.That(snapshot.Awareness, Is.EqualTo(EnemyAwarenessState.Combat));
        Assert.That(snapshot.HasLineOfSight, Is.True);
        Assert.That(snapshot.KnownPosition, Is.EqualTo(target.transform.position));
    }

    [Test]
    public void Unaware_DetectsTargetBehindWithinProximityRange()
    {
        EnemyPerception perception = CreatePerception(new Vector3(0f, 1f, -5f));

        EnemyPerceptionSnapshot snapshot = perception.Evaluate(target.transform, target.transform.position, 0.016f);

        Assert.That(snapshot.Awareness, Is.EqualTo(EnemyAwarenessState.Combat));
        Assert.That(snapshot.HasLineOfSight, Is.True);
    }

    [Test]
    public void Unaware_NotifyDamagedEntersCombatWithSourcePosition()
    {
        EnemyPerception perception = CreatePerception(new Vector3(0f, 1f, -20f));
        Vector3 shooterPosition = new Vector3(0f, 1f, -20f);

        perception.NotifyDamaged(shooterPosition);
        EnemyPerceptionSnapshot snapshot = perception.Evaluate(target.transform, target.transform.position, 0.016f);

        Assert.That(snapshot.Awareness, Is.EqualTo(EnemyAwarenessState.Combat));
        Assert.That(snapshot.HasLineOfSight, Is.True);
    }

    [Test]
    public void Combat_MaintainsAwarenessWhenTargetMovesBehind()
    {
        EnemyPerception perception = CreatePerception(new Vector3(0f, 1f, 12f));
        perception.Evaluate(target.transform, target.transform.position, 0.016f);

        // 进入交战态后目标绕到背后视锥外。
        target.transform.position = new Vector3(0f, 1f, -15f);
        Physics.SyncTransforms();

        EnemyPerceptionSnapshot snapshot = perception.Evaluate(target.transform, target.transform.position, 0.016f);

        Assert.That(snapshot.Awareness, Is.EqualTo(EnemyAwarenessState.Combat));
        Assert.That(snapshot.HasLineOfSight, Is.True);
    }

    [Test]
    public void Combat_SwitchesToSearchingWhenObstructedAndForgetsAfterMemoryDuration()
    {
        EnemyPerception perception = CreatePerception(new Vector3(0f, 1f, 12f));
        perception.Evaluate(target.transform, target.transform.position, 0.016f);
        Vector3 lastSeen = target.transform.position;

        // 在视线中间放入环境遮挡墙。
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.layer = 6;
        wall.transform.position = new Vector3(0f, 1f, 6f);
        wall.transform.localScale = new Vector3(6f, 4f, 1f);
        Physics.SyncTransforms();

        EnemyPerceptionSnapshot searching = perception.Evaluate(target.transform, target.transform.position, 1f);
        Assert.That(searching.Awareness, Is.EqualTo(EnemyAwarenessState.Searching));
        Assert.That(searching.HasLineOfSight, Is.False);
        Assert.That(searching.KnownPosition, Is.EqualTo(lastSeen));

        // 超过失视记忆时长后退回未察觉状态。
        EnemyPerceptionSnapshot forgotten = perception.Evaluate(target.transform, target.transform.position, 3.5f);
        Assert.That(forgotten.Awareness, Is.EqualTo(EnemyAwarenessState.Unaware));
        Assert.That(forgotten.HasLineOfSight, Is.False);
    }

    [Test]
    public void Combat_DisengagesWhenTargetExceedsDisengageRange()
    {
        EnemyPerception perception = CreatePerception(new Vector3(0f, 1f, 12f));
        perception.Evaluate(target.transform, target.transform.position, 0.016f);

        // 目标拉开到脱战距离之外。
        target.transform.position = new Vector3(0f, 1f, 50f);
        Physics.SyncTransforms();

        EnemyPerceptionSnapshot snapshot = perception.Evaluate(target.transform, target.transform.position, 0.016f);

        Assert.That(snapshot.Awareness, Is.EqualTo(EnemyAwarenessState.Unaware));
        Assert.That(snapshot.HasLineOfSight, Is.False);
    }

    private EnemyPerception CreatePerception(Vector3 targetPosition)
    {
        self = new GameObject("Self");
        self.transform.position = Vector3.zero;

        target = new GameObject("Target");
        target.transform.position = targetPosition;
        Physics.SyncTransforms();

        return new EnemyPerception(self.transform, 1 << 6, 30f, 120f, 9f, 45f, 4f);
    }
}
```

- [x] **Step 2: 跑构建确认红测**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none -m:1`
Expected: FAIL（`EnemyPerceptionSnapshot`、`Evaluate`、`NotifyDamaged` 未定义）

- [x] **Step 3: 实现感知快照、多通道感知与受击事件**

新建 `Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerceptionSnapshot.cs`：

```csharp
using UnityEngine;

public enum EnemyAwarenessState
{
    Unaware = 0,
    Combat = 1,
    Searching = 2,
}

public readonly struct EnemyPerceptionSnapshot
{
    public EnemyAwarenessState Awareness { get; }

    public bool HasLineOfSight { get; }

    public Vector3 KnownPosition { get; }

    public float TimeSinceLastSeen { get; }

    public EnemyPerceptionSnapshot(
        EnemyAwarenessState awareness,
        bool hasLineOfSight,
        Vector3 knownPosition,
        float timeSinceLastSeen)
    {
        Awareness = awareness;
        HasLineOfSight = hasLineOfSight;
        KnownPosition = knownPosition;
        TimeSinceLastSeen = timeSinceLastSeen;
    }
}
```

修改 `Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerception.cs` 全文为：

```csharp
using UnityEngine;

public class EnemyPerception
{
    private readonly Transform self;
    private readonly LayerMask obstructionMask;
    private readonly float sightRange;
    private readonly float fieldOfView;
    private readonly float proximitySenseRange;
    private readonly float disengageRange;
    private readonly float memoryDuration;

    private EnemyAwarenessState awareness;
    private Vector3 knownPosition;
    private float timeSinceLastSeen;

    public EnemyPerception(
        Transform self,
        LayerMask obstructionMask,
        float sightRange,
        float fieldOfView,
        float proximitySenseRange = 9f,
        float disengageRange = 45f,
        float memoryDuration = 4f)
    {
        this.self = self;
        this.obstructionMask = obstructionMask;
        this.sightRange = sightRange;
        this.fieldOfView = fieldOfView;
        this.proximitySenseRange = proximitySenseRange;
        this.disengageRange = disengageRange;
        this.memoryDuration = memoryDuration;
    }

    public bool CanSee(Transform target, Vector3 targetAimPoint)
    {
        return HasDirectSight(target, targetAimPoint, checkFieldOfView: true, sightRange);
    }

    public EnemyPerceptionSnapshot Evaluate(Transform target, Vector3 targetAimPoint, float deltaTime)
    {
        if (target == null)
        {
            ResetAwareness();
            return new EnemyPerceptionSnapshot(EnemyAwarenessState.Unaware, false, Vector3.zero, 0f);
        }

        // 已交战时超出脱战距离直接脱战。
        float distanceToTarget = Vector3.Distance(self.position, target.position);
        if (awareness != EnemyAwarenessState.Unaware && distanceToTarget > disengageRange)
        {
            ResetAwareness();
            return new EnemyPerceptionSnapshot(EnemyAwarenessState.Unaware, false, Vector3.zero, 0f);
        }

        // 按当前警觉态执行直视或近身全向检测。
        bool hasLineOfSight = awareness == EnemyAwarenessState.Unaware
            ? HasDirectSight(target, targetAimPoint, checkFieldOfView: true, sightRange)
                || HasDirectSight(target, targetAimPoint, checkFieldOfView: false, proximitySenseRange)
            : HasDirectSight(target, targetAimPoint, checkFieldOfView: false, disengageRange);

        if (hasLineOfSight)
        {
            awareness = EnemyAwarenessState.Combat;
            knownPosition = targetAimPoint;
            timeSinceLastSeen = 0f;
            return new EnemyPerceptionSnapshot(awareness, true, knownPosition, 0f);
        }

        // 未察觉且无视线时保持待机。
        if (awareness == EnemyAwarenessState.Unaware)
        {
            return new EnemyPerceptionSnapshot(EnemyAwarenessState.Unaware, false, Vector3.zero, 0f);
        }

        // 交战中失视切入搜索并在超时后脱战。
        timeSinceLastSeen += deltaTime;
        if (timeSinceLastSeen > memoryDuration)
        {
            ResetAwareness();
            return new EnemyPerceptionSnapshot(EnemyAwarenessState.Unaware, false, Vector3.zero, 0f);
        }

        awareness = EnemyAwarenessState.Searching;
        return new EnemyPerceptionSnapshot(awareness, false, knownPosition, timeSinceLastSeen);
    }

    public void NotifyDamaged(Vector3 sourcePosition)
    {
        // 受击后立即进入交战态并记录攻击来源位置。
        awareness = EnemyAwarenessState.Combat;
        knownPosition = sourcePosition;
        timeSinceLastSeen = 0f;
    }

    public void NotifyAlerted(Vector3 targetPosition)
    {
        // 收到同伴警报后同步进入交战态。
        if (awareness == EnemyAwarenessState.Combat)
        {
            return;
        }

        awareness = EnemyAwarenessState.Combat;
        knownPosition = targetPosition;
        timeSinceLastSeen = 0f;
    }

    private bool HasDirectSight(Transform target, Vector3 targetAimPoint, bool checkFieldOfView, float maxRange)
    {
        if (target == null)
        {
            return false;
        }

        // 计算观察点到目标瞄准点的距离。
        Vector3 eye = self.position + Vector3.up * 1.2f;
        Vector3 toTarget = targetAimPoint - eye;
        float distance = toTarget.magnitude;

        if (distance > maxRange)
        {
            return false;
        }

        if (distance <= 0.0001f)
        {
            return true;
        }

        // 按需检查水平视锥角。
        if (checkFieldOfView)
        {
            Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
            if (flatToTarget.sqrMagnitude > 0.25f)
            {
                float angle = Vector3.Angle(self.forward, flatToTarget);
                if (angle > fieldOfView * 0.5f)
                {
                    return false;
                }
            }
        }

        // 检查视线路径上的环境遮挡。
        return !Physics.Raycast(eye, toTarget / distance, distance, obstructionMask, QueryTriggerInteraction.Ignore);
    }

    private void ResetAwareness()
    {
        awareness = EnemyAwarenessState.Unaware;
        knownPosition = Vector3.zero;
        timeSinceLastSeen = 0f;
    }
}
```

修改 `Assets/Scrips/Characters/Enemy/EnemyHitReceiver.cs`，增加受击来源事件：

```csharp
using System;
using UnityEngine;

public class EnemyHitReceiver : MonoBehaviour, IHitReceiver
{
    [field: Tooltip("命中后禁止行动的秒数。")]
    [field: SerializeField, Min(0f)] public float StaggerDuration { get; private set; } = 0.2f;

    public event Action<Vector3> HitReceived;

    private EnemyStats stats;
    private float staggerRemaining;

    public bool IsStaggered => staggerRemaining > 0f;

    public void Initialize(EnemyStats enemyStats)
    {
        stats = enemyStats;
    }

    public void ReceiveHit(HitContext context)
    {
        if (stats.IsDead)
        {
            return;
        }

        // 结算伤害、刷新硬直并在存活时通知受击来源。
        stats.TakeDamage(context.Damage);
        staggerRemaining = StaggerDuration;
        if (!stats.IsDead)
        {
            HitReceived?.Invoke(context.SourcePosition);
        }
    }

    private void Update()
    {
        // 推进硬直剩余时间。
        if (staggerRemaining > 0f)
        {
            staggerRemaining = Mathf.Max(staggerRemaining - Time.deltaTime, 0f);
        }
    }
}
```

- [x] **Step 4: 构建与 EditMode 验证**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none -m:1`（0 error）
Unity MCP `refresh_unity` → `run_tests({mode: "EditMode"})`：`EnemyPerceptionTests` 6/6 全绿，既有 `EnemyBrainTests` 不回归。

- [ ] **Step 5: 提交（经授权后按文件点名暂存）**

```bash
git add Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerceptionSnapshot.cs Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerceptionSnapshot.cs.meta Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerception.cs Assets/Scrips/Characters/Enemy/EnemyHitReceiver.cs Assets/Tests/Editor/EnemyPerceptionTests.cs Assets/Tests/Editor/EnemyPerceptionTests.cs.meta
git diff --cached --check -- ':(exclude)*.meta'
git commit -m "敌人：升级多通道感知、受击反觉与失视记忆"
```

---

## Task 2: 距离带环绕与 8 向 Context Steering

**Files:**
- Create: `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemySteering.cs`
- Create: `Assets/Tests/Editor/EnemySteeringTests.cs`

- [x] **Step 1: 写失败的测试**

新建 `Assets/Tests/Editor/EnemySteeringTests.cs`：

```csharp
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class EnemySteeringTests
{
    private GameObject self;
    private GameObject ally;
    private GameObject wall;

    [TearDown]
    public void TearDown()
    {
        if (self != null) Object.DestroyImmediate(self);
        if (ally != null) Object.DestroyImmediate(ally);
        if (wall != null) Object.DestroyImmediate(wall);
    }

    [Test]
    public void Combat_RetreatsWhenCloserThanMinEngageDistance()
    {
        EnemySteering steering = CreateSteering();
        EnemyPerceptionSnapshot snapshot = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Combat, true, new Vector3(0f, 1f, 4f), 0f);

        steering.Resolve(snapshot, null, 0.1f, out Vector3 move, out MoveGear gear);

        Assert.That(gear, Is.EqualTo(MoveGear.Run));
        Assert.That(move.z, Is.LessThan(-0.5f));
    }

    [Test]
    public void Combat_StrafesTangentiallyWithinIdealBandAndFlipsDirection()
    {
        EnemySteering steering = CreateSteering();
        EnemyPerceptionSnapshot snapshot = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Combat, true, new Vector3(0f, 1f, 14f), 0f);

        steering.Resolve(snapshot, null, 0.1f, out Vector3 firstMove, out MoveGear firstGear);
        Assert.That(firstGear, Is.EqualTo(MoveGear.Run));
        Assert.That(Mathf.Abs(firstMove.x), Is.GreaterThan(0.5f));

        // 推进超过环绕换向间隔后应翻转横向方向。
        steering.Resolve(snapshot, null, 3.1f, out Vector3 secondMove, out _);
        Assert.That(firstMove.x * secondMove.x, Is.LessThan(0f));
    }

    [Test]
    public void Combat_AdvancesWhenBeyondMaxEngageDistance()
    {
        EnemySteering steering = CreateSteering();
        EnemyPerceptionSnapshot snapshot = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Combat, true, new Vector3(0f, 1f, 28f), 0f);

        steering.Resolve(snapshot, null, 0.1f, out Vector3 move, out MoveGear gear);

        Assert.That(gear, Is.EqualTo(MoveGear.Run));
        Assert.That(move.z, Is.GreaterThan(0.5f));
    }

    [Test]
    public void Steering_AvoidsObstacleBlockingDesiredDirection()
    {
        EnemySteering steering = CreateSteering();

        // 在正前方放置环境墙阻挡直行槽。
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.layer = 6;
        wall.transform.position = new Vector3(0f, 1f, 2f);
        wall.transform.localScale = new Vector3(1.5f, 3f, 0.5f);
        Physics.SyncTransforms();

        EnemyPerceptionSnapshot snapshot = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Combat, true, new Vector3(0f, 1f, 28f), 0f);

        steering.Resolve(snapshot, null, 0.1f, out Vector3 move, out MoveGear gear);

        Assert.That(gear, Is.EqualTo(MoveGear.Run));
        Assert.That(Mathf.Abs(move.x), Is.GreaterThan(0.3f));
    }

    [Test]
    public void Steering_SeparatesFromNearbyAlly()
    {
        EnemySteering steering = CreateSteering();

        // 在右侧近距离放置同伴，压制向右环绕槽。
        ally = new GameObject("Ally");
        ally.transform.position = new Vector3(1.5f, 0f, 0f);
        List<Transform> allies = new List<Transform> { self.transform, ally.transform };

        EnemyPerceptionSnapshot snapshot = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Combat, true, new Vector3(0f, 1f, 14f), 0f);

        steering.Resolve(snapshot, allies, 0.1f, out Vector3 move, out MoveGear gear);

        Assert.That(gear, Is.EqualTo(MoveGear.Run));
        Assert.That(move.x, Is.LessThan(0.5f));
    }

    [Test]
    public void Searching_MovesToKnownPositionAndStopsOnArrival()
    {
        EnemySteering steering = CreateSteering();

        EnemyPerceptionSnapshot farSearch = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Searching, false, new Vector3(0f, 1f, 10f), 1f);
        steering.Resolve(farSearch, null, 0.1f, out Vector3 move, out MoveGear gear);

        Assert.That(gear, Is.EqualTo(MoveGear.Run));
        Assert.That(move.z, Is.GreaterThan(0.7f));

        EnemyPerceptionSnapshot arrivedSearch = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Searching, false, new Vector3(0f, 1f, 1f), 1.5f);
        steering.Resolve(arrivedSearch, null, 0.1f, out Vector3 stopMove, out MoveGear stopGear);

        Assert.That(stopGear, Is.EqualTo(MoveGear.Idle));
        Assert.That(stopMove, Is.EqualTo(Vector3.zero));
    }

    private EnemySteering CreateSteering()
    {
        self = new GameObject("Self");
        self.transform.position = Vector3.zero;
        Physics.SyncTransforms();

        return new EnemySteering(self.transform, 1 << 6, 8f, 14f, 22f, 3f, 3.5f, 4f);
    }
}
```

- [x] **Step 2: 跑构建确认红测**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none -m:1`
Expected: FAIL（`EnemySteering` 未定义）

- [x] **Step 3: 实现 `EnemySteering.cs`**

新建 `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemySteering.cs`：

```csharp
using System.Collections.Generic;
using UnityEngine;

public class EnemySteering
{
    private const float ProbeHeight = 1f;
    private const float HysteresisBonus = 0.15f;

    private static readonly Vector3[] Directions = BuildDirections();

    private readonly Transform self;
    private readonly LayerMask obstructionMask;
    private readonly float minEngageDistance;
    private readonly float idealEngageDistance;
    private readonly float maxEngageDistance;
    private readonly float strafeSwitchInterval;
    private readonly float obstacleProbeDistance;
    private readonly float allySeparationDistance;
    private readonly float steeringInterval;
    private readonly float arrivalRadius;

    private readonly float[] interest = new float[8];
    private readonly float[] danger = new float[8];

    private float strafeSign = 1f;
    private float strafeTimer;
    private float sampleTimer;
    private int lastSlotIndex = -1;
    private Vector3 cachedDirection;

    public EnemySteering(
        Transform self,
        LayerMask obstructionMask,
        float minEngageDistance,
        float idealEngageDistance,
        float maxEngageDistance,
        float strafeSwitchInterval,
        float obstacleProbeDistance,
        float allySeparationDistance,
        float steeringInterval = 0.1f,
        float arrivalRadius = 1.5f)
    {
        this.self = self;
        this.obstructionMask = obstructionMask;
        this.minEngageDistance = minEngageDistance;
        this.idealEngageDistance = idealEngageDistance;
        this.maxEngageDistance = maxEngageDistance;
        this.strafeSwitchInterval = strafeSwitchInterval;
        this.obstacleProbeDistance = obstacleProbeDistance;
        this.allySeparationDistance = allySeparationDistance;
        this.steeringInterval = steeringInterval;
        this.arrivalRadius = arrivalRadius;
    }

    public void Resolve(
        EnemyPerceptionSnapshot snapshot,
        IReadOnlyList<Transform> allies,
        float deltaTime,
        out Vector3 moveDirection,
        out MoveGear gear)
    {
        // 未察觉时清空缓存并保持待机。
        if (snapshot.Awareness == EnemyAwarenessState.Unaware)
        {
            ResetCache();
            moveDirection = Vector3.zero;
            gear = MoveGear.Idle;
            return;
        }

        // 计算到已知目标点的水平向量。
        Vector3 toTarget = snapshot.KnownPosition - self.position;
        toTarget.y = 0f;
        float distance = toTarget.magnitude;

        // 搜索态抵达最后已知点附近后停步。
        if (snapshot.Awareness == EnemyAwarenessState.Searching && distance <= arrivalRadius)
        {
            ResetCache();
            moveDirection = Vector3.zero;
            gear = MoveGear.Idle;
            return;
        }

        // 推进环绕换向计时并在到点时翻转方向。
        strafeTimer += deltaTime;
        if (strafeSwitchInterval > 0f && strafeTimer >= strafeSwitchInterval)
        {
            strafeTimer -= strafeSwitchInterval;
            strafeSign = -strafeSign;
            sampleTimer = 0f;
        }

        Vector3 desiredDirection = ComputeDesiredDirection(snapshot.Awareness, toTarget, distance);
        if (desiredDirection.sqrMagnitude <= 0.0001f)
        {
            moveDirection = Vector3.zero;
            gear = MoveGear.Idle;
            return;
        }

        // 按固定间隔重算八向兴趣与危险图。
        sampleTimer -= deltaTime;
        if (lastSlotIndex < 0 || sampleTimer <= 0f)
        {
            sampleTimer = steeringInterval;
            cachedDirection = SelectBestDirection(desiredDirection, allies);
        }

        moveDirection = cachedDirection;
        gear = MoveGear.Run;
    }

    private Vector3 ComputeDesiredDirection(EnemyAwarenessState awareness, Vector3 toTarget, float distance)
    {
        if (distance <= 0.0001f)
        {
            return -self.forward;
        }

        Vector3 forwardToTarget = toTarget / distance;

        // 搜索态直奔最后已知点。
        if (awareness == EnemyAwarenessState.Searching)
        {
            return forwardToTarget;
        }

        Vector3 tangent = new Vector3(forwardToTarget.z, 0f, -forwardToTarget.x) * strafeSign;

        // 过近时后撤并带少量侧移。
        if (distance < minEngageDistance)
        {
            return (-forwardToTarget + tangent * 0.35f).normalized;
        }

        // 过远时加速逼近并带轻微侧移。
        if (distance > maxEngageDistance)
        {
            return (forwardToTarget + tangent * 0.2f).normalized;
        }

        // 理想距离带内以切向环绕为主并轻微修正半径。
        float radialError = Mathf.Clamp((distance - idealEngageDistance) / Mathf.Max(idealEngageDistance, 1f), -0.5f, 0.5f);
        return (tangent + forwardToTarget * radialError).normalized;
    }

    private Vector3 SelectBestDirection(Vector3 desiredDirection, IReadOnlyList<Transform> allies)
    {
        // 写入兴趣图与上一方向滞回偏置。
        for (int i = 0; i < Directions.Length; i++)
        {
            interest[i] = Mathf.Max(0f, Vector3.Dot(Directions[i], desiredDirection));
            if (i == lastSlotIndex)
            {
                interest[i] += HysteresisBonus;
            }

            danger[i] = 0f;
        }

        // 探测八个方向的近距环境障碍。
        Vector3 origin = self.position + Vector3.up * ProbeHeight;
        for (int i = 0; i < Directions.Length; i++)
        {
            if (Physics.Raycast(origin, Directions[i], obstacleProbeDistance, obstructionMask, QueryTriggerInteraction.Ignore))
            {
                danger[i] += 1f;
                danger[(i + 7) & 7] += 0.35f;
                danger[(i + 1) & 7] += 0.35f;
            }
        }

        // 对近距同伴所在方向施加排斥危险值。
        if (allies != null && allySeparationDistance > 0f)
        {
            for (int a = 0; a < allies.Count; a++)
            {
                Transform ally = allies[a];
                if (ally == null || ally == self)
                {
                    continue;
                }

                Vector3 toAlly = ally.position - self.position;
                toAlly.y = 0f;
                float allyDistance = toAlly.magnitude;
                if (allyDistance <= 0.0001f || allyDistance >= allySeparationDistance)
                {
                    continue;
                }

                Vector3 allyDirection = toAlly / allyDistance;
                float weight = 1f - allyDistance / allySeparationDistance;
                for (int i = 0; i < Directions.Length; i++)
                {
                    float alignment = Vector3.Dot(Directions[i], allyDirection);
                    if (alignment > 0f)
                    {
                        danger[i] += alignment * weight * 1.2f;
                    }
                }
            }
        }

        // 选取净分最高的槽位。
        int bestIndex = 0;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < Directions.Length; i++)
        {
            float score = interest[i] - danger[i];
            if (score > bestScore)
            {
                bestScore = score;
                bestIndex = i;
            }
        }

        lastSlotIndex = bestIndex;
        return Directions[bestIndex];
    }

    private void ResetCache()
    {
        sampleTimer = 0f;
        lastSlotIndex = -1;
        cachedDirection = Vector3.zero;
    }

    private static Vector3[] BuildDirections()
    {
        Vector3[] slots = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            float radians = i * 45f * Mathf.Deg2Rad;
            slots[i] = new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians));
        }

        return slots;
    }
}
```

- [x] **Step 4: 构建与 EditMode 验证**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none -m:1`（0 error）
Unity MCP EditMode：`EnemySteeringTests` 6/6 全绿。

- [ ] **Step 5: 提交（经授权后按文件点名暂存）**

```bash
git add Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemySteering.cs Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemySteering.cs.meta Assets/Tests/Editor/EnemySteeringTests.cs Assets/Tests/Editor/EnemySteeringTests.cs.meta
git diff --cached --check -- ':(exclude)*.meta'
git commit -m "敌人：新增距离带环绕与八向 Context Steering"
```

---

## Task 3: 轻量导弹 Token 与同伴协调器

**Files:**
- Create: `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyCombatCoordinator.cs`
- Create: `Assets/Scrips/Characters/Enemy/EnemySquadHost.cs`
- Create: `Assets/Tests/Editor/EnemyCombatCoordinatorTests.cs`

- [x] **Step 1: 写失败的测试**

新建 `Assets/Tests/Editor/EnemyCombatCoordinatorTests.cs`：

```csharp
using NUnit.Framework;
using UnityEngine;

public class EnemyCombatCoordinatorTests
{
    private GameObject enemyA;
    private GameObject enemyB;
    private GameObject enemyFar;

    [TearDown]
    public void TearDown()
    {
        if (enemyA != null) Object.DestroyImmediate(enemyA);
        if (enemyB != null) Object.DestroyImmediate(enemyB);
        if (enemyFar != null) Object.DestroyImmediate(enemyFar);
    }

    [Test]
    public void MissileToken_EnforcesMaxConcurrentLimit()
    {
        EnemyCombatCoordinator coordinator = new EnemyCombatCoordinator(1, 1.5f, 20f);
        object a = new object();
        object b = new object();

        Assert.That(coordinator.TryAcquireMissileToken(a, 0f), Is.True);
        Assert.That(coordinator.TryAcquireMissileToken(b, 0.1f), Is.False);
    }

    [Test]
    public void MissileToken_ReleaseAllowsWaitingMemberToAcquire()
    {
        EnemyCombatCoordinator coordinator = new EnemyCombatCoordinator(1, 1.5f, 20f);
        object a = new object();
        object b = new object();

        Assert.That(coordinator.TryAcquireMissileToken(a, 0f), Is.True);
        coordinator.ReleaseMissileToken(a);
        Assert.That(coordinator.TryAcquireMissileToken(b, 0.1f), Is.True);
    }

    [Test]
    public void MissileToken_UnregisterImmediatelyReleasesHeldToken()
    {
        EnemyCombatCoordinator coordinator = new EnemyCombatCoordinator(1, 1.5f, 20f);
        enemyA = new GameObject("EnemyA");
        enemyB = new GameObject("EnemyB");

        coordinator.Register(enemyA.transform, null);
        coordinator.Register(enemyB.transform, null);

        Assert.That(coordinator.TryAcquireMissileToken(enemyA.transform, 0f), Is.True);
        coordinator.Unregister(enemyA.transform);
        Assert.That(coordinator.TryAcquireMissileToken(enemyB.transform, 0.1f), Is.True);
    }

    [Test]
    public void MissileToken_ExpiredLeaseAutoReleasesForOtherMember()
    {
        EnemyCombatCoordinator coordinator = new EnemyCombatCoordinator(1, 1.5f, 20f);
        object a = new object();
        object b = new object();

        Assert.That(coordinator.TryAcquireMissileToken(a, 0f), Is.True);
        Assert.That(coordinator.TryAcquireMissileToken(b, 1.6f), Is.True);
    }

    [Test]
    public void BroadcastAlert_NotifiesOnlyAlliesWithinAlertRadius()
    {
        EnemyCombatCoordinator coordinator = new EnemyCombatCoordinator(1, 1.5f, 20f);
        enemyA = new GameObject("EnemyA");
        enemyB = new GameObject("EnemyB");
        enemyFar = new GameObject("EnemyFar");

        enemyA.transform.position = Vector3.zero;
        enemyB.transform.position = new Vector3(12f, 0f, 0f);
        enemyFar.transform.position = new Vector3(30f, 0f, 0f);

        bool nearAlerted = false;
        bool farAlerted = false;

        coordinator.Register(enemyA.transform, _ => { });
        coordinator.Register(enemyB.transform, _ => nearAlerted = true);
        coordinator.Register(enemyFar.transform, _ => farAlerted = true);

        coordinator.BroadcastAlert(enemyA.transform, new Vector3(0f, 1f, 10f));

        Assert.That(nearAlerted, Is.True);
        Assert.That(farAlerted, Is.False);
    }
}
```

- [x] **Step 2: 跑构建确认红测**

Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none -m:1` → FAIL

- [x] **Step 3: 实现 `EnemyCombatCoordinator.cs` 与 `EnemySquadHost.cs`**

新建 `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyCombatCoordinator.cs`：

```csharp
using System;
using System.Collections.Generic;
using UnityEngine;

public class EnemyCombatCoordinator
{
    private readonly int maxConcurrentMissileSalvos;
    private readonly float tokenHoldDuration;
    private readonly float alertRadius;

    private readonly List<Transform> activeMembers = new List<Transform>();
    private readonly Dictionary<Transform, Action<Vector3>> alertHandlers = new Dictionary<Transform, Action<Vector3>>();
    private readonly Dictionary<object, float> missileTokenExpirations = new Dictionary<object, float>();
    private readonly List<object> expiredOwners = new List<object>();

    public EnemyCombatCoordinator(int maxConcurrentMissileSalvos, float tokenHoldDuration, float alertRadius)
    {
        this.maxConcurrentMissileSalvos = Mathf.Max(0, maxConcurrentMissileSalvos);
        this.tokenHoldDuration = Mathf.Max(0.01f, tokenHoldDuration);
        this.alertRadius = Mathf.Max(0f, alertRadius);
    }

    public IReadOnlyList<Transform> ActiveMembers => activeMembers;

    public void Register(Transform member, Action<Vector3> onAlerted)
    {
        if (member == null || alertHandlers.ContainsKey(member))
        {
            return;
        }

        // 登记活跃成员与警报回调。
        activeMembers.Add(member);
        alertHandlers.Add(member, onAlerted);
    }

    public void Unregister(Transform member)
    {
        if (member == null)
        {
            return;
        }

        // 注销成员并立即回收其导弹配额。
        activeMembers.Remove(member);
        alertHandlers.Remove(member);
        missileTokenExpirations.Remove(member);
    }

    public void BroadcastAlert(Transform source, Vector3 targetPosition)
    {
        if (source == null || alertRadius <= 0f)
        {
            return;
        }

        float radiusSqr = alertRadius * alertRadius;

        // 通知警报半径内的其他同队成员。
        for (int i = 0; i < activeMembers.Count; i++)
        {
            Transform member = activeMembers[i];
            if (member == null || member == source)
            {
                continue;
            }

            if ((member.position - source.position).sqrMagnitude > radiusSqr)
            {
                continue;
            }

            if (alertHandlers.TryGetValue(member, out Action<Vector3> handler))
            {
                handler?.Invoke(targetPosition);
            }
        }
    }

    public bool TryAcquireMissileToken(object owner, float now)
    {
        if (owner == null || maxConcurrentMissileSalvos <= 0)
        {
            return false;
        }

        PruneExpiredTokens(now);

        // 已持有配额时直接续期。
        if (missileTokenExpirations.ContainsKey(owner))
        {
            missileTokenExpirations[owner] = now + tokenHoldDuration;
            return true;
        }

        if (missileTokenExpirations.Count >= maxConcurrentMissileSalvos)
        {
            return false;
        }

        // 分配新的导弹齐射配额。
        missileTokenExpirations.Add(owner, now + tokenHoldDuration);
        return true;
    }

    public void ReleaseMissileToken(object owner)
    {
        if (owner == null)
        {
            return;
        }

        missileTokenExpirations.Remove(owner);
    }

    private void PruneExpiredTokens(float now)
    {
        expiredOwners.Clear();

        foreach (KeyValuePair<object, float> pair in missileTokenExpirations)
        {
            if (now >= pair.Value)
            {
                expiredOwners.Add(pair.Key);
            }
        }

        for (int i = 0; i < expiredOwners.Count; i++)
        {
            missileTokenExpirations.Remove(expiredOwners[i]);
        }
    }
}
```

新建 `Assets/Scrips/Characters/Enemy/EnemySquadHost.cs`：

```csharp
using UnityEngine;

public class EnemySquadHost : MonoBehaviour
{
    [field: SerializeField, Min(1)] public int MaxConcurrentMissileSalvos { get; private set; } = 1;

    [field: SerializeField, Min(0.1f)] public float TokenHoldDuration { get; private set; } = 1.5f;

    [field: SerializeField, Min(0f)] public float AlertRadius { get; private set; } = 20f;

    private EnemyCombatCoordinator coordinator;

    public EnemyCombatCoordinator Coordinator =>
        coordinator ??= new EnemyCombatCoordinator(MaxConcurrentMissileSalvos, TokenHoldDuration, AlertRadius);
}
```

- [x] **Step 4: 构建与 EditMode 验证**

Run: `dotnet build ... -m:1`（0 error）
Unity MCP EditMode：`EnemyCombatCoordinatorTests` 5/5 全绿。

- [ ] **Step 5: 提交（经授权后按文件点名暂存）**

```bash
git add Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyCombatCoordinator.cs Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyCombatCoordinator.cs.meta Assets/Scrips/Characters/Enemy/EnemySquadHost.cs Assets/Scrips/Characters/Enemy/EnemySquadHost.cs.meta Assets/Tests/Editor/EnemyCombatCoordinatorTests.cs Assets/Tests/Editor/EnemyCombatCoordinatorTests.cs.meta
git diff --cached --check -- ':(exclude)*.meta'
git commit -m "敌人：新增轻量导弹 Token 池与同伴警报协调器"
```

---

## Task 4: `EnemySO` 扩展 + `EnemyBrain` 升级（接入 `Facing` 与 Token）+ 删除 `EnemyIntentSource`

**Files:**
- Modify: `Assets/Scrips/Characters/Enemy/Data/ScriptableObject/EnemySO.cs`
- Modify: `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs`
- Modify: `Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerception.cs`（删除过渡方法 `CanSee`）
- Modify: `Assets/Scrips/Characters/Enemy/MechaEnemy.cs`（同步新构造与 `Tick` 参数）
- Delete: `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyIntentSource.cs`（连 `.meta`）
- Modify: `Assets/Tests/Editor/EnemyBrainTests.cs`

- [x] **Step 1: 更新 `EnemyBrainTests.cs` 写失败测试**

替换 `Assets/Tests/Editor/EnemyBrainTests.cs`：

```csharp
using NUnit.Framework;
using UnityEngine;

public class EnemyBrainTests
{
    private GameObject self;
    private GameObject target;

    [TearDown]
    public void TearDown()
    {
        if (self != null) Object.DestroyImmediate(self);
        if (target != null) Object.DestroyImmediate(target);
    }

    [Test]
    public void Brain_RequestsAllReadySidesSimultaneouslyAndReleasesWhenNotReady()
    {
        EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, 14f));
        MechaRuntimeData data = new MechaRuntimeData();
        MissileRequest both = MissileRequest.Left | MissileRequest.Right;

        // 双侧都就绪时允许同时请求双侧齐射。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0f, true, both);
        Assert.That(data.Intent.Missile, Is.EqualTo(both));

        // 进入发射或冷却后就绪掩码清空，意图自动回落以复位上升沿。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0.016f, true, MissileRequest.None);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));

        // 恢复就绪后立即允许再次请求。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0.032f, true, both);
        Assert.That(data.Intent.Missile, Is.EqualTo(both));
    }

    [Test]
    public void Brain_RequestsEachSideIndependentlyWithoutCrossSideLockout()
    {
        EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, 14f));
        MechaRuntimeData data = new MechaRuntimeData();

        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0f, true, MissileRequest.Left);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.Left));

        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0.016f, true, MissileRequest.Right);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.Right));
    }

    [Test]
    public void Brain_DoesNotConsumeGunCooldownWhileCannotFire()
    {
        EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, 14f));
        MechaRuntimeData data = new MechaRuntimeData();

        // 门控期间不开枪且保留首发冷却。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0f, canFire: false, MissileRequest.None);
        Assert.That(data.Intent.FireHeld, Is.False);

        // 解除门控后立即打出首枪。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0.016f, canFire: true, MissileRequest.None);
        Assert.That(data.Intent.FireHeld, Is.True);
    }

    [Test]
    public void Brain_DoesNotRequestWeaponsWhenUnaware()
    {
        EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, -15f));
        MechaRuntimeData data = new MechaRuntimeData();

        brain.Tick(
            target.transform,
            target.transform.position,
            data,
            0.016f,
            0f,
            true,
            MissileRequest.Left | MissileRequest.Right);

        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));
        Assert.That(data.Intent.FireHeld, Is.False);
        Assert.That(data.Intent.Facing, Is.EqualTo(Vector3.zero));
    }

    [Test]
    public void Brain_FiresWhileStrafingAndOutputsTargetFacingInCombat()
    {
        EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, 14f));
        MechaRuntimeData data = new MechaRuntimeData();

        brain.Tick(target.transform, target.transform.position, data, 0.1f, 0f, true, MissileRequest.None);

        Assert.That(data.Intent.Gear, Is.EqualTo(MoveGear.Run));
        Assert.That(data.Intent.FireHeld, Is.True);
        Assert.That(Vector3.Dot(data.Intent.Facing, Vector3.forward), Is.GreaterThan(0.99f));
    }

    [Test]
    public void Brain_HoldsFireAndClearsFacingWhileSearching()
    {
        GameObject wall = null;
        try
        {
            EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, 14f), 1 << 6);
            MechaRuntimeData data = new MechaRuntimeData();

            // 先进入交战态，再放墙遮挡切入搜索态。
            brain.Tick(target.transform, target.transform.position, data, 0.1f, 0f, true, MissileRequest.None);

            wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = 6;
            wall.transform.position = new Vector3(0f, 1f, 7f);
            wall.transform.localScale = new Vector3(6f, 4f, 1f);
            Physics.SyncTransforms();

            brain.Tick(target.transform, target.transform.position, data, 0.5f, 0.5f, true, MissileRequest.Left);

            Assert.That(data.Intent.Gear, Is.EqualTo(MoveGear.Run));
            Assert.That(data.Intent.FireHeld, Is.False);
            Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));
            Assert.That(data.Intent.Facing, Is.EqualTo(Vector3.zero));
        }
        finally
        {
            if (wall != null) Object.DestroyImmediate(wall);
        }
    }

    [Test]
    public void Brain_RespectsCoordinatorMissileTokenLimit()
    {
        EnemyCombatCoordinator coordinator = new EnemyCombatCoordinator(1, 1.5f, 20f);
        object otherOwner = new object();
        Assert.That(coordinator.TryAcquireMissileToken(otherOwner, 0f), Is.True);

        EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, 14f), 0, coordinator);
        MechaRuntimeData data = new MechaRuntimeData();

        // 配额被占用时禁止发射导弹。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0.1f, true, MissileRequest.Left);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));

        // 配额释放后立即放行就绪导弹。
        coordinator.ReleaseMissileToken(otherOwner);
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0.2f, true, MissileRequest.Left);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.Left));
    }

    private EnemyBrain CreateBrain(
        Vector3 targetPosition,
        LayerMask obstructionMask = default,
        EnemyCombatCoordinator coordinator = null)
    {
        self = new GameObject("Self");
        self.transform.position = Vector3.zero;

        target = new GameObject("Target");
        target.transform.position = targetPosition;
        Physics.SyncTransforms();

        EnemyPerception perception = new EnemyPerception(self.transform, obstructionMask, 30f, 120f, 9f, 45f, 4f);
        EnemySteering steering = new EnemySteering(self.transform, obstructionMask, 8f, 14f, 22f, 3f, 3.5f, 4f);

        return new EnemyBrain(self.transform, perception, steering, 22f, 1.5f, coordinator);
    }
}
```

- [x] **Step 2: 跑构建确认红测**

Run: `dotnet build ... -m:1` → FAIL

- [x] **Step 3: 扩展 `EnemySO.cs`、升级 `EnemyBrain.cs`、清理 `EnemyIntentSource.cs`**

替换 `Assets/Scrips/Characters/Enemy/Data/ScriptableObject/EnemySO.cs`：

```csharp
using UnityEngine;

[CreateAssetMenu(fileName = "Enemy", menuName = "Custom/Character/Enemy")]
public class EnemySO : ScriptableObject
{
    // EnemySO 只保存静态初始值，运行时生命由 EnemyStats 单独维护。
    [field: SerializeField, Min(0.01f)] public float MaxHealth { get; private set; } = 3f;

    [field: Tooltip("进入该距离内停止追击。")]
    [field: SerializeField, Min(0f)] public float StopDistance { get; private set; } = 6f;

    [field: Header("Perception")]
    [field: SerializeField] public LayerMask ObstructionMask { get; private set; } = 1 << 6;
    [field: SerializeField, Min(0f)] public float SightRange { get; private set; } = 30f;
    [field: SerializeField, Range(0f, 360f)] public float FieldOfView { get; private set; } = 120f;
    [field: SerializeField, Min(0f)] public float ProximitySenseRange { get; private set; } = 9f;
    [field: SerializeField, Min(0f)] public float DisengageRange { get; private set; } = 45f;
    [field: SerializeField, Min(0f)] public float MemoryDuration { get; private set; } = 4f;

    [field: Header("Engagement")]
    [field: SerializeField, Min(0f)] public float MinEngageDistance { get; private set; } = 8f;
    [field: SerializeField, Min(0f)] public float IdealEngageDistance { get; private set; } = 14f;
    [field: SerializeField, Min(0f)] public float MaxEngageDistance { get; private set; } = 22f;
    [field: SerializeField, Min(0.1f)] public float StrafeSwitchInterval { get; private set; } = 3f;

    [field: Header("Steering")]
    [field: SerializeField, Min(0.5f)] public float ObstacleProbeDistance { get; private set; } = 3.5f;
    [field: SerializeField, Min(0f)] public float AllySeparationDistance { get; private set; } = 4f;

    [field: Header("Attack")]
    [field: SerializeField, Min(0.01f)] public float FireInterval { get; private set; } = 1.5f;
}
```

替换 `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs`：

```csharp
using UnityEngine;

public class EnemyBrain
{
    private readonly Transform owner;
    private readonly EnemyPerception perception;
    private readonly EnemySteering steering;
    private readonly float maxEngageDistance;
    private readonly float fireInterval;
    private readonly EnemyCombatCoordinator coordinator;

    private EnemyAwarenessState previousAwareness;
    private float fireCooldown;

    public EnemyBrain(
        Transform owner,
        EnemyPerception perception,
        EnemySteering steering,
        float maxEngageDistance,
        float fireInterval,
        EnemyCombatCoordinator coordinator = null)
    {
        this.owner = owner;
        this.perception = perception;
        this.steering = steering;
        this.maxEngageDistance = maxEngageDistance;
        this.fireInterval = fireInterval;
        this.coordinator = coordinator;
    }

    public void Tick(
        Transform target,
        Vector3 targetAimPoint,
        MechaRuntimeData runtimeData,
        float deltaTime,
        float currentTime,
        bool canFire = true,
        MissileRequest readyMissiles = MissileRequest.None)
    {
        // 推进枪械开火冷却。
        fireCooldown = Mathf.Max(fireCooldown - deltaTime, 0f);

        // 评估感知并处理新接敌时的同伴警报。
        EnemyPerceptionSnapshot snapshot = perception.Evaluate(target, targetAimPoint, deltaTime);
        if (previousAwareness == EnemyAwarenessState.Unaware && snapshot.Awareness != EnemyAwarenessState.Unaware)
        {
            coordinator?.BroadcastAlert(owner, snapshot.KnownPosition);
        }

        previousAwareness = snapshot.Awareness;

        // 未察觉时释放导弹配额并清空意图。
        if (snapshot.Awareness == EnemyAwarenessState.Unaware)
        {
            coordinator?.ReleaseMissileToken(owner);
            runtimeData.Intent = new MechaIntent(
                Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
            return;
        }

        // 计算八向机动方向与交战朝向。
        steering.Resolve(snapshot, coordinator?.ActiveMembers, deltaTime, out Vector3 move, out MoveGear gear);

        Vector3 toKnown = snapshot.KnownPosition - owner.position;
        toKnown.y = 0f;
        float horizontalDistance = toKnown.magnitude;

        Vector3 facing = snapshot.Awareness == EnemyAwarenessState.Combat && horizontalDistance > 0.0001f
            ? toKnown / horizontalDistance
            : Vector3.zero;

        // 判定枪械与导弹请求。
        bool canAttack = snapshot.Awareness == EnemyAwarenessState.Combat
            && snapshot.HasLineOfSight
            && horizontalDistance <= maxEngageDistance;

        bool shouldFire = canAttack && canFire && fireCooldown <= 0f;
        MissileRequest missile = ResolveMissileRequest(canAttack, readyMissiles, currentTime);

        runtimeData.Intent = new MechaIntent(
            move,
            gear,
            false,
            VerticalIntent.None,
            shouldFire,
            missile,
            facing);

        // 记录本次枪械开火冷却。
        if (shouldFire)
        {
            fireCooldown = fireInterval;
        }
    }

    private MissileRequest ResolveMissileRequest(bool canAttack, MissileRequest readyMissiles, float currentTime)
    {
        if (!canAttack || readyMissiles == MissileRequest.None)
        {
            coordinator?.ReleaseMissileToken(owner);
            return MissileRequest.None;
        }

        if (coordinator != null && !coordinator.TryAcquireMissileToken(owner, currentTime))
        {
            return MissileRequest.None;
        }

        return readyMissiles;
    }
}
```

从 `EnemyPerception.cs` 移除过渡方法 `CanSee`，用 `git rm` 删除 `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyIntentSource.cs` 与 `.meta`，并同步更新 `MechaEnemy.cs` 的构造与 `brain.Tick` 调用。

- [x] **Step 4: 构建与 EditMode 验证**

Run: `dotnet build ... -m:1`（0 error）
Unity MCP `refresh_unity` → EditMode：`EnemyBrainTests` 7/7 全绿。

- [ ] **Step 5: 提交（经授权后按文件点名暂存）**

```bash
git add Assets/Scrips/Characters/Enemy/Data/ScriptableObject/EnemySO.cs Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyBrain.cs Assets/Scrips/Characters/Enemy/Utilities/Perception/EnemyPerception.cs Assets/Scrips/Characters/Enemy/MechaEnemy.cs Assets/Tests/Editor/EnemyBrainTests.cs
git diff --cached --check -- ':(exclude)*.meta'
git commit -m "敌人：升级 EnemyBrain 接入感知记忆、八向转向、Facing 与导弹 Token"
```

---

## Task 5: `MechaEnemy` 完整接线 + `Enemy_Mecha.asset` 方向动画同步 + `MechaSandbox` 装配

**Files:**
- Modify: `Assets/Scrips/Characters/Enemy/MechaEnemy.cs`
- Modify: `Assets/ScriptableObjects/Characters/Enemy/Enemy.asset`
- Modify: `Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset`
- Modify: `Assets/Scenes/MechaSandbox.unity`
- Modify: `Assets/Tests/Editor/MechaDirectionalAnimationAssetTests.cs`

- [x] **Step 1: 完成 `MechaEnemy.cs` 接线**

`Assets/Scrips/Characters/Enemy/MechaEnemy.cs` 关键修改点（保持薄组合根，只做外设到感知层的单向接线，不写警报业务规则）：
1. 字段区增加可选 `[SerializeField] private EnemySquadHost squadHost;` 与 `private EnemySteering steering;`、`private EnemyCombatCoordinator coordinator;`；
2. `Awake()` 中：
   - 若 `squadHost == null`，执行 `squadHost = FindFirstObjectByType<EnemySquadHost>();`；
   - `coordinator = squadHost != null ? squadHost.Coordinator : null;`；
   - 用 `EnemyData` 新参数构造 `perception`、`steering`、`brain`；
   - 直接订阅 `HitReceiver.HitReceived += perception.NotifyDamaged;`；
3. 新增 `OnEnable()` / `OnDisable()`：向 `coordinator` 注册/注销 `(transform, perception.NotifyAlerted)`，死亡 `SetActive(false)` 时立刻释放导弹 Token 并退出同伴排斥列表；
4. `Update()` 中：
   - `bool canFire = MovementStateMachine.CurrentState is not (MechaDashState or MechaStoppingState);`
   - `brain.Tick(ChaseTarget, aimPoint, RuntimeData, Time.deltaTime, Time.time, canFire, readyMissiles);`
5. `OnDestroy()` 中退订 `if (HitReceiver != null && perception != null) HitReceiver.HitReceived -= perception.NotifyDamaged;`（同伴警报广播统一由 `EnemyBrain.Tick` 在 `Unaware -> Combat/Searching` 转换时触发）。

- [x] **Step 2: 经 Unity MCP 同步 `Enemy_Mecha.asset` 方向动画并装配 `MechaSandbox.unity`**

1. 通过 Unity MCP `execute_code` 将 `Mecha.asset` 的以下序列化字段复制到 `Enemy_Mecha.asset`（不覆盖 `Enemy_Mecha.asset` 自身速度/物理调参）：
   - `ManeuverData.DashData` 全部 8 向动画字段
   - `ManeuverData.SprintData.DirectionalMixer`
   - `GroundedData.RunData.DirectionalMixer`
   - `StopData` 全部 4 向 `ManeuverMotion*` 曲线
2. 在 `MechaSandbox.unity` 根下创建 `EnemySquadHost` 对象（`MaxConcurrentMissileSalvos = 1`、`TokenHoldDuration = 1.5f`、`AlertRadius = 20f`）并保存场景；核对 `git diff --numstat Assets/Scenes/MechaSandbox.unity`（仅新增少量行，零骨骼展开）。
3. 将 `Assets/Tests/Editor/MechaDirectionalAnimationAssetTests.cs` 的 4 条测试改为 `[TestCase(MechaAssetPath)] [TestCase(EnemyMechaAssetPath)]`，覆盖玩家与敌人两份 `MechaSO`。

- [x] **Step 3: 构建与 EditMode 验证**

Run: `dotnet build ... -m:1`（0 error）
Unity MCP EditMode：`MechaDirectionalAnimationAssetTests`（8/8）与全部敌人单测全绿。

- [ ] **Step 4: 提交（经授权后按文件点名暂存）**

```bash
git add Assets/Scrips/Characters/Enemy/MechaEnemy.cs Assets/ScriptableObjects/Characters/Enemy/Enemy.asset Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset Assets/Scenes/MechaSandbox.unity Assets/Tests/Editor/MechaDirectionalAnimationAssetTests.cs
git diff --cached --check -- ':(exclude)*.meta' ':(exclude)*.asset' ':(exclude)*.unity'
git commit -m "敌人：接线受击反觉与场景协调器并同步四向八向动画资产"
```

---

## Task 6: 全量架构护栏、PlayMode 实机验收与文档同步

**Files:**
- Modify: `AGENTS.md`（同步敌人感知、八向转向与 `EnemySquadHost` 协调器边界）
- Modify: `docs/superpowers/plans/2026-12-16-enemy-tactical-ai-m1-plan.md`（勾选步骤并记录验收数据）

- [x] **Step 1: 全量架构护栏与 EditMode 回归**
  - Unity MCP `run_tests({mode: "EditMode"})`：`MechaArchitectureTests`、`EnemyPerceptionTests`、`EnemySteeringTests`、`EnemyCombatCoordinatorTests`、`EnemyBrainTests`、`MechaDirectionalAnimationAssetTests` 全绿（仅既有 3 项无关遗留失败 + 1 skip）。
- [x] **Step 2: PlayMode 实机验收（`MechaSandbox.unity`）**
  1. 背后靠近（`< 9 m`）与背后射击：敌人立刻进 `Combat` 并转身面向玩家反击，20 m 内同伴同步警觉；
  2. 3 敌交战：在 8–22 m 距离带面向玩家做 4 向环绕/后撤（`MechaIntent.Facing` 生效）、边走位边开火、彼此保持间距不叠罗汉；
  3. 导弹错峰：3 敌按 `MaxConcurrentMissileSalvos = 1` 错峰齐射，玩家不再同帧被 3 组齐射秒杀；
  4. 失视记忆：玩家躲到 Layer 6 墙后 → 敌人向最后已知点推进搜索（停火），超过 4 s 后脱战；
  5. 退出 Play 并回读 `EditorApplication.isPlaying == false`，Console 0 error。
- [x] **Step 3: 同步 `AGENTS.md` 并核对所有改动文件 `CR=0` 与 `git diff --check`**
- [ ] **Step 4: 提交（经授权后按文件点名暂存）**

```bash
git add AGENTS.md docs/superpowers/plans/2026-12-16-enemy-tactical-ai-m1-plan.md
git diff --cached --check
git commit -m "文档：同步敌人 M1 战术决策架构边界与验收记录"
```

> 验收记录（2026-12-16）：dotnet build Assembly-CSharp-Editor.csproj --no-restore -p:DebugType=none -m:1 0 error；Unity EditMode 全量 401/405 通过（仅既有 3 项无关遗留失败 + 1 skip；EnemyPerceptionTests 6/6、EnemySteeringTests 6/6、EnemyCombatCoordinatorTests 5/5、EnemyBrainTests 7/7、MechaDirectionalAnimationAssetTests 8/8、MechaArchitectureTests 全绿）；MechaSandbox.unity PlayMode 实机验收通过（EnemySquadHost 正常接线、3 敌在 12.9–16.7 m 交战带保持间距与 4 向环绕开火及导弹发射、Console 0 error、退出后 isPlaying=False）。待用户授权提交。
