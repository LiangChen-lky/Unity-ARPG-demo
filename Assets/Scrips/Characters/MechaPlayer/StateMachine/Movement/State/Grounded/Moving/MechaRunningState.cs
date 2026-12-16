using System;
using Animancer;
using UnityEngine;

public class MechaRunningState : MechaLocomotionState
{
    private Vector2MixerState directionalMixerState;
    private Vector2 mixerParameterVelocity;

    public MechaRunningState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override MoveGear Gear => MoveGear.Run;

    protected override MechaStoppingState StoppingState => stateMachine.RunStoppingState;

    public override void Enter()
    {
        base.Enter();
        mixerParameterVelocity = Vector2.zero;
        SetMovementSpeed(GroundedData.RunData.Speed);

        // 播放四向奔跑混合树并初始化参数。
        MixerTransition2D mixer = GroundedData.RunData.DirectionalMixer;
        if (mixer == null || mixer.Animations == null || mixer.Animations.Length == 0)
        {
            throw new InvalidOperationException(
                nameof(MechaRunningState) + " 未配置 " + nameof(MechaRunData.DirectionalMixer) + "。");
        }

        directionalMixerState = (Vector2MixerState)stateMachine.Agent.Animancer.Play(mixer);
        directionalMixerState.Parameter = ResolveTargetMixerParameter();
    }

    public override void Exit()
    {
        directionalMixerState = null;
        base.Exit();
    }

    protected override void OnGroundedUpdate()
    {
        base.OnGroundedUpdate();
        UpdateDirectionalMixerParameter();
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
            GroundedData.RunData.BlendSmoothTime,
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
}
