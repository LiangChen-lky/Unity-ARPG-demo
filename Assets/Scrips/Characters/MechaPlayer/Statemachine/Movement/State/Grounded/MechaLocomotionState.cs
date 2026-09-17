using System;
using Animancer;

/// <summary>
/// 地面移动：仅 Walk/Run；水平归零 → Stopping。
/// </summary>
public class MechaLocomotionState : MechaGroundedState
{
    private SpeedTier playingTier;

    public MechaLocomotionState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        PlayLocomotionLoopForCurrentTier();
    }

    protected override void OnGroundedUpdate()
    {
        if (!HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.StoppingState);
            return;
        }

        // 走↔跑切档时换循环；同档不重 Play，避免每帧重置归一化时间。
        if (stateMachine.ReusableData.Intent.Tier != playingTier)
        {
            PlayLocomotionLoopForCurrentTier();
        }
    }

    private void PlayLocomotionLoopForCurrentTier()
    {
        playingTier = stateMachine.ReusableData.Intent.Tier;
        PlayAnimation(GetLoopAnimation(playingTier));
    }

    // 走/跑循环只在本状态消费，选片留在这里，不抬到基类。
    private ClipTransition GetLoopAnimation(SpeedTier tier)
    {
        switch (tier)
        {
            case SpeedTier.Walk:
                return LocomotionAnimData.WalkAnimation;

            case SpeedTier.Run:
                return LocomotionAnimData.RunAnimation;

            default:
                throw new InvalidOperationException(
                    nameof(MechaLocomotionState) + " 没有 " + tier + " 档的移动循环动画。");
        }
    }
}
