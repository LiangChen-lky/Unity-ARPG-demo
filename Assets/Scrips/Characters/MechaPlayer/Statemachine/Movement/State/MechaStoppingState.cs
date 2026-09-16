using Animancer;
using UnityEngine;

/// <summary>
/// 收油门：按当前水平速度成比例施加反向力把速度收掉，停稳后回待机。
/// 同样只作用于水平方向，下落中的机娘不会被这个状态刹住。
/// Enter 时按速度选 Walk/Run 停步片离散 Play（无 MotionDriver，位移仍归刚体减速）。
/// </summary>
public class MechaStoppingState : MechaMovementState
{
    public MechaStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        PlayAnimation(GetStopAnimationForCurrentSpeed());
    }

    public override void Update()
    {
        base.Update();

        // 收油过程中重新给输入就直接回到移动，不必先停稳。
        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.LocomotionState);
            return;
        }

        float stopSpeed = stateMachine.Player.Data.HorizontalData.StopSpeedThreshold;
        if (GetHorizontalVelocity().sqrMagnitude <= stopSpeed * stopSpeed)
        {
            stateMachine.ChangeState(stateMachine.IdlingState);
        }
    }

    public override void PhysicsUpdate()
    {
        // 基类此时已是空操作（无输入，Move/Rotate 各自早退），保留调用是为了不切断基类的物理职责。
        base.PhysicsUpdate();

        // 比例衰减：乘 fixedDeltaTime 让减速速度与物理步长无关。
        Vector3 horizontalVelocity = GetHorizontalVelocity();
        stateMachine.Player.Rigidbody.AddForce(
            -horizontalVelocity * stateMachine.Player.Data.HorizontalData.Deceleration * Time.fixedDeltaTime,
            ForceMode.VelocityChange);
    }

    // 停步片只在本状态消费：超过走/跑中点用跑停，否则走停。
    private ClipTransition GetStopAnimationForCurrentSpeed()
    {
        float speed = GetHorizontalVelocity().magnitude;
        float walk = stateMachine.Player.Data.HorizontalData.WalkSpeed;
        float run = stateMachine.Player.Data.HorizontalData.RunSpeed;
        float midpoint = (walk + run) * 0.5f;

        return speed >= midpoint
            ? LocomotionAnimData.RunStopAnimation
            : LocomotionAnimData.WalkStopAnimation;
    }
}
