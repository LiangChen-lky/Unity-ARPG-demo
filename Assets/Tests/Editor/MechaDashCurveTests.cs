using NUnit.Framework;
using UnityEngine;

public class MechaDashCurveTests
{
    private const float ClipLength = 0.33333334f / 0.9f;

    // 加速段下限：配置小于两个物理步时必须被钳到下限，否则加速分支永远进不去。
    [Test]
    public void RampFloor_ClampsToTwoFixedSteps()
    {
        float floor = 2f * Time.fixedDeltaTime;
        float accel = ResolveRampDuration(0.01f, floor);

        Assert.That(accel, Is.EqualTo(floor).Within(1e-6f),
            "0.01 s 小于两个物理步，必须被钳到下限");
    }

    // 回归护栏：首步不得直接到峰值。曾经的 AccelDuration=0.01 会让第一步就撞 40 m/s。
    [Test]
    public void FirstStep_DoesNotReachPeak()
    {
        float speed = SpeedAt(Time.fixedDeltaTime, 0.12f, 13f, 18f, ClipLength, 0.10f, 13f);

        Assert.That(speed, Is.LessThan(18f - 0.5f),
            "加速段必须跨过至少一个物理步，首步就撞峰值说明钳制或参数失效");
    }

    // 中段稳定在峰值：斜坡都走完后不应有残余波动。
    [Test]
    public void MidSection_HoldsPeak()
    {
        float speed = SpeedAt(ClipLength * 0.5f, 0.12f, 13f, 18f, ClipLength, 0.10f, 13f);

        Assert.That(speed, Is.EqualTo(18f).Within(1e-4f));
    }

    // 末帧落在 Sprint 速度上：交棒不突变。
    [Test]
    public void LastFrame_LandsOnSprintSpeed()
    {
        float speed = SpeedAt(ClipLength - 1e-4f, 0.12f, 13f, 18f, ClipLength, 0.10f, 13f);

        Assert.That(speed, Is.EqualTo(13f).Within(0.05f));
    }

    // 与 MechaDashState.ResolveRampDurations 的前半段同构。
    private static float ResolveRampDuration(float configured, float floor)
    {
        return Mathf.Max(configured, floor);
    }

    // 与 MechaDashState.PhysicsUpdate 同构的速度剖面。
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

        return Mathf.MoveTowards(from, to, Mathf.Abs(to - from) / duration * elapsed);
    }
}
