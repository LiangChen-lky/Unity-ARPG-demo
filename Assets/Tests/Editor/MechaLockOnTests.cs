using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public class MechaLockOnTests
{
    private const string MechaAssetPath = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";
    private const int TargetLayer = 8;

    private Camera testCamera;
    private Transform origin;
    private TargetingService targetingService;
    private MechaLockOnData data;

    private readonly List<GameObject> createdObjects = new List<GameObject>();
    private readonly List<PlayerInputAction> createdInputs = new List<PlayerInputAction>();

    [SetUp]
    public void SetUp()
    {
        testCamera = CreateObject("TestCamera").AddComponent<Camera>();
        testCamera.transform.position = Vector3.zero;
        testCamera.transform.rotation = Quaternion.identity;

        // 视口偏移依赖宽高比，固定 16:9 让断言与屏幕设置无关。
        testCamera.aspect = 16f / 9f;

        origin = CreateObject("Origin").transform;
        origin.position = Vector3.zero;

        targetingService = new TargetingService();
        data = new MechaLockOnData();
    }

    [TearDown]
    public void TearDown()
    {
        // 只销毁本用例创建的对象：FindObjectsByType 会把场景里真实的敌人一起删掉。
        foreach (GameObject created in createdObjects)
        {
            if (created != null)
            {
                UnityEngine.Object.DestroyImmediate(created);
            }
        }

        createdObjects.Clear();

        // Dispose() 内部走 Object.Destroy，在 EditMode 会刷错误；这里直接销毁底层资产。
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
    public void PicksTheCandidateNearestToScreenCenter()
    {
        Targetable center = CreateTarget(new Vector3(0f, 0f, 10f));
        CreateTarget(new Vector3(2f, 0f, 10f));

        Targetable best = FindBestInRect();

        Assert.That(best, Is.SameAs(center));
    }

    [Test]
    public void IgnoresCandidatesOutsideTheRect()
    {
        // 60° 垂直 FOV、16:9 下横向 7 m@10 m 对应视口偏移约 0.34，已在 0.3 半宽之外。
        CreateTarget(new Vector3(7f, 0f, 10f));

        Targetable best = FindBestInRect();

        Assert.That(best, Is.Null, "矩形外的目标不该被锁定。");
    }

    [Test]
    public void IgnoresCandidatesBeyondMaximumDistance()
    {
        // 100 m 已在 30 m 搜索球之外，连候选都收不到。
        CreateTarget(new Vector3(0f, 0f, 100f));

        Targetable best = FindBestInRect();

        Assert.That(best, Is.Null, "超出最大锁定距离的目标不该被选中。");
    }

    [Test]
    public void IgnoresUnavailableCandidates()
    {
        Targetable target = CreateTarget(new Vector3(0f, 0f, 10f));
        target.SetAvailable(false);

        Targetable best = FindBestInRect();

        Assert.That(best, Is.Null, "失效目标不该被选中。");
    }

    [Test]
    public void TiesOnViewportDistanceAreBrokenByWorldDistance()
    {
        // 这两个位置的视口横向偏移同为 0.0974（已实测位相等），只有世界距离不同。
        CreateTarget(new Vector3(2f, 0f, 10f));
        Targetable nearer = CreateTarget(new Vector3(1f, 0f, 5f));

        Targetable best = FindBestInRect();

        Assert.That(best, Is.SameAs(nearer), "视口距离打平时应由世界距离决胜，不依赖物理查询顺序。");
    }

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

    [Test]
    public void ReleasingTheCameraReselectsWithoutHysteresis()
    {
        Targetable left = CreateTarget(new Vector3(0f, 0f, 10f));
        Targetable right = CreateTarget(new Vector3(1f, 0f, 10f));

        MechaLockOnController controller = CreateController();
        controller.ToggleLock();
        Assert.That(controller.CurrentTarget, Is.SameAs(left), "首次锁定应选屏幕中心的目标。");

        // 交换位置：当前目标落到视口偏移 0.049，另一个补到 0.007。
        left.transform.position = new Vector3(1f, 0f, 10f);
        right.transform.position = new Vector3(0.15f, 0f, 10f);
        Physics.SyncTransforms();

        // 在动期间：0.049 - 0.08 为负，迟滞挡住切换。
        controller.Update(true);
        Assert.That(controller.CurrentTarget, Is.SameAs(left), "在动期间迟滞应挡住切换。");

        // 松手那一帧：无迟滞重选，改锁更靠中心的目标。
        controller.Update(false);
        Assert.That(controller.CurrentTarget, Is.SameAs(right), "松手那一帧应无迟滞地重选到中心目标。");
    }

    [Test]
    public void SwitchNeedsViewportAdvantage()
    {
        // 2 m 横向 @10 m ⇒ 视口偏移约 0.097；0 m ⇒ 0。差值 0.097 刚好越过默认迟滞 0.08。
        Targetable current = CreateTarget(new Vector3(2f, 0f, 10f));
        Targetable closer = CreateTarget(new Vector3(0f, 0f, 10f));

        Targetable notEnough = FindSwitchTarget(current, 0.9f);
        Assert.That(notEnough, Is.Null, "优势不足时不该切换。");

        Targetable switched = FindSwitchTarget(current, data.SwitchViewportAdvantage);
        Assert.That(switched, Is.SameAs(closer));
    }

    [Test]
    public void SwitchIgnoresCurrentTargetEvenWhenItIsTheBest()
    {
        Targetable current = CreateTarget(new Vector3(0f, 0f, 10f));
        CreateTarget(new Vector3(2f, 0f, 10f));

        // 当前目标就在正中（视口距离 0），若没被排除就一定会被选中；返回 null 才算排除生效。
        Targetable switched = FindSwitchTarget(current, 0f);

        Assert.That(switched, Is.Null, "当前目标必须被排除，否则会「切换到自己」。");
    }

    [Test]
    public void SwitchPicksAnyCandidateWhenCurrentLeftTheRect()
    {
        // 当前目标在 0.34，已在矩形外；此时矩形内候选一律算更优。
        Targetable current = CreateTarget(new Vector3(7f, 0f, 10f));
        Targetable inside = CreateTarget(new Vector3(2f, 0f, 10f));

        Targetable switched = FindSwitchTarget(current, data.SwitchViewportAdvantage);

        Assert.That(switched, Is.SameAs(inside), "当前目标出框后应立刻改锁矩形内的候选。");
    }

    [Test]
    public void LeavingTheRectKeepsTheLockModeOnButClearsCurrentTarget()
    {
        CreateTarget(new Vector3(0f, 0f, 10f));
        MechaLockOnController controller = CreateController();
        controller.ToggleLock();
        Assert.That(controller.IsLockedOn, Is.True);
        Assert.That(controller.CurrentTarget, Is.Not.Null);

        // 相机转开 40°，目标被推到矩形外。
        testCamera.transform.rotation = Quaternion.Euler(0f, -40f, 0f);
        controller.Update(true);

        Assert.That(controller.IsLockedOn, Is.True, "中键是锁定模式的唯一开关，转开视角不该关掉模式。");
        Assert.That(controller.CurrentTarget, Is.Null, "目标出框后不再可操作，相机与瞄准都不该跟。");
    }

    [Test]
    public void TurningBackRestoresCurrentTargetWithoutPressingAgain()
    {
        CreateTarget(new Vector3(0f, 0f, 10f));
        MechaLockOnController controller = CreateController();
        controller.ToggleLock();

        testCamera.transform.rotation = Quaternion.Euler(0f, -40f, 0f);
        controller.Update(true);
        Assert.That(controller.CurrentTarget, Is.Null);

        testCamera.transform.rotation = Quaternion.identity;
        controller.Update(true);

        Assert.That(controller.IsLockedOn, Is.True);
        Assert.That(controller.CurrentTarget, Is.Not.Null, "转回目标后应自动恢复，不需要再按中键。");
    }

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

    [Test]
    public void TogglingOffClearsBothModeAndTarget()
    {
        CreateTarget(new Vector3(0f, 0f, 10f));
        MechaLockOnController controller = CreateController();
        controller.ToggleLock();
        Assert.That(controller.IsLockedOn, Is.True);

        controller.ToggleLock();

        Assert.That(controller.IsLockedOn, Is.False, "中键第二次按下必须关掉锁定模式。");
        Assert.That(controller.CurrentTarget, Is.Null);

        // 只验证关闭当帧；下一帧软锁会重新选中目标，见 TurningOffLockLeavesTheSoftTargetNextFrame。
    }

    [Test]
    public void InvalidTargetIsReplacedByAnotherCandidateWhileModeStaysOn()
    {
        Targetable first = CreateTarget(new Vector3(0f, 0f, 10f));
        MechaLockOnController controller = CreateController();
        controller.ToggleLock();
        Assert.That(controller.CurrentTarget, Is.SameAs(first));

        first.SetAvailable(false);
        Targetable second = CreateTarget(new Vector3(1f, 0f, 10f));
        controller.Update(false);

        Assert.That(controller.IsLockedOn, Is.True, "目标失效不该关掉锁定模式。");
        Assert.That(controller.CurrentTarget, Is.SameAs(second), "矩形内还有候选时应自动接上。");
    }

    [Test]
    public void LosingTheLastTargetKeepsTheModeOnUntilToggledOff()
    {
        Targetable only = CreateTarget(new Vector3(0f, 0f, 10f));
        MechaLockOnController controller = CreateController();
        controller.ToggleLock();

        only.SetAvailable(false);
        controller.Update(false);

        Assert.That(controller.IsLockedOn, Is.True, "没有候选时停在「已锁定但无目标」，模式仍开着。");
        Assert.That(controller.CurrentTarget, Is.Null);
    }

    [Test]
    public void IsInsideLockRectAcceptsTargetsWithinTheRect()
    {
        Targetable target = CreateTarget(new Vector3(2f, 0f, 10f));

        Assert.That(targetingService.IsInsideLockRect(testCamera, data.ViewportSize, target), Is.True);
    }

    [Test]
    public void IsInsideLockRectRejectsTargetsOutsideTheRect()
    {
        Targetable target = CreateTarget(new Vector3(7f, 0f, 10f));

        Assert.That(targetingService.IsInsideLockRect(testCamera, data.ViewportSize, target), Is.False);
    }

    [Test]
    public void IsInsideLockRectRejectsTargetsBehindTheCamera()
    {
        Targetable target = CreateTarget(new Vector3(0f, 0f, -10f));

        Assert.That(
            targetingService.IsInsideLockRect(testCamera, data.ViewportSize, target),
            Is.False,
            "相机平面之后的目标视口坐标会翻转，必须按出框处理。");
    }

    [Test]
    public void MechaAssetSerializesEveryLockOnField()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null, "找不到 MechaSO：" + MechaAssetPath);
        Assert.That(mecha.LockOnData, Is.Not.Null, "MechaSO 上没有 LockOnData。");

        SerializedObject serialized = new SerializedObject(mecha);
        SerializedProperty lockOn = serialized.FindProperty("<LockOnData>k__BackingField");
        Assert.That(lockOn, Is.Not.Null, "Mecha.asset 里没有 LockOnData 段。");

        HashSet<string> names = new HashSet<string>();
        SerializedProperty child = lockOn.Copy();
        SerializedProperty end = child.GetEndProperty();
        bool enterChildren = true;
        while (child.NextVisible(enterChildren) && !SerializedProperty.EqualContents(child, end))
        {
            enterChildren = false;
            names.Add(child.name);
        }

        // 自动属性在序列化里叫 <Name>k__BackingField。
        Assert.That(
            names,
            Is.EquivalentTo(new[]
            {
                "<ViewportSize>k__BackingField",
                "<MaximumDistance>k__BackingField",
                "<TargetLayerMask>k__BackingField",
                "<SwitchViewportAdvantage>k__BackingField",
                "<SwitchPullSmoothTime>k__BackingField",
                "<SwitchPullDamping>k__BackingField",
                "<SwitchSnapDuration>k__BackingField",
                "<FollowResumeDelay>k__BackingField",
                "<LookMotionThreshold>k__BackingField",
                "<FollowDeadZone>k__BackingField",
                "<FollowSmoothTime>k__BackingField",
                "<LockedAxisAccelTime>k__BackingField",
                "<PivotBaseRate>k__BackingField",
                "<PivotSpeedDecrease>k__BackingField",
                "<PivotMaxSpeed>k__BackingField",
                "<PivotMaxDampTime>k__BackingField",
            }),
            "资产里缺字段时该字段会退回代码默认值，改配参数会失效。");
    }

    [Test]
    public void MechaAssetAuthorsUsableLockOnValues()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null);

        MechaLockOnData lockOn = mecha.LockOnData;
        Assert.That(
            lockOn.TargetLayerMask.value,
            Is.Not.Zero,
            "可锁定层为 0 时物理查询永远命中不到，锁定会彻底失效。");
        Assert.That(lockOn.MaximumDistance, Is.GreaterThan(0f));
        Assert.That(lockOn.ViewportSize.x, Is.InRange(0.01f, 1f));
        Assert.That(lockOn.ViewportSize.y, Is.InRange(0.01f, 1f));
        Assert.That(lockOn.SwitchViewportAdvantage, Is.GreaterThanOrEqualTo(0f));
        Assert.That(lockOn.SwitchPullSmoothTime, Is.GreaterThan(0f));
        Assert.That(lockOn.SwitchPullDamping, Is.InRange(0.1f, 1f));
        Assert.That(lockOn.SwitchSnapDuration, Is.GreaterThanOrEqualTo(0f));
        Assert.That(lockOn.LockedAxisAccelTime, Is.GreaterThan(0f));
        Assert.That(lockOn.PivotBaseRate, Is.InRange(0.01f, 1f));
        Assert.That(lockOn.PivotSpeedDecrease, Is.InRange(0f, 0.9f));
        Assert.That(lockOn.PivotMaxSpeed, Is.GreaterThanOrEqualTo(5f));
        Assert.That(lockOn.PivotMaxDampTime, Is.GreaterThanOrEqualTo(0.1f));
    }

    [Test]
    public void InputAssetBindsMechaLookToMouseDelta()
    {
        PlayerInputAction input = CreateInput();

        InputAction look = input.Mecha.Look;
        Assert.That(look.type, Is.EqualTo(InputActionType.Value));
        Assert.That(look.bindings[0].path, Is.EqualTo("<Mouse>/delta"));
    }

    [Test]
    public void InputAssetBindsMechaLockOnToMiddleButton()
    {
        PlayerInputAction input = CreateInput();

        InputAction lockOn = input.Mecha.LockOn;
        Assert.That(lockOn.type, Is.EqualTo(InputActionType.Button));
        Assert.That(lockOn.bindings[0].path, Is.EqualTo("<Mouse>/middleButton"));
    }

    private Targetable FindBestInRect()
    {
        return targetingService.FindBestTargetInRect(
            origin.position, testCamera, data.ViewportSize, data.MaximumDistance, data.TargetLayerMask);
    }

    private Targetable FindSwitchTarget(Targetable current, float viewportAdvantage)
    {
        return targetingService.FindSwitchTarget(
            origin.position,
            testCamera,
            data.ViewportSize,
            data.MaximumDistance,
            data.TargetLayerMask,
            current,
            viewportAdvantage);
    }

    private PlayerInputAction CreateInput()
    {
        PlayerInputAction input = new PlayerInputAction();
        createdInputs.Add(input);
        return input;
    }

    private MechaLockOnController CreateController()
    {
        return new MechaLockOnController(
            CreateInput().Mecha, origin, testCamera, data);
    }

    private GameObject CreateObject(string name)
    {
        GameObject created = new GameObject(name);
        createdObjects.Add(created);
        return created;
    }

    private Targetable CreateTarget(Vector3 position)
    {
        GameObject targetObject = CreateObject("Target");
        targetObject.layer = TargetLayer;
        targetObject.transform.position = position;

        SphereCollider sphere = targetObject.AddComponent<SphereCollider>();
        sphere.radius = 0.4f;

        Targetable target = targetObject.AddComponent<Targetable>();

        // 物理查询读的是同步过的变换，移动后不刷新就查不到新位置。
        Physics.SyncTransforms();
        return target;
    }
}
