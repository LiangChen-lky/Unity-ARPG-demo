using NUnit.Framework;
using UnityEditor;

/// <summary>
/// 验证 Mecha.asset 填好了软 / 硬两条着陆动画（缺 Clip 时落地播放即抛）。
/// </summary>
public class MechaFallLandingTests
{
    private const string MechaAssetPath = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";

    [Test]
    public void MechaAssetProvidesBothLandingAnimations()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);

        Assert.That(mecha, Is.Not.Null);

        MechaLandingData landingData = mecha.GroundedData.LandingData;

        Assert.That(landingData.LightAnimation, Is.Not.Null);
        Assert.That(
            landingData.LightAnimation.Clip,
            Is.Not.Null,
            "软着陆动画缺失：播放时会抛，落地即报错。");
        Assert.That(landingData.LightAnimation.Clip.name, Does.Contain("LightLand"));

        Assert.That(landingData.HardAnimation, Is.Not.Null);
        Assert.That(
            landingData.HardAnimation.Clip,
            Is.Not.Null,
            "硬着陆动画缺失：播放时会抛，重落地即报错。");
        Assert.That(landingData.HardAnimation.Clip.name, Does.Contain("HardLand"));
    }
}
