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

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = StopPolicy;

        // 停步一定要有动画：缺 Clip 会抛。
        stoppingAnimationState = PlayAnimation(StopMotion.Animation);
        stoppingAnimationState.Events(this).OnEnd = FinishStop;

        stateMachine.MechaPlayer.CurveSampler.Begin(
            StopMotion, GetEntryDirection(), stoppingAnimationState.NormalizedTime);
    }

    public override void Exit()
    {
        if (stoppingAnimationState != null)
        {
            // 清掉 OnEnd。
            stoppingAnimationState.Events(this).OnEnd = null;
        }

        stateMachine.MechaPlayer.CurveSampler.Stop();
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
            if (stateMachine.MechaPlayer.Thruster.IsGrounded)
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
        stateMachine.MechaPlayer.CurveSampler.SetNormalizedTime(stoppingAnimationState.NormalizedTime);
    }

    private void FinishStop()
    {
        if (!stateMachine.MechaPlayer.Thruster.IsGrounded)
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
