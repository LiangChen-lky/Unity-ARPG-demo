using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class VfxAssetTests
{
    private const string SourcePath = "Assets/Hovl Studio/MOBA projectiles/Prefabs/Hit comics.prefab";
    private const string ImpactPath = "Assets/Prefabs/VFX/MOBA/Impact_Comic.prefab";

    [Test]
    public void ImpactComicIsNonLoopingVariantOfHitComics()
    {
        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);
        GameObject impact = AssetDatabase.LoadAssetAtPath<GameObject>(ImpactPath);

        Assert.That(source, Is.Not.Null);
        Assert.That(impact, Is.Not.Null);
        Assert.That(impact.name, Is.EqualTo("Impact_Comic"));
        Assert.That(PrefabUtility.GetPrefabAssetType(impact), Is.EqualTo(PrefabAssetType.Variant));
        Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(impact), Is.SameAs(source));

        ParticleSystem[] sourceSystems = source.GetComponentsInChildren<ParticleSystem>(true);
        ParticleSystem[] impactSystems = impact.GetComponentsInChildren<ParticleSystem>(true);
        Assert.That(sourceSystems, Is.Not.Empty);
        Assert.That(impactSystems, Has.Length.EqualTo(sourceSystems.Length));
        foreach (ParticleSystem system in impactSystems)
        {
            Assert.That(system.main.loop, Is.False, system.name + " 必须只播放一次。");
        }

        foreach (ParticleSystem system in sourceSystems)
        {
            Assert.That(system.main.loop, Is.True, "原 Hovl 资产保持原样。");
        }
    }
}
