using System;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(MechaPlayer))]
public class MechaMissileMount : MonoBehaviour
{
    [field: Tooltip("左巢的发射器预制体；必须指定，缺失时启动抛错。")]
    [field: SerializeField] public MissileLauncher LeftLauncherPrefab { get; private set; }

    [field: Tooltip("右巢的发射器预制体；必须指定，缺失时启动抛错。")]
    [field: SerializeField] public MissileLauncher RightLauncherPrefab { get; private set; }

    [field: Tooltip("左巢挂点节点名，在角色模型下按名查找。")]
    [field: SerializeField] public string LeftSocketName { get; private set; } = "MissileSocket_L";

    [field: Tooltip("右巢挂点节点名，在角色模型下按名查找。")]
    [field: SerializeField] public string RightSocketName { get; private set; } = "MissileSocket_R";

    private MechaPlayer mecha;
    private IMissileLauncher leftLauncher;
    private IMissileLauncher rightLauncher;

    #region Lifecycle

    private void Awake()
    {
        // 只取引用，MechaPlayer 的输入和刚体到 Start 才可用。
        mecha = GetComponent<MechaPlayer>();
    }

    private void Start()
    {
        // 先完成左右挂载，再首次订阅输入。
        leftLauncher = MountLauncher(LeftLauncherPrefab, LeftSocketName, "左");
        rightLauncher = MountLauncher(RightLauncherPrefab, RightSocketName, "右");
        Subscribe();
    }

    private void OnEnable()
    {
        // Start 前不订阅；重新启用时恢复输入。
        if (leftLauncher != null && rightLauncher != null)
        {
            Subscribe();
        }
    }

    private void OnDisable()
    {
        // 停用时退订，避免回调已禁用装备。
        Unsubscribe();
    }

    private void OnDestroy()
    {
        // Mount 单独销毁时也清理两侧发射器，在飞弹不随层级销毁。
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

    #region Input

    private void OnLeftStarted(InputAction.CallbackContext context)
    {
        // 只转发当帧目标，不读取移动或射击状态。
        leftLauncher.FireSalvo(mecha.LockOnDriver.LockOnController.CurrentTarget);
    }

    private void OnRightStarted(InputAction.CallbackContext context)
    {
        // 只转发当帧目标，不读取移动或射击状态。
        rightLauncher.FireSalvo(mecha.LockOnDriver.LockOnController.CurrentTarget);
    }

    private void Subscribe()
    {
        PlayerInputAction.MechaActions actions = mecha.Input.MechaActions;
        actions.MissileLeft.started += OnLeftStarted;
        actions.MissileRight.started += OnRightStarted;
    }

    private void Unsubscribe()
    {
        PlayerInputAction.MechaActions actions = mecha.Input.MechaActions;
        actions.MissileLeft.started -= OnLeftStarted;
        actions.MissileRight.started -= OnRightStarted;
    }

    #endregion

    #region Mounting

    // 按名字在 root 下找唯一挂点；找不到或重名都是配置错误，必须当场炸。
    public static Transform FindSocket(Transform root, string socketName)
    {
        if (root == null)
        {
            throw new InvalidOperationException("找不到挂点 " + socketName + "：角色根节点为空。");
        }

        Transform found = null;
        int count = 0;

        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            // 只认精确同名节点：模型里成千上万个骨骼不该参与比较。
            if (child.name != socketName)
            {
                continue;
            }

            found = child;
            count++;

            if (count > 1)
            {
                break;
            }
        }

        if (count == 0)
        {
            throw new InvalidOperationException(
                "角色模型里找不到名为 " + socketName + " 的节点，导弹没有挂点。");
        }

        if (count > 1)
        {
            throw new InvalidOperationException(
                "角色模型里有多个名为 " + socketName + " 的节点，无法判断导弹该挂哪个。");
        }

        return found;
    }

    // 把一侧预制体挂到对应节点上，并把发射者与刚体注入进去。
    private IMissileLauncher MountLauncher(MissileLauncher prefab, string socketName, string side)
    {
        if (prefab == null)
        {
            string fieldName = side == "右" ? nameof(RightLauncherPrefab) : nameof(LeftLauncherPrefab);
            throw new InvalidOperationException(
                name + " 的" + side + "侧没有指定 " + fieldName + "，该侧不会有导弹。");
        }

        Transform socket = FindSocket(transform.root, socketName);
        MissileLauncher launcher = Instantiate(prefab, socket, false);
        launcher.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        launcher.Initialize(transform.root, mecha.Rigidbody);
        return launcher;
    }

    #endregion
}
