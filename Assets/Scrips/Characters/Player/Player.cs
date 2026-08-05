using UnityEngine;
using Animancer;

[RequireComponent(typeof(PlayerInput))]
[RequireComponent(typeof(AnimancerComponent))]
public class Player : MonoBehaviour
{
    [field: Header("References")]
    [field: SerializeField] public PlayerSO Data { get; private set; }
    
    [field: Header("Collisions")]
    [field: SerializeField] public PlayerCapsuleColliderUtility ColliderUtility { get; private set; }
    [field: SerializeField] public PlayerLayerData LayerData { get; private set; }

    [field: Header("Cameras")]
    [field: SerializeField] public PlayerCameraUtility CameraUtility { get; private set; }

    [Header("Combat")]
    // 场景中实际挂载的武器控制器；Player 通过接口驱动武器，不依赖具体 Sword 类型。
    [SerializeField] private MonoBehaviour weaponControllerSource;
    
    public Animator Animator { get; private set; }
    public AnimancerComponent Animancer { get; private set; }
    public PlayerInput Input { get; private set; }
    // 玩家状态机唯一使用的武器入口，避免状态机和场景对象耦合到具体武器类。
    public IWeaponController WeaponController => weaponControllerSource as IWeaponController;
    public Rigidbody Rigidbody { get; private set; }
    public Transform MainCameraTransform { get; private set; }
    // 镜头锁定运行时控制器；由 Player 持有，移动/战斗状态只读取其结果，不改写锁定流程。
    public PlayerLockOnController LockOnController { get; private set; }

    private PlayerMovementStateMachine movementStateMachine;

    private void Awake()
    {
        // Animator 和 Animancer 必须使用同一个动画输出组件，否则原生 Controller 与 Animancer 会各自驱动一份姿势。
        Animancer = GetComponent<AnimancerComponent>();
        Animator = Animancer.Animator;
        Input = GetComponent<PlayerInput>();
        // PlayerActions 是结构体，未初始化时内部 wrapper 为空。
        // OnEnable 中的锁定输入订阅早于 PlayerInput 自身的 Awake，这里先手动初始化保证可用。
        Input.EnsureInitialized();
        Rigidbody = GetComponent<Rigidbody>();
        
        ColliderUtility.Initialize(gameObject);
        ColliderUtility.CalculateCapsuleColliderDimensions();

        CameraUtility?.Initialize();
        
        if (Camera.main != null) MainCameraTransform = Camera.main.transform;

        // 锁定控制器依赖真实相机做屏幕中心评分，传入 Camera.main 而非仅其 Transform。
        LockOnController = new PlayerLockOnController(Input, transform, Camera.main, Data.LockOnData, CameraUtility);

        movementStateMachine = new PlayerMovementStateMachine(this);
    }

    private void OnEnable()
    {
        // 与 OnDisable 配对订阅锁定输入，保持输入回调注册的对称性。
        // LockOnController 在 Awake 构造，生命周期内非空，与 movementStateMachine 一致不做空判。
        LockOnController.Enable();
    }

    private void OnDisable()
    {
        LockOnController.Disable();
    }

    private void OnValidate()
    {
        ColliderUtility.Initialize(gameObject);
        ColliderUtility.CalculateCapsuleColliderDimensions();

        if (weaponControllerSource != null && !(weaponControllerSource is IWeaponController))
        {
            Debug.LogError($"{weaponControllerSource.name} must implement {nameof(IWeaponController)}.", this);
        }
    }

    private void Start()
    {
        movementStateMachine.ChangeState(movementStateMachine.IdlingState);
    }

    private void Update()
    {
        // 先更新锁定会话（可能因目标失效/越界解除），再让状态机读取当前锁定结果。
        LockOnController.Update();

        // 锁定结果以中立的 Transform 交给状态机，HFSM 因此不必认识 Targetable 或锁定控制器。
        movementStateMachine.ReusableData.FacingTarget = LockOnController.CurrentTarget?.LockPoint;

        movementStateMachine.HandleInput();
        movementStateMachine.Update();
    }

    private void FixedUpdate()
    {
        movementStateMachine.PhysicsUpdate();
    }

    private void OnTriggerEnter(Collider collider)
    {
        movementStateMachine.OnTriggerEnter(collider);
    }
    
    private void OnTriggerExit(Collider collider)
    {
        movementStateMachine.OnTriggerExit(collider);
    }

    public void OnMovementStateAnimationEnterEvent()
    {
        movementStateMachine.OnAnimationEnterEvent();
    }
    
    public void OnMovementStateAnimationExitEvent()
    {
        movementStateMachine.OnAnimationExitEvent();
    }
    
    public void OnMovementStateAnimationTransitionEvent()
    {
        movementStateMachine.OnAnimationTransitionEvent();
    }
}
