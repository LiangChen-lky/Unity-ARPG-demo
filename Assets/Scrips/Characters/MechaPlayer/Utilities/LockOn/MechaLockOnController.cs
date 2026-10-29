using System;
using UnityEngine;
using UnityEngine.InputSystem;

// 锁定会话：中键切换、按屏幕中心矩形选目标与切换、目标失效或越界时解除。
public class MechaLockOnController
{
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly Transform searchOrigin;
    private readonly Camera camera;
    private readonly MechaLockOnData data;
    private readonly TargetingService targetingService = new TargetingService();

    public Targetable CurrentTarget { get; private set; }

    public bool IsLockedOn => CurrentTarget != null;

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

    // 每帧推进：松手那帧先重选，在动期间再逐帧切换，最后判释放。
    public void Update(bool isPlayerDriving)
    {
        bool released = WasPlayerDriving && !isPlayerDriving;
        WasPlayerDriving = isPlayerDriving;

        if (!IsLockedOn)
        {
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

        if (ShouldRelease(isPlayerDriving))
        {
            Release();
        }
    }

    // 中键语义：未锁定则搜索并锁定，已锁定则解除。
    public void ToggleLock()
    {
        if (IsLockedOn)
        {
            Release();
            return;
        }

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

    private bool ShouldRelease(bool isPlayerDriving)
    {
        if (!CurrentTarget.IsAvailable)
        {
            return true;
        }

        float maximumDistance = data.MaximumDistance;
        if ((CurrentTarget.LockPoint.position - searchOrigin.position).sqrMagnitude
            > maximumDistance * maximumDistance)
        {
            return true;
        }

        // 相机跟随期间目标被钉在中心，出框只可能是玩家自己把镜头转开。
        return isPlayerDriving && !targetingService.IsInsideLockRect(camera, data.ViewportSize, CurrentTarget);
    }

    private void Release()
    {
        CurrentTarget = null;
    }
}