using Animancer;
using UnityEngine;

// 停步骨架：锁入场方向回放停步曲线，媒介、可取消性与进度源由子类声明。
public abstract class MechaStoppingState : MechaMovementState
{
    private AnimancerState stoppingAnimationState;
    private float normalizedTime;
    private float bakedDuration;

    public MechaStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected MechaStopData StopData => Data.StopData;

    protected abstract AnimationMotionData StopMotion { get; }

    protected virtual MechaVerticalPolicy StopPolicy => MechaVerticalPolicy.GroundFloat;

    protected virtual bool CancellableByMovement => true;

    protected virtual bool IsAnimationDriven => true;

    // 贴地媒介才做 Space 进 Flight、探针打空进 Fall。
    private bool IsGroundedStop => StopPolicy == MechaVerticalPolicy.GroundFloat;

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = StopPolicy;

        if (IsAnimationDriven)
        {
            stoppingAnimationState = PlayAnimation(StopMotion);
            stoppingAnimationState.Events(this).OnEnd = FinishStop;
        }
        else
        {
            bakedDuration = StopMotion.BakedDuration;
        }

        stateMachine.MechaPlayer.CurveSampler.Begin(StopMotion, GetEntryDirection(), GetStartNormalizedTime());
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
        if (CancellableByMovement && ThrottleEdge)
        {
            stateMachine.ChangeState(stateMachine.DashState);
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

        AdvanceProgress();
    }

    private float GetStartNormalizedTime()
    {
        return stoppingAnimationState == null ? 0f : stoppingAnimationState.NormalizedTime;
    }

    private void AdvanceProgress()
    {
        if (IsAnimationDriven)
        {
            stateMachine.MechaPlayer.CurveSampler.SetNormalizedTime(stoppingAnimationState.NormalizedTime);
            return;
        }

        // 占位曲线无动画：用 timer 推进（P2 真烘焙后与动画同步）。
        normalizedTime += Time.deltaTime / bakedDuration;
        stateMachine.MechaPlayer.CurveSampler.SetNormalizedTime(normalizedTime);
        if (normalizedTime >= 1f)
        {
            FinishStop();
        }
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
