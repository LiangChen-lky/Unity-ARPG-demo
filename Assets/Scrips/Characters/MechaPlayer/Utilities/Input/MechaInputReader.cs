using UnityEngine;

public class MechaInputReader
{
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly MechaInputData inputData;

    private bool shouldWalk;

    public MechaInputReader(PlayerInputAction.MechaActions mechaActions, MechaInputData inputData)
    {
        this.mechaActions = mechaActions;
        this.inputData = inputData;
    }

    public MechaIntent Read()
    {
        if (mechaActions.WalkToggle.WasPressedThisFrame())
        {
            shouldWalk = !shouldWalk;
        }

        Vector2 move = mechaActions.Movement.ReadValue<Vector2>();

        // Move 传归一化方向，幅度只参与判档。
        return new MechaIntent(
            move.normalized,
            ResolveGear(move),
            mechaActions.Throttle.IsPressed(),
            ResolveVertical());
    }

    // 幅度落在走行区间，或键鼠走行开关打开，都判为走档。
    private MoveGear ResolveGear(Vector2 move)
    {
        if (move == Vector2.zero)
        {
            return MoveGear.Idle;
        }

        return move.magnitude < inputData.WalkInputThreshold || shouldWalk
            ? MoveGear.Walk
            : MoveGear.Run;
    }

    // 上升优先于下压。
    private VerticalIntent ResolveVertical()
    {
        if (mechaActions.Ascend.IsPressed())
        {
            return VerticalIntent.Ascend;
        }

        return mechaActions.Descend.IsPressed() ? VerticalIntent.Descend : VerticalIntent.None;
    }
}
