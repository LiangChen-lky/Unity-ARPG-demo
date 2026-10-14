using System;
using Animancer;

public class MechaLocomotionState : MechaGroundedState
{
    private MoveGear playingGear;

    public MechaLocomotionState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        ApplyCurrentGear();
    }

    protected override void OnGroundedUpdate()
    {
        if (!HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.StoppingState);
            return;
        }

        // 只有换档才重播与改速，避免重置归一化时间。
        if (stateMachine.ReusableData.Intent.Gear != playingGear)
        {
            ApplyCurrentGear();
        }
    }

    // 换档同时改动画与速度：速度由本状态声明，基类 Move 只读。
    private void ApplyCurrentGear()
    {
        playingGear = stateMachine.ReusableData.Intent.Gear;
        SetMovementSpeed(GetGearSpeed(playingGear));
        PlayAnimation(GetLoopAnimation(playingGear));
    }

    // 档位速度只在这里选：Locomotion 是唯一知道当前档位的状态。
    private float GetGearSpeed(MoveGear gear)
    {
        switch (gear)
        {
            case MoveGear.Walk:
                return stateMachine.MechaPlayer.Data.HorizontalData.WalkSpeed;

            case MoveGear.Run:
                return stateMachine.MechaPlayer.Data.HorizontalData.RunSpeed;

            default:
                throw new InvalidOperationException(
                    nameof(MechaLocomotionState) + " 没有 " + gear + " 档的速度。");
        }
    }

    private ClipTransition GetLoopAnimation(MoveGear gear)
    {
        switch (gear)
        {
            case MoveGear.Walk:
                return AnimData.WalkAnimation;

            case MoveGear.Run:
                return AnimData.RunAnimation;

            default:
                throw new InvalidOperationException(
                    nameof(MechaLocomotionState) + " 没有 " + gear + " 档的移动循环动画。");
        }
    }
}
