using System;
using UnityEngine;

public class MechaInputReader
{
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly MechaInputData inputData;
    private readonly Transform moveBasis;
    private readonly Transform selfTransform;
    private readonly MechaLockOnDriver lockOnDriver;

    private bool shouldWalk;

    public MechaInputReader(
        PlayerInputAction.MechaActions mechaActions,
        MechaInputData inputData,
        Transform moveBasis,
        Transform selfTransform,
        MechaLockOnDriver lockOnDriver)
    {
        if (moveBasis == null)
        {
            throw new ArgumentNullException(
                nameof(moveBasis),
                nameof(MechaInputReader) + " 需要移动参考系（相机的 Transform），否则无法把摇杆输入转成世界方向。");
        }

        if (selfTransform == null)
        {
            throw new ArgumentNullException(
                nameof(selfTransform),
                nameof(MechaInputReader) + " 需要机体 Transform，否则无法计算相对锁定目标的水平朝向。");
        }

        if (lockOnDriver == null)
        {
            throw new ArgumentNullException(
                nameof(lockOnDriver),
                nameof(MechaInputReader) + " 需要锁定驱动组件，否则无法判断硬锁朝向。");
        }

        this.mechaActions = mechaActions;
        this.inputData = inputData;
        this.moveBasis = moveBasis;
        this.selfTransform = selfTransform;
        this.lockOnDriver = lockOnDriver;
    }

    public MechaIntent Read()
    {
        if (mechaActions.WalkToggle.WasPressedThisFrame())
        {
            shouldWalk = !shouldWalk;
        }

        Vector2 move = mechaActions.Movement.ReadValue<Vector2>();
        MechaLockOnController lockOnController = lockOnDriver.LockOnController;
        Targetable hardLockTarget = lockOnController != null && lockOnController.IsLockedOn
            ? lockOnController.CurrentTarget
            : null;

        // 组合本帧的移动、朝向与战斗意图。
        return new MechaIntent(
            ResolveWorldDirection(move),
            ResolveGear(move),
            mechaActions.Throttle.IsPressed(),
            ResolveVertical(),
            mechaActions.Fire.IsPressed(),
            ResolveMissile(),
            ResolveFacing(selfTransform.position, hardLockTarget));
    }

    // 硬锁目标投影到水平面，得到世界期望朝向。
    internal static Vector3 ResolveFacing(Vector3 selfPosition, Targetable hardLockTarget)
    {
        if (hardLockTarget == null)
        {
            return Vector3.zero;
        }

        Vector3 toTarget = hardLockTarget.LockPoint.position - selfPosition;
        toTarget.y = 0f;
        return toTarget.sqrMagnitude > 1e-6f ? toTarget.normalized : Vector3.zero;
    }

    // 摇杆输入投影到参考系的水平面，得到世界方向。
    private Vector3 ResolveWorldDirection(Vector2 input)
    {
        if (input == Vector2.zero)
        {
            return Vector3.zero;
        }

        Vector3 forward = moveBasis.forward;
        Vector3 right = moveBasis.right;

        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        return forward * input.normalized.y + right * input.normalized.x;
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

    private MissileRequest ResolveMissile()
    {
        // 组合左右两侧的导弹请求。
        MissileRequest request = MissileRequest.None;

        if (mechaActions.MissileLeft.IsPressed())
        {
            request |= MissileRequest.Left;
        }

        if (mechaActions.MissileRight.IsPressed())
        {
            request |= MissileRequest.Right;
        }

        return request;
    }
}
