using UnityEngine;

/// <summary>
/// 机娘组合根：只负责取组件、构造状态机、把 Unity 生命周期转发出去。
/// 这里不出现任何位移计算，移动规则的唯一入口是状态机。
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(PlayerInput))]
public class MechaPlayer : MonoBehaviour
{
    [field: Header("Movement")]
    [field: SerializeField] public MechaMovementData MovementData { get; private set; } = new MechaMovementData();

    // 状态机唯一使用的刚体入口，状态不直接接触 Transform。
    public Rigidbody Rigidbody { get; private set; }
    public PlayerInput Input { get; private set; }
    // 移动方向按相机偏航解算，机头朝向不参与输入解算。
    public Transform MainCameraTransform { get; private set; }

    private MechaMovementStateMachine movementStateMachine;

    private void Awake()
    {
        Rigidbody = GetComponent<Rigidbody>();
        Input = GetComponent<PlayerInput>();
        // PlayerActions 是结构体，未初始化时内部 wrapper 为空；
        // 订阅方可能早于 PlayerInput 自身的 Awake，这里先手动初始化保证可用。
        Input.EnsureInitialized();

        Camera mainCamera = Camera.main;
        // 缺主相机时移动方向没有定义，直接失败而不是静默退化成世界方向。
        if (mainCamera == null)
        {
            throw new MissingReferenceException(
                nameof(MechaPlayer) + " needs a camera tagged MainCamera to resolve the movement direction.");
        }

        MainCameraTransform = mainCamera.transform;

        movementStateMachine = new MechaMovementStateMachine(this);
    }

    private void Start()
    {
        movementStateMachine.ChangeState(movementStateMachine.IdlingState);
    }

    private void Update()
    {
        movementStateMachine.HandleInput();
        movementStateMachine.Update();
    }

    private void FixedUpdate()
    {
        movementStateMachine.PhysicsUpdate();
    }
}
