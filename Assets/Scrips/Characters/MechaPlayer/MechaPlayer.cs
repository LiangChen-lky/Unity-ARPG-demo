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

    public MechaMissileMount MissileMount { get; private set; }

    public MechaRuntimeData RuntimeData { get; private set; }

    public Targetable AttackTarget => LockOnDriver.LockOnController.CurrentTarget;

    public IFirearm Weapon => WeaponMount.Weapon;

    public Vector3 AttackTargetPosition => RuntimeData.AttackTargetPosition;

    public MechaStats Stats { get; private set; }

    public MechaHitReceiver HitReceiver { get; private set; }

    public Targetable Targetable { get; private set; }

    public bool IsDown { get; private set; }

    private MechaInputReader intentReader;

    private void Awake()
    {
        ResolveDependencies();

        // 推导胸部锁定点。
        if (!Targetable.HasLockPoint && Animancer.Animator != null)
        {
            Targetable.SetLockPoint(Animancer.Animator.GetBoneTransform(HumanBodyBones.Chest));
        }

        // 初始化属性并订阅死亡。
        Stats.Initialize(Data.MaxHealth);
        HitReceiver.Initialize(Stats);
        Stats.Died += OnDown;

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
        intentReader = new MechaInputReader(
            Input.MechaActions, Data.InputData, MainCameraTransform, transform, LockOnDriver);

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
        // 在倒地后清空输入意图。
        RuntimeData.Intent = IsDown ? default : intentReader.Read();
        Targetable lockTarget = AttackTarget;
        RuntimeData.AttackTargetPosition = lockTarget != null
            ? lockTarget.LockPoint.position
            : MainCameraTransform.position + MainCameraTransform.forward * Data.FiringData.AimDistance;

        MovementStateMachine.HandleInput();
        MovementStateMachine.Update();
        FiringStateMachine.HandleInput();
        FiringStateMachine.Update();
        MissileMount?.Tick();
    }

    private void FixedUpdate()
    {
        // 状态机先提交本步候选，推力器最后统一落笔。
        MovementStateMachine.PhysicsUpdate();
        Thruster.PhysicsUpdate(RuntimeData.VerticalPolicy, RuntimeData.Intent.Vertical);
    }

    private void OnDestroy()
    {
        // 退订死亡事件。
        Stats.Died -= OnDown;
    }

    private void OnDown()
    {
        // 关闭运动、射击和锁定。
        IsDown = true;

        MovementStateMachine.ChangeState(MovementStateMachine.IdlingState);
        FiringStateMachine.ChangeState(FiringStateMachine.IdlingState);
        Targetable.SetAvailable(false);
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

        // 解析战斗组件依赖。
        Targetable = GetComponent<Targetable>();
        if (Targetable == null)
        {
            throw new InvalidOperationException(
                nameof(MechaPlayer) + " 所在物体缺少 " + nameof(Targetable) + "，敌人无法瞄准或制导它。");
        }

        Stats = GetComponent<MechaStats>();
        if (Stats == null)
        {
            throw new InvalidOperationException(
                nameof(MechaPlayer) + " 所在物体缺少 " + nameof(MechaStats) + "，玩家不会受伤。");
        }

        HitReceiver = GetComponent<MechaHitReceiver>();
        if (HitReceiver == null)
        {
            throw new InvalidOperationException(
                nameof(MechaPlayer) + " 所在物体缺少 " + nameof(MechaHitReceiver) + "，命中不会被结算。");
        }

        MissileMount = GetComponent<MechaMissileMount>();
    }
}
