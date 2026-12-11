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

    public Rigidbody Rigidbody { get; private set; }
    public AnimancerComponent Animancer { get; private set; }
    public MechaThruster Thruster { get; private set; }
    public MechaCurveSampler CurveSampler { get; private set; }
    public MechaMovementStateMachine MovementStateMachine { get; private set; }
    public MechaRuntimeData RuntimeData { get; private set; }
    public MechaWeaponMount WeaponMount { get; private set; }

    public Targetable AttackTarget { get; private set; }

    public IFirearm Weapon => WeaponMount != null ? WeaponMount.Weapon : null;

    public Vector3 AttackTargetPosition => RuntimeData.AttackTargetPosition;

    private EnemyIntentSource intentSource;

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
        MovementStateMachine = new MechaMovementStateMachine(this);

        intentSource = new EnemyIntentSource(transform, EnemyData.StopDistance);

        // 推导胸部锁定点并初始化受击组件。
        if (!Targetable.HasLockPoint && Animancer.Animator != null)
        {
            Targetable.SetLockPoint(Animancer.Animator.GetBoneTransform(HumanBodyBones.Chest));
        }

        Stats.Initialize(EnemyData.MaxHealth);
        HitReceiver.Initialize(Stats);
        Stats.Died += OnDied;

        // 解析追击目标与可锁定引用。
        if (ChaseTarget == null)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            ChaseTarget = player != null ? player.transform : null;
        }

        AttackTarget = ChaseTarget != null ? ChaseTarget.GetComponent<Targetable>() : null;
    }

    private void Start()
    {
        // 启动待机状态。
        MovementStateMachine.ChangeState(MovementStateMachine.IdlingState);
    }

    private void Update()
    {
        // 采样追击意图并推进运动状态机。
        RuntimeData.Intent = intentSource.Read(ChaseTarget);

        MovementStateMachine.HandleInput();
        MovementStateMachine.Update();
    }

    private void FixedUpdate()
    {
        // 先推进状态机再由推力器统一落笔速度。
        MovementStateMachine.PhysicsUpdate();
        Thruster.PhysicsUpdate(RuntimeData.VerticalPolicy, RuntimeData.Intent.Vertical);
    }

    private void OnDestroy()
    {
        // 退订死亡事件。
        if (Stats != null)
        {
            Stats.Died -= OnDied;
        }
    }

    private void OnDied()
    {
        // 关闭被锁定资格并停用敌人对象。
        Targetable.SetAvailable(false);
        gameObject.SetActive(false);
    }
}
