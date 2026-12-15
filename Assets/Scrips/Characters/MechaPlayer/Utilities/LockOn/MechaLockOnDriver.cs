using Cinemachine;
using UnityEngine;

[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(MechaPlayer))]
public class MechaLockOnDriver : MonoBehaviour
{
    public MechaLockOnController LockOnController { get; private set; }

    public MechaCameraController CameraController { get; private set; }

    private MechaPlayer mecha;

    private void Awake()
    {
        // 缓存同一根对象上的机娘组件。
        mecha = GetComponent<MechaPlayer>();
    }

    private void Start()
    {
        // 相机与 MechaActions 由 MechaPlayer.Awake 赋值，构造只能等到 Start。
        LockOnController = new MechaLockOnController(
            mecha.Input.MechaActions, mecha.transform, Camera.main, mecha.Data.LockOnData);
        CameraController = new MechaCameraController(mecha, mecha.VirtualCamera);

        LockOnController.Enable();
    }

    // 停用期间不接锁定键；Start 之前启用时控制器还没建，订阅留给 Start 补。
    private void OnEnable()
    {
        if (LockOnController != null)
        {
            LockOnController.Enable();
        }
    }

    // 停用时退订并还原锁定期间改过的轴参数。
    private void OnDisable()
    {
        if (LockOnController != null)
        {
            LockOnController.Disable();
        }

        if (CameraController != null)
        {
            CameraController.Disable();
        }
    }

    private void Update()
    {
        CameraController.HandleInput();
        LockOnController.Update(CameraController.IsPlayerDriving);
        // 仅在硬锁状态下驱动相机跟随。
        CameraController.Update(LockOnController.IsLockedOn ? LockOnController.CurrentTarget : null);
    }
}