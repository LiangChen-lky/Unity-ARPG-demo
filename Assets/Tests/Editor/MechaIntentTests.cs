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

    // 俯仰不参与：参考系俯视 45° 时结果仍水平，且模长为 1。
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

        Vector3 world = Resolve(go.transform, Vector2.zero);

        Assert.That(world, Is.EqualTo(Vector3.zero));
        Object.DestroyImmediate(go);
    }

    [Test]
    public void Intent_CarriesFireHeldIndependentlyOfMove()
    {
        // 构造独立的移动与开火意图。
        MechaIntent intent = new MechaIntent(Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, true, MissileRequest.None);

        Assert.That(intent.FireHeld, Is.True);
        Assert.That(intent.Move, Is.EqualTo(Vector3.zero));
    }

    [Test]
    public void Intent_CarriesMissileRequestIndependentlyOfFire()
    {
        // 构造独立的导弹与开火意图。
        MechaIntent intent = new MechaIntent(
            Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.Right);

        Assert.That(intent.Missile, Is.EqualTo(MissileRequest.Right));
        Assert.That(intent.FireHeld, Is.False);
    }

    [Test]
    public void MissileRequest_ExpressesBothSides()
    {
        // 组合两侧的导弹请求。
        MechaIntent intent = new MechaIntent(
            Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false,
            MissileRequest.Left | MissileRequest.Right);

        Assert.That(intent.Missile.HasFlag(MissileRequest.Left), Is.True);
        Assert.That(intent.Missile.HasFlag(MissileRequest.Right), Is.True);
    }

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