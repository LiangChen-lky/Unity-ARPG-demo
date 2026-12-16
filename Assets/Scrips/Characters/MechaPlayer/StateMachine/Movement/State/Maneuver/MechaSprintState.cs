using System;
using Animancer;
using UnityEngine;

public class MechaSprintState : MechaMovementState
{
    // 连续无移动输入的累计时长，用于区分「换向空档」与「松手」。
    private float inputClearedDuration;
    private Vector2MixerState directionalMixerState;
    private Vector2 mixerParameterVelocity;

    public MechaSprintState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        inputClearedDuration = 0f;
        mixerParameterVelocity = Vector2.zero;
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.DashGate;
        stateMachine.Agent.Thruster.ClearVerticalVelocity();
        SetMovementSpeed(Data.ManeuverData.SprintData.Speed);

        // 播放四向冲刺混合树并初始化参数。
        MixerTransition2D mixer = Data.ManeuverData.SprintData.DirectionalMixer;
        if (mixer == null || mixer.Animations == null || mixer.Animations.Length == 0)
        {
            throw new InvalidOperationException(
                nameof(MechaSprintState) + " 未配置 " + nameof(MechaSprintData.DirectionalMixer) + "。");
        }

        directionalMixerState = (Vector2MixerState)stateMachine.Agent.Animancer.Play(mixer);
        directionalMixerState.Parameter = ResolveTargetMixerParameter();
    }

    public override void Exit()
    {
        directionalMixerState = null;
        base.Exit();
    }

    public override void Update()
    {
        base.Update();

        if (TryEnterDash())
        {
            return;
        }

        // Space 优先于停步判定，与 GroundedState 同序。
        if (TrySwitchToFlightFromAscend())
        {
            return;
        }

        UpdateDirectionalMixerParameter();
        TryExitOnInputCleared();
    }

    // 硬锁时朝向锁定目标，无锁顺向对齐位移。
    protected override Vector3 ResolveRotationDirection()
    {
        Vector3 facing = stateMachine.ReusableData.Intent.Facing;
        return facing != Vector3.zero ? facing : base.ResolveRotationDirection();
    }

    private void UpdateDirectionalMixerParameter()
    {
        if (directionalMixerState == null)
        {
            return;
        }

        Vector2 targetParameter = ResolveTargetMixerParameter();
        directionalMixerState.Parameter = Vector2.SmoothDamp(
            directionalMixerState.Parameter,
            targetParameter,
            ref mixerParameterVelocity,
            Data.ManeuverData.SprintData.BlendSmoothTime,
            Mathf.Infinity,
            Time.deltaTime);
    }

    // 无锁时混合树固定停在前向，硬锁时按机头与输入夹角取局部平面方向。
    private Vector2 ResolveTargetMixerParameter()
    {
        if (stateMachine.ReusableData.Intent.Facing == Vector3.zero)
        {
            return Vector2.up;
        }

        return MechaDirectionalResolver.ResolveLocalPlanarDirection(
            GetNoseDirection(),
            stateMachine.ReusableData.Intent.Move);
    }

    // 换向时按键有先后，连续清零超宽限才算松手。
    private void TryExitOnInputCleared()
    {
        if (HasMovementInput())
        {
            inputClearedDuration = 0f;
            return;
        }

        inputClearedDuration += Time.deltaTime;
        if (inputClearedDuration < Data.ManeuverData.SprintData.ExitInputGrace)
        {
            return;
        }

        stateMachine.ChangeState(stateMachine.ManeuverStoppingState);
    }
}
