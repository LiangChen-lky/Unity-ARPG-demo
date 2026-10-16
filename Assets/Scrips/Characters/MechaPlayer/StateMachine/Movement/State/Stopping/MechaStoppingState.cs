using Animancer;
using UnityEngine;

// 停步骨架：锁入场方向回放停步曲线与其动画，媒介与可取消性由子类声明。
public abstract class MechaStoppingState : MechaMovementState
{
    private AnimancerState stoppingAnimationState;

    public MechaStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected MechaStopData StopData => Data.StopData;

    protected abstract AnimationMotionData StopMotion { get; }

    protected virtual MechaVerticalPolicy StopPolicy => MechaVerticalPolicy.GroundFloat;

    protected virtual bool CancellableByMovement => true;

    // 贴地媒介才做 Space 进 Flight、探针打空进 Fall。
    private bool IsGroundedStop => StopPolicy == MechaVerticalPolicy.GroundFloat;

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = StopPolicy;

        // 停步一定要有动画：缺 Clip 会抛（配置错误不静默降级成"人滑动画不播"）。
        stoppingAnimationState = PlayAnimation(StopMotion);
        stoppingAnimationState.Events(this).OnEnd = FinishStop;

        stateMachine.MechaPlayer.CurveSampler.Begin(
            StopMotion, GetEntryDirection(), stoppingAnimationState.NormalizedTime);
    }

    public override void Exit()
    {
        if (stoppingAnimationState != null)
        {
            // 清掉 OnEnd，避免迟到回调再切状态。
            stoppingAnimationState.Events(this).OnEnd = null;
        }

        stateMachine.MechaPlayer.CurveSampler.Stop();
        stoppingAnimationState = null;
        base.Exit();
    }

    public override void Update()
    {
        base.Update();

        // 可取消的停步允许直接点火冲刺。
        if (CancellableByMovement && TryEnterDash())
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

        if (CancellableByMovement && HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.GetLocomotionState(stateMachine.ReusableData.Intent.Gear));
            return;
        }

        // 位移进度跟动画：曲线与动画同源，才不会人滑动画不播。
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
            stateMachine.ChangeState(stateMachine.GetLocomotionState(stateMachine.ReusableData.Intent.Gear));
            return;
        }

        stateMachine.ChangeState(stateMachine.IdlingState);
    }
}
