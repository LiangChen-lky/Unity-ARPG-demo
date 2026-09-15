using UnityEngine;

/// <summary>
/// 机娘移动状态基类：读输入、解算方向、转向与水平速度。
/// 与 ARPG 的 PlayerMovementState 的关键差别是没有「无输入就整体早退」的公共门：
/// 水平推动由输入决定，垂直方向完全不归它管，两者互不牵连，
/// 否则收油门时机娘会连同重力一起被冻在空中。
/// 注意：垂直方向的唯一写入者将来是推力器（Task 5）；当前阶段组合根关掉了 useGravity、机体不落体，
/// 所以这里既不该、也没有写任何垂直分量。
/// </summary>
public class MechaMovementState : IState
{
    protected readonly MechaMovementStateMachine stateMachine;

    public MechaMovementState(MechaMovementStateMachine stateMachine)
    {
        this.stateMachine = stateMachine;
    }

    #region IState Methods

    public virtual void Enter() { }

    public virtual void Exit() { }

    public virtual void HandleInput()
    {
        ReadMovementInput();
    }

    public virtual void Update() { }

    public virtual void PhysicsUpdate()
    {
        Rotate();
        Move();
    }

    #endregion

    #region Main Methods

    private void ReadMovementInput()
    {
        stateMachine.MovementInput = stateMachine.Player.Input.PlayerActions.Movement.ReadValue<Vector2>();
    }

    // 只负责水平位移：垂直分量不参与，下落与上升不受移动输入影响。
    private void Move()
    {
        if (!HasMovementInput())
        {
            return;
        }

        Vector3 movementDirection = GetMovementDirection();
        Vector3 currentHorizontalVelocity = GetHorizontalVelocity();
        float speed = GetMovementSpeed();

        stateMachine.Player.Rigidbody.AddForce(
            movementDirection * speed - currentHorizontalVelocity,
            ForceMode.VelocityChange);
    }

    // 只负责朝向；与 Move 共用同一个输入判断，避免无输入时原地打转。
    private void Rotate()
    {
        if (!HasMovementInput())
        {
            return;
        }

        Vector3 movementDirection = GetMovementDirection();
        if (movementDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            return;
        }

        // 读刚体朝向而不是 transform.forward：MoveRotation 只保证刚体位姿当帧更新，Transform 会滞后。
        Quaternion targetRotation = Quaternion.LookRotation(movementDirection, Vector3.up);
        Quaternion rotation = Quaternion.RotateTowards(
            stateMachine.Player.Rigidbody.rotation,
            targetRotation,
            stateMachine.Player.MovementData.TurnRate * Time.fixedDeltaTime);

        stateMachine.Player.Rigidbody.MoveRotation(rotation);
    }

    #endregion

    #region Reusable Methods

    protected bool HasMovementInput()
    {
        return stateMachine.MovementInput != Vector2.zero;
    }

    // 输入是相机相对的：按相机偏航把二维输入转成世界方向，镜头转动后操控意图不变。
    protected Vector3 GetMovementDirection()
    {
        Vector2 input = stateMachine.MovementInput;
        Vector3 forward = stateMachine.Player.MainCameraTransform.forward;
        Vector3 right = stateMachine.Player.MainCameraTransform.right;

        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        return forward * input.y + right * input.x;
    }

    protected float GetMovementSpeed()
    {
        return stateMachine.MovementInput.magnitude < stateMachine.Player.MovementData.WalkInputThreshold
            ? stateMachine.Player.MovementData.WalkSpeed
            : stateMachine.Player.MovementData.RunSpeed;
    }

    // 单独取水平速度，避免把垂直速度算进加减速而被抵消掉。
    protected Vector3 GetHorizontalVelocity()
    {
        Vector3 velocity = stateMachine.Player.Rigidbody.linearVelocity;
        velocity.y = 0f;

        return velocity;
    }

    #endregion
}
