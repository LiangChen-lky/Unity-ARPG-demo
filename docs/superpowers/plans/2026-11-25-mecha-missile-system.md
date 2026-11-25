# 机娘导弹系统实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在机娘沙盒实现 Q/E 分控、全状态并行、整舱六发、两段式可脱靶制导、直接命中的独立导弹装备。

**Architecture:** `MechaMissileMount` 自管理输入和左右挂载，`MissileLauncher` 各自管理齐射与整舱冷却，`Missile` 自管理飞行和命中。枪械、移动状态机和 `MechaPlayer` 零改动；后续换装只扩展 Mount。

**Tech Stack:** Unity 6000.5.3f1、C#、Input System、NUnit EditMode、MCP for Unity。

---

## 执行约束

- 设计依据：`docs/superpowers/specs/2026-11-25-mecha-missile-system-design.md`。
- 先写失败测试，再写最小实现；新增脚本后用 `refresh_unity` 重生成 csproj，再构建。
- 不修改 `MechaPlayer.cs`、`IFirearm.cs`、`Firearm.cs`、`Projectile.cs`、移动/射击状态机。
- 不实现场景拾取、背包、交互键和 `Equip` 方法；只验证销毁旧发射器不影响在飞弹。
- 每个 Task 的提交步骤仅在用户明确要求提交该 Task 时执行；不得自行提交。
- 测试命令优先用 MCP：`run_tests` 的 `testPlatform=EditMode`、`test_names=["类名"]`；最后 `get_test_job` 收结果。编译用：

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
```

## 文件地图

| 操作 | 文件 | 职责 |
|---|---|---|
| Create | `Assets/Scrips/Weapons/Missiles/Missile.cs` | 两段制导、推进、命中 |
| Create | `Assets/Scrips/Weapons/Missiles/IMissileLauncher.cs` | 装备契约 |
| Create | `Assets/Scrips/Weapons/Missiles/MissileLauncher.cs` | 六管齐射与整舱冷却 |
| Create | `Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaMissileMount.cs` | Q/E、挂点、左右实例 |
| Modify | `Assets/InputActions/Character/Player/PlayerInputAction.inputactions` | 两个输入动作 |
| Modify | `Assets/InputActions/Character/Player/PlayerInputAction.cs` | Unity 重新生成的强类型访问器 |
| Create | `Assets/Tests/Editor/MissileTests.cs` | 飞行和命中测试 |
| Create | `Assets/Tests/Editor/MissileLauncherTests.cs` | 齐射与冷却测试 |
| Create | `Assets/Tests/Editor/MissileAssetTests.cs` | prefab 与场景接线测试 |
| Modify | `Assets/Tests/Editor/MechaArchitectureTests.cs` | 导弹边界护栏 |
| Create | `Assets/Model/Weapons/Missiles/*.fbx` | 四份模型导入副本 |
| Create | `Assets/Prefabs/Weapons/Missiles/MissileLauncher_Mk12.prefab` | 发射器资产 |
| Create | `Assets/Prefabs/Weapons/Missiles/Missile_Mk12.prefab` | 飞行导弹资产 |
| Modify | `Assets/Prefabs/Characters/Players/洁塔薇_泛用式_破晓.prefab` | 左右肩挂点 |
| Modify | `Assets/Scenes/MechaSandbox.unity` | 添加 Mount 并绑定两侧 prefab |
| Modify | `AGENTS.md`、`.codebuddy/rules/combat-and-animation-motion.md`、`.codebuddy/rules/conventions-and-layout.md`、`.codebuddy/rules/development-and-tests.md` | 同步架构事实 |

### Task 1: `Missile` 两段飞行与直接命中

**Files:**
- Create: `Assets/Scrips/Weapons/Missiles/Missile.cs`
- Test: `Assets/Tests/Editor/MissileTests.cs`

- [x] **Step 1: 写飞行失败测试**

新建 `MissileTests.cs`，用临时 GameObject 和 `TearDown.DestroyImmediate` 清理。测试必须包含：

```csharp
[Test]
public void GuidedVelocityRespectsTurnRateAndAcceleration()
{
    // 90°/s 转 0.1 秒最多转 9°，速率同期从 10 增至 11。
    Vector3 result = Missile.CalculateGuidedVelocity(
        Vector3.forward * 10f, Vector3.right, 30f, 10f, 90f, 0.1f);

    Assert.That(Vector3.Angle(Vector3.forward, result.normalized),
        Is.LessThanOrEqualTo(9.001f));
    Assert.That(result.magnitude, Is.EqualTo(11f).Within(0.001f));
}

[Test]
public void EjectionVelocityIncludesOwnerVelocityOnce()
{
    // 角色速度只在初始化时叠加一次，出膛方向仍由炮管决定。
    GameObject go = new GameObject("Missile");
    Missile missile = go.AddComponent<Missile>();
    missile.Initialize(null, null, Vector3.right * 20f, Vector3.forward);

    Assert.That(missile.Velocity, Is.EqualTo(
        Vector3.right * 20f + Vector3.forward * missile.LaunchSpeed));
    Object.DestroyImmediate(go);
}
```

继续在同一文件实现以下测试，均直接操作临时导弹并调用私有 `Advance(float)` 的反射包装：

```csharp
private static void Advance(Missile missile, float deltaTime)
{
    // 测试显式推进时间，避免 EditMode 等待真实帧。
    typeof(Missile).GetMethod("Advance",
        System.Reflection.BindingFlags.Instance |
        System.Reflection.BindingFlags.NonPublic)
        .Invoke(missile, new object[] { deltaTime });
}
```

- `TargetLossSwitchesToBallistic`：目标 `SetAvailable(false)` 后 `Phase == Ballistic`，再 `SetAvailable(true)` 不恢复追踪。
- `NoTargetStartsDirectFlight`：初始化目标为 null，越过 `EjectionDistance` 后 `Phase == Ballistic`。
- `HitReceiverReceivesExactlyOneHit`：用碰撞体和接收 stub，调用 `Advance` 后计数为 1，命中特效实例为 1，导弹进入销毁流程。
- `OwnerHierarchyIsIgnored`：碰撞体位于 owner 子级，后方墙仍被命中。
- `LifetimeDestroysMissile` 与 `MaxDistanceDestroysMissile`：写成 `[UnityTest] IEnumerator`，无碰撞环境下分别推进到阈值，`yield return null` 等 Unity 完成延迟销毁后用 `missile == null` 断言；不写成同步 `[Test]`。
- `ZeroDirectionThrows`：`Initialize(..., Vector3.zero)` 抛 `ArgumentException`。

- [x] **Step 2: 运行测试，确认因 `Missile` 不存在而失败**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
```

预期：`CS0246: The type or namespace name 'Missile' could not be found`。

- [x] **Step 3: 实现导弹**

在 `Missile.cs` 定义 `MissileFlightPhase { Ejection, Homing, Ballistic }`。字段默认：`LaunchSpeed=8`、`CruiseSpeed=35`、`Acceleration=25`、`TurnRate=120`（度/秒）、`EjectionDistance=1.5`、`Lifetime=8`、`MaxDistance=200`、`HitRadius=0.12`、`Damage=35`、`Force=Hard`、`ImpactLifetime=2`；`ImpactEffect` 可空。

核心实现必须保持以下签名和顺序：

```csharp
public Vector3 Velocity { get; private set; }
public MissileFlightPhase Phase { get; private set; }

public void Initialize(
    Targetable target, Transform fireOwner,
    Vector3 inheritedVelocity, Vector3 launchDirection)
{
    if (launchDirection.sqrMagnitude < 1e-8f)
        throw new ArgumentException("导弹发射方向是零向量。", nameof(launchDirection));
    // 初始化时固定目标和发射者，之后不再读取角色速度。
    this.target = target;
    this.fireOwner = fireOwner;
    origin = transform.position;
    Velocity = inheritedVelocity + launchDirection.normalized * LaunchSpeed;
    Phase = MissileFlightPhase.Ejection;
    transform.rotation = Quaternion.LookRotation(launchDirection);
    initialized = true;
    Destroy(gameObject, Lifetime);
}

public static Vector3 CalculateGuidedVelocity(
    Vector3 currentVelocity, Vector3 targetDirection,
    float cruiseSpeed, float acceleration, float turnRate, float deltaTime)
{
    // 方向与速率分别收敛，避免继承速度在进入制导时瞬间被覆盖。
    float speed = Mathf.MoveTowards(
        currentVelocity.magnitude, cruiseSpeed, acceleration * deltaTime);
    Vector3 direction = Vector3.RotateTowards(
        currentVelocity.normalized, targetDirection.normalized,
        turnRate * Mathf.Deg2Rad * deltaTime, 0f);
    return direction * speed;
}

private void Advance(float deltaTime)
{
    if (!initialized)
        throw new InvalidOperationException("导弹必须先 Initialize 再推进。");
    // 目标失效只退化一次，保持当前速度直飞且不重新捕获。
    if (target != null && !target.IsAvailable)
    {
        target = null;
        Phase = MissileFlightPhase.Ballistic;
    }
    // 出膛距离足够后才允许进入追踪段。
    if (Phase == MissileFlightPhase.Ejection &&
        (transform.position - origin).magnitude >= EjectionDistance)
    {
        Phase = target == null
            ? MissileFlightPhase.Ballistic : MissileFlightPhase.Homing;
    }
    // 追踪同一目标的实时锁定点，转向与加速都受参数限制。
    if (Phase == MissileFlightPhase.Homing && target != null)
    {
        Vector3 toTarget = target.LockPoint.position - transform.position;
        if (toTarget.sqrMagnitude > 1e-8f)
            Velocity = CalculateGuidedVelocity(Velocity, toTarget,
                CruiseSpeed, Acceleration, TurnRate, deltaTime);
    }
    // 扫掠本帧线段，命中结算先于位移写入。
    Vector3 next = transform.position + Velocity * deltaTime;
    if (Projectile.TryFindHit(transform.position, next,
        HitRadius, fireOwner, out RaycastHit hit))
    {
        ResolveHit(hit);
        return;
    }
    transform.position = next;
    if (Velocity.sqrMagnitude > 1e-8f)
        transform.rotation = Quaternion.LookRotation(Velocity);
    if ((transform.position - origin).sqrMagnitude >= MaxDistance * MaxDistance)
        Destroy(gameObject);
}
```

私有字段仅为 `target/fireOwner/origin/initialized`。Unity 更新与命中结算按下面实现，不加 Rigidbody、Collider 或范围伤害：

```csharp
private void Update()
{
    // 每帧只推进一次，测试则通过同名 Advance 显式注入时间。
    Advance(Time.deltaTime);
}

private void ResolveHit(RaycastHit hit)
{
    // 命中特效归弹药，敌人和环境都在实际命中点播放。
    if (ImpactEffect != null)
    {
        GameObject effect = Instantiate(ImpactEffect,
            hit.point, Quaternion.LookRotation(hit.normal));
        Destroy(effect, ImpactLifetime);
    }
    // 伤害只通过共享契约传递，不读取具体敌人类型。
    IHitReceiver receiver = hit.collider.GetComponentInParent<IHitReceiver>();
    if (receiver != null)
        receiver.ReceiveHit(new HitContext(
            hit.point, Velocity.normalized, Force, Damage));
    // 单点命中后销毁当前导弹，不穿透也不重复结算。
    Destroy(gameObject);
}
```

- [x] **Step 4: 运行测试**

`refresh_unity` 后构建，MCP 运行 `MissileTests`。
预期：导弹测试全绿，`ProjectileTests` 3/3 回归全绿。
结果：`MissileTests` 12/12、`ProjectileTests`+`MechaArchitectureTests`+`CombatArchitectureTests` 75/75 全通过。

- [x] **Step 5: 经用户明确授权后提交（已完成：`6b640d6`）**

```bash
git add Assets/Scrips/Weapons/Missiles/Missile.cs* Assets/Tests/Editor/MissileTests.cs*
git commit -m "导弹：实现两段制导与直接命中"
```

### Task 2: `MissileLauncher` 齐射与整舱冷却

**Files:**
- Create: `Assets/Scrips/Weapons/Missiles/IMissileLauncher.cs`
- Create: `Assets/Scrips/Weapons/Missiles/MissileLauncher.cs`
- Test: `Assets/Tests/Editor/MissileLauncherTests.cs`

- [x] **Step 1: 写发射器失败测试**

用六个带独立 Muzzle/LoadedVisual 的临时 Tube、一个 `hideFlags=HideAndDontSave` 的临时 `Missile` prefab 根、一个 `Rigidbody` owner 构造 launcher；计数只统计 `missile.hideFlags == HideFlags.None` 的实际出膛实例，避免把 prefab 根算进去。测试：

```csharp
[Test]
public void BusySalvoDoesNotRestartOrReplaceTarget()
{
    // 忙碌输入既不新增导弹，也不覆盖本轮目标。
    launcher.FireSalvo(firstTarget);
    int countAfterFirst = LiveMissileCount();
    launcher.FireSalvo(secondTarget);

    Assert.That(LiveMissileCount(), Is.EqualTo(countAfterFirst));
    Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Salvo));
}

[Test]
public void SixthLaunchStartsWholePodCooldownAndReloadsTogether()
{
    // 六发耗尽才计时，冷却结束整舱一起装填。
    launcher.FireSalvo(null);
    for (int i = 0; i < 5; i++) Advance(launcher, 0.12f);
    Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Cooldown));
    Assert.That(launcher.Tubes.All(t => !t.LoadedVisual.activeSelf), Is.True);

    Advance(launcher, launcher.Cooldown);
    Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Ready));
    Assert.That(launcher.Tubes.All(t => t.LoadedVisual.activeSelf), Is.True);
}
```

覆盖其余断言：`FirstLaunchIsImmediate`、`LaunchSequenceFollowsTubeArray`（第 N 发位置 = `Tubes[N-1].Muzzle.position`）、`EachLaunchReadsCurrentOwnerVelocity`（两发之间改 owner 速度）、`SalvoUsesSameTargetSnapshot`、`TwoLauncherInstancesAreIndependent`、`InvalidTubeConfigurationThrows`。推进反射与 Task 1 同法，但目标方法为 `MissileLauncher.Advance(float)`。`LiveMissileCount()` 定义为 `Object.FindObjectsByType<Missile>().Count(m => m.hideFlags == HideFlags.None)`。

- [x] **Step 2: 运行构建，确认缺少类型**

预期：`IMissileLauncher` / `MissileLauncher` / `MissileLauncherState` 相关 `CS0246`。

- [x] **Step 3: 实现接口和发射器**

接口固定为：

```csharp
public interface IMissileLauncher
{
    void Initialize(Transform fireOwner, Rigidbody ownerBody);
    void FireSalvo(Targetable target);
}
```

`MissileLauncher.cs` 中定义（`State` 默认 `Ready`，`nextTubeIndex/elapsed` 默认 0）：

```csharp
[Serializable]
public class MissileTubeData
{
    [field: SerializeField] public Transform Muzzle { get; private set; }
    [field: SerializeField] public GameObject LoadedVisual { get; private set; }
}
public enum MissileLauncherState { Ready, Salvo, Cooldown }
```

实现要求：

```csharp
public void FireSalvo(Targetable target)
{
    // 只有待命才接受新批次，第一发立即出膛。
    if (State != MissileLauncherState.Ready) return;
    this.target = target;
    nextTubeIndex = 0;
    elapsed = 0f;
    State = MissileLauncherState.Salvo;
    LaunchNext();
}

private void Advance(float deltaTime)
{
    // 用累计时间驱动逐管出膛和整舱装填。
    elapsed += deltaTime;
    if (State == MissileLauncherState.Salvo)
    {
        // 帧时间变长时补发到当前应出的管数，不永久拖延后续节奏。
        while (State == MissileLauncherState.Salvo && elapsed >= LaunchInterval)
        {
            elapsed -= LaunchInterval;
            LaunchNext();
        }
    }
    else if (State == MissileLauncherState.Cooldown && elapsed >= Cooldown)
    {
        // 冷却结束整舱一起恢复填装和待命。
        foreach (MissileTubeData tube in Tubes)
            tube.LoadedVisual.SetActive(true);
        target = null;
        elapsed = 0f;
        State = MissileLauncherState.Ready;
    }
}

private void LaunchNext()
{
    // 每枚实际出膛时才读取一次角色速度。
    MissileTubeData tube = Tubes[nextTubeIndex++];
    Missile missile = Instantiate(MissilePrefab,
        tube.Muzzle.position, tube.Muzzle.rotation);
    missile.Initialize(target, fireOwner, ownerBody.linearVelocity, tube.Muzzle.forward);
    tube.LoadedVisual.SetActive(false);
    if (nextTubeIndex == Tubes.Length)
    {
        State = MissileLauncherState.Cooldown;
        elapsed = 0f;
    }
}
```

序列化 `Tubes`、`MissilePrefab`、`LaunchInterval=0.12f`、`Cooldown=4f`。Unity 更新入口：

```csharp
private void Update()
{
    // 每个发射器实例独立推进自己的齐射和冷却。
    Advance(Time.deltaTime);
}
```

Initialize 注入 owner 并校验：Tubes 必须恰好 6 项，Muzzle/LoadedVisual/MissilePrefab 均非空，LaunchInterval>0、Cooldown>=0；否则 `InvalidOperationException` 指明侧别/字段。左右独立只靠实例字段，不用静态状态、协程或全局事件。

- [x] **Step 4: 运行发射器与导弹测试**

预期：`MissileLauncherTests`、`MissileTests` 全绿。
结果：`MissileLauncherTests` 11/11、`MissileTests` 12/12 共 23/23；加 `MechaArchitectureTests`（含两条新增发射器护栏）35/35；含 `ProjectileTests`/`CombatArchitectureTests` 的全量回归 100/100。

- [x] **Step 5: 经用户明确授权后提交（已完成：`9eafa85`）**

```bash
git add Assets/Scrips/Weapons/Missiles/*.cs* Assets/Tests/Editor/MissileLauncherTests.cs*
git commit -m "导弹：实现左右独立齐射与整舱冷却"
```

### Task 3: Q/E 输入与 `MechaMissileMount`

**Files:**
- Modify: `Assets/InputActions/Character/Player/PlayerInputAction.inputactions`
- Modify: `Assets/InputActions/Character/Player/PlayerInputAction.cs`
- Create: `Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaMissileMount.cs`
- Test: `Assets/Tests/Editor/MissileLauncherTests.cs`

- [x] **Step 1: 写输入和挂点失败测试**

```csharp
[Test]
public void MissileInputsUseSeparateLeftAndRightButtons()
{
    // 左右动作分别绑定 Q/E，不复用枪械 Fire。
    var input = new PlayerInputAction();
    Assert.That(input.Mecha.MissileLeft.bindings[0].path, Is.EqualTo("<Keyboard>/q"));
    Assert.That(input.Mecha.MissileRight.bindings[0].path, Is.EqualTo("<Keyboard>/e"));
    input.Dispose();
}

[Test]
public void SocketLookupRejectsMissingAndDuplicateNames()
{
    // 找不到与重名都属于配置错误，必须明确暴露。
    var root = new GameObject("Root");
    Assert.Throws<InvalidOperationException>(() =>
        MechaMissileMount.FindSocket(root.transform, "MissileSocket_L"));
    new GameObject("MissileSocket_L").transform.SetParent(root.transform);
    new GameObject("MissileSocket_L").transform.SetParent(root.transform);
    Assert.Throws<InvalidOperationException>(() =>
        MechaMissileMount.FindSocket(root.transform, "MissileSocket_L"));
    Object.DestroyImmediate(root);
}
```

- [x] **Step 2: 运行构建确认失败**

预期：生成类尚无 `MissileLeft/MissileRight`，Mount 尚不存在。

- [x] **Step 3: 在 Mecha map 添加动作并由 Unity 重生成**

在 `Fire` 后加入 `MissileLeft`、`MissileRight`，均 `type=Button`；绑定分别 `<Keyboard>/q`、`<Keyboard>/e`。新 action/binding 的 id 用 `Guid.NewGuid()` 写入，不复用现有 id。通过 Unity 的 Input Actions 编辑器执行 **Generate C# Class**，确认 `PlayerInputAction.cs` 出现：

```csharp
public InputAction @MissileLeft => m_Wrapper.m_Mecha_MissileLeft;
public InputAction @MissileRight => m_Wrapper.m_Mecha_MissileRight;
```

Mount 字段固定：左右 `MissileLauncher LauncherPrefab` 与左右挂点字符串（默认 `MissileSocket_L/R`），私有 `IMissileLauncher leftLauncher/rightLauncher` 和 `MechaPlayer mecha`。

```csharp
[RequireComponent(typeof(MechaPlayer))]
public class MechaMissileMount : MonoBehaviour
{
    private void Awake()
    {
        // 只取引用，MechaPlayer 的输入和刚体到 Start 才可用。
        mecha = GetComponent<MechaPlayer>();
    }
    private void Start()
    {
        // 先完成左右挂载，再首次订阅输入。
        leftLauncher = MountLauncher(leftLauncherPrefab, leftSocketName);
        rightLauncher = MountLauncher(rightLauncherPrefab, rightSocketName);
        Subscribe();
    }
    private void OnEnable()
    {
        // Start 前不订阅；重新启用时恢复输入。
        if (leftLauncher != null && rightLauncher != null) Subscribe();
    }
    private void OnDisable()
    {
        // 停用时退订，避免回调已禁用装备。
        Unsubscribe();
    }
    private void OnLeftStarted(InputAction.CallbackContext context)
    {
        // 只转发当帧目标，不读取移动或射击状态。
        leftLauncher.FireSalvo(mecha.LockOnDriver.LockOnController.CurrentTarget);
    }
    private void OnRightStarted(InputAction.CallbackContext context)
    {
        // 只转发当帧目标，不读取移动或射击状态。
        rightLauncher.FireSalvo(mecha.LockOnDriver.LockOnController.CurrentTarget);
    }
}
```

`MountLauncher` 先检查该侧 prefab 非空，否则抛 `InvalidOperationException` 指明左右侧和字段；再用 `FindSocket` 找节点，实例化 prefab 并 `Initialize(transform.root, mecha.Rigidbody)`。`FindSocket` 用 `GetComponentsInChildren<Transform>(true)` 收集同名节点，找不到/重复名称抛 `InvalidOperationException`。Start 首次订阅；OnEnable 仅在已挂载后恢复；OnDisable 退订；OnDestroy 清理两侧发射器但不销毁在飞弹。角色销毁时子级发射器随层级销毁，不销毁在飞弹。不要在 Mount 写 `Equip`。

- [x] **Step 4: 构建并运行输入测试**

预期：`MissileLauncherTests` 全绿；`PlayerInputAction.cs` 由 Unity 生成，未新建第二个输入所有者。
结果：原始 Task 3 测试 15/15；审查整改后 `MissileLauncherTests` 29/29，`MissileTests` 13/13、`MechaArchitectureTests` 15/15，合 57/57。

- [x] **Step 5: 经用户明确授权后提交（已完成：`d448512`）**

```bash
git add Assets/InputActions/Character/Player/PlayerInputAction.* Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaMissileMount.cs* Assets/Tests/Editor/MissileLauncherTests.cs*
git commit -m "导弹：接入左右输入与角色挂载"
```

### Task 4: 模型、预制体和场景接线

**Files:**
- Create: `Assets/Model/Weapons/Missiles/` 下四个 FBX
- Create: `Assets/Prefabs/Weapons/Missiles/MissileLauncher_Mk12.prefab`
- Create: `Assets/Prefabs/Weapons/Missiles/Missile_Mk12.prefab`
- Modify: `Assets/Prefabs/Characters/Players/洁塔薇_泛用式_破晓.prefab`
- Modify: `Assets/Scenes/MechaSandbox.unity`
- Test: `Assets/Tests/Editor/MissileAssetTests.cs`

- [ ] **Step 1: 写资产失败测试**

用 `AssetDatabase.LoadAssetAtPath<MissileLauncher>` 和 `SerializedObject` 断言：两个 prefab 存在；launcher 恰好六个 Tube、每个 Muzzle/LoadedVisual 非空；Missile prefab 不含 Rigidbody/Collider；左右挂点在角色 prefab 各恰一个且缩放为正；MechaSandbox 的 Player 恰有一个 `MechaMissileMount`，左右 prefab 引用一致。测试还要记录角色 prefab 中左右 Socket 的世界位置不相同，防止两侧挂点误用同一节点；左右 Muzzle 的运行时位置放入 Play 验收。

- [ ] **Step 2: 运行资产测试确认缺失**

预期：prefab 路径不存在、场景无 Mount 等断言失败。

- [ ] **Step 3: 导入模型并建立 prefab**

```bash
mkdir -p Assets/Model/Weapons/Missiles Assets/Prefabs/Weapons/Missiles
cp /d/data/blender/missile-pod/deliver/Launcher_Mk12_Loaded.fbx Assets/Model/Weapons/Missiles/
cp /d/data/blender/missile-pod/deliver/Launcher_Mk12.fbx Assets/Model/Weapons/Missiles/
cp /d/data/blender/missile-pod/deliver/Missile_FoldedWings.fbx Assets/Model/Weapons/Missiles/
cp /d/data/blender/missile-pod/deliver/Missile_DeployedWings.fbx Assets/Model/Weapons/Missiles/
```

用 `PrefabUtility.LoadPrefabContents/SaveAsPrefabAsset/UnloadPrefabContents` 创建与修改：

```text
MissileLauncher_Mk12（MissileLauncher）
└─ Launcher_Mk12_Loaded（嵌套模型）
   ├─ Muzzle_0 … Muzzle_5
   └─ Loaded_0 … Loaded_5

Missile_Mk12（Missile）
└─ Visual
   └─ Missile_DeployedWings（嵌套模型）
```

六个 Muzzle 分别放在实际管口中心、forward 朝管外；六个 LoadedVisual 引用对应管内弹头，若模型把六弹头合为一个 Mesh，则在 Blender 交付副本中按管拆分后重导出，不用“整巢一起隐藏”代替。左右共用同一 prefab，不设置负缩放。

角色 prefab 的 `Left shoulder`、`Right shoulder` 下分别新建 `MissileSocket_L/R`；两侧 Socket 的世界姿态关于角色中线对称，`forward` 与角色 `transform.forward` 同向。位置先用 `shoulder.position + root.up*0.28f + root.right*(left?-0.25f:0.25f)`，随后按实测 Renderer.bounds 调整，确保模型不插肩、不悬空；所有缩放为正。

在 MechaSandbox 的 Player 上添加 Mount，左右 LauncherPrefab 都引用 `MissileLauncher_Mk12`，挂点名保持 L/R。不要改 `MechaPlayer.cs`。

- [ ] **Step 4: 编译并运行资产测试**

`refresh_unity`、构建、运行 `MissileAssetTests`。
预期：全绿；Console 无 error；预制体 .meta 保留且场景引用未断。

- [ ] **Step 5: 经用户明确授权后提交**

```bash
git add Assets/Model/Weapons/Missiles Assets/Prefabs/Weapons/Missiles Assets/Prefabs/Characters/Players/洁塔薇_泛用式_破晓.prefab* Assets/Scenes/MechaSandbox.unity Assets/Tests/Editor/MissileAssetTests.cs*
git commit -m "导弹：接入六管模型与左右肩挂点"
```

### Task 5: 架构护栏与文档同步

**Files:**
- Modify: `Assets/Tests/Editor/MechaArchitectureTests.cs`
- Modify: `AGENTS.md`
- Modify: `.codebuddy/rules/combat-and-animation-motion.md`
- Modify: `.codebuddy/rules/conventions-and-layout.md`
- Modify: `.codebuddy/rules/development-and-tests.md`

- [ ] **Step 1: 先添加失败护栏**

增加源码扫描方法 `MissileFilesContaining(token)`，根目录为 `Assets/Scrips/Weapons/Missiles`，并断言：

```csharp
[Test]
public void MissilesDoNotTouchCharacterMotionOrStateMachines()
{
    // 导弹只读角色速度，不能改写运动或状态机。
    Assert.That(MissileFilesContaining("linearVelocity ="), Is.Empty);
    Assert.That(MissileFilesContaining("MoveRotation"), Is.Empty);
    Assert.That(MissileFilesContaining("AddForce"), Is.Empty);
    string mount = File.ReadAllText(ProjectPath(
        "Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/MechaMissileMount.cs"));
    Assert.That(mount, Does.Not.Contain("MovementStateMachine"));
    Assert.That(mount, Does.Not.Contain("FiringStateMachine"));
}

[Test]
public void MissileDamageOnlyUsesHitContract()
{
    // 命中判定复用弹丸扫掠，伤害只走共享契约。
    string source = File.ReadAllText(ProjectPath(
        "Assets/Scrips/Weapons/Missiles/Missile.cs"));
    Assert.That(source, Does.Not.Contain("Enemy"));
    Assert.That(source, Does.Contain("IHitReceiver"));
    Assert.That(source, Does.Contain("Projectile.TryFindHit"));
}
```

单输入所有者沿用现有扫描并补查全仓 `new PlayerInputAction()` 只出现 `PlayerInput.cs` 和测试。用 `git diff --exit-code -- Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs Assets/Scrips/Weapons/Firearms` 验证组合根和枪械零改动。

- [ ] **Step 2: 运行护栏确认新目录被实际扫描**

若 `MissileFilesContaining` 找不到目录必须抛 `DirectoryNotFoundException`；先临时加入一个违规 token 确认测试会红，移除后再跑，防止空扫描假绿。

- [ ] **Step 3: 同步架构文档**

只更新与导弹相关的段落：`MechaMissileMount` 自管理、Q/E 动作、Weapons/Missiles 依赖、六发整舱冷却、两段制导可脱靶、模型挂点和 MissileTests；保留现有 Hit/Projectile/Combat 事实，不复制历史过程。AGENTS 的三个镜像只同步各自对应段落。

- [ ] **Step 4: 全量回归**

构建两程序集，MCP 运行 `MissileTests`、`MissileLauncherTests`、`MissileAssetTests`、`ProjectileTests`、`MechaArchitectureTests`、`CombatArchitectureTests`，再跑全库 EditMode。
预期：新增与上述回归全绿；全库只允许记录中的既有失败（Toon 环境光、PlayerInput 生命周期、MagicaCloth），不得新增失败。

- [ ] **Step 5: 经用户明确授权后提交**

```bash
git add Assets/Tests/Editor/MechaArchitectureTests.cs AGENTS.md .codebuddy/rules
git commit -m "导弹：补充架构护栏与接入文档"
```

### Task 6: Play 十二步验收与交付

**Files:**
- Modify: `docs/superpowers/plans/2026-11-25-mecha-missile-system.md`（只勾实际完成步骤）
- Modify: `docs/superpowers/specs/2026-11-25-mecha-missile-system-design.md`（状态改实测结果）

- [ ] **Step 1: 准备可重复的 Play 测量脚本**

使用 MCP `execute_code` 注册临时 `EditorApplication.update` 采样器，记录每帧 `Missile` 数量、各实例 position/Velocity/Phase、左右 launcher State、各 LoadedVisual.activeSelf、角色 linearVelocity/rotation、敌人 HP、Console error。不改输入资产；用 `InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.Q))` / `Key.E` 后调用 `InputSystem.Update()` 触发 started，再排队空 `KeyboardState` 松开。每步从采样日志读取数量、时间戳和状态，不用桌面截图/桌面控制。

- [ ] **Step 2: 执行十二项实测**

按设计 §6.2 顺序执行并保存数值结果：
1. Q 左巢六发、间隔、弹头依次隐藏。
2. Salvo/Cooldown 中 Q 无新增。
3. Q 后 E 两侧独立，峰值数量为实际出膛累计值。
4. 移动/Flight/Dash/Stopping 均可发射，角色速度/朝向无额外写入。
5. Shooting 中子弹和导弹并存。
6. 冷却结束六弹头一起恢复。
7. 齐射后切锁，在飞弹目标身份不变。
8. 目标 SetAvailable(false) 后 Phase=Ballistic。
9. 高速出膛继承速度，随后急停不改变在飞弹 Velocity。
10. 敌人命中扣血一次、特效一次；环境只特效无伤害。
11. 全落空后 Lifetime 结束导弹数归零。
12. 在飞弹存在时销毁一个 launcher，导弹继续到命中或寿命结束。

若制导算法需要替换，只允许改 `Missile` 制导段，不能改 Mount/Launcher 契约来掩盖测试失败。

- [ ] **Step 3: 收尾验证**

同次运行停止 Play，回读 `is_playing=false`；清临时采样器，Console 无 error。检查 `git diff --stat`、`git diff --numstat` 与语义改动匹配，不得整文件 EOL churn；确认无 `Equip`、Pickup、对象池和第二输入所有者混入。

- [ ] **Step 4: 回填结果**

在设计文档状态行记录测试数量、Play 十二步结果和 stop 回读；只勾选计划真实完成的步骤，不把计划写成已实现。若某项失败，保留未勾选并记录失败证据。

- [ ] **Step 5: 经用户明确授权后提交**

```bash
git add docs/superpowers/specs/2026-11-25-mecha-missile-system-design.md docs/superpowers/plans/2026-11-25-mecha-missile-system.md
git commit -m "文档：记录导弹系统验收结果"
```