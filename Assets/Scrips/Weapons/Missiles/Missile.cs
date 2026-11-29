using UnityEngine;

public enum MissileFlightPhase
{
    Ejection,
    Homing,
    Ballistic
}

public class Missile : MonoBehaviour
{
    [field: Tooltip("出膛初速（米/秒）：只由炮管方向决定，不含继承来的角色速度。")]
    [field: SerializeField] public float LaunchSpeed { get; private set; } = 8f;

    [field: Tooltip("追踪段的目标速率（米/秒）。")]
    [field: SerializeField] public float CruiseSpeed { get; private set; } = 35f;

    [field: Tooltip("速率收敛加速度（米/秒²）。")]
    [field: SerializeField] public float Acceleration { get; private set; } = 25f;

    [field: Tooltip("最大转弯角速度（度/秒）：这是导弹可被甩掉的原因。")]
    [field: SerializeField] public float TurnRate { get; private set; } = 360f;

    [field: Tooltip("兜底生存期（秒）。")]
    [field: SerializeField] public float Lifetime { get; private set; } = 8f;

    [field: Tooltip("最大飞行距离（米），超出即销毁。")]
    [field: SerializeField] public float MaxDistance { get; private set; } = 200f;

    [field: Tooltip("扫掠半径（米）：给浮点误差留的容错厚度。")]
    [field: SerializeField] public float HitRadius { get; private set; } = 0.12f;

    [field: SerializeField] public float Damage { get; private set; } = 35f;

    [field: Tooltip("命中点瞬时特效；留空表示不打特效。")]
    [field: SerializeField] public GameObject ImpactEffect { get; private set; }

    [field: SerializeField] public float ImpactLifetime { get; private set; } = 2f;

    [field: Tooltip("出膛制导权重平滑上升时间（秒）。")]
    [field: SerializeField] public float EjectionBlendDuration { get; private set; } = 0.08f;

    [field: Tooltip("转向角速度建立加速度（度/秒²）。")]
    [field: SerializeField] public float TurnAcceleration { get; private set; } = 1440f;

    [field: Tooltip("接近目标方向时收束转向的时间常数（秒）。")]
    [field: SerializeField] public float TurnResponseTime { get; private set; } = 0.25f;

    [field: Tooltip("开发期显示真实飞行轨迹。")]
    [field: SerializeField] public bool ShowTrajectory { get; set; }

    [field: Tooltip("开发期显示目标点、预测点和速度方向。")]
    [field: SerializeField] public bool ShowGuidance { get; set; }

    [field: Tooltip("开发期按固定间隔写入轨迹数值。")]
    [field: SerializeField] public bool WriteTelemetry { get; set; }

    public float CurrentTurnRate => currentTurnRate;
    public int TrajectorySampleCount { get; private set; }
    public Vector3 Velocity { get; private set; }
    public MissileFlightPhase Phase { get; private set; }

    private const int TrajectoryCapacity = 512;
    private readonly TrajectoryPoint[] trajectory = new TrajectoryPoint[TrajectoryCapacity];
    private LineRenderer trajectoryRenderer;
    private int trajectoryStart;
    private float currentTurnRate;
    private Vector3 previousTargetPosition;
    private Vector3 targetVelocity;
    private Vector3 aimPoint;
    private bool hasTargetSample;
    private float nextTelemetryTime;
    private Targetable target;
    private Transform fireOwner;
    private Vector3 origin;
    private float elapsed;

    public readonly struct TrajectoryPoint
    {
        public TrajectoryPoint(Vector3 position, MissileFlightPhase phase)
        {
            Position = position;
            Phase = phase;
        }

        public Vector3 Position { get; }
        public MissileFlightPhase Phase { get; }
    }

    private void Update()
    {
        // 每帧只推进一次，测试则通过同名 Advance 显式注入时间。
        Advance(Time.deltaTime);
    }

    #region Flight

    // 由发射器在实例化后立刻调用：目标、发射者与炮管朝向都在这一刻固定。
    public void Initialize(
        Targetable target,
        Transform fireOwner,
        Vector3 inheritedVelocity,
        Vector3 launchDirection)
    {
        // 初始化时固定目标和发射者，之后不再读取角色速度。
        this.target = target;
        this.fireOwner = fireOwner;
        origin = transform.position;
        elapsed = 0f;
        Velocity = inheritedVelocity + launchDirection.normalized * LaunchSpeed;
        Phase = MissileFlightPhase.Ejection;
        currentTurnRate = 0f;
        targetVelocity = Vector3.zero;
        hasTargetSample = false;
        aimPoint = target != null ? target.LockPoint.position : transform.position;
        TrajectorySampleCount = 0;
        trajectoryStart = 0;
        nextTelemetryTime = 0f;
        transform.rotation = Quaternion.LookRotation(launchDirection);
    }

    private void Advance(float deltaTime)
    {
        elapsed += deltaTime;

        // 目标失效只退化一次，保持当前速度直飞且不重新捕获。
        if ((Phase == MissileFlightPhase.Homing && target == null) ||
            (target != null && !target.IsAvailable))
        {
            target = null;
            currentTurnRate = 0f;
            Phase = MissileFlightPhase.Ballistic;
        }

        // 出膛整形时间结束后进入追踪段，制导本身从第一帧已经参与。
        if (Phase == MissileFlightPhase.Ejection && elapsed >= EjectionBlendDuration)
        {
            Phase = target == null
                ? MissileFlightPhase.Ballistic : MissileFlightPhase.Homing;
            if (Phase == MissileFlightPhase.Ballistic) currentTurnRate = 0f;
        }

        // 有目标即从首帧制导，出膛权重平滑建立而不是盲飞固定距离。
        UpdateGuidance(deltaTime);

        // 扫掠本帧线段，命中结算先于位移写入。
        Vector3 next = transform.position + Velocity * deltaTime;
        if (Projectile.TryFindHit(transform.position, next, HitRadius, fireOwner, out RaycastHit hit))
        {
            ResolveHit(hit);
            return;
        }

        transform.position = next;
        RecordTrajectory();

        if (Velocity.sqrMagnitude > 1e-8f)
        {
            transform.rotation = Quaternion.LookRotation(Velocity);
        }

        if ((transform.position - origin).sqrMagnitude >= MaxDistance * MaxDistance)
        {
            DestroySelf();
            return;
        }

        // 既没命中也没超距时，寿命是最后一道出口。
        if (elapsed >= Lifetime)
        {
            DestroySelf();
        }
    }

    private void UpdateGuidance(float deltaTime)
    {
        if (target == null)
        {
            return;
        }

        // 采样同一目标的帧间速度，并计算本次巡航拦截点。
        Vector3 targetPosition = target.LockPoint.position;
        if (hasTargetSample && deltaTime > 0f)
        {
            targetVelocity = (targetPosition - previousTargetPosition) / deltaTime;
        }
        previousTargetPosition = targetPosition;
        hasTargetSample = true;

        float interceptTime = CalculateInterceptTime(
            targetPosition - transform.position, Velocity, targetVelocity, CruiseSpeed);
        aimPoint = interceptTime > 0f
            ? targetPosition + targetVelocity * interceptTime
            : targetPosition;

        // 出膛权重平滑上升，追踪段保持完整转向能力。
        float blend = Phase == MissileFlightPhase.Ejection && EjectionBlendDuration > 0f
            ? Mathf.SmoothStep(0f, 1f, elapsed / EjectionBlendDuration)
            : 1f;
        Velocity = CalculateGuidedVelocity(
            Velocity, aimPoint - transform.position, CruiseSpeed, Acceleration,
            TurnRate * blend, TurnAcceleration, TurnResponseTime, deltaTime, ref currentTurnRate);
    }

    // 方向与速率分别收敛，避免继承速度在进入制导时瞬间被覆盖。
    public static Vector3 CalculateGuidedVelocity(
        Vector3 currentVelocity,
        Vector3 targetDirection,
        float cruiseSpeed,
        float acceleration,
        float turnRate,
        float turnAcceleration,
        float turnResponseTime,
        float deltaTime,
        ref float currentTurnRate)
    {
        Vector3 direction = currentVelocity.normalized;
        float speed = currentVelocity.magnitude;
        float error = Vector3.Angle(direction, targetDirection);
        speed = error <= 90f
            ? Mathf.MoveTowards(speed, cruiseSpeed, acceleration * deltaTime)
            : speed;
        if (error > 90f)
        {
            float braking = Mathf.InverseLerp(90f, 180f, error);
            speed = Mathf.MoveTowards(speed, 0f, acceleration * braking * deltaTime);
            Vector3 axis = Vector3.Cross(direction, targetDirection);
            if (axis.sqrMagnitude < 1e-8f) axis = Vector3.Cross(direction, Vector3.up);
            if (axis.sqrMagnitude < 1e-8f) axis = Vector3.Cross(direction, Vector3.right);
            direction = Quaternion.AngleAxis(
                Mathf.Min(turnRate * deltaTime, error), axis) * direction;
            currentTurnRate = turnRate;
        }
        else if (error > Mathf.Epsilon)
        {
            float desiredTurnRate = Mathf.Min(turnRate, error / turnResponseTime);
            currentTurnRate = Mathf.MoveTowards(
                currentTurnRate, desiredTurnRate, turnAcceleration * deltaTime);
            Vector3 axis = Vector3.Cross(direction, targetDirection);
            if (axis.sqrMagnitude < 1e-8f) axis = Vector3.Cross(direction, Vector3.up);
            if (axis.sqrMagnitude < 1e-8f) axis = Vector3.Cross(direction, Vector3.right);
            direction = Quaternion.AngleAxis(
                Mathf.Min(currentTurnRate * deltaTime, error), axis) * direction;
        }
        else
        {
            currentTurnRate = 0f;
        }

        return direction * speed;
    }

    // 求匀速目标与巡航导弹的最小正拦截时间，零表示使用目标当前位置。
    public static float CalculateInterceptTime(
        Vector3 relativePosition,
        Vector3 missileVelocity,
        Vector3 targetVelocity,
        float cruiseSpeed)
    {
        Vector3 relativeVelocity = targetVelocity - missileVelocity;
        float a = relativeVelocity.sqrMagnitude - cruiseSpeed * cruiseSpeed;
        float b = 2f * Vector3.Dot(relativePosition, relativeVelocity);
        float c = relativePosition.sqrMagnitude;
        const float Epsilon = 1e-6f;

        if (Mathf.Abs(a) < Epsilon)
        {
            return Mathf.Abs(b) > Epsilon ? Mathf.Max(0f, -c / b) : 0f;
        }

        float discriminant = b * b - 4f * a * c;
        if (discriminant < 0f)
        {
            return 0f;
        }

        float root = Mathf.Sqrt(discriminant);
        float first = (-b - root) / (2f * a);
        float second = (-b + root) / (2f * a);
        float positive = float.PositiveInfinity;
        if (first > Epsilon) positive = first;
        if (second > Epsilon) positive = Mathf.Min(positive, second);
        return float.IsPositiveInfinity(positive) ? 0f : positive;
    }

    #endregion

    #region Trajectory Debug

    public TrajectoryPoint GetTrajectoryPoint(int index)
    {
        if (index < 0 || index >= TrajectorySampleCount)
        {
            throw new System.ArgumentOutOfRangeException(nameof(index));
        }

        return trajectory[(trajectoryStart + index) % TrajectoryCapacity];
    }

    // 只在显式开启时记录真实推进结果，最多保留最近 512 点。
    private void RecordTrajectory()
    {
        if (ShowTrajectory)
        {
            int index = (trajectoryStart + TrajectorySampleCount) % TrajectoryCapacity;
            trajectory[index] = new TrajectoryPoint(transform.position, Phase);
            UpdateTrajectoryRenderer();
            if (TrajectorySampleCount < TrajectoryCapacity)
            {
                TrajectorySampleCount++;
            }
            else
            {
                trajectoryStart = (trajectoryStart + 1) % TrajectoryCapacity;
            }
        }

        if (WriteTelemetry && elapsed >= nextTelemetryTime)
        {
            System.IO.Directory.CreateDirectory("Temp");
            string path = "Temp/MissileTelemetry.csv";
            if (!System.IO.File.Exists(path))
            {
                System.IO.File.WriteAllText(path, "time,phase,x,y,z,speed,targetAngle,turnRate\n");
            }
            System.IO.File.AppendAllText(path, string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{0:F3},{1},{2:F3},{3:F3},{4:F3},{5:F3},{6:F3},{7:F3}\n",
                elapsed, Phase, transform.position.x, transform.position.y, transform.position.z,
                Velocity.magnitude, Vector3.Angle(Velocity, aimPoint - transform.position), currentTurnRate));
            nextTelemetryTime = elapsed + 0.1f;
        }
    }

    private void UpdateTrajectoryRenderer()
    {
        if (trajectoryRenderer == null)
        {
            GameObject lineObject = new GameObject("TrajectoryDebug");
            lineObject.transform.SetParent(transform, false);
            trajectoryRenderer = lineObject.AddComponent<LineRenderer>();
            trajectoryRenderer.useWorldSpace = true;
            trajectoryRenderer.widthMultiplier = 0.035f;
            trajectoryRenderer.numCapVertices = 2;
            trajectoryRenderer.material = new Material(Shader.Find("Sprites/Default"));
            trajectoryRenderer.startColor = Color.yellow;
            trajectoryRenderer.endColor = Color.cyan;
        }

        trajectoryRenderer.positionCount = TrajectorySampleCount + 1;
        trajectoryRenderer.SetPosition(0, origin);
        for (int i = 0; i < TrajectorySampleCount; i++)
        {
            trajectoryRenderer.SetPosition(i + 1, GetTrajectoryPoint(i).Position);
        }
    }

    private void OnDrawGizmos()
    {
        if (ShowTrajectory)
        {
            for (int i = 1; i < TrajectorySampleCount; i++)
            {
                TrajectoryPoint previous = GetTrajectoryPoint(i - 1);
                TrajectoryPoint current = GetTrajectoryPoint(i);
                Gizmos.color = current.Phase == MissileFlightPhase.Ejection
                    ? Color.yellow
                    : current.Phase == MissileFlightPhase.Homing ? Color.cyan : Color.gray;
                Gizmos.DrawLine(previous.Position, current.Position);
            }
        }

        if (ShowGuidance && target != null)
        {
            Gizmos.color = Color.white;
            Gizmos.DrawWireSphere(target.LockPoint.position, 0.12f);
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(aimPoint, 0.18f);
            Gizmos.color = Color.green;
            Gizmos.DrawLine(transform.position, transform.position + Velocity.normalized);
        }
    }

    #endregion

    #region Impact

    private void ResolveHit(RaycastHit hit)
    {
        // 命中点特效归弹药：打敌人和打环境都播，位置与朝向都取命中事实。
        if (ImpactEffect != null)
        {
            GameObject effect = Instantiate(
                ImpactEffect, hit.point, Quaternion.LookRotation(hit.normal));
            // 编辑器内命中立即清理，Play 中按配置寿命保留。
            if (Application.isPlaying)
            {
                Destroy(effect, ImpactLifetime);
            }
            else
            {
                DestroyImmediate(effect);
            }
        }

        // 伤害只通过共享契约传递，不读取具体敌人类型。
        IHitReceiver receiver = hit.collider.GetComponentInParent<IHitReceiver>();
        if (receiver != null)
        {
            receiver.ReceiveHit(new HitContext(
                hit.point, Velocity.normalized, AttackForce.Medium, Damage));
        }

        // 单点命中后销毁当前导弹，不穿透也不重复结算。
        DestroySelf();
    }

    // Destroy 在 EditMode 下是非法调用，销毁出口统一在这里分环境。
    private void DestroySelf()
    {
        if (Application.isPlaying)
        {
            Destroy(gameObject);
            return;
        }

        DestroyImmediate(gameObject);
    }

    #endregion
}
