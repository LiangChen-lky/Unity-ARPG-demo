using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class ProjectileTests
{
    private readonly List<GameObject> spawned = new List<GameObject>();

    [TearDown]
    public void TearDown()
    {
        // EditMode 下用 DestroyImmediate，否则测试之间会互相污染。
        foreach (GameObject go in spawned)
        {
            Object.DestroyImmediate(go);
        }

        spawned.Clear();
    }

    [Test]
    public void ProjectileDoesNotExposeAttackForce()
    {
        Assert.That(typeof(Projectile).GetProperty("Force"), Is.Null);
    }

    [Test]
    public void ThinWallIsNotTunneledThrough()
    {
        // 墙放在 2.5 m：位于这一帧的位移区间（0 → 3.33 m）内，且只有 0.1 m 厚。
        GameObject wall = CreateBox(new Vector3(0f, 0f, 2.5f), new Vector3(5f, 5f, 0.1f));

        // 一帧位移 3.33 m（200 m/s × 1/60）远大于墙厚：碰撞体式判定必然穿过去。
        bool found = Projectile.TryFindHit(
            new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 3.33f), 0.02f, null, out RaycastHit hit);

        Assert.That(found, Is.True, "扫掠判定必须能抓到薄墙。");
        Assert.That(hit.collider.gameObject, Is.SameAs(wall));
    }

    [Test]
    public void ColliderUnderOwnerIsSkipped()
    {
        // owner 是一个 1 m 立方体，占 z ∈ [-0.5, 0.5]。
        GameObject owner = new GameObject("Owner");
        owner.transform.position = Vector3.zero;
        BoxCollider ownerCollider = owner.AddComponent<BoxCollider>();
        ownerCollider.size = new Vector3(1f, 1f, 1f);
        spawned.Add(owner);

        GameObject wall = CreateBox(new Vector3(0f, 0f, 5f), new Vector3(5f, 5f, 0.1f));

        // 起点在 owner 身后 3 m：先穿过 owner 自己，再撞墙。
        bool found = Projectile.TryFindHit(
            new Vector3(0f, 0f, -3f), new Vector3(0f, 0f, 10f), 0.02f, owner.transform, out RaycastHit hit);

        Assert.That(found, Is.True, "跳过 owner 后仍必须命中后面的墙。");
        Assert.That(hit.collider.gameObject, Is.SameAs(wall), "命中点必须落在 owner 之后的墙上。");
    }

    [Test]
    public void NearestHitWins()
    {
        GameObject near = CreateBox(new Vector3(0f, 0f, 3f), new Vector3(2f, 2f, 0.1f));
        CreateBox(new Vector3(0f, 0f, 7f), new Vector3(2f, 2f, 0.1f));

        // SphereCastAll 的返回顺序不保证，这条守的是自己排序而不是靠引擎顺序。
        bool found = Projectile.TryFindHit(
            new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 10f), 0.02f, null, out RaycastHit hit);

        Assert.That(found, Is.True);
        Assert.That(hit.collider.gameObject, Is.SameAs(near), "必须返回最近的命中。");
    }

    [Test]
    public void SameFactionIsNeitherHitNorBlocking()
    {
        // 放置同阵营目标和后方障碍。
        GameObject friend = CreateBox(new Vector3(0f, 0f, 3f), new Vector3(2f, 2f, 0.1f));
        friend.AddComponent<Targetable>();
        GameObject wall = CreateBox(new Vector3(0f, 0f, 6f), new Vector3(5f, 5f, 0.1f));

        bool found = Projectile.TryFindHit(
            Vector3.zero, new Vector3(0f, 0f, 10f), 0.02f, null,
            HitFaction.Hostile, out RaycastHit hit);

        Assert.That(found, Is.True);
        Assert.That(hit.collider.gameObject, Is.SameAs(wall), "同阵营不阻挡，命中落在友军之后的墙上。");
    }

    [Test]
    public void DifferentFactionIsStillHit()
    {
        // 放置不同阵营目标。
        GameObject enemy = CreateBox(new Vector3(0f, 0f, 3f), new Vector3(2f, 2f, 0.1f));
        enemy.AddComponent<Targetable>();

        bool found = Projectile.TryFindHit(
            Vector3.zero, new Vector3(0f, 0f, 10f), 0.02f, null,
            HitFaction.Player, out RaycastHit hit);

        Assert.That(found, Is.True);
        Assert.That(hit.collider.gameObject, Is.SameAs(enemy));
    }

    [Test]
    public void UnmarkedObjectBlocksEveryFaction()
    {
        // 放置没有阵营的障碍物。
        GameObject wall = CreateBox(new Vector3(0f, 0f, 3f), new Vector3(2f, 2f, 0.1f));

        bool found = Projectile.TryFindHit(
            Vector3.zero, new Vector3(0f, 0f, 10f), 0.02f, null,
            HitFaction.Hostile, out RaycastHit hit);

        Assert.That(found, Is.True);
        Assert.That(hit.collider.gameObject, Is.SameAs(wall));
    }

    private GameObject CreateBox(Vector3 center, Vector3 size)
    {
        GameObject box = new GameObject("Box");
        box.transform.position = center;
        BoxCollider collider = box.AddComponent<BoxCollider>();
        collider.size = size;
        spawned.Add(box);

        // EditMode 里新建的 collider 要显式同步才会进物理查询。
        Physics.SyncTransforms();
        return box;
    }
}
