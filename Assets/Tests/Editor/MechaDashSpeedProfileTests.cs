using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class MechaDashSpeedProfileTests
{
    private const string MechaAssetPath = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";

    // 冲刺要冲得出去：峰值明显高于 Sprint，否则玩家看不出和跑的区别；两段斜坡要能装进剪辑。
    [Test]
    public void MechaAssetAuthorsAnAggressiveDashProfile()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null);

        MechaDashData dashData = mecha.ManeuverData.DashData;
        MechaSprintData sprintData = mecha.ManeuverData.SprintData;

        // 1.3 倍是视觉下限：低于它冲刺与 Sprint 的位移差不到 20%，屏幕上分不出来。
        Assert.That(dashData.PeakSpeed, Is.GreaterThan(sprintData.Speed * 1.3f));
        // 加速段必须跨过两个物理步，否则会被采样直接跳过（曾经的 0.01 s 就是这样失效的）。
        Assert.That(dashData.AccelDuration, Is.GreaterThanOrEqualTo(2f * Time.fixedDeltaTime));
        Assert.That(dashData.DecelDuration, Is.GreaterThan(0f));
    }

    [Test]
    public void DashAnimationCanHostBothRamps()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null);

        MechaDashData dashData = mecha.ManeuverData.DashData;

        Assert.That(dashData.Animation, Is.Not.Null);
        Assert.That(dashData.Animation.Clip, Is.Not.Null, "冲刺剪辑缺失：进 Dash 即抛。");
        Assert.That(
            dashData.AccelDuration + dashData.DecelDuration,
            Is.LessThanOrEqualTo(dashData.Animation.Clip.length),
            "两段斜坡超过剪辑时长，峰值段会被挤没。");
    }
}
