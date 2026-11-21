using System;
using UnityEngine;

public class Firearm : MonoBehaviour, IFirearm
{
    [field: Tooltip("要挂到角色模型里同名的空节点上。")]
    [field: SerializeField] public string SocketName { get; private set; } = "WeaponSocket";

    [field: Tooltip("枪口：弹丸从这里出发。留空会直接抛异常。")]
    [field: SerializeField] public Transform Muzzle { get; private set; }

    [field: Tooltip("弹丸预制体：弹道与伤害都在它身上。")]
    [field: SerializeField] public Projectile ProjectilePrefab { get; private set; }

    // 瞄准点是要打的世界坐标，方向由枪口到它现算：腰部被限幅钳到界时，只有这样才能保证打中瞄的那个点。
    public void Fire(Vector3 aimPoint)
    {
        if (Muzzle == null)
        {
            throw new InvalidOperationException(nameof(Firearm) + " 没有指定 " + nameof(Muzzle) + "，子弹没有出发点。");
        }

        if (ProjectilePrefab == null)
        {
            throw new InvalidOperationException(nameof(Firearm) + " 没有指定 " + nameof(ProjectilePrefab) + "，开火打不出东西。");
        }

        Vector3 direction = aimPoint - Muzzle.position;

        if (direction.sqrMagnitude < 1e-6f)
        {
            throw new InvalidOperationException(
                "瞄准点与枪口重合（距离 < 1 mm），无法确定弹道：检查瞄准点是否落进了枪口里。");
        }

        Projectile projectile = Instantiate(ProjectilePrefab, Muzzle.position, Quaternion.LookRotation(direction));
        projectile.Initialize(direction, transform.root);
    }
}
