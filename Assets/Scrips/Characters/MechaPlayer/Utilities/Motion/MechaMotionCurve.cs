using System;
using UnityEngine;

/// <summary>
/// 一次性动作的水平运动曲线采样器：只算不写。
/// 契约对齐 Player MotionDriver 的两种 Begin，但 Rigidbody 写入归 MechaThruster。
/// </summary>
public sealed class MechaMotionCurve
{
    private enum Mode
    {
        None,
        LockedDirection,
        CurveDriven
    }

    private AnimationMotionData motionData;
    private Vector3 motionDirection;
    private float normalizedTime;
    private bool isActive;
    private bool hasNormalizedTime;
    private Mode mode;
    private float lastCurveYaw;

    // 曲线是否处于激活期（Begin 之后、Stop 之前）。状态据此让位：
    // 「曲线驱动」是模式属性，与本步是否已拿到播放进度无关——否则首个物理步会被阻尼抢写朝向。
    public bool IsActive => isActive;

    // 经典：锁定入场水平方向，只消费 SpeedCurve（Stop / 多数 Dash）。
    public void Begin(AnimationMotionData data, Vector3 direction)
    {
        ValidateData(data);
        motionData = data;
        direction.y = 0f;
        if (direction.sqrMagnitude <= Mathf.Epsilon)
        {
            throw new InvalidOperationException(nameof(MechaMotionCurve) + " 锁定方向不能为零。");
        }

        motionDirection = direction.normalized;
        mode = Mode.LockedDirection;
        ResetRuntimeState();
    }

    // 曲线：速度沿当前朝向，消费 RotationCurve 增量（需要转身的一次性动作）。
    public void Begin(AnimationMotionData data)
    {
        ValidateData(data);
        motionData = data;
        mode = Mode.CurveDriven;
        ResetRuntimeState();
    }

    public void SetNormalizedTime(float time)
    {
        normalizedTime = time;
        hasNormalizedTime = true;
    }

    // 清缓存；不碰刚体速度（写入权在推力器）。
    public void Stop()
    {
        motionData = null;
        hasNormalizedTime = false;
        isActive = false;
        mode = Mode.None;
        lastCurveYaw = 0f;
    }

    // 按归一化进度采样。bodyRotation 仅 CurveDriven 用来算转身后的 forward。
    // 未 Begin 或尚未收到进度时返回 false（调用方不得当零速吞掉）。
    public bool TrySample(Quaternion bodyRotation, out MechaHorizontalSample sample)
    {
        sample = default;
        if (!isActive || !hasNormalizedTime)
        {
            return false;
        }

        float sampleTime = Mathf.Clamp01(normalizedTime) * motionData.BakedDuration;
        float speed = motionData.SpeedCurve.Evaluate(sampleTime);

        if (mode == Mode.CurveDriven)
        {
            float curveYaw = motionData.RotationCurve.Evaluate(sampleTime);
            float deltaYaw = curveYaw - lastCurveYaw;
            lastCurveYaw = curveYaw;

            Quaternion afterRotation = bodyRotation * Quaternion.Euler(0f, deltaYaw, 0f);
            Vector3 forward = afterRotation * Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude <= Mathf.Epsilon)
            {
                forward = Vector3.forward;
            }
            else
            {
                forward.Normalize();
            }

            sample = new MechaHorizontalSample(forward * speed, deltaYaw);
            return true;
        }

        sample = new MechaHorizontalSample(motionDirection * speed, 0f);
        return true;
    }

    private static void ValidateData(AnimationMotionData data)
    {
        if (data == null)
        {
            throw new ArgumentNullException(nameof(data));
        }

        if (data.BakedDuration <= 0f)
        {
            throw new InvalidOperationException(
                nameof(MechaMotionCurve) + " 需要 BakedDuration > 0（先烘焙 AnimationMotionData）。");
        }
    }

    private void ResetRuntimeState()
    {
        normalizedTime = 0f;
        hasNormalizedTime = false;
        isActive = true;
        lastCurveYaw = 0f;
    }
}
