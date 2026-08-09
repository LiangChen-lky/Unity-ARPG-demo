using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovementState : IState, ITriggerHandler
{
    protected PlayerMovementStateMachine stateMachine;

    protected PlayerGroundedData GroundedData;
    protected PlayerAirborneData AirborneData;

    public PlayerMovementState(PlayerMovementStateMachine stateMachine)
    {
        this.stateMachine = stateMachine;
        GroundedData = stateMachine.Player.Data.GroundedData;
        AirborneData = stateMachine.Player.Data.AirborneData;

        InitializeData();
    }

    private void InitializeData()
    {
        SetRotationData(GroundedData.BaseRotationData);
    }

    #region IState Methods
    public virtual void Enter()
    {
        Debug.Log(GetType().Name);

        AddInputActionCallbacks();
    }

    public virtual void Exit()
    {
        RemoveInputActionCallbacks();
    }

    public virtual void HandleInput()
    {
        ReadMovementInput();
    }

    public virtual void Update()
    {
        
    }

    public virtual void PhysicsUpdate()
    {
        Rotate();

        Move();
    }

    public virtual void OnAnimationEnterEvent()
    {
        
    }

    public virtual void OnAnimationExitEvent()
    {
        
    }

    public virtual void OnAnimationTransitionEvent()
    {
        
    }

    #endregion

    #region ITrigger Methods

    public virtual void OnTriggerEnter(Collider collider)
    {
        OnContactWithGround();
    }

    public virtual void OnTriggerExit(Collider collider)
    {
        OnExitWithGround();
    }

    #endregion
    
    #region Main Methods
    
    private void ReadMovementInput()
    {
        stateMachine.ReusableData.MovementInput = stateMachine.Player.Input.PlayerActions.Movement.ReadValue<Vector2>();
    }

    // 只负责水平位移：移动方向恒由玩家输入与相机偏航决定，与角色当前朝向无关。
    private void Move()
    {
        if (stateMachine.ReusableData.MovementSpeedModifier == 0f || stateMachine.ReusableData.MovementInput == Vector2.zero)
        {
            return;
        }

        Vector3 movementDirection = GetMovementDirection();

        Vector3 currentHorizontalVelocity = GetPlayerHorizontalVelocity();
        float speed = GetMovementSpeed();

        stateMachine.Player.Rigidbody.AddForce(movementDirection * speed - currentHorizontalVelocity, ForceMode.VelocityChange);
    }

    // 只负责角色朝向；与 Move 共用早退条件，保证无移动输入时既不位移也不转身。
    private void Rotate()
    {
        if (stateMachine.ReusableData.MovementSpeedModifier == 0f || stateMachine.ReusableData.MovementInput == Vector2.zero)
        {
            return;
        }

        UpdateFacingRotation();

        RotateTowardTargetRotation();
    }

    // 决定本帧的目标朝向角：没有朝向目标时朝向移动方向，有目标时看向目标。
    private void UpdateFacingRotation()
    {
        Transform facingTarget = stateMachine.ReusableData.FacingTarget;

        if (facingTarget == null)
        {
            UpdateTargetRotation(GetMovementInput());

            return;
        }

        Vector3 directionToTarget = facingTarget.position - stateMachine.Player.transform.position;
        directionToTarget.y = 0f;

        // 与目标水平重合时方向没有定义，保持当前朝向，避免被算成正北后突然转身。
        if (directionToTarget.sqrMagnitude <= Mathf.Epsilon)
        {
            return;
        }

        // 指向目标的向量已经在世界空间，不能再叠加相机偏航。
        UpdateTargetRotation(directionToTarget, false);
    }

    private float AddCameraRotationToAngle(float directionAngle)
    {
        if (stateMachine.Player.MainCameraTransform == null)
        {
            return directionAngle;
        }

        directionAngle += stateMachine.Player.MainCameraTransform.eulerAngles.y;
        if (directionAngle > 360)
        {
            directionAngle %= 360;
        }

        return directionAngle;
    }

    private static float GetDirectionAngle(Vector3 direction)
    {
        float directionAngle = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        if (directionAngle < 0f)
        {
            directionAngle += 360f;
        }

        return directionAngle;
    }

    #endregion
    
    #region Reusable Methods

    protected float GetMovementSpeed()
    {
        return GetMovementSpeed(stateMachine.ReusableData.MovementSpeedModifier);
    }

    /// <summary>
    /// 按指定档位计算目标速度，让过渡状态无需改写 ReusableData 也能取得后续 Run 的速度。
    /// </summary>
    protected float GetMovementSpeed(float speedModifier)
    {
        return speedModifier * GroundedData.BaseSpeed *
               stateMachine.ReusableData.MovementOnSlopeSpeedModifier;
    }

    protected Vector3 GetMovementInput()
    {
        return new Vector3(stateMachine.ReusableData.MovementInput.x, 0f, stateMachine.ReusableData.MovementInput.y);
    }

    // 输入方向叠加相机偏航后的世界移动方向；算法与 UpdateTargetRotation 内部一致，但不写入朝向数据。
    // Dash 等自行决定方向的状态复用它，保证方向口径与普通移动一致。
    protected Vector3 GetMovementDirection()
    {
        float movementYAngle = AddCameraRotationToAngle(GetDirectionAngle(GetMovementInput()));

        return GetTargetRotationDirection(movementYAngle);
    }
    
    /// <summary>
    /// 把世界移动方向转换到角色本地坐标系的二维分量：x 为左右、y 为前后。
    /// 未锁定时角色朝向跟随移动方向，此值收敛为 (0, 1)；锁定时随相对位置持续变化。
    /// 作为八向动画混合树（Vector2MixerState）的统一参数，一个变量同时覆盖锁定与未锁定两种情形。
    /// </summary>
    protected Vector2 GetLocalMovementDirection()
    {
        Vector3 worldDirection = GetMovementDirection();
        if (worldDirection.sqrMagnitude < Mathf.Epsilon)
        {
            return Vector2.zero;
        }

        Vector3 local = stateMachine.Player.transform.InverseTransformDirection(worldDirection);
        return new Vector2(local.x, local.z);
    }

    protected Vector3 GetPlayerHorizontalVelocity()
    {
        Vector3 horizontalVelocity = stateMachine.Player.Rigidbody.linearVelocity;
        horizontalVelocity.y = 0f;
        return horizontalVelocity;
    }

    protected Vector3 GetPlayerVerticalVelocity()
    {
        return new Vector3(0f, stateMachine.Player.Rigidbody.linearVelocity.y, 0f);
    }
    
    protected void ResetVelocity()
    {
        stateMachine.Player.Rigidbody.linearVelocity = Vector3.zero;
    }

    protected void ResetHorizontalVelocity()
    {
        stateMachine.Player.Rigidbody.linearVelocity = GetPlayerVerticalVelocity();
    }

    protected void ResetVerticalVelocity()
    {
        Vector3 playerHorizontalVelocity = GetPlayerHorizontalVelocity();
        stateMachine.Player.Rigidbody.linearVelocity = playerHorizontalVelocity;
    }
    
    protected Vector3 GetTargetRotationDirection(float targetAngle)
    {
        return Quaternion.Euler(0f, targetAngle, 0f) * Vector3.forward;
    }
    
    protected float UpdateTargetRotation(Vector3 direction, bool shouldConsiderCameraRotation = true)
    {
        float directionAngle = GetDirectionAngle(direction);

        if (shouldConsiderCameraRotation)
        {
            directionAngle = AddCameraRotationToAngle(directionAngle);
        }

        if (!Mathf.Approximately(directionAngle, stateMachine.ReusableData.CurrentTargetRotation.y))
        {
            UpdateTargetRotationData(directionAngle);
        }
        return directionAngle;
    }

    private void UpdateTargetRotationData(float directionAngle)
    {
        stateMachine.ReusableData.CurrentTargetRotation.y = directionAngle;
        stateMachine.ReusableData.DampedTargetRotationPassedTime.y = 0f;
    }


    protected void RotateTowardTargetRotation()
    {
        float currentYAngle = stateMachine.Player.Rigidbody.rotation.eulerAngles.y;

        if (Mathf.Approximately(currentYAngle, stateMachine.ReusableData.CurrentTargetRotation.y))
        {
            return;
        }

        float smoothingYAngle = Mathf.SmoothDampAngle(currentYAngle, stateMachine.ReusableData.CurrentTargetRotation.y,
            ref stateMachine.ReusableData.DampedTargetRotationVelocity.y, stateMachine.ReusableData.TimeToReachTargetRotation.y - stateMachine.ReusableData.DampedTargetRotationPassedTime.y);
        stateMachine.ReusableData.DampedTargetRotationPassedTime.y += Time.deltaTime;
        
        Quaternion targetRotation = Quaternion.Euler(0f, smoothingYAngle, 0f);
        stateMachine.Player.Rigidbody.MoveRotation(targetRotation);
    }

    protected bool IsMovingHorizontally(float minimumMagnitude = 0.1f)
    {
        Vector3 horizontalVelocity = GetPlayerHorizontalVelocity();
        Vector2 velocity = new Vector2(horizontalVelocity.x, horizontalVelocity.z);
        return velocity.magnitude > minimumMagnitude;
    }
    
    protected void SetRotationData(PlayerRotationData rotationData)
    {
        stateMachine.ReusableData.RotationData = rotationData;
        stateMachine.ReusableData.TimeToReachTargetRotation.y =
            stateMachine.ReusableData.RotationData.TargetRotationReachTime.y;
    }

    protected void SetBaseRotationData()
    {
        SetRotationData(GroundedData.BaseRotationData);
    }
    
    protected bool IsMovingUp(float minimum = 0.1f)
    {
        return GetPlayerVerticalVelocity().y > minimum;
    }
    
    protected bool IsMovingDown(float minimum = 0.1f)
    {
        return GetPlayerVerticalVelocity().y < -minimum;
    }
    
    protected virtual void OnContactWithGround()
    {
        
    }

    protected virtual void OnExitWithGround()
    {
        
    }

    protected void UpdateCameraRecenteringState(Vector2 movementInput)
    {
        if (movementInput == Vector2.zero || stateMachine.Player.MainCameraTransform == null)
        {
            return;
        }

        if (movementInput == Vector2.up)
        {
            DisableCameraRecentering();
            return;
        }

        float cameraVerticalAngle = stateMachine.Player.MainCameraTransform.eulerAngles.x;
        if (cameraVerticalAngle >= 270f)
        {
            cameraVerticalAngle -= 360f;
        }

        cameraVerticalAngle = Mathf.Abs(cameraVerticalAngle);

        if (movementInput == Vector2.down)
        {
            SetCameraRecenteringState(cameraVerticalAngle, GroundedData.BackwardsCameraRecenteringData);
            return;
        }

        SetCameraRecenteringState(cameraVerticalAngle, GroundedData.SidewaysCameraRecenteringData);
    }

    protected void EnableCameraRecentering(float waitTime = -1f, float recenteringTime = -1f)
    {
        float movementSpeed = GetMovementSpeed();

        if (movementSpeed == 0f)
        {
            movementSpeed = GroundedData.BaseSpeed;
        }

        stateMachine.Player.CameraUtility?.EnableRecentering(waitTime, recenteringTime, GroundedData.BaseSpeed, movementSpeed);
    }

    protected void DisableCameraRecentering()
    {
        stateMachine.Player.CameraUtility?.DisableRecentering();
    }

    protected void SetCameraRecenteringState(float cameraVerticalAngle, List<PlayerCameraRecenteringData> cameraRecenteringData)
    {
        if (cameraRecenteringData == null)
        {
            DisableCameraRecentering();
            return;
        }

        foreach (PlayerCameraRecenteringData recenteringData in cameraRecenteringData)
        {
            if (!recenteringData.IsWithinRange(cameraVerticalAngle))
            {
                continue;
            }

            EnableCameraRecentering(recenteringData.WaitTime, recenteringData.RecenteringTime);
            return;
        }

        DisableCameraRecentering();
    }
    
    protected virtual void AddInputActionCallbacks()
    {
        stateMachine.Player.Input.PlayerActions.WalkToggle.started += OnWalkToggleStarted;
        stateMachine.Player.Input.PlayerActions.Look.started += OnMouseMovementStarted;
        stateMachine.Player.Input.PlayerActions.Movement.performed += OnMovementPerformed;
        stateMachine.Player.Input.PlayerActions.Movement.canceled += OnMovementCanceled;
        stateMachine.Player.Input.PlayerActions.Attack.started += OnAttackStarted;
    }

    protected virtual void RemoveInputActionCallbacks()
    {
        stateMachine.Player.Input.PlayerActions.WalkToggle.started -= OnWalkToggleStarted;
        stateMachine.Player.Input.PlayerActions.Look.started -= OnMouseMovementStarted;
        stateMachine.Player.Input.PlayerActions.Movement.performed -= OnMovementPerformed;
        stateMachine.Player.Input.PlayerActions.Movement.canceled -= OnMovementCanceled;
        stateMachine.Player.Input.PlayerActions.Attack.started -= OnAttackStarted;
    }
    
    #endregion

    #region Input Methods
    
    protected virtual void OnMovementCanceled(InputAction.CallbackContext context)
    {
        DisableCameraRecentering();
    }

    protected virtual void OnMovementStarted(InputAction.CallbackContext context)
    {
        
    }

    protected virtual void OnWalkToggleStarted(InputAction.CallbackContext context)
    {
        stateMachine.ReusableData.ShouldWalk = !stateMachine.ReusableData.ShouldWalk;
    }

    private void OnMouseMovementStarted(InputAction.CallbackContext context)
    {
        UpdateCameraRecenteringState(stateMachine.ReusableData.MovementInput);
    }

    private void OnMovementPerformed(InputAction.CallbackContext context)
    {
        UpdateCameraRecenteringState(context.ReadValue<Vector2>());
    }
    
    protected virtual void OnAttackStarted(InputAction.CallbackContext context)
    {
        // 攻击状态会在 Enter 的最开始校验配置，避免在两个入口重复执行同一份校验。
        stateMachine.ChangeState(stateMachine.AttackState);
    }
    #endregion
}
