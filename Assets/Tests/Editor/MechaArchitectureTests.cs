using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

public class MechaArchitectureTests
{
    private const string MechaScriptRoot = "Assets/Scrips/Characters/MechaPlayer";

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

    // 逐个机娘脚本读源码，按「哪些文件出现了该 token」判定，新增违规文件会被抓住。
    private static string[] FilesContaining(string token)
    {
        string root = ProjectPath(MechaScriptRoot);
        string[] paths = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories);
        if (paths.Length == 0)
        {
            throw new DirectoryNotFoundException(root + " 下没有机娘脚本，护栏形同虚设。");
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
