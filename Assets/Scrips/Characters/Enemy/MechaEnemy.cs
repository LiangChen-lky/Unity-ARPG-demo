using System;
using Animancer;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
[RequireComponent(typeof(AnimancerComponent))]
public class MechaEnemy : MonoBehaviour, IMechaAgent
{
    [field: Header("Data")]
    [field: SerializeField] public MechaSO Data { get; private set; }
    [field: SerializeField] public EnemySO EnemyData { get; private set; }

    [field: Header("Collision")]
    [field: SerializeField] public MechaGroundingData GroundingData { get; private set; } = new MechaGroundingData();

    [field: Header("Runtime Components")]
    [field: SerializeField] public EnemyStats Stats { get; private set; }
    [field: SerializeField] public EnemyHitReceiver HitReceiver { get; private set; }
    [field: SerializeField] public Targetable Targetable { get; private set; }

    [field: Tooltip("追击目标；留空则在 Awake 时按 Player tag 查找。")]
    [field: SerializeField] public Transform ChaseTarget { get; private set; }

    [SerializeField] private EnemySquadHost squadHost;

    [field: SerializeField] public bool AiEnabled { get; set; } = true;

    public Rigidbody Rigidbody { get; private set; }
    public AnimancerComponent Animancer { get; private set; }
    public MechaThruster Thruster { get; private set; }
    public MechaCurveSampler CurveSampler { get; private set; }
    public MechaMovementStateMachine MovementStateMachine { get; private set; }
    public MechaFiringStateMachine FiringStateMachine { get; private set; }
    public MechaRuntimeData RuntimeData { get; private set; }
    public MechaWeaponMount WeaponMount { get; private set; }
    public MechaMissileMount MissileMount { get; private set; }

    public Targetable AttackTarget { get; private set; }

    public IFirearm Weapon => WeaponMount != null ? WeaponMount.Weapon : null;

    public Vector3 AttackTargetPosition => RuntimeData.AttackTargetPosition;

    private EnemyPerception perception;
    private EnemySteering steering;
    private EnemyBrain brain;
    private EnemyCombatCoordinator coordinator;

    private void Awake()
    {
        if (Data == null)
        {
            throw new InvalidOperationException(name + " 未指定 " + nameof(Data) + "，无法装配运动参数。");
        }

        if (EnemyData == null)
        {
            throw new InvalidOperationException(name + " 未指定 " + nameof(EnemyData) + "，无法读取敌人配置。");
        }

        Rigidbody = GetComponent<Rigidbody>();
        Animancer = GetComponent<AnimancerComponent>();
        WeaponMount = GetComponent<MechaWeaponMount>();
        MissileMount = GetComponent<MechaMissileMount>();

        // 按配置更新胶囊尺寸。
        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        MechaCapsuleSizing.Apply(capsule, GroundingData);

        Rigidbody.useGravity = false;

        // 创建运动组件与状态机。
        Thruster = new MechaThruster(
            Rigidbody,
            new MechaGrounding(capsule, Rigidbody, GroundingData),
            Data.VerticalData);
        CurveSampler = new MechaCurveSampler();
        RuntimeData = new MechaRuntimeData();
        RuntimeData.TargetRotationAngle = transform.eulerAngles.y;
        MovementStateMachine = new MechaMovementStateMachine(this);

        if (squadHost == null)
        {
            squadHost = FindFirstObjectByType<EnemySquadHost>();
        }

        coordinator = squadHost != null ? squadHost.Coordinator : null;
        perception = new EnemyPerception(
            transform,
            EnemyData.ObstructionMask,
            EnemyData.SightRange,
            EnemyData.FieldOfView,
            EnemyData.ProximitySenseRange,
            EnemyData.DisengageRange,
            EnemyData.MemoryDuration);
        steering = new EnemySteering(
            transform,
            EnemyData.ObstructionMask,
            EnemyData.MinEngageDistance,
            EnemyData.IdealEngageDistance,
            EnemyData.MaxEngageDistance,
            EnemyData.StrafeSwitchInterval,
            EnemyData.ObstacleProbeDistance,
            EnemyData.AllySeparationDistance);
        brain = new EnemyBrain(
            transform,
            perception,
            steering,
            EnemyData.MaxEngageDistance,
            EnemyData.FireInterval,
            coordinator);
        FiringStateMachine = new MechaFiringStateMachine(this);

        // 推导胸部锁定点并初始化受击组件。
        if (!Targetable.HasLockPoint && Animancer.Animator != null)
        {
            Targetable.SetLockPoint(Animancer.Animator.GetBoneTransform(HumanBodyBones.Chest));
        }

        Stats.Initialize(EnemyData.MaxHealth);
        HitReceiver.Initialize(Stats);
        Stats.Died += OnDied;
        HitReceiver.HitReceived += perception.NotifyDamaged;

        // 解析追击目标与可锁定引用。
        if (ChaseTarget == null)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            ChaseTarget = player != null ? player.transform : null;
        }

        AttackTarget = ChaseTarget != null ? ChaseTarget.GetComponent<Targetable>() : null;
    }

    private void OnEnable()
    {
        // 向协调器登记成员与警报回调。
        coordinator?.Register(transform, perception.NotifyAlerted);
    }

    private void OnDisable()
    {
        // 从协调器注销成员并回收导弹配额。
        coordinator?.Unregister(transform);
    }

    private void Start()
    {
        // 挂载武器、构建上半身瞄准约束并启动两棵状态机。
        WeaponMount?.Remount();
        FiringStateMachine.BuildAim();
        MovementStateMachine.ChangeState(MovementStateMachine.IdlingState);
        FiringStateMachine.ChangeState(FiringStateMachine.IdlingState);
    }

    private void Update()
    {
        // 解析本帧对目标胸口的瞄准点。
        if (AttackTarget == null && ChaseTarget != null)
        {
            AttackTarget = ChaseTarget.GetComponent<Targetable>();
        }

        Vector3 aimPoint = AttackTarget != null
            ? AttackTarget.LockPoint.position
            : ChaseTarget != null
                ? ChaseTarget.position + Vector3.up
                : transform.position + transform.forward;
        RuntimeData.AttackTargetPosition = aimPoint;

        // 在硬直或关闭决策时清空意图，否则运行决策。
        if (HitReceiver.IsStaggered || !AiEnabled)
        {
            coordinator?.ReleaseMissileToken(transform);
            RuntimeData.Intent = new MechaIntent(
                Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
        }
        else
        {
            bool canFire = MovementStateMachine.CurrentState is not (MechaDashState or MechaStoppingState);
            MissileRequest readyMissiles = MissileMount != null ? MissileMount.ReadySides : MissileRequest.None;
            brain.Tick(ChaseTarget, aimPoint, RuntimeData, Time.deltaTime, Time.time, canFire, readyMissiles);
        }

        // 按顺序推进运动与射击状态机。
        MovementStateMachine.HandleInput();
        MovementStateMachine.Update();
        FiringStateMachine.HandleInput();
        FiringStateMachine.Update();
        MissileMount?.Tick();
    }

    private void FixedUpdate()
    {
        // 先推进状态机再由推力器统一落笔速度。
        MovementStateMachine.PhysicsUpdate();
        Thruster.PhysicsUpdate(RuntimeData.VerticalPolicy, RuntimeData.Intent.Vertical);
    }

    private void OnDestroy()
    {
        // 退订死亡与受击事件。
        if (Stats != null)
        {
            Stats.Died -= OnDied;
        }

        if (HitReceiver != null && perception != null)
        {
            HitReceiver.HitReceived -= perception.NotifyDamaged;
        }
    }

    private void OnDied()
    {
        // 关闭被锁定资格并停用敌人对象。
        Targetable.SetAvailable(false);
        gameObject.SetActive(false);
    }
}
