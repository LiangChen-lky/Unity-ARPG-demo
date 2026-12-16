using UnityEngine;

public class MechaManeuverStoppingState : MechaStoppingState
{
    public MechaManeuverStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override AnimationMotionData StopMotion => StopData.ManeuverMotion;

    protected override MechaVerticalPolicy StopPolicy => MechaVerticalPolicy.DashGate;

    // 硬锁时按机头与滑行方向的夹角选四向刹停，无锁沿用前向刹停。
    protected override AnimationMotionData ResolveStopMotion(Vector3 entryDirection)
    {
        Vector3 facing = stateMachine.ReusableData.Intent.Facing;
        if (facing == Vector3.zero)
        {
            return StopData.ManeuverMotion;
        }

        SnapRotationToDirection(facing);
        MechaQuadrant quadrant = MechaDirectionalResolver.ResolveQuadrant(facing, entryDirection);
        return StopData.GetManeuverMotion(quadrant);
    }
}
