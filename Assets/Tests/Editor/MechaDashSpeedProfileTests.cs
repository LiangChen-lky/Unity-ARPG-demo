using NUnit.Framework;
using UnityEditor;

public class MechaDashSpeedProfileTests
{
    private const string MechaAssetPath = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";

    // 峰值必须明显高于 Sprint，否则 Sprint 中冲刺看不出加速；两段斜坡要能装进剪辑。
    [Test]
    public void MechaAssetAuthorsAnAggressiveDashProfile()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null);

        MechaDashData dashData = mecha.ManeuverData.DashData;
        MechaSprintData sprintData = mecha.ManeuverData.SprintData;

        Assert.That(dashData.PeakSpeed, Is.GreaterThanOrEqualTo(sprintData.Speed * 2f));
        Assert.That(dashData.AccelDuration, Is.GreaterThan(0f));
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
