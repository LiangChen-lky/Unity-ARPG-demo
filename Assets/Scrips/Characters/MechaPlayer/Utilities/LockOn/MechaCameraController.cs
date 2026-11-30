using System;
using Cinemachine;
using UnityEngine;

// 锁定期间把自由相机的 POV 收敛到锁定目标；玩家一动鼠标就完全交还给输入。
public class MechaCameraController
{
    private readonly CinemachinePOV pov;
    private readonly CinemachineFramingTransposer transposer;
    private readonly Transform cameraTransform;
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly MechaLockOnData data;
    private readonly Rigidbody body;

    private float followVelocityYaw;
    private float followVelocityPitch;
    private float idleTime;

    private float snapRemaining;
    private Targetable lastTarget;
    private float sceneAccelTime;
    private bool wasLocked;

    // 换目标牵引：角度偏差与它在两根轴上的速度，逐帧积分到停稳。
    private float pullGapYaw;
    private float pullGapPitch;
    private float pullSpeedYaw;
    private float pullSpeedPitch;
    private bool isPulling;

    public bool IsPlayerDriving { get; private set; }

    public MechaCameraController(MechaPlayer mecha, CinemachineVirtualCamera virtualCamera)
    {
        if (virtualCamera == null)
        {
            throw new InvalidOperationException(
                nameof(MechaPlayer) + " 未接线自由相机，请在 Inspector 的 VirtualCamera 字段指定。");
        }

        pov = virtualCamera.GetCinemachineComponent<CinemachinePOV>();
        if (pov == null)
        {
            throw new InvalidOperationException(
                "自由相机 " + virtualCamera.name + " 的 Aim 阶段缺少 " + nameof(CinemachinePOV) + "，锁定跟随无法工作。");
        }

        transposer = virtualCamera.GetCinemachineComponent<CinemachineFramingTransposer>();
        if (transposer == null)
        {
            throw new InvalidOperationException(
                "自由相机 " + virtualCamera.name + " 的 Body 阶段缺少 "
                + nameof(CinemachineFramingTransposer) + "，机位速度感无法工作。");
        }

        cameraTransform = mecha.MainCameraTransform;
        mechaActions = mecha.Input.MechaActions;
        data = mecha.Data.LockOnData;
        body = mecha.Rigidbody;
    }

    // 停用时还原锁定期间改过的轴参数。
    public void Disable()
    {
        if (wasLocked)
        {
            pov.m_HorizontalAxis.m_AccelTime = sceneAccelTime;
            wasLocked = false;
        }

        lastTarget = null;
        snapRemaining = 0f;
        isPulling = false;
        followVelocityYaw = 0f;
        followVelocityPitch = 0f;
    }

    // 采样本帧视角输入，判定玩家是否在操控相机。
    public void HandleInput()
    {
        if (mechaActions.Look.ReadValue<Vector2>().magnitude > data.LookMotionThreshold)
        {
            IsPlayerDriving = true;
            idleTime = 0f;
            return;
        }

        idleTime += Time.deltaTime;
        if (idleTime >= data.FollowResumeDelay)
        {
            IsPlayerDriving = false;
        }
    }

    // 锁定时把 POV 收敛到目标；玩家在操控相机且换目标窗口已过时不写任何值。
    public void Update(Targetable target)
    {
        // 位置跟随与锁定无关，每帧无条件推进。
        ApplyPivotRate();

        ApplyAxisAccel(target != null);

        bool switched = target != null && target != lastTarget;
        lastTarget = target;

        if (target == null)
        {
            snapRemaining = 0f;
            isPulling = false;
            followVelocityYaw = 0f;
            followVelocityPitch = 0f;
            return;
        }

        if (switched)
        {
            snapRemaining = data.SwitchSnapDuration;
        }
        else if (snapRemaining > 0f)
        {
            snapRemaining -= Time.deltaTime;
        }

        // 牵引是一次有意为之的抢镜头，走完再判断玩家是否已经接管。
        if (!isPulling && IsPlayerDriving && snapRemaining <= 0f)
        {
            followVelocityYaw = 0f;
            followVelocityPitch = 0f;
            return;
        }

        // 跟随期间先清掉轴自身残留的输入与速度，否则阈值以下的微小抖动仍会被累加。
        pov.m_HorizontalAxis.Reset();
        pov.m_VerticalAxis.Reset();

        if (!TryGetLookAngles(target, out float targetYaw, out float targetPitch))
        {
            return;
        }

        if (switched)
        {
            BeginPull(targetYaw, targetPitch);
        }

        // 牵引期间由弹簧全权写值，走完再交回常规跟随。
        if (isPulling && Pull(targetYaw, targetPitch))
        {
            return;
        }

        // 死区内不推进，避免目标静止时相机持续微抖。
        if (Mathf.Abs(Mathf.DeltaAngle(pov.m_HorizontalAxis.Value, targetYaw)) <= data.FollowDeadZone
            && Mathf.Abs(targetPitch - pov.m_VerticalAxis.Value) <= data.FollowDeadZone)
        {
            followVelocityYaw = 0f;
            followVelocityPitch = 0f;
            return;
        }

        Follow(targetYaw, targetPitch);
    }

    // 锁定期间换用更小的轴加速度，解锁时还原。
    private void ApplyAxisAccel(bool locked)
    {
        if (locked == wasLocked)
        {
            return;
        }

        wasLocked = locked;

        if (locked)
        {
            sceneAccelTime = pov.m_HorizontalAxis.m_AccelTime;
        }

        pov.m_HorizontalAxis.m_AccelTime = locked ? data.LockedAxisAccelTime : sceneAccelTime;
    }

    // 目标相对相机的偏航与俯仰；目标与相机重合时无方向可解，返回 false。
    private bool TryGetLookAngles(Targetable target, out float targetYaw, out float targetPitch)
    {
        targetYaw = 0f;
        targetPitch = 0f;

        Vector3 toTarget = target.LockPoint.position - cameraTransform.position;
        if (toTarget.sqrMagnitude <= Mathf.Epsilon)
        {
            return false;
        }

        Vector3 lookEuler = Quaternion.LookRotation(toTarget).eulerAngles;
        targetYaw = lookEuler.y;
        targetPitch = Mathf.DeltaAngle(0f, lookEuler.x);
        return true;
    }

    // 换目标时把当前偏差记成弹簧起点，速度从零开始。
    private void BeginPull(float targetYaw, float targetPitch)
    {
        pullGapYaw = Mathf.DeltaAngle(pov.m_HorizontalAxis.Value, targetYaw);
        pullGapPitch = Mathf.DeltaAngle(pov.m_VerticalAxis.Value, targetPitch);
        pullSpeedYaw = 0f;
        pullSpeedPitch = 0f;
        isPulling = true;
    }

    // 把偏差当成弹簧位移积分一帧；两根轴都停稳后返回 false 交回常规跟随。
    private bool Pull(float targetYaw, float targetPitch)
    {
        float omega = 2f / data.SwitchPullSmoothTime;
        float damping = data.SwitchPullDamping;
        float step = Time.deltaTime;

        pullSpeedYaw += (-omega * omega * pullGapYaw - 2f * damping * omega * pullSpeedYaw) * step;
        pullSpeedPitch += (-omega * omega * pullGapPitch - 2f * damping * omega * pullSpeedPitch) * step;
        pullGapYaw += pullSpeedYaw * step;
        pullGapPitch += pullSpeedPitch * step;

        pov.m_HorizontalAxis.Value = Mathf.Repeat(targetYaw - pullGapYaw, 360f);
        pov.m_VerticalAxis.Value = Mathf.Clamp(
            targetPitch - pullGapPitch, pov.m_VerticalAxis.m_MinValue, pov.m_VerticalAxis.m_MaxValue);

        if (Mathf.Abs(pullGapYaw) > 0.05f || Mathf.Abs(pullGapPitch) > 0.05f
            || Mathf.Abs(pullSpeedYaw) > 0.05f || Mathf.Abs(pullSpeedPitch) > 0.05f)
        {
            return true;
        }

        isPulling = false;
        followVelocityYaw = 0f;
        followVelocityPitch = 0f;
        return false;
    }

    // 位置跟随率随速度线性下降，再换算成三轴阻尼；速度越高相机被甩得越远。
    private void ApplyPivotRate()
    {
        Vector3 velocity = body.linearVelocity;
        float speed = new Vector2(velocity.x, velocity.z).magnitude;

        float decrease = data.PivotSpeedDecrease * Mathf.Clamp01(speed / data.PivotMaxSpeed);
        float rate = Mathf.Max(data.PivotBaseRate - decrease, 0.0001f);
        float dampTime = RateToDampTime(rate);

        transposer.m_XDamping = dampTime;
        transposer.m_YDamping = dampTime;
        transposer.m_ZDamping = dampTime;
    }

    // 每帧率换成阻尼时长：两种实现的时间常数 k 相等则行为相同。
    private float RateToDampTime(float rate)
    {
        float k = -Mathf.Log(1f - Mathf.Clamp(rate, 0.0001f, 0.9999f)) * 60f;
        return Mathf.Clamp(4.605f / k, 0.02f, data.PivotMaxDampTime);
    }

    // 两根轴各自阻尼到目标角，再写回；水平轴 wrap，垂直轴 clamp 到实配范围。
    private void Follow(float targetYaw, float targetPitch)
    {
        float smoothTime = data.FollowSmoothTime;
        float dampedYaw = Mathf.SmoothDampAngle(
            pov.m_HorizontalAxis.Value, targetYaw, ref followVelocityYaw, smoothTime, Mathf.Infinity, Time.deltaTime);
        float dampedPitch = Mathf.SmoothDampAngle(
            pov.m_VerticalAxis.Value, targetPitch, ref followVelocityPitch, smoothTime, Mathf.Infinity, Time.deltaTime);

        // 水平轴实配 0–360 且 wrap，负值与越界都会被 clamp 到边界。
        pov.m_HorizontalAxis.Value = Mathf.Repeat(dampedYaw, 360f);
        pov.m_VerticalAxis.Value = Mathf.Clamp(
            dampedPitch, pov.m_VerticalAxis.m_MinValue, pov.m_VerticalAxis.m_MaxValue);
    }
}
