using System;
using UnityEngine;

public class MechaMissileMount : MonoBehaviour
{
    [field: Tooltip("左巢的发射器预制体；单巢配置时可只填一侧，但左右不能同时为空。")]
    [field: SerializeField] public MissileLauncher LeftLauncherPrefab { get; private set; }

    [field: Tooltip("右巢的发射器预制体；单巢配置时可留空。")]
    [field: SerializeField] public MissileLauncher RightLauncherPrefab { get; private set; }

    [field: Tooltip("左巢挂点节点名，在角色根下按名查找。")]
    [field: SerializeField] public string LeftSocketName { get; private set; } = "MissileSocket_L";

    [field: Tooltip("右巢挂点节点名，在角色根下按名查找。")]
    [field: SerializeField] public string RightSocketName { get; private set; } = "MissileSocket_R";

    private IMechaAgent agent;
    private IMissileLauncher leftLauncher;
    private IMissileLauncher rightLauncher;

    public MissileRequest ConfiguredSides =>
        (LeftLauncherPrefab != null ? MissileRequest.Left : MissileRequest.None)
        | (RightLauncherPrefab != null ? MissileRequest.Right : MissileRequest.None);

    public MissileRequest ReadySides =>
        (leftLauncher != null && leftLauncher.State == MissileLauncherState.Ready ? MissileRequest.Left : MissileRequest.None)
        | (rightLauncher != null && rightLauncher.State == MissileLauncherState.Ready ? MissileRequest.Right : MissileRequest.None);

    #region Lifecycle

    private void Awake()
    {
        // 解析同一根对象上的代理宿主。
        agent = GetComponent<IMechaAgent>();
        if (agent == null)
        {
            throw new InvalidOperationException(name + " 缺少 " + nameof(IMechaAgent) + " 宿主，导弹无法挂载。");
        }
    }

    private void Start()
    {
        // 校验至少配置了一侧发射器并完成挂载。
        if (LeftLauncherPrefab == null && RightLauncherPrefab == null)
        {
            throw new InvalidOperationException(
                name + " 的左右两侧都没有指定发射器预制体，导弹挂载无效。");
        }

        if (LeftLauncherPrefab != null)
        {
            leftLauncher = MountLauncher(LeftLauncherPrefab, LeftSocketName, "左");
        }

        if (RightLauncherPrefab != null)
        {
            rightLauncher = MountLauncher(RightLauncherPrefab, RightSocketName, "右");
        }
    }

    private void OnDestroy()
    {
        // 清理已挂载的发射器对象。
        if (leftLauncher is Component left)
        {
            if (Application.isPlaying)
            {
                Destroy(left.gameObject);
            }
            else
            {
                DestroyImmediate(left.gameObject);
            }
        }

        if (rightLauncher is Component right)
        {
            if (Application.isPlaying)
            {
                Destroy(right.gameObject);
            }
            else
            {
                DestroyImmediate(right.gameObject);
            }
        }
    }

    #endregion

    #region Dispatch

    public void Tick()
    {
        // 比较并记录导弹请求电平。
        MissileRequest request = agent.RuntimeData.Intent.Missile;
        MissileRequest pressed = request & ~agent.RuntimeData.WasMissile;
        agent.RuntimeData.WasMissile = request;

        if (pressed == MissileRequest.None)
        {
            return;
        }

        Targetable target = agent.AttackTarget;

        // 发射左侧导弹。
        if ((pressed & MissileRequest.Left) != 0 && leftLauncher != null)
        {
            leftLauncher.FireSalvo(target);
        }

        // 发射右侧导弹。
        if ((pressed & MissileRequest.Right) != 0 && rightLauncher != null)
        {
            rightLauncher.FireSalvo(target);
        }
    }

    #endregion

    #region Mounting

    public static Transform FindSocket(Transform root, string socketName)
    {
        return MissileSocket.Find(root, socketName);
    }

    private IMissileLauncher MountLauncher(MissileLauncher prefab, string socketName, string side)
    {
        if (prefab == null)
        {
            string fieldName = side == "右" ? nameof(RightLauncherPrefab) : nameof(LeftLauncherPrefab);
            throw new InvalidOperationException(
                name + " 的" + side + "侧没有指定 " + fieldName + "，该侧不会有导弹。");
        }

        // 在挂点实例化发射器并注入发射者与刚体。
        Transform socket = MissileSocket.Find(transform.root, socketName);
        MissileLauncher launcher = Instantiate(prefab, socket, false);
        launcher.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        launcher.Initialize(transform.root, agent.Rigidbody);
        return launcher;
    }

    #endregion
}
