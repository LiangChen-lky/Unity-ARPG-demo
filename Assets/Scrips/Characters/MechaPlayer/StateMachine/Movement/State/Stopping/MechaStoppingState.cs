using Animancer;
using UnityEngine;

public abstract class MechaStoppingState : MechaMovementState
{
    private AnimancerState stoppingAnimationState;

    public MechaStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected MechaStopData StopData => Data.StopData;

    protected abstract AnimationMotionData StopMotion { get; }

    protected virtual MechaVerticalPolicy StopPolicy => MechaVerticalPolicy.GroundFloat;

    // 贴地媒介才做 Space 进 Flight、探针打空进 Fall。
    private bool IsGroundedStop => StopPolicy == MechaVerticalPolicy.GroundFloat;

    // 默认按停步档位取固定动作，派生状态可按入场方向改选。
    protected virtual AnimationMotionData ResolveStopMotion(Vector3 entryDirection)
    {
        return StopMotion;
    }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = StopPolicy;

        Vector3 entryDirection = GetEntryDirection();
        AnimationMotionData stopMotion = ResolveStopMotion(entryDirection);

        // 播放停步动画。
        stoppingAnimationState = PlayAnimation(stopMotion.Animation);
        stoppingAnimationState.Events(this).OnEnd = FinishStop;

        stateMachine.Agent.CurveSampler.Begin(
            stopMotion, entryDirection, stoppingAnimationState.NormalizedTime);
    }

    public override void Exit()
    {
        if (stoppingAnimationState != null)
        {
            // 清掉 OnEnd。
            stoppingAnimationState.Events(this).OnEnd = null;
        }

        stateMachine.Agent.CurveSampler.Stop();
        stoppingAnimationState = null;
        base.Exit();
    }

    public override void Update()
    {
        base.Update();

        if (TryEnterDash())
        {
            return;
        }

        if (IsGroundedStop)
        {
            if (TrySwitchToFlightFromAscend())
            {
                return;
            }

            if (TrySwitchToFallIfAirborne())
            {
                return;
            }
        }

        if (HasMovementInput())
        {
            // 空中被打断按弹道落下。
            if (stateMachine.Agent.Thruster.IsGrounded)
            {
                OnMove();
            }
            else
            {
                stateMachine.ChangeState(stateMachine.FallingState);
            }

            return;
        }

        // 位移进度跟动画。
        stateMachine.Agent.CurveSampler.SetNormalizedTime(stoppingAnimationState.NormalizedTime);
    }

    private void FinishStop()
    {
        if (!stateMachine.Agent.Thruster.IsGrounded)
        {
            stateMachine.ChangeState(stateMachine.FallingState);
            return;
        }

        if (HasMovementInput())
        {
            OnMove();
            return;
        }

        stateMachine.ChangeState(stateMachine.IdlingState);
    }
}
