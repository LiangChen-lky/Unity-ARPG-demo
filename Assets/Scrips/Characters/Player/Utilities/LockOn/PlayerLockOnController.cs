using UnityEngine;
using UnityEngine.InputSystem;

// 普通 C# 运行时类，负责镜头锁定的“会话”：订阅 LockOn 输入、保存当前目标、
// 切换锁定/自由相机，并在目标越界或不可用时自动解除。
// 由 Player 创建持有，不作为 HFSM 状态，也不新增 Player MonoBehaviour。
// 锁定不是移动状态，移动状态只读取 CurrentTarget / IsLockedOn 的只读结果（后续批次）。
public class PlayerLockOnController
{
    private readonly PlayerInput input;
    private readonly Transform searchOrigin;
    private readonly Camera camera;
    private readonly PlayerLockOnData data;
    private readonly PlayerCameraUtility cameraUtility;
    private readonly TargetingService targetingService;

    public Targetable CurrentTarget { get; private set; }
    public bool IsLockedOn => CurrentTarget != null;

    public PlayerLockOnController(
        PlayerInput input,
        Transform searchOrigin,
        Camera camera,
        PlayerLockOnData data,
        PlayerCameraUtility cameraUtility)
    {
        this.input = input;
        this.searchOrigin = searchOrigin;
        this.camera = camera;
        this.data = data;
        this.cameraUtility = cameraUtility;
        targetingService = new TargetingService();
    }

    // 与 Player 生命周期配对：OnEnable 订阅、OnDisable 退订，保证不重复注册也不悬挂。
    public void Enable()
    {
        input.PlayerActions.LockOn.started += OnLockOnStarted;
    }

    public void Disable()
    {
        input.PlayerActions.LockOn.started -= OnLockOnStarted;
    }

    // 每帧检查锁定有效性；由 Player.Update 驱动。
    public void Update()
    {
        if (!IsLockedOn)
        {
            return;
        }

        // 目标失效（被禁用等）或超出解除半径都要解锁。第二批会补充死亡桥接。
        if (!CurrentTarget.IsAvailable || IsBeyondReleaseRadius())
        {
            Release();
        }
    }

    private void OnLockOnStarted(InputAction.CallbackContext context)
    {
        // 已锁定则本次按键用于主动解除；未锁定则尝试搜索目标。
        if (IsLockedOn)
        {
            // 临时日志
            Debug.Log("退出锁定模式");

            Release();
            return;
        }

        // 临时日志
        Debug.Log("进入锁定模式");

        Targetable target = targetingService.FindBestTarget(
            searchOrigin.position,
            camera,
            data.SearchRadius,
            data.TargetLayerMask,
            data.MaximumViewportDistance);

        if (target == null)
        {
            return;
        }

        Lock(target);
    }

    private void Lock(Targetable target)
    {
        CurrentTarget = target;
        cameraUtility?.EnableLockOn(target.LockPoint);
    }

    // 幂等：清空目标并恢复自由相机，重复调用无副作用。
    private void Release()
    {
        if (!IsLockedOn)
        {
            return;
        }

        CurrentTarget = null;
        cameraUtility?.DisableLockOn();
    }

    private bool IsBeyondReleaseRadius()
    {
        float releaseRadiusSqr = data.ReleaseRadius * data.ReleaseRadius;
        return (CurrentTarget.LockPoint.position - searchOrigin.position).sqrMagnitude > releaseRadiusSqr;
    }
}
