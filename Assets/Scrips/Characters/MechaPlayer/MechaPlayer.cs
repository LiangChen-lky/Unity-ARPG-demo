using UnityEngine;

/// <summary>
/// 机娘组合根：只负责取组件、构造状态机、把 Unity 生命周期转发出去。
/// 这里不出现任何位移计算，移动规则的唯一入口是状态机。
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(PlayerInput))]
public class MechaPlayer : MonoBehaviour
{
    [field: Header("Data")]
    [field: SerializeField] public MechaSO Data { get; private set; }

    // 状态机唯一使用的刚体入口，状态不直接接触 Transform。
    public Rigidbody Rigidbody { get; private set; }
    public PlayerInput Input { get; private set; }
    // 移动方向按相机偏航解算，机头朝向不参与输入解算。
    public Transform MainCameraTransform { get; private set; }

    // 暴露给调试 HUD 与后续表现层读取当前状态名；移动规则的唯一入口仍是状态机自身。
    public MechaMovementStateMachine MovementStateMachine { get; private set; }

    private void Awake()
    {
        // 参数资产是硬前置：状态机连速度都要从它取，缺了只会在运行期变成一句看不懂的空引用。
        // 与其让「忘了在 Inspector 里赋值」退化成一个 NRE，不如在这里明确失败。
        if (Data == null)
        {
            throw new MissingReferenceException(nameof(MechaPlayer) + " 没有指定 MechaSO，参数无处可读。");
        }

        Rigidbody = GetComponent<Rigidbody>();
        // 设计 D0 把重力定义为推力器的一个参数，将来由推力器自己积分；M0 先用最粗的方式抵消它：
        // 关掉 PhysX 施加的重力，机体便停在场景摆放的高度上（脚底正好落地），
        // 不会一路沉到胶囊底贴地、把腿埋进地面。精细的浮空力补偿并入 Task 5b 的推力器。
        Rigidbody.useGravity = false;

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

        MovementStateMachine = new MechaMovementStateMachine(this);
    }

    private void Start()
    {
        MovementStateMachine.ChangeState(MovementStateMachine.IdlingState);
    }

    private void Update()
    {
        MovementStateMachine.HandleInput();
        MovementStateMachine.Update();
    }

    private void FixedUpdate()
    {
        MovementStateMachine.PhysicsUpdate();
    }
}
