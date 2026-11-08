using System;
using UnityEngine;
using UnityEngine.InputSystem;

// 锁定会话：中键是锁定模式的唯一开关，内部负责按中心矩形选目标与切换。
public class MechaLockOnController
{
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly Transform searchOrigin;
    private readonly Camera camera;
    private readonly MechaLockOnData data;
    private readonly TargetingService targetingService = new TargetingService();

    // 锁定模式的开与关只由中键决定。
    public bool IsLockedOn { get; private set; }

    // 当前可操作的目标：只在矩形内选取，相机、瞄准、准星都读它。
    public Targetable CurrentTarget { get; private set; }

    // 上一帧玩家是否在操控相机，用来识别「松手」这个下降沿。
    private bool WasPlayerDriving;

    public MechaLockOnController(
        PlayerInputAction.MechaActions mechaActions,
        Transform searchOrigin,
        Camera camera,
        MechaLockOnData data)
    {
        if (camera == null)
        {
            throw new InvalidOperationException(nameof(MechaLockOnController) + " 没有传入场景相机，无法判定可锁定矩形。");
        }

        if (data.ViewportSize.x <= 0f || data.ViewportSize.y <= 0f)
        {
            throw new InvalidOperationException(nameof(MechaLockOnData) + "." + nameof(MechaLockOnData.ViewportSize) + " 必须为正。");
        }

        if (data.TargetLayerMask.value == 0)
        {
            throw new InvalidOperationException(nameof(MechaLockOnData) + " 未指定可锁定层（" + nameof(MechaLockOnData.TargetLayerMask) + "），锁定将找不到任何目标。");
        }

        this.mechaActions = mechaActions;
        this.searchOrigin = searchOrigin;
        this.camera = camera;
        this.data = data;
    }

    // 与 MechaLockOnDriver 生命周期配对：Start 订阅、OnDisable 退订。
    public void Enable()
    {
        mechaActions.LockOn.started += OnLockOnStarted;
    }

    public void Disable()
    {
        mechaActions.LockOn.started -= OnLockOnStarted;
    }

    // 每帧推进：先补目标，松手那帧再选一次，在动期间逐帧切换。
    public void Update(bool isPlayerDriving)
    {
        bool released = WasPlayerDriving && !isPlayerDriving;
        WasPlayerDriving = isPlayerDriving;

        if (!IsLockedOn)
        {
            return;
        }

        // 目标出框、失效或超距就立刻换一个；仍在框内则继续跟着。
        if (!IsTargetUsable())
        {
            AcquireTarget();
            return;
        }

        // 迟滞会让「两目标与中心等距」停手时不切换，松手这帧改用无迟滞语义重新选优。
        if (released && TryReselectOnRelease())
        {
            return;
        }

        if (isPlayerDriving && TrySwitch())
        {
            return;
        }
    }

    // 中键语义：锁定模式的唯一开关。
    public void ToggleLock()
    {
        if (IsLockedOn)
        {
            Disengage();
            return;
        }

        IsLockedOn = true;
        AcquireTarget();
    }

    // 目标是否还值得保留：可用、在最大距离内、且仍在矩形里。
    private bool IsTargetUsable()
    {
        if (CurrentTarget == null || !CurrentTarget.IsAvailable)
        {
            return false;
        }

        float maximumDistance = data.MaximumDistance;
        if ((CurrentTarget.LockPoint.position - searchOrigin.position).sqrMagnitude
            > maximumDistance * maximumDistance)
        {
            return false;
        }

        return targetingService.IsInsideLockRect(camera, data.ViewportSize, CurrentTarget);
    }

    // 在中心矩形内接管离中心最近的候选；没有候选就停在「已锁定但无目标」。
    private void AcquireTarget()
    {
        CurrentTarget = targetingService.FindBestTargetInRect(
            searchOrigin.position,
            camera,
            data.ViewportSize,
            data.MaximumDistance,
            data.TargetLayerMask);
    }

    // 松手瞬间的重新选优：不带迟滞，选画面中心矩形内最近的候选。
    private bool TryReselectOnRelease()
    {
        Targetable target = targetingService.FindBestTargetInRect(
            searchOrigin.position,
            camera,
            data.ViewportSize,
            data.MaximumDistance,
            data.TargetLayerMask);

        if (target == null || target == CurrentTarget)
        {
            return false;
        }

        CurrentTarget = target;
        return true;
    }

    private void OnLockOnStarted(InputAction.CallbackContext context)
    {
        ToggleLock();
    }

    // 相机本来就归玩家操控，切换只换目标，不碰相机。
    private bool TrySwitch()
    {
        Targetable target = targetingService.FindSwitchTarget(
            searchOrigin.position,
            camera,
            data.ViewportSize,
            data.MaximumDistance,
            data.TargetLayerMask,
            CurrentTarget,
            data.SwitchViewportAdvantage);

        if (target == null)
        {
            return false;
        }

        CurrentTarget = target;
        return true;
    }

    // 目标脱离，清空状态
    private void Disengage()
    {
        IsLockedOn = false;
        CurrentTarget = null;
    }
}