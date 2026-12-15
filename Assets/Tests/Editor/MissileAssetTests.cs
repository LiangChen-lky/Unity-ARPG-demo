using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class MissileAssetTests
{
    private const string LauncherPath = "Assets/Prefabs/Weapons/Missiles/MissileLauncher_Mk12.prefab";
    private const string MissilePath = "Assets/Prefabs/Weapons/Missiles/Missile_Mk12.prefab";
    private const string CharacterPath = "Assets/Prefabs/Characters/Players/洁塔薇_泛用式_破晓.prefab";
    private const string ScenePath = "Assets/Scenes/MechaSandbox.unity";

    [Test]
    public void LauncherPrefabHasSixConfiguredTubes()
    {
        MissileLauncher launcher = AssetDatabase.LoadAssetAtPath<MissileLauncher>(LauncherPath);

        Assert.That(launcher, Is.Not.Null);
        Assert.That(launcher.Tubes, Is.Not.Null);
        Assert.That(launcher.Tubes, Has.Length.EqualTo(6));
        Assert.That(launcher.MissilePrefab, Is.Not.Null);
        foreach (MissileTubeData tube in launcher.Tubes)
        {
            Assert.That(tube, Is.Not.Null);
            Assert.That(tube.Muzzle, Is.Not.Null);
            Assert.That(tube.LoadedVisual, Is.Not.Null);
            Assert.That(tube.LoadedVisual.activeSelf, Is.True);
        }

        Assert.That(launcher.Tubes.Select(tube => tube.Muzzle.position).Distinct().Count(), Is.EqualTo(6));
    }

    [Test]
    public void MissilePrefabHasVisualAndNoPhysics()
    {
        Missile missile = AssetDatabase.LoadAssetAtPath<Missile>(MissilePath);

        Assert.That(missile, Is.Not.Null);
        Assert.That(missile.transform.Find("Visual"), Is.Not.Null);
        Assert.That(missile.GetComponentsInChildren<Renderer>(true), Is.Not.Empty);
        Assert.That(missile.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
        Assert.That(missile.GetComponentsInChildren<Collider>(true), Is.Empty);
    }

    [Test]
    public void MissilePrefabHasContinuousGuidanceParameters()
    {
        Missile missile = AssetDatabase.LoadAssetAtPath<Missile>(MissilePath);
        Assert.That(missile.EjectionPitch, Is.EqualTo(15f));
        Assert.That(missile.RearArcSpeed, Is.EqualTo(12f));
        Assert.That(missile.RearArcAngle, Is.EqualTo(45f));
        Assert.That(missile.RearArcExitAngle, Is.EqualTo(10f));
        Assert.That(missile.RearArcMaxTime, Is.EqualTo(2.5f));
        Assert.That(missile.TraceLimitAngle, Is.EqualTo(80f));
    }

    [Test]
    public void CharacterPrefabDoesNotOwnMissileSockets()
    {
        GameObject character = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPath);
        Assert.That(character, Is.Not.Null);
        Assert.That(character.GetComponentsInChildren<Transform>(true)
            .Any(child => child.name == "MissileSocket_L" || child.name == "MissileSocket_R"), Is.False);
    }

    [Test]
    public void SceneHasOneMountWithMatchingLauncherReferences()
    {
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool closeAfter = !scene.IsValid() || !scene.isLoaded;
        if (closeAfter)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        }

        try
        {
            MechaPlayer[] players = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MechaPlayer>(true)).ToArray();
            Assert.That(players, Has.Length.EqualTo(1));

            MechaPlayer player = players[0];
            MechaMissileMount playerMount = player.GetComponent<MechaMissileMount>();
            Assert.That(playerMount, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(playerMount.LeftLauncherPrefab), Is.EqualTo(LauncherPath));
            Assert.That(AssetDatabase.GetAssetPath(playerMount.RightLauncherPrefab), Is.EqualTo(LauncherPath));
            Assert.That(playerMount.LeftSocketName, Is.EqualTo("MissileSocket_L"));
            Assert.That(playerMount.RightSocketName, Is.EqualTo("MissileSocket_R"));

            Transform leftSocket = player.transform.Find("MissileSocket_L");
            Transform rightSocket = player.transform.Find("MissileSocket_R");
            Assert.That(leftSocket, Is.Not.Null);
            Assert.That(rightSocket, Is.Not.Null);
            Assert.That(leftSocket.parent, Is.SameAs(player.transform));
            Assert.That(rightSocket.parent, Is.SameAs(player.transform));
            Assert.That(Vector3.Distance(leftSocket.position, rightSocket.position), Is.GreaterThan(0.0001f));
            Assert.That(Vector3.Angle(leftSocket.forward, player.transform.forward), Is.LessThan(0.01f));
            Assert.That(Vector3.Angle(rightSocket.forward, player.transform.forward), Is.LessThan(0.01f));
            AssertPositiveScale(leftSocket.localScale);
            AssertPositiveScale(rightSocket.localScale);
        }
        finally
        {
            if (closeAfter)
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }

    private static void AssertPositiveScale(Vector3 scale)
    {
        Assert.That(scale.x, Is.GreaterThan(0f));
        Assert.That(scale.y, Is.GreaterThan(0f));
        Assert.That(scale.z, Is.GreaterThan(0f));
    }
}