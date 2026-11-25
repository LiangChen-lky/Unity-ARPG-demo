using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class MissileLauncherTests
{
    // 发射器一律放在高空隔离面，避免撞到 MechaSandbox 场景里的地形和道具。
    private const float IsolationHeight = 1000f;

    private readonly List<GameObject> spawned = new List<GameObject>();
    private readonly List<PlayerInputAction> createdInputs = new List<PlayerInputAction>();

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
    }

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
        // 每枚出膛时各读一次角色速度，出膛后改速度不再影响在飞弹。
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
            Is.EqualTo(new Vector3(-5f, 2f, 0f) + Vector3.forward * second.LaunchSpeed),
            "第二发必须继承它自己出膛那一刻的速度。");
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
        // 忙碌输入既不新增导弹，也不覆盖本轮目标。
        Targetable first = CreateTarget(new Vector3(0f, IsolationHeight, 60f), "First");
        Targetable second = CreateTarget(new Vector3(0f, IsolationHeight, -60f), "Second");

        MissileLauncher launcher = CreateLauncher("Left", out MissileTubeData[] tubes, out _);

        launcher.FireSalvo(first);
        int countAfterFirst = LiveMissileCount();
        launcher.FireSalvo(second);

        Assert.That(LiveMissileCount(), Is.EqualTo(countAfterFirst));
        Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Salvo));
        Assert.That(TargetOf(MissileAt(tubes[0])), Is.SameAs(first), "忙碌时的输入不得覆盖本轮目标。");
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
        // 冷却中不接受新批次，也不提前装填。
        MissileLauncher launcher = CreateLauncher("Left", out MissileTubeData[] tubes, out _);

        launcher.FireSalvo(null);
        for (int i = 0; i < 5; i++)
        {
            Advance(launcher, launcher.LaunchInterval);
        }

        int countAfterSalvo = LiveMissileCount();
        launcher.FireSalvo(null);

        Assert.That(LiveMissileCount(), Is.EqualTo(countAfterSalvo));
        Assert.That(launcher.State, Is.EqualTo(MissileLauncherState.Cooldown));
        Assert.That(tubes.All(tube => !tube.LoadedVisual.activeSelf), Is.True);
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
    public void TwoLauncherInstancesAreIndependent()
    {
        // 左右两舱状态完全独立：左舱齐射期间右舱照常接受。
        MissileLauncher left = CreateLauncher("Left", out MissileTubeData[] leftTubes, out _);
        MissileLauncher right = CreateLauncher("Right", out MissileTubeData[] rightTubes, out _);

        left.FireSalvo(null);
        Advance(left, left.LaunchInterval);

        right.FireSalvo(null);

        Assert.That(right.State, Is.EqualTo(MissileLauncherState.Salvo));
        Assert.That(MissileAt(rightTubes[0]), Is.Not.Null, "右舱必须能有自己的第一发。");
        Assert.That(MissileAt(leftTubes[1]), Is.Not.Null, "左舱进度不得被右舱重置。");

        // 右舱装填只恢复右舱。
        for (int i = 0; i < 5; i++)
        {
            Advance(right, right.LaunchInterval);
        }

        Assert.That(right.State, Is.EqualTo(MissileLauncherState.Cooldown));
        Assert.That(left.State, Is.EqualTo(MissileLauncherState.Salvo), "右舱冷却不得改变左舱状态。");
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

        // 序列化字段是 private set 的自动属性，测试只能从 backing field 注入。
    private static void SetAutoProperty(object target, string propertyName, object value)
    {
        FieldInfo field = target.GetType().GetField(
            "<" + propertyName + ">k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.That(field, Is.Not.Null, target.GetType().Name + " 没有名为 " + propertyName + " 的序列化字段。");
        field.SetValue(target, value);
    }
}