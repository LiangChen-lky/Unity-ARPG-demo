using UnityEngine;

public class MechaInputReader
{
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly MechaHorizontalData horizontalData;

    private bool shouldWalk;

    public MechaInputReader(PlayerInputAction.MechaActions mechaActions, MechaHorizontalData horizontalData)
    {
        this.mechaActions = mechaActions;
        this.horizontalData = horizontalData;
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
            ResolveTier(move),
            mechaActions.Throttle.IsPressed(),
            ResolveVertical());
    }

    // 幅度落在走行区间，或键鼠走行开关打开，都判为 1 档。
    private SpeedTier ResolveTier(Vector2 move)
    {
        if (move == Vector2.zero)
        {
            return SpeedTier.Idle;
        }

        return move.magnitude < horizontalData.WalkInputThreshold || shouldWalk
            ? SpeedTier.Walk
            : SpeedTier.Run;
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
