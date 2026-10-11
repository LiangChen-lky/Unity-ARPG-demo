using Animancer;
using UnityEngine;

/// <summary>
/// 机娘组合根：只负责取组件、构造状态机、把 Unity 生命周期转发出去。
/// 这里不出现任何位移计算，移动规则的唯一入口是状态机。
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(PlayerInput))]
[RequireComponent(typeof(CapsuleCollider))]
[RequireComponent(typeof(AnimancerComponent))]
public class MechaPlayer : MonoBehaviour
{
    [field: Header("Data")]
    [field: SerializeField] public MechaSO Data { get; private set; }

    // 状态机唯一使用的刚体入口，状态不直接接触 Transform。
    public Rigidbody Rigidbody { get; private set; }
    public PlayerInput Input { get; private set; }
    // 移动方向按相机偏航解算，机头朝向不参与输入解算。
    public Transform MainCameraTransform { get; private set; }

    // 状态各自 Animancer.Play；组合根只暴露组件。
    public AnimancerComponent Animancer { get; private set; }

    // 暴露给调试 HUD 与后续表现层读取当前状态名；移动规则的唯一入口仍是状态机自身。
    public MechaMovementStateMachine MovementStateMachine { get; private set; }

    // 速度的合成与编排入口：状态只提交；垂直按 VerticalPolicy 分派（贴地吸附由 MechaGrounding 落笔），水平取曲线或连续候选。
    public MechaThruster Thruster { get; private set; }

    // 一次性动作曲线采样器：Stop / 未来 Dash·Land 共用。只算不写——由状态基类每物理步采样一次，速度交推力器、偏航自己落笔。
    public MechaMotionCurve MotionCurve { get; private set; }

    private void Awake()
    {
        // 依赖：状态机的构造函数要读 Input.MechaActions，竖直轴要读 Data 与刚体。
        ResolveDependencies();

        // 设计 D0 把重力算作推力器的参数：关掉 PhysX 重力，垂直一律由 Thruster 按 VerticalPolicy 写。
        Rigidbody.useGravity = false;

        // 先按 StepHeightPercentage 写回胶囊，再交给贴地工具——目标高度读的就是算完后的 center.y。
        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        MechaCapsuleSizing.Apply(capsule, Data.GroundingData);
        Thruster = new MechaThruster(
            Rigidbody,
            new MechaGrounding(capsule, Rigidbody, Data.GroundingData),
            Data.VerticalData);
        MotionCurve = new MechaMotionCurve();

        MovementStateMachine = new MechaMovementStateMachine(this);
    }

    private void OnValidate()
    {
        // 缺参数资产在运行期只会变成一句空引用（Awake 里第一次读 Data.GroundingData），
        // 在 Inspector 期当场报错才是可修的位置；与 Player.OnValidate 对武器引用的处理同款。
        if (Data == null)
        {
            Debug.LogError(nameof(MechaPlayer) + " 没有指定 MechaSO，参数无处可读。", this);
            return;
        }

        // 与 Player.OnValidate 一样：改 percent / 默认尺寸时立刻重算场景胶囊，编辑器里看得见。
        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        if (capsule != null)
        {
            MechaCapsuleSizing.Apply(capsule, Data.GroundingData);
        }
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
        // 本步顺序：状态机走曲线段或输入段，提交本步水平与朝向；推力器再按政策写垂直、最后落笔水平。
        // 每步只在最后合成一次，所以推力器必须排在状态机之后。
        MovementStateMachine.PhysicsUpdate();
        Thruster.PhysicsUpdate(
            MovementStateMachine.ReusableData.VerticalPolicy,
            MovementStateMachine.ReusableData.Intent.Vertical);
    }

    private void ResolveDependencies()
    {
        Rigidbody = GetComponent<Rigidbody>();
        Animancer = GetComponent<AnimancerComponent>();

        Input = GetComponent<PlayerInput>();
        // PlayerActions 是结构体，未初始化时内部 wrapper 为空；
        // 订阅方可能早于 PlayerInput 自身的 Awake，这里先手动初始化保证可用。
        Input.EnsureInitialized();

        // 没有主相机就没有移动方向，不存在可降级的路径；Camera.main 为空时这一行自己就会炸，不必另加守卫。
        MainCameraTransform = Camera.main.transform;
    }
}
