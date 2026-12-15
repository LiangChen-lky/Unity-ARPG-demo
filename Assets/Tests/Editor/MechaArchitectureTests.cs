using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

public class MechaArchitectureTests
{
    private const string MechaScriptRoot = "Assets/Scrips/Characters/MechaPlayer";
    private const string MissileScriptRoot = "Assets/Scrips/Weapons/Missiles";
    private const string EnemyScriptRoot = "Assets/Scrips/Characters/Enemy";

    [Test]
    public void OnlyThrusterAndGroundingWriteLinearVelocity()
    {
        Assert.That(
            FilesContaining("linearVelocity ="),
            Is.EquivalentTo(new[] { "MechaThruster.cs", "MechaGrounding.cs" }));
    }

    [Test]
    public void OnlyMovementStateRotatesTheBody()
    {
        Assert.That(
            FilesContaining("MoveRotation"),
            Is.EquivalentTo(new[] { "MechaMovementState.cs" }));
    }

    [Test]
    public void MechaStackDoesNotUseAddForce()
    {
        Assert.That(FilesContaining("AddForce"), Is.Empty);
        Assert.That(FilesContaining("VelocityChange"), Is.Empty);
    }

    [Test]
    public void OnlyMovementStateSamplesTheMotionCurve()
    {
        Assert.That(
            FilesContaining("TrySample"),
            Is.EquivalentTo(new[] { "MechaCurveSampler.cs", "MechaMovementState.cs" }));
    }

    [Test]
    public void OnlyMovementStateDispatchesPhysicsUpdate()
    {
        Assert.That(
            FilesContaining("PhysicsUpdateCurveSegment"),
            Is.EquivalentTo(new[] { "MechaMovementState.cs" }));
        Assert.That(
            FilesContaining("PhysicsUpdateInputSegment"),
            Is.EquivalentTo(new[] { "MechaMovementState.cs" }));
        Assert.That(
            FilesContaining("CurveSampler.IsActive"),
            Is.EquivalentTo(new[] { "MechaMovementState.cs" }));
    }

    [Test]
    public void CurveSamplerBeginAndStopArePaired()
    {
        Assert.That(
            FilesContaining("CurveSampler.Begin"),
            Is.EquivalentTo(FilesContaining("CurveSampler.Stop")));
    }

    [Test]
    public void MechaStackDoesNotSweepForHits()
    {
        // 判定属于弹丸（Weapons/Firearms）；机娘侧的命中只能通过 IHitReceiver 接收。
        Assert.That(FilesContaining("SphereCastAll"), Is.Empty);
    }

    [Test]
    public void MechaStackDoesNotConstructHitContext()
    {
        // 命中事实由攻击方（弹丸）构造，机娘状态机不许自己造一个假命中。
        Assert.That(FilesContaining("new HitContext"), Is.Empty);
    }

    [Test]
    public void MissileDomainDoesNotTouchMovementAuthority()
    {
        // 导弹是独立装备：它既不改角色运动权威，也不认识机娘状态机与具体敌人。
        string[] paths = Directory.GetFiles(ProjectPath(MissileScriptRoot), "*.cs", SearchOption.AllDirectories);
        Assert.That(paths.Length, Is.GreaterThan(0), MissileScriptRoot + " 下没有导弹脚本，护栏形同虚设。");

        foreach (string path in paths)
        {
            string source = File.ReadAllText(path);
            Assert.That(source, Does.Not.Contain("linearVelocity ="), Path.GetFileName(path));
            Assert.That(source, Does.Not.Contain("MoveRotation"), Path.GetFileName(path));
            Assert.That(source, Does.Not.Contain("AddForce"), Path.GetFileName(path));
            Assert.That(source, Does.Not.Contain("MechaMovementStateMachine"), Path.GetFileName(path));
            Assert.That(source, Does.Not.Contain("MechaFiringStateMachine"), Path.GetFileName(path));
            Assert.That(source, Does.Not.Contain("Enemy"), Path.GetFileName(path));
        }
    }

    [Test]
    public void MissilesReuseTheProjectileSweepInsteadOfTheirOwn()
    {
        // 命中判定只有一份：导弹借用 Projectile.TryFindHit，不另写一遍 SphereCastAll。
        string source = File.ReadAllText(ProjectPath(MissileScriptRoot + "/Missile.cs"));
        Assert.That(source, Does.Contain("Projectile.TryFindHit"));
        Assert.That(source, Does.Not.Contain("SphereCastAll"));
        Assert.That(source, Does.Contain("IHitReceiver"), "伤害只能经共享契约传递。");
        Assert.That(source, Does.Not.Contain("Enemy"));
    }

    [Test]
    public void MissileLauncherKeepsItsOwnRhythmAndKnowsNoCharacter()
    {
        // 齐射与冷却只由发射器实例字段驱动：不用静态状态、协程或全局事件，也不认识角色类型。
        string source = File.ReadAllText(ProjectPath(MissileScriptRoot + "/MissileLauncher.cs"));
        Assert.That(source, Does.Not.Contain("StartCoroutine"), "节奏由 Advance 推进，不用协程。");
        Assert.That(source, Does.Not.Contain("MechaPlayer"), "发射器不得依赖角色类型，才能换装到其他载体。");
        Assert.That(source, Does.Not.Contain("CurrentTarget"), "目标由调用方传入，发射器不自己找目标。");
    }

    [Test]
    public void MissileLauncherIsTheOnlyOwnerOfItsRhythm()
    {
        // 齐射计时只允许出现在发射器里，导弹与挂载都不许自己数间隔。
        Assert.That(
            FilesContainingUnder(MissileScriptRoot, "LaunchInterval"),
            Is.EquivalentTo(new[] { "MissileLauncher.cs" }),
            "LaunchInterval 只属于 MissileLauncher。");
    }

    [Test]
    public void MissileMountOnlyReadsIntentAndTarget()
    {
        // 读取并检查导弹挂载源码。
        string source = File.ReadAllText(ProjectPath(MechaScriptRoot + "/Utilities/Weapons/MechaMissileMount.cs"));
        Assert.That(source, Does.Not.Contain("InputSystem"), "导弹触发走 MechaIntent 电平。");
        Assert.That(source, Does.Not.Contain("MechaActions"), "动作表属于输入所有者。");
        Assert.That(source, Does.Not.Contain("LockOnController"), "目标由 IMechaAgent.AttackTarget 给出。");
        Assert.That(source, Does.Not.Contain("MechaPlayer"), "挂载只依赖 IMechaAgent，供玩家与敌人共用。");
        Assert.That(source, Does.Contain("RuntimeData.Intent.Missile"), "必须消费意图电平。");
    }

    [Test]
    public void MissileMountOnlyForwardsInputAndTarget()
    {
        // Mount 不判断能否发射、不数间隔、不碰移动或射击状态。
        string source = File.ReadAllText(ProjectPath(MechaScriptRoot + "/Utilities/Weapons/MechaMissileMount.cs"));
        Assert.That(source, Does.Not.Contain("LaunchInterval"), "节奏属于发射器。");
        Assert.That(source, Does.Not.Contain("Cooldown"), "冷却属于发射器。");
        Assert.That(source, Does.Not.Contain("MovementStateMachine"), "导弹与移动状态无关。");
        Assert.That(source, Does.Not.Contain("FiringStateMachine"), "导弹与射击状态无关。");
        Assert.That(source, Does.Not.Contain("Equip"), "本轮不实现换装入口。");
    }

    [Test]
    public void MissileInputsLiveOnlyInTheMechaMap()
    {
        // 左右导弹是机娘专属动作，ARPG 旧栈的动作表不许被改动。
        string asset = File.ReadAllText(ProjectPath(
            "Assets/InputActions/Character/Player/PlayerInputAction.inputactions"));
        int leftCount = CountBindingsFor(asset, "MissileLeft");
        int rightCount = CountBindingsFor(asset, "MissileRight");
        Assert.That(leftCount, Is.EqualTo(1), "MissileLeft 只能有一个绑定。");
        Assert.That(rightCount, Is.EqualTo(1), "MissileRight 只能有一个绑定。");
    }

    [Test]
    public void StateMachinesDependOnTheAgentContract()
    {
        // 扫描状态机子树中的具体玩家宿主引用。
        Assert.That(
            FilesContainingUnder(MechaScriptRoot + "/StateMachine", "MechaPlayer"),
            Is.Empty,
            "状态机子树不得引用具体宿主 MechaPlayer。");
    }

    [Test]
    public void FiringTreeDoesNotTouchInputActions()
    {
        // 扫描射击树中的输入动作依赖。
        Assert.That(
            FilesContainingUnder(MechaScriptRoot + "/StateMachine/Firing", "MechaActions"),
            Is.Empty);
        Assert.That(
            FilesContainingUnder(MechaScriptRoot + "/StateMachine/Firing", "InputSystem"),
            Is.Empty);
    }

    [Test]
    public void InputIsCollectedByTheCompositionRoot()
    {
        // 扫描状态机中的意图读取器引用。
        Assert.That(
            FilesContainingUnder(MechaScriptRoot + "/StateMachine", "IntentReader"),
            Is.Empty);
    }

    [Test]
    public void EachCharacterStackHasOneVelocityAuthority()
    {
        // 扫描敌人的速度直接赋值。
        Assert.That(
            FilesContainingUnder(EnemyScriptRoot, "linearVelocity ="),
            Is.Empty,
            "敌人的速度必须经 MechaThruster 写入。");
    }

    [Test]
    public void EnemyDoesNotConstructHitContext()
    {
        // 扫描敌人的命中构造。
        Assert.That(FilesContainingUnder(EnemyScriptRoot, "new HitContext"), Is.Empty);
    }

    [Test]
    public void MovementTreeDoesNotKnowTheCamera()
    {
        // 扫描运动树中的相机引用。
        Assert.That(
            FilesContainingUnder(MechaScriptRoot + "/StateMachine/Movement", "Camera"),
            Is.Empty);
    }

    [Test]
    public void HitFilteringIsGeometryAndFactionNotLayers()
    {
        // 检查弹丸的命中过滤规则。
        string source = File.ReadAllText(ProjectPath("Assets/Scrips/Weapons/Firearms/Projectile.cs"));
        Assert.That(source, Does.Not.Contain("LayerMask"), "弹丸不得用图层过滤命中。");
        Assert.That(source, Does.Contain("HitFaction"), "阵营判定必须经 Targetable 的 Faction。");
    }

    [Test]
    public void FactionHasExactlyOneSource()
    {
        // 扫描独立的阵营组件。
        Assert.That(
            FilesContainingUnder("Assets/Scrips/Weapons", "HitFactionMember"),
            Is.Empty,
            "没有 HitFactionMember 这种组件，阵营只在 Targetable 上。");
    }

    [Test]
    public void MechaCommentsOnlyLabelCodeBlocks()
    {
        // 扫描所有机娘源码的注释。
        string[] paths = Directory.GetFiles(ProjectPath(MechaScriptRoot), "*.cs", SearchOption.AllDirectories);

        // 逐行检查注释形式。
        foreach (string path in paths)
        {
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                string comment = lines[i].TrimStart();
                if (!comment.StartsWith("//"))
                {
                    continue;
                }

                string location = path + ":" + (i + 1);
                Assert.That(comment.StartsWith("///"), Is.False, location);
                Assert.That(comment, Does.Not.Contain("："), location);
                Assert.That(comment, Does.Not.Contain("实测"), location);
                Assert.That(comment, Does.Not.Contain("曾经"), location);
                Assert.That(comment, Does.Not.Contain("刻意"), location);
                Assert.That(comment, Does.Match(@"^// [^。\r\n]+。$"), location);
            }
        }
    }

    // 逐个机娘脚本读源码，按「哪些文件出现了该 token」判定，新增违规文件会被抓住。
    private static string[] FilesContaining(string token)
    {
        return FilesContainingUnder(MechaScriptRoot, token);
    }

    // 只数绑定条目：action 定义块里也会出现同名，数 token 会重复计算。
    private static int CountBindingsFor(string asset, string actionName)
    {
        string token = "\"action\": \"" + actionName + "\"";
        return CountOccurrences(asset, token);
    }

    // 数某个 token 在文本里出现的次数，用于断言绑定没有重复。
    private static int CountOccurrences(string text, string token)
    {
        int count = 0;
        int index = text.IndexOf(token, System.StringComparison.Ordinal);
        while (index >= 0)
        {
            count++;
            index = text.IndexOf(token, index + token.Length, System.StringComparison.Ordinal);
        }

        return count;
    }

    // 同一套扫描，用于机娘目录以外的域（例如 Weapons/Missiles）。
    private static string[] FilesContainingUnder(string relativeRoot, string token)
    {
        string root = ProjectPath(relativeRoot);
        string[] paths = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories);
        if (paths.Length == 0)
        {
            throw new DirectoryNotFoundException(root + " 下没有脚本，护栏形同虚设。");
        }

        List<string> matches = new List<string>();
        foreach (string path in paths)
        {
            if (File.ReadAllText(path).Contains(token))
            {
                matches.Add(Path.GetFileName(path));
            }
        }

        return matches.ToArray();
    }

    private static string ProjectPath(string relativePath)
    {
        return Path.Combine(Directory.GetParent(Application.dataPath).FullName, relativePath);
    }
}
