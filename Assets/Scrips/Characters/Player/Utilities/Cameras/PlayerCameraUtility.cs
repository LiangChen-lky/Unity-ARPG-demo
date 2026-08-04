using System;
using Cinemachine;
using UnityEngine;

[Serializable]
public class PlayerCameraUtility
{
    // 自由相机全程保持启用：即使锁定期间未被 Brain 选中，它仍按 StandbyUpdate 跟随玩家，
    // 解除锁定时才处在正确位置，否则混合会从一个陈旧的机位飘回来。
    [field: SerializeField] public CinemachineVirtualCamera VirtualCamera { get; private set; }
    // 专用锁定相机，与自由相机分开。两台的取舍由场景中的 Priority 决定（锁定 11 > 自由 10），
    // 这里只负责开关：禁用时被移出 Brain 的候选队列，启用时凭更高 Priority 自动抢占为激活相机。
    [field: SerializeField] public CinemachineVirtualCamera LockOnVirtualCamera { get; private set; }
    [field: SerializeField] public float DefaultHorizontalWaitTime { get; private set; } = 0f;
    [field: SerializeField] public float DefaultHorizontalRecenteringTime { get; private set; } = 4f;

    private CinemachinePOV cinemachinePOV;

    public void Initialize()
    {
        // 两台相机与 POV 都是回中和锁定的前置条件，缺失属场景配置错误。
        // 这里直接抛出而不是静默跳过，避免错误延迟到按锁定键时才以空引用形式暴露。
        if (VirtualCamera == null)
        {
            throw new InvalidOperationException($"{nameof(PlayerCameraUtility)} 未接线自由相机 {nameof(VirtualCamera)}，请在 Player 的 Inspector 中指定。");
        }

        if (LockOnVirtualCamera == null)
        {
            throw new InvalidOperationException($"{nameof(PlayerCameraUtility)} 未接线锁定相机 {nameof(LockOnVirtualCamera)}，请在 Player 的 Inspector 中指定。");
        }

        cinemachinePOV = VirtualCamera.GetCinemachineComponent<CinemachinePOV>();

        if (cinemachinePOV == null)
        {
            throw new InvalidOperationException($"自由相机 {VirtualCamera.name} 的 Aim 阶段缺少 {nameof(CinemachinePOV)}，水平回中无法工作。");
        }

        // 与场景中的禁用状态保持一致，确保运行时起点是自由相机。
        LockOnVirtualCamera.enabled = false;
        LockOnVirtualCamera.LookAt = null;
    }

    // 启用锁定相机并看向目标；Brain 按 Priority 自动将其选为激活相机。
    public void EnableLockOn(Transform lookAtTarget)
    {
        // 临时日志
        Debug.Log("使用锁定相机");
        Debug.Log($"目标物体: {lookAtTarget.name}");

        LockOnVirtualCamera.LookAt = lookAtTarget;
        LockOnVirtualCamera.enabled = true;
    }

    // 禁用锁定相机并清空目标，Brain 自动回到自由相机。
    public void DisableLockOn()
    {
        // 临时日志
        Debug.Log("使用自由相机");

        LockOnVirtualCamera.enabled = false;
        LockOnVirtualCamera.LookAt = null;
    }

    public void EnableRecentering(float waitTime = -1f, float recenteringTime = -1f, float baseMovementSpeed = 1f, float movementSpeed = 1f)
    {
        cinemachinePOV.m_HorizontalRecentering.m_enabled = true;
        cinemachinePOV.m_HorizontalRecentering.CancelRecentering();

        if (waitTime == -1f)
        {
            waitTime = DefaultHorizontalWaitTime;
        }

        if (recenteringTime == -1f)
        {
            recenteringTime = DefaultHorizontalRecenteringTime;
        }

        recenteringTime = recenteringTime * baseMovementSpeed / movementSpeed;

        cinemachinePOV.m_HorizontalRecentering.m_WaitTime = waitTime;
        cinemachinePOV.m_HorizontalRecentering.m_RecenteringTime = recenteringTime;
    }

    public void DisableRecentering()
    {
        cinemachinePOV.m_HorizontalRecentering.m_enabled = false;
    }
}
