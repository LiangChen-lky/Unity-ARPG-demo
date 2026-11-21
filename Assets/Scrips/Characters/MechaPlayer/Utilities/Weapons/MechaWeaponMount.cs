using System;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(MechaPlayer))]
public class MechaWeaponMount : MonoBehaviour
{
    [field: Tooltip("角色要用的武器预制体；换它等于换枪。")]
    [field: SerializeField] public Firearm WeaponPrefab { get; private set; }

    private readonly Dictionary<string, Transform> sockets = new Dictionary<string, Transform>();

    private MechaPlayer mecha;
    private Firearm weapon;

    // 角色唯一的武器出口；未挂上时为 null。
    public IFirearm Weapon => weapon;

    private void Awake()
    {
        mecha = GetComponent<MechaPlayer>();
    }

    // 找挂点、实例化武器并父子化。换模型后可以再调一次重建。
    public void Remount()
    {
        if (WeaponPrefab == null)
        {
            throw new InvalidOperationException(
                nameof(MechaWeaponMount) + " 没有指定 " + nameof(WeaponPrefab) + "，角色不会有武器。");
        }

        CollectSockets();

        if (!sockets.TryGetValue(WeaponPrefab.SocketName, out Transform socket))
        {
            throw new InvalidOperationException(
                "武器要挂的节点 " + WeaponPrefab.SocketName + " 在 " + mecha.name + " 的模型里不存在。"
                + "请在角色预制体的右手腕下新建同名空节点。");
        }

        // Play 内可以再调一次重建，先把旧的清掉，避免枪叠成两把。
        if (weapon != null)
        {
            Destroy(weapon.gameObject);
        }

        weapon = Instantiate(WeaponPrefab, socket, false);
        weapon.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }

    private void CollectSockets()
    {
        sockets.Clear();

        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            // 只记录被武器声明过的名字：模型里成千上万个骨骼不该全进字典。
            if (child.name != WeaponPrefab.SocketName)
            {
                continue;
            }

            if (!sockets.TryAdd(child.name, child))
            {
                throw new InvalidOperationException(
                    "模型里有多个名为 " + child.name + " 的节点，无法判断枪该挂哪个。");
            }
        }
    }
}
