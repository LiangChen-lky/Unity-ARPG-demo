using System;
using Animancer;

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

        // 只有换档才重播，避免重置归一化时间。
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
