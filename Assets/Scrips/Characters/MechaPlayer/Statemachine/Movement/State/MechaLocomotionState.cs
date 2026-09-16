using System;
using Animancer;

/// <summary>
/// 移动（设计 §4 的 Locomotion）：推进与转向由基类 PhysicsUpdate 完成；水平输入归零即转入收油门。
/// 名字对齐设计表——它承载的是「有输入时的持续运动」，与方向、档位、介质都无关。
/// Walk / Run 循环按意图档离散 Play，切档时重播。
/// </summary>
public class MechaLocomotionState : MechaMovementState
{
    private SpeedTier playingTier;

    public MechaLocomotionState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        PlayLocomotionLoopForCurrentTier();
    }

    public override void Update()
    {
        base.Update();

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
