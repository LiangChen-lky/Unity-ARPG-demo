using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

public class MissileLauncherTests
{
    // 发射器一律放在高空隔离面，避免撞到 MechaSandbox 场景里的地形和道具。
    private const float IsolationHeight = 1000f;

    private readonly List<GameObject> spawned = new List<GameObject>();
    private readonly List<PlayerInputAction> createdInputs = new List<PlayerInputAction>();
    private readonly List<ScriptableObject> createdData = new List<ScriptableObject>();

    private GameObject missilePrefabRoot;
    private Missile missilePrefab;

    [SetUp]
    public void SetUp()
    {
        // prefab 根不能算进「实际出膛」的计数里，用 HideAndDontSave 把它与运行实例区分开。
        missilePrefabRoot = new GameObject("MissilePrefab");
        missilePrefabRoot.hideFlags = HideFlags.HideAndDontSave;
        missilePrefab = missilePrefabRoot.AddComponent<Missile>();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (GameObject go in spawned)
        {
            if (go != null)
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        spawned.Clear();

        // 出膛实例是 Instantiate 出来的、不归 spawned 管，必须单独清场。
        foreach (Missile missile in UnityEngine.Object.FindObjectsByType<Missile>(FindObjectsSortMode.None))
        {
            if (missile != null && missile.hideFlags == HideFlags.None)
            {
                UnityEngine.Object.DestroyImmediate(missile.gameObject);
            }
        }

        if (missilePrefabRoot != null)
        {
            UnityEngine.Object.DestroyImmediate(missilePrefabRoot);
        }

        // Dispose 内部走 Destroy，在 EditMode 下会报错，直接销毁资产对象。
        foreach (PlayerInputAction input in createdInputs)
        {
            if (input?.asset != null)
            {
                UnityEngine.Object.DestroyImmediate(input.asset);
            }
        }

        createdInputs.Clear();

        foreach (ScriptableObject data in createdData)
        {
            if (data != null)
            {
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        createdData.Clear();
    }

    #region Launcher

    [Test]
    public void FirstLaunchIsImmediate()
    {
        // 按下即出膛：不等待任何间隔。
        MissileLauncher launcher = CreateLauncher("Left", out MissileTubeData[] tubes, out _);

        launcher.FireSalvo(null);

        Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Salvo));
        Assert.That(LiveMissileCount(), Is.EqualTo(1));
        Assert.That(MissileAt(tubes[0]), Is.Not.Null, "第一发必须从 Tubes[0] 出膛。");
    }

    [Test]
    public void LaunchSequenceFollowsTubeArray()
    {
        // 出膛顺序只看数组下标，不按空间位置排序。
        MissileLauncher launcher = CreateLauncher("Left", out MissileTubeData[] tubes, out _);

        launcher.FireSalvo(null);
        for (int i = 1; i < tubes.Length; i++)
        {
            Advance(launcher, launcher.LaunchInterval);
            Assert.That(MissileAt(tubes[i]), Is.Not.Null, "第 " + (i + 1) + " 发必须从 Tubes[" + i + "] 出膛。");
        }

        Assert.That(LiveMissileCount(), Is.EqualTo(tubes.Length));
    }

    [Test]
    public void LoadedVisualHidesOnLaunchAndRestoresOnReload()
    {
        // 出膛只隐藏该管弹头，装填整舱一起恢复。
        MissileLauncher launcher = CreateLauncher("Left", out MissileTubeData[] tubes, out _);

        launcher.FireSalvo(null);
        Assert.That(tubes[0].LoadedVisual.activeSelf, Is.False);
        Assert.That(tubes[1].LoadedVisual.activeSelf, Is.True, "未出膛的管必须还显示弹头。");

        for (int i = 1; i < tubes.Length; i++)
        {
            Advance(launcher, launcher.LaunchInterval);
        }

        Assert.That(tubes.All(tube => !tube.LoadedVisual.activeSelf), Is.True);

        Advance(launcher, launcher.Cooldown);
        Assert.That(tubes.All(tube => tube.LoadedVisual.activeSelf), Is.True);
    }

    [Test]
    public void EachLaunchReadsCurrentOwnerVelocity()
    {
        // 每枚出膛时各读一次角色水平速度，垂直清零，之后不再影响在飞弹。
        MissileLauncher launcher = CreateLauncher("Left", out MissileTubeData[] tubes, out Rigidbody ownerBody);

        ownerBody.linearVelocity = new Vector3(10f, 0f, 0f);
        launcher.FireSalvo(null);

        ownerBody.linearVelocity = new Vector3(-5f, 2f, 0f);
        Advance(launcher, launcher.LaunchInterval);

        Missile first = MissileAt(tubes[0]);
        Missile second = MissileAt(tubes[1]);
        Assert.That(first, Is.Not.Null);
        Assert.That(second, Is.Not.Null);

        Assert.That(
            first.Velocity,
            Is.EqualTo(new Vector3(10f, 0f, 0f) + Vector3.forward * first.LaunchSpeed),
            "第一发必须继承出膛那一刻的速度。");
        Assert.That(
            second.Velocity,
            Is.EqualTo(new Vector3(-5f, 0f, 0f) + Vector3.forward * second.LaunchSpeed),
            "第二发继承它自己出膛那一刻的水平速度，垂直速度必须清零。");
    }

    [Test]
    public void SalvoUsesSameTargetSnapshot()
    {
        // 一轮六发共享开火时保存的目标身份，中途换锁不影响本轮。
        Targetable first = CreateTarget(new Vector3(0f, IsolationHeight, 60f), "First");
        Targetable second = CreateTarget(new Vector3(0f, IsolationHeight, -60f), "Second");

        MissileLauncher launcher = CreateLauncher("Left", out MissileTubeData[] tubes, out _);

        launcher.FireSalvo(first);
        for (int i = 1; i < tubes.Length; i++)
        {
            Advance(launcher, launcher.LaunchInterval);
        }

        foreach (MissileTubeData tube in tubes)
        {
            Missile missile = MissileAt(tube);
            Assert.That(missile, Is.Not.Null);
            Assert.That(TargetOf(missile), Is.SameAs(first), "六发必须共用同一个目标快照。");
        }

        Assert.That(second, Is.Not.Null);
    }

    [Test]
    public void BusySalvoDoesNotRestartOrReplaceTarget()
    {
        // 忙碌重按不得重置已推进的出膛相位、目标快照和冷却终点。
        Targetable first = CreateTarget(new Vector3(0f, IsolationHeight, 60f), "First");
        Targetable second = CreateTarget(new Vector3(0f, IsolationHeight, -60f), "Second");

        MissileLauncher launcher = CreateLauncher("Left", out MissileTubeData[] tubes, out _);

        launcher.FireSalvo(first);
        Advance(launcher, launcher.LaunchInterval * 0.5f);
        launcher.FireSalvo(second);

        Assert.That(LiveMissileCount(), Is.EqualTo(1));
        Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Salvo));

        // 绝对时刻 1.25 个间隔时必须有第二发，重按不能从零重新计时。
        Advance(launcher, launcher.LaunchInterval * 0.75f);
        Assert.That(LiveMissileCount(), Is.EqualTo(2));
        Assert.That(TargetOf(MissileAt(tubes[1])), Is.SameAs(first));

        // 原时间线的冷却终点前半秒仍冷却，六发始终沿用首轮目标。
        Advance(launcher, launcher.LaunchInterval * 3.75f + launcher.Cooldown - 0.5f);
        Assert.That(LiveMissileCount(), Is.EqualTo(6));
        Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Cooldown));
        foreach (MissileTubeData tube in tubes)
        {
            Assert.That(TargetOf(MissileAt(tube)), Is.SameAs(first));
        }

        // 越过原冷却终点后整舱恢复待命，不能按重按时刻另算冷却。
        Advance(launcher, 1f);
        Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Ready));
        Assert.That(tubes.All(tube => tube.LoadedVisual.activeSelf), Is.True);
    }

    [Test]
    public void SixthLaunchStartsWholePodCooldownAndReloadsTogether()
    {
        // 六发耗尽才计时，冷却结束整舱一起装填。
        MissileLauncher launcher = CreateLauncher("Left", out MissileTubeData[] tubes, out _);

        launcher.FireSalvo(null);
        for (int i = 0; i < 5; i++)
        {
            Advance(launcher, launcher.LaunchInterval);
        }

        Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Cooldown));
        Assert.That(tubes.All(tube => !tube.LoadedVisual.activeSelf), Is.True);

        Advance(launcher, launcher.Cooldown);
        Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Ready));
        Assert.That(tubes.All(tube => tube.LoadedVisual.activeSelf), Is.True);
    }

    [Test]
    public void FireSalvoDuringCooldownIsIgnored()
    {
        // 冷却过半后重按不得提前装填，也不能把冷却终点向后推迟。
        MissileLauncher launcher = CreateLauncher("Left", out MissileTubeData[] tubes, out _);

        launcher.FireSalvo(null);
        for (int i = 0; i < 5; i++)
        {
            Advance(launcher, launcher.LaunchInterval);
        }

        int countAfterSalvo = LiveMissileCount();
        Advance(launcher, launcher.Cooldown * 0.5f);
        launcher.FireSalvo(null);

        Assert.That(LiveMissileCount(), Is.EqualTo(countAfterSalvo));
        Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Cooldown));
        Assert.That(tubes.All(tube => !tube.LoadedVisual.activeSelf), Is.True);

        Advance(launcher, launcher.Cooldown * 0.5f - 0.1f);
        Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Cooldown));
        Advance(launcher, 0.2f);
        Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Ready));
        Assert.That(tubes.All(tube => tube.LoadedVisual.activeSelf), Is.True);
    }

    [Test]
    public void LongFrameCatchesUpToScheduledTubes()
    {
        // 单帧时间超过多个间隔时补发到当前应出的管数，不永久拖延后续节奏。
        MissileLauncher launcher = CreateLauncher("Left", out _, out _);

        launcher.FireSalvo(null);

        // 取 3.5 个间隔：落在两档边界正中，避免浮点误差决定多补还是少补一发。
        Advance(launcher, launcher.LaunchInterval * 3.5f);

        Assert.That(LiveMissileCount(), Is.EqualTo(4), "一帧跨三个间隔必须补出三发。");
    }

    [Test]
    public void LongFrameAcrossSixthLaunchAndCooldownEndsReady()
    {
        // 一帧跨过第六发的 0.60 秒与整个 4 秒冷却后，绝对时刻 4.60 秒必须已装填。
        MissileLauncher launcher = CreateLauncher("Left", out MissileTubeData[] tubes, out _);

        launcher.FireSalvo(null);
        float readyTime = launcher.LaunchInterval * (tubes.Length - 1) + launcher.Cooldown;
        Advance(launcher, readyTime + 0.5f);

        Assert.That(LiveMissileCount(), Is.EqualTo(6));
        Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Ready));
        Assert.That(tubes.All(tube => tube.LoadedVisual.activeSelf), Is.True);
    }

    [TestCase(1, -0.1f, 1)]
    [TestCase(1, 0f, 2)]
    [TestCase(1, 0.1f, 2)]
    [TestCase(3, -0.1f, 3)]
    [TestCase(3, 0f, 4)]
    [TestCase(3, 0.1f, 4)]
    [TestCase(5, -0.1f, 5)]
    [TestCase(5, 0f, 6)]
    [TestCase(5, 0.1f, 6)]
    public void LaunchCountAtIntervalThreshold(int intervalCount, float thresholdOffset, int expectedCount)
    {
        // 出膛数量由绝对阈值决定，阈值前后各留十分之一间隔避免非边界断言受误差影响。
        MissileLauncher launcher = CreateLauncher("Left", out _, out _);

        launcher.FireSalvo(null);
        Advance(launcher, launcher.LaunchInterval * (intervalCount + thresholdOffset));

        Assert.That(LiveMissileCount(), Is.EqualTo(expectedCount));
    }

    [Test]
    public void TwoLauncherInstancesAreIndependent()
    {
        // 左右 Muzzle 使用不同世界坐标，逐舱核对出膛数量和填装视觉，避免 MissileAt 串弹。
        MissileLauncher left = CreateLauncher("Left", out MissileTubeData[] leftTubes, out _);
        MissileLauncher right = CreateLauncher("Right", out MissileTubeData[] rightTubes, out _);
        foreach (MissileTubeData tube in rightTubes)
        {
            tube.Muzzle.position += new Vector3(20f, 0f, 0f);
        }

        left.FireSalvo(null);
        Advance(left, left.LaunchInterval);
        right.FireSalvo(null);

        Assert.That(right.State, Is.EqualTo(MissileLauncherState.Salvo));
        Assert.That(leftTubes.Count(tube => MissileAt(tube) != null), Is.EqualTo(2));
        Assert.That(rightTubes.Count(tube => MissileAt(tube) != null), Is.EqualTo(1));
        Assert.That(LiveMissileCount(), Is.EqualTo(3));
        Assert.That(leftTubes.Take(2).All(tube => !tube.LoadedVisual.activeSelf), Is.True);
        Assert.That(leftTubes.Skip(2).All(tube => tube.LoadedVisual.activeSelf), Is.True);
        Assert.That(rightTubes[0].LoadedVisual.activeSelf, Is.False);
        Assert.That(rightTubes.Skip(1).All(tube => tube.LoadedVisual.activeSelf), Is.True);

        // 右舱完成整舱装填后，左舱仍保留自己的两发出膛状态。
        for (int i = 0; i < 5; i++)
        {
            Advance(right, right.LaunchInterval);
        }
        Advance(right, right.Cooldown + 0.5f);

        Assert.That(right.State, Is.EqualTo(MissileLauncherState.Ready));
        Assert.That(left.State, Is.EqualTo(MissileLauncherState.Salvo));
        Assert.That(rightTubes.All(tube => tube.LoadedVisual.activeSelf), Is.True);
        Assert.That(leftTubes.Take(2).All(tube => !tube.LoadedVisual.activeSelf), Is.True);
        Assert.That(leftTubes.Skip(2).All(tube => tube.LoadedVisual.activeSelf), Is.True);
        Assert.That(leftTubes.Count(tube => MissileAt(tube) != null), Is.EqualTo(2));
        Assert.That(rightTubes.Count(tube => MissileAt(tube) != null), Is.EqualTo(6));

        // 右舱装填后左舱仍从自己的第三管继续，双方不共享计时或下标。
        Advance(left, left.LaunchInterval);
        Assert.That(left.State, Is.EqualTo(MissileLauncherState.Salvo));
        Assert.That(right.State, Is.EqualTo(MissileLauncherState.Ready));
        Assert.That(leftTubes.Count(tube => MissileAt(tube) != null), Is.EqualTo(3));
        Assert.That(rightTubes.Count(tube => MissileAt(tube) != null), Is.EqualTo(6));
        Assert.That(leftTubes.Take(3).All(tube => !tube.LoadedVisual.activeSelf), Is.True);
        Assert.That(leftTubes.Skip(3).All(tube => tube.LoadedVisual.activeSelf), Is.True);
        Assert.That(rightTubes.All(tube => tube.LoadedVisual.activeSelf), Is.True);
    }

    [Test]
    public void InvalidTubeConfigurationThrows()
    {
        // 配置错误在 Initialize 就炸，不留在发射时才炸。
        AssertConfigurationThrows("Tubes", launcher => SetAutoProperty(launcher, "Tubes", new MissileTubeData[5]));
        AssertConfigurationThrows(
            "Muzzle",
            launcher =>
            {
                MissileTubeData[] tubes = CreateTubeData();
                SetAutoProperty(tubes[2], "Muzzle", null);
                SetAutoProperty(launcher, "Tubes", tubes);
            });
        AssertConfigurationThrows(
            "LoadedVisual",
            launcher =>
            {
                MissileTubeData[] tubes = CreateTubeData();
                SetAutoProperty(tubes[4], "LoadedVisual", null);
                SetAutoProperty(launcher, "Tubes", tubes);
            });
        AssertConfigurationThrows("MissilePrefab", launcher => SetAutoProperty(launcher, "MissilePrefab", null));
        AssertConfigurationThrows("LaunchInterval", launcher => SetAutoProperty(launcher, "LaunchInterval", 0f));
        AssertConfigurationThrows("Cooldown", launcher => SetAutoProperty(launcher, "Cooldown", -1f));
    }

    #endregion

    #region Mount Input

    [Test]
    public void MissileInputsUseSeparateLeftAndRightButtons()
    {
        // 左右动作分别绑定 Q/E，不复用枪械 Fire。
        PlayerInputAction input = CreateInput();
        Assert.That(input.Mecha.MissileLeft.bindings[0].path, Is.EqualTo("<Keyboard>/q"));
        Assert.That(input.Mecha.MissileRight.bindings[0].path, Is.EqualTo("<Keyboard>/e"));
    }

    [Test]
    public void MissileInputsAreNotBoundToFire()
    {
        // 导弹与枪械同帧互不干扰的前提是动作完全独立。
        PlayerInputAction input = CreateInput();
        Assert.That(input.Mecha.Fire, Is.Not.SameAs(input.Mecha.MissileLeft));
        Assert.That(input.Mecha.Fire, Is.Not.SameAs(input.Mecha.MissileRight));
        Assert.That(input.Mecha.MissileLeft, Is.Not.SameAs(input.Mecha.MissileRight));
    }

    [Test]
    public void SocketLookupRejectsMissingAndDuplicateNames()
    {
        // 找不到与重名都属于配置错误，必须明确暴露。
        GameObject root = new GameObject("Root");
        spawned.Add(root);

        Assert.Throws<InvalidOperationException>(
            () => MechaMissileMount.FindSocket(root.transform, "MissileSocket_L"));

        new GameObject("MissileSocket_L").transform.SetParent(root.transform);
        new GameObject("MissileSocket_L").transform.SetParent(root.transform);

        Assert.Throws<InvalidOperationException>(
            () => MechaMissileMount.FindSocket(root.transform, "MissileSocket_L"));
    }

    [Test]
    public void SocketLookupReturnsTheOnlyMatch()
    {
        // 唯一同名节点必须原样返回，且允许未激活的节点参与查找。
        GameObject root = new GameObject("Root");
        spawned.Add(root);

        GameObject socket = new GameObject("MissileSocket_R");
        socket.transform.SetParent(root.transform);
        socket.SetActive(false);

        Assert.That(MechaMissileMount.FindSocket(root.transform, "MissileSocket_R"), Is.SameAs(socket.transform));
    }


    [Test]
    public void MountLauncherAttachesAndInitializesPrefab()
    {
        MountHarness harness = CreateMountHarness();
        MissileLauncher prefab = CreateLauncher("MountTemplate", out _, out _);
        GameObject socket = new GameObject("MissileSocket_L");
        socket.transform.SetParent(harness.Root.transform, false);
        socket.transform.localPosition = new Vector3(1f, 2f, 3f);

        MissileLauncher mounted = (MissileLauncher)InvokeMount(
            harness.Mount, "MountLauncher", prefab, "MissileSocket_L", "左");

        Assert.That(mounted.transform.parent, Is.SameAs(socket.transform));
        Assert.That(mounted.transform.localPosition, Is.EqualTo(Vector3.zero));
        Assert.That(mounted.transform.localRotation, Is.EqualTo(Quaternion.identity));
        FieldInfo ownerField = typeof(MissileLauncher).GetField(
            "fireOwner", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo bodyField = typeof(MissileLauncher).GetField(
            "ownerBody", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(ownerField.GetValue(mounted), Is.SameAs(harness.Root.transform));
        Assert.That(bodyField.GetValue(mounted), Is.SameAs(harness.Mecha.Rigidbody));
    }

    [Test]
    public void MissingRightPrefabNamesRightField()
    {
        MountHarness harness = CreateMountHarness();

        TargetInvocationException exception = Assert.Throws<TargetInvocationException>(() =>
            InvokeMount(harness.Mount, "MountLauncher", null, "MissileSocket_R", "右"));

        Assert.That(exception.InnerException, Is.TypeOf<InvalidOperationException>());
        Assert.That(exception.InnerException.Message, Does.Contain(nameof(MechaMissileMount.RightLauncherPrefab)));
        Assert.That(exception.InnerException.Message, Does.Not.Contain(nameof(MechaMissileMount.LeftLauncherPrefab)));
    }

    [Test]
    public void DestroyingMountDestroysMountedLaunchersButNotLiveMissiles()
    {
        MountHarness harness = CreateMountHarness();
        MissileLauncher prefab = CreateLauncher("DestroyTemplate", out _, out _);
        GameObject leftSocket = new GameObject("MissileSocket_L");
        leftSocket.transform.SetParent(harness.Root.transform, false);
        GameObject rightSocket = new GameObject("MissileSocket_R");
        rightSocket.transform.SetParent(harness.Root.transform, false);
        MissileLauncher left = (MissileLauncher)InvokeMount(
            harness.Mount, "MountLauncher", prefab, "MissileSocket_L", "左");
        MissileLauncher right = (MissileLauncher)InvokeMount(
            harness.Mount, "MountLauncher", prefab, "MissileSocket_R", "右");
        SetPrivateField(harness.Mount, "leftLauncher", left);
        SetPrivateField(harness.Mount, "rightLauncher", right);
        left.FireSalvo(null);
        Missile liveMissile = MissileAt(left.Tubes[0]);
        Assert.That(liveMissile, Is.Not.Null);

        InvokeMount(harness.Mount, "OnDestroy");

        Assert.That(left == null, Is.True, "左侧发射器必须随 Mount 清理。");
        Assert.That(right == null, Is.True, "右侧发射器必须随 Mount 清理。");
        Assert.That(liveMissile != null, Is.True, "在飞弹不能随发射器销毁。");
    }

    [Test]
    public void MountInputForwardsTargetAndRestoresAfterDisable()
    {
        MountHarness harness = CreateMountHarness();
        InputAction leftAction = harness.Input.MechaActions.MissileLeft;
        InputAction rightAction = harness.Input.MechaActions.MissileRight;
        Assert.That(StartedCallbackCount(leftAction), Is.Zero);
        Assert.That(StartedCallbackCount(rightAction), Is.Zero);

        InvokeMount(harness.Mount, "OnEnable");
        Assert.That(StartedCallbackCount(leftAction), Is.EqualTo(1));
        Assert.That(StartedCallbackCount(rightAction), Is.EqualTo(1));

        InvokeMount(harness.Mount, "OnDisable");
        Assert.That(StartedCallbackCount(leftAction), Is.Zero);
        Assert.That(StartedCallbackCount(rightAction), Is.Zero);

        InvokeMount(harness.Mount, "OnEnable");
        InvokeMount(harness.Mount, "OnDisable");
        InvokeMount(harness.Mount, "OnEnable");
        Assert.That(StartedCallbackCount(leftAction), Is.EqualTo(1), "重复启停不能叠加左侧回调。");
        Assert.That(StartedCallbackCount(rightAction), Is.EqualTo(1), "重复启停不能叠加右侧回调。");

        InvokeMount(harness.Mount, "OnLeftStarted", default(InputAction.CallbackContext));
        Assert.That(harness.Left.FireCount, Is.EqualTo(1));
        Assert.That(harness.Left.LastTarget, Is.SameAs(harness.Target));
        Assert.That(harness.Right.FireCount, Is.Zero);

        InvokeMount(harness.Mount, "OnRightStarted", default(InputAction.CallbackContext));
        Assert.That(harness.Right.FireCount, Is.EqualTo(1));
        Assert.That(harness.Right.LastTarget, Is.SameAs(harness.Target));
        InvokeMount(harness.Mount, "OnDisable");
    }

    private MountHarness CreateMountHarness()
    {
        GameObject root = new GameObject("MountHarness");
        root.SetActive(false);
        spawned.Add(root);

        bool previousIgnore = LogAssert.ignoreFailingMessages;
        MechaPlayer mecha;
        try
        {
            LogAssert.ignoreFailingMessages = true;
            mecha = root.AddComponent<MechaPlayer>();
        }
        finally
        {
            LogAssert.ignoreFailingMessages = previousIgnore;
        }

        MechaSO data = ScriptableObject.CreateInstance<MechaSO>();
        createdData.Add(data);
        SetAutoProperty(mecha, "Data", data);
        PlayerInput input = root.GetComponent<PlayerInput>();
        input.EnsureInitialized();
        createdInputs.Add(input.InputAction);
        SetAutoProperty(mecha, "Input", input);
        SetAutoProperty(mecha, "Rigidbody", root.GetComponent<Rigidbody>());

        MechaLockOnDriver driver = root.AddComponent<MechaLockOnDriver>();
        SetAutoProperty(mecha, "LockOnDriver", driver);
        GameObject cameraObject = new GameObject("MountTestCamera");
        spawned.Add(cameraObject);
        Camera camera = cameraObject.AddComponent<Camera>();
        MechaLockOnController controller = new MechaLockOnController(
            input.MechaActions, root.transform, camera, new MechaLockOnData());
        SetAutoProperty(driver, "LockOnController", controller);
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 10f), "MountTarget");
        SetAutoProperty(controller, "CurrentTarget", target);

        MechaMissileMount mount = root.AddComponent<MechaMissileMount>();
        SetPrivateField(mount, "mecha", mecha);
        RecordingLauncher left = new RecordingLauncher();
        RecordingLauncher right = new RecordingLauncher();
        SetPrivateField(mount, "leftLauncher", left);
        SetPrivateField(mount, "rightLauncher", right);
        return new MountHarness
        {
            Root = root,
            Mount = mount,
            Mecha = mecha,
            Input = input,
            Left = left,
            Right = right,
            Target = target
        };
    }

    #endregion

    #region Helpers

    private static int StartedCallbackCount(InputAction action)
    {
        object callbackArray = typeof(InputAction).GetField(
            "m_OnStarted", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(action);
        object callbacks = callbackArray.GetType().GetField(
            "m_Callbacks", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(callbackArray);
        return (int)callbacks.GetType().GetField("length").GetValue(callbacks);
    }

    private static object InvokeMount(MechaMissileMount mount, string methodName, params object[] args)
    {
        return typeof(MechaMissileMount).GetMethod(
            methodName, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(mount, args);
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(
            fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, target.GetType().Name + " 没有名为 " + fieldName + " 的字段。");
        field.SetValue(target, value);
    }

    private sealed class RecordingLauncher : IMissileLauncher
    {
        public int FireCount;
        public Targetable LastTarget;

        public void Initialize(Transform fireOwner, Rigidbody ownerBody)
        {
        }

        public void FireSalvo(Targetable target)
        {
            FireCount++;
            LastTarget = target;
        }
    }

    private sealed class MountHarness
    {
        public GameObject Root;
        public MechaMissileMount Mount;
        public MechaPlayer Mecha;
        public PlayerInput Input;
        public RecordingLauncher Left;
        public RecordingLauncher Right;
        public Targetable Target;
    }

    // 序列化字段是 private set 的自动属性，测试只能从 backing field 注入。
    private static void SetAutoProperty(object target, string propertyName, object value)
    {
        FieldInfo field = target.GetType().GetField(
            "<" + propertyName + ">k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.That(field, Is.Not.Null, target.GetType().Name + " 没有名为 " + propertyName + " 的序列化字段。");
        field.SetValue(target, value);
    }
    // 造一个配置合法的发射器，供正常路径的用例复用。
    private MissileLauncher CreateLauncher(string name, out MissileTubeData[] tubes, out Rigidbody ownerBody)
    {
        GameObject root = new GameObject(name);
        root.transform.position = new Vector3(0f, IsolationHeight, 0f);
        spawned.Add(root);

        GameObject owner = new GameObject(name + "Owner");
        owner.transform.position = new Vector3(0f, IsolationHeight, 0f);
        spawned.Add(owner);
        ownerBody = owner.AddComponent<Rigidbody>();

        tubes = CreateTubeData();

        MissileLauncher launcher = root.AddComponent<MissileLauncher>();
        SetAutoProperty(launcher, "Tubes", tubes);
        SetAutoProperty(launcher, "MissilePrefab", missilePrefab);
        launcher.Initialize(owner.transform, ownerBody);
        return launcher;
    }

    // 六管各自带独立的 Muzzle 与 LoadedVisual，统一挂在隔离平面。
    private MissileTubeData[] CreateTubeData()
    {
        MissileTubeData[] tubes = new MissileTubeData[6];

        for (int i = 0; i < tubes.Length; i++)
        {
            GameObject muzzle = new GameObject("Muzzle_" + i);
            muzzle.transform.position = new Vector3(i * 0.5f, IsolationHeight, 0f);
            spawned.Add(muzzle);

            GameObject loaded = new GameObject("Loaded_" + i);
            loaded.transform.position = muzzle.transform.position;
            spawned.Add(loaded);

            MissileTubeData tube = new MissileTubeData();
            SetAutoProperty(tube, "Muzzle", muzzle.transform);
            SetAutoProperty(tube, "LoadedVisual", loaded);
            tubes[i] = tube;
        }

        return tubes;
    }

    // 只造一个不接在 launcher 上的病例：先套用完好的配置，再由调用方破坏一处。
    private void AssertConfigurationThrows(string fieldName, System.Action<MissileLauncher> corrupt)
    {
        GameObject root = new GameObject("BadLauncher");
        root.transform.position = new Vector3(0f, IsolationHeight, 0f);
        spawned.Add(root);

        GameObject owner = new GameObject("BadLauncherOwner");
        owner.transform.position = new Vector3(0f, IsolationHeight, 0f);
        spawned.Add(owner);

        MissileLauncher launcher = root.AddComponent<MissileLauncher>();
        SetAutoProperty(launcher, "Tubes", CreateTubeData());
        SetAutoProperty(launcher, "MissilePrefab", missilePrefab);
        corrupt(launcher);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => launcher.Initialize(owner.transform, owner.AddComponent<Rigidbody>()));

        Assert.That(exception.Message, Does.Contain(fieldName), "异常消息必须指明缺哪个字段。");
    }

    private PlayerInputAction CreateInput()
    {
        PlayerInputAction input = new PlayerInputAction();
        createdInputs.Add(input);
        return input;
    }

    private Targetable CreateTarget(Vector3 position, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.position = position;
        spawned.Add(go);
        return go.AddComponent<Targetable>();
    }

    private static int LiveMissileCount()
    {
        // prefab 根带 HideAndDontSave，只有真正出膛的实例才算数。
        return UnityEngine.Object.FindObjectsByType<Missile>(FindObjectsSortMode.None)
            .Count(missile => missile.hideFlags == HideFlags.None);
    }

    private static Missile MissileAt(MissileTubeData tube)
    {
        if (tube == null || tube.Muzzle == null)
        {
            return null;
        }

        Vector3 muzzlePosition = tube.Muzzle.position;
        foreach (Missile missile in UnityEngine.Object.FindObjectsByType<Missile>(FindObjectsSortMode.None))
        {
            if (missile.hideFlags != HideFlags.None)
            {
                continue;
            }

            // EditMode 下导弹不推进，位置就是出膛点。
            if ((missile.transform.position - muzzlePosition).sqrMagnitude < 1e-6f)
            {
                return missile;
            }
        }

        return null;
    }

    private static Targetable TargetOf(Missile missile)
    {
        FieldInfo field = typeof(Missile).GetField("target", BindingFlags.Instance | BindingFlags.NonPublic);
        return (Targetable)field.GetValue(missile);
    }

    private static void Advance(MissileLauncher launcher, float deltaTime)
    {
        // 测试显式推进时间，避免 EditMode 等待真实帧。
        typeof(MissileLauncher).GetMethod(
            "Advance",
            BindingFlags.Instance | BindingFlags.NonPublic).Invoke(launcher, new object[] { deltaTime });
    }


    #endregion
}