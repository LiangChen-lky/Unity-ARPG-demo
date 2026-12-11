using System;
using Animancer;
using Cinemachine;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(PlayerInput))]
[RequireComponent(typeof(CapsuleCollider))]
[RequireComponent(typeof(AnimancerComponent))]
public class MechaPlayer : MonoBehaviour, IMechaAgent
{
    [field: Header("Data")]
    [field: SerializeField] public MechaSO Data { get; private set; }

    [field: Header("Collision")]
    [field: SerializeField] public MechaGroundingData GroundingData { get; private set; } = new MechaGroundingData();

    [field: Header("Camera")]
    [field: SerializeField] public CinemachineVirtualCamera VirtualCamera { get; private set; }

    public Rigidbody Rigidbody { get; private set; }
    public PlayerInput Input { get; private set; }
    public Transform MainCameraTransform { get; private set; }

    public AnimancerComponent Animancer { get; private set; }

    public MechaMovementStateMachine MovementStateMachine { get; private set; }

    public MechaFiringStateMachine FiringStateMachine { get; private set; }

    public MechaThruster Thruster { get; private set; }

    public MechaCurveSampler CurveSampler { get; private set; }

    public MechaLockOnDriver LockOnDriver { get; private set; }

    public MechaWeaponMount WeaponMount { get; private set; }

    public MechaRuntimeData RuntimeData { get; private set; }

    public Targetable AttackTarget => LockOnDriver.LockOnController.CurrentTarget;

    public IFirearm Weapon => WeaponMount.Weapon;

    public Vector3 AttackTargetPosition => RuntimeData.AttackTargetPosition;

    private MechaInputReader intentReader;

    private void Awake()
    {
        ResolveDependencies();

        Rigidbody.useGravity = false;

        // 先按 StepHeightPercentage 写回胶囊，再交给贴地工具。
        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        MechaCapsuleSizing.Apply(capsule, GroundingData);
        Thruster = new MechaThruster(
            Rigidbody,
            new MechaGrounding(capsule, Rigidbody, GroundingData),
            Data.VerticalData);
        CurveSampler = new MechaCurveSampler();
        RuntimeData = new MechaRuntimeData();
        intentReader = new MechaInputReader(Input.MechaActions, Data.InputData, MainCameraTransform);

        MovementStateMachine = new MechaMovementStateMachine(this);
        FiringStateMachine = new MechaFiringStateMachine(this);
    }

    private void OnValidate()
    {
        // 改 percent / 默认尺寸时立刻重算场景胶囊。
        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        if (capsule != null)
        {
            MechaCapsuleSizing.Apply(capsule, GroundingData);
        }

        if (Data == null)
        {
            Debug.LogError(nameof(MechaPlayer) + " 未指定 " + nameof(Data) + "，所有参数都读不到。", this);
        }
    }

    private void Start()
    {
        WeaponMount.Remount();
        FiringStateMachine.BuildAim();

        MovementStateMachine.ChangeState(MovementStateMachine.IdlingState);
        FiringStateMachine.ChangeState(FiringStateMachine.IdlingState);
    }

    private void Update()
    {
        // 采集本帧输入与瞄准点并推进两棵状态机。
        RuntimeData.Intent = intentReader.Read();
        Targetable lockTarget = AttackTarget;
        RuntimeData.AttackTargetPosition = lockTarget != null
            ? lockTarget.LockPoint.position
            : MainCameraTransform.position + MainCameraTransform.forward * Data.FiringData.AimDistance;

        MovementStateMachine.HandleInput();
        MovementStateMachine.Update();
        FiringStateMachine.HandleInput();
        FiringStateMachine.Update();
    }

    private void FixedUpdate()
    {
        // 状态机先提交本步候选，推力器最后统一落笔。
        MovementStateMachine.PhysicsUpdate();
        Thruster.PhysicsUpdate(RuntimeData.VerticalPolicy, RuntimeData.Intent.Vertical);
    }

    private void ResolveDependencies()
    {
        Rigidbody = GetComponent<Rigidbody>();
        Animancer = GetComponent<AnimancerComponent>();

        Input = GetComponent<PlayerInput>();
        Input.EnsureInitialized();

        MainCameraTransform = Camera.main.transform;

        LockOnDriver = GetComponent<MechaLockOnDriver>();
        if (LockOnDriver == null)
        {
            throw new InvalidOperationException(
                nameof(MechaPlayer) + " 所在物体缺少 " + nameof(MechaLockOnDriver) + "，锁定与相机跟随都不会运行。");
        }

        WeaponMount = GetComponent<MechaWeaponMount>();
        if (WeaponMount == null)
        {
            throw new InvalidOperationException(
                nameof(MechaPlayer) + " 所在物体缺少 " + nameof(MechaWeaponMount) + "，武器不会生成。");
        }
    }
}
