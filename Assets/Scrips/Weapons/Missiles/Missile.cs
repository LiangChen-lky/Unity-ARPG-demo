using UnityEngine;

public enum MissileFlightPhase
{
    Ejection,
    RearArc,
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

    [field: Tooltip("恢复弧最大转弯角速度（度/秒）。")]
    [field: SerializeField] public float TurnRate { get; private set; } = 360f;

    [field: Tooltip("追踪段最大转弯角速度（度/秒）：这是高速横移可甩掉导弹的原因。")]
    [field: SerializeField] public float HomingTurnRate { get; private set; } = 95f;

    [field: Tooltip("预测拦截提前量系数：0 为纯追踪，1 为完全提前拦截。")]
    [field: SerializeField, Range(0f, 1f)] public float LeadFactor { get; private set; } = 0.30f;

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
    [field: SerializeField] public float TurnResponseTime { get; private set; } = 0.06f;

    [field: Tooltip("出膛时相对炮管方向的上仰角（度）。")]
    [field: SerializeField] public float EjectionPitch { get; private set; } = 15f;

    [field: Tooltip("恢复弧的期望速率（米/秒）：12m/s 对应约 1.9m 名义转弯半径。")]
    [field: SerializeField] public float RearArcSpeed { get; private set; } = 12f;

    [field: Tooltip("进入恢复弧的水平偏航误差阈值（度）。")]
    [field: SerializeField] public float RearArcAngle { get; private set; } = 45f;

    [field: Tooltip("恢复弧收敛到该水平偏航误差内即交接三维制导（度）。")]
    [field: SerializeField] public float RearArcExitAngle { get; private set; } = 30f;

    [field: Tooltip("恢复弧最长持续时长（秒），超时直接转直飞。")]
    [field: SerializeField] public float RearArcMaxTime { get; private set; } = 1f;

    [field: Tooltip("三维制导允许的最大目标方向误差（度），超出即放弃制导。")]
    [field: SerializeField] public float TraceLimitAngle { get; private set; } = 80f;

    [field: Tooltip("开发期显示真实飞行轨迹。")]
    [field: SerializeField] public bool ShowTrajectory { get; set; }

    [field: Tooltip("开发期显示目标点、预测点和速度方向。")]
    [field: SerializeField] public bool ShowGuidance { get; set; }

    [field: Tooltip("开发期按固定间隔写入轨迹数值。")]
    [field: SerializeField] public bool WriteTelemetry { get; set; }

    [field: Tooltip("开发期遥测 CSV 路径。")]
    public string TelemetryPath { get; set; } = "Temp/MissileTelemetry.csv";

    public float CurrentTurnRate => currentTurnRate;
    public int TrajectorySampleCount { get; private set; }
    public Vector3 Velocity { get; private set; }
    public MissileFlightPhase Phase { get; private set; }

    private const int TrajectoryCapacity = 512;
    private const string TelemetryHeader = "missileId,time,phase,x,y,z,speed,distance,targetAngle,turnRate,targetX,targetY,targetZ,aimX,aimY,aimZ,targetVelocityX,targetVelocityY,targetVelocityZ,hitCollider";
    private readonly TrajectoryPoint[] trajectory = new TrajectoryPoint[TrajectoryCapacity];
    private LineRenderer trajectoryRenderer;
    private int trajectoryStart;
    private float currentTurnRate;
    private Vector3 previousTargetPosition;
    private Vector3 launchDirection;
    private Vector3 sampledTargetPosition;
    private Vector3 targetVelocity;
    private Vector3 aimPoint;
    private float rearArcStartTime;
    private bool hasTargetSample;
    private bool hadTarget;
    private bool followLastKnownPosition;
    private float nextTelemetryTime;
    private string telemetryId;
    private Targetable target;
    private Rigidbody targetBody;
    private Transform fireOwner;
    private HitFaction fireFaction;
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
        targetBody = target != null ? target.GetComponentInParent<Rigidbody>() : null;
        this.fireOwner = fireOwner;
        fireFaction = Projectile.ResolveFaction(fireOwner);
        origin = transform.position;
        this.launchDirection = launchDirection.normalized;
        elapsed = 0f;
        // 清除继承速度的垂直分量。
        inheritedVelocity.y = 0f;
        Velocity = inheritedVelocity + this.launchDirection * LaunchSpeed;
        Phase = MissileFlightPhase.Ejection;
        currentTurnRate = 0f;
        rearArcStartTime = 0f;
        targetVelocity = Vector3.zero;
        hasTargetSample = false;
        hadTarget = target != null;
        followLastKnownPosition = false;
        sampledTargetPosition = target != null ? target.LockPoint.position : transform.position;
        aimPoint = sampledTargetPosition;
        telemetryId = System.Guid.NewGuid().ToString("N");
        TrajectorySampleCount = 0;
        trajectoryStart = 0;
        nextTelemetryTime = 0f;
        transform.rotation = Quaternion.LookRotation(launchDirection);
    }

    private void Advance(float deltaTime)
    {
        elapsed += deltaTime;

        // 曾绑定的目标失效后冻结最后位置，继续制导且不再重新捕获。
        if (hadTarget && (target == null || !target.IsAvailable))
        {
            target = null;
            targetBody = null;
            hadTarget = false;
            followLastKnownPosition = true;
            targetVelocity = Vector3.zero;
            aimPoint = sampledTargetPosition;
        }

        // 出膛整形结束后只判定一次进入哪一段，之后不再回流。
        if (Phase == MissileFlightPhase.Ejection && elapsed >= EjectionBlendDuration)
        {
            if (target == null && !followLastKnownPosition)
            {
                Phase = MissileFlightPhase.Ballistic;
                currentTurnRate = 0f;
            }
            else if (ShouldEnterRearArc())
            {
                Phase = MissileFlightPhase.RearArc;
                rearArcStartTime = elapsed;
            }
            else
            {
                Phase = MissileFlightPhase.Homing;
            }
        }

        // 有目标即从首帧制导，出膛权重平滑建立而不是盲飞固定距离。
        UpdateGuidance(deltaTime);

        // 扫掠本帧线段，命中结算先于位移写入。
        Vector3 next = transform.position + Velocity * deltaTime;
        if (Projectile.TryFindHit(transform.position, next, HitRadius, fireOwner, fireFaction, out RaycastHit hit))
        {
            ResolveHit(hit);
            return;
        }

        transform.position = next;
        if (followLastKnownPosition && Phase == MissileFlightPhase.Homing &&
            Vector3.Dot(transform.position - sampledTargetPosition, Velocity) >= 0f)
        {
            followLastKnownPosition = false;
            Phase = MissileFlightPhase.Ballistic;
            currentTurnRate = 0f;
        }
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

    // 进入时刻只判定一次是否需要恢复弧；水平投影退化即正上/正下时直接三维制导。
    private bool ShouldEnterRearArc()
    {
        Vector3 flatDesired = Vector3.ProjectOnPlane(
            sampledTargetPosition - transform.position, Vector3.up);
        if (flatDesired.sqrMagnitude < 1e-8f)
        {
            return false;
        }

        float yawError = Vector3.Angle(
            Vector3.ProjectOnPlane(Velocity, Vector3.up), flatDesired);
        return yawError > RearArcAngle;
    }

    private void UpdateGuidance(float deltaTime)
    {
        // 直飞段只保持惯性，不再读取目标。
        if (Phase == MissileFlightPhase.Ballistic)
        {
            return;
        }

        if (target == null && !followLastKnownPosition)
        {
            return;
        }

        // 有效目标持续采样；失效后只使用冻结的位置。
        Vector3 targetPosition = followLastKnownPosition
            ? sampledTargetPosition
            : target.LockPoint.position;
        if (followLastKnownPosition)
        {
            targetVelocity = Vector3.zero;
        }
        else
        {
            sampledTargetPosition = targetPosition;
            if (targetBody != null && !targetBody.isKinematic)
            {
                targetVelocity = targetBody.linearVelocity;
            }
            else if (hasTargetSample && deltaTime > 0f)
            {
                targetVelocity = (targetPosition - previousTargetPosition) / deltaTime;
            }
            previousTargetPosition = targetPosition;
            hasTargetSample = true;
        }

        float interceptTime = CalculateInterceptTime(
            targetPosition - transform.position, targetVelocity, CruiseSpeed) * LeadFactor;
        aimPoint = followLastKnownPosition
            ? targetPosition
            : interceptTime > 0f
                ? targetPosition + targetVelocity * interceptTime
                : targetPosition;

        Vector3 toTarget = targetPosition - transform.position;
        Vector3 toAimPoint = aimPoint - transform.position;
        Vector3 desiredDirection = toAimPoint.normalized;
        float targetSightError = toTarget.sqrMagnitude > 1e-8f
            ? Vector3.Angle(Velocity, toTarget)
            : 0f;

        // 恢复弧超时直接放弃，避免任何情况下无限绕飞。
        if (Phase == MissileFlightPhase.RearArc &&
            elapsed - rearArcStartTime >= RearArcMaxTime)
        {
            Phase = MissileFlightPhase.Ballistic;
            currentTurnRate = 0f;
            return;
        }

        // 三维制导段只在真实目标超界时放弃，冻结位置不受限。
        if (Phase == MissileFlightPhase.Homing && !followLastKnownPosition &&
            targetSightError > TraceLimitAngle)
        {
            Phase = MissileFlightPhase.Ballistic;
            currentTurnRate = 0f;
            return;
        }

        bool rearArc = Phase == MissileFlightPhase.RearArc;
        float speedTarget = rearArc ? RearArcSpeed : CruiseSpeed;
        if (rearArc)
        {
            Vector3 flatAim = Vector3.ProjectOnPlane(aimPoint - transform.position, Vector3.up);
            if (flatAim.sqrMagnitude < 1e-8f)
            {
                flatAim = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            }
            desiredDirection = flatAim.sqrMagnitude > 1e-8f
                ? flatAim.normalized
                : Vector3.ProjectOnPlane(Velocity, Vector3.up).normalized;
        }
        else if (Phase == MissileFlightPhase.Ejection)
        {
            // 出膛方向先上仰，再连续混入预测拦截方向。
            float blend = EjectionBlendDuration > 0f
                ? Mathf.SmoothStep(0f, 1f, elapsed / EjectionBlendDuration)
                : 1f;
            Vector3 liftAxis = Vector3.Cross(Vector3.up, launchDirection);
            if (liftAxis.sqrMagnitude < 1e-8f) liftAxis = Vector3.right;
            Vector3 liftedDirection = Quaternion.AngleAxis(-EjectionPitch, liftAxis) * launchDirection;
            desiredDirection = Vector3.Slerp(liftedDirection, desiredDirection, blend);
        }

        float turnScale = rearArc || Phase != MissileFlightPhase.Ejection || EjectionBlendDuration <= 0f
            ? 1f
            : Mathf.SmoothStep(0f, 1f, elapsed / EjectionBlendDuration);
        float maxTurnRate = rearArc ? TurnRate : HomingTurnRate;
        Velocity = CalculateGuidedVelocity(
            Velocity, desiredDirection, speedTarget, Acceleration,
            maxTurnRate * turnScale, TurnAcceleration, TurnResponseTime, deltaTime, ref currentTurnRate, rearArc);

        // 本帧转向后再判定是否已对准或满足高空安全俯冲交接条件。
        if (Phase == MissileFlightPhase.RearArc)
        {
            Vector3 flatToAim = Vector3.ProjectOnPlane(aimPoint - transform.position, Vector3.up);
            Vector3 flatToTarget = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            Vector3 flatReference = flatToAim.sqrMagnitude >= 1e-8f ? flatToAim : flatToTarget;
            float postTurnSightError = toTarget.sqrMagnitude > 1e-8f
                ? Vector3.Angle(Velocity, toTarget)
                : 0f;
            bool highAltitudeHandoff = Mathf.Abs(toTarget.y) > flatToTarget.magnitude &&
                postTurnSightError <= TraceLimitAngle - 10f;
            if (flatReference.sqrMagnitude < 1e-8f ||
                Vector3.Angle(Vector3.ProjectOnPlane(Velocity, Vector3.up), flatReference) <= RearArcExitAngle ||
                highAltitudeHandoff)
            {
                Phase = MissileFlightPhase.Homing;
            }
        }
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
        ref float currentTurnRate,
        bool yawOnly = false)
    {
        Vector3 direction = currentVelocity.sqrMagnitude > 1e-8f
            ? currentVelocity.normalized
            : targetDirection.normalized;
        if (yawOnly)
        {
            direction = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
        }
        float speed = Mathf.MoveTowards(
            currentVelocity.magnitude, cruiseSpeed, acceleration * deltaTime);
        float error = Vector3.Angle(direction, targetDirection);
        if (error > Mathf.Epsilon)
        {
            float desiredTurnRate = yawOnly
                ? turnRate
                : Mathf.Min(turnRate, error / turnResponseTime);
            currentTurnRate = Mathf.MoveTowards(
                currentTurnRate, desiredTurnRate, turnAcceleration * deltaTime);
            Vector3 axis = Vector3.Cross(direction, targetDirection);
            if (yawOnly)
            {
                // 偏航只绕世界Y轴：取叉积的Y符号决定左右，完全反向时固定一侧。
                float side = Mathf.Sign(axis.y);
                axis = Mathf.Abs(axis.y) < 1e-8f ? Vector3.up : Vector3.up * side;
            }
            else
            {
                if (axis.sqrMagnitude < 1e-8f) axis = Vector3.Cross(direction, Vector3.up);
                if (axis.sqrMagnitude < 1e-8f) axis = Vector3.Cross(direction, Vector3.right);
            }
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
        Vector3 targetVelocity,
        float cruiseSpeed)
    {
        float a = targetVelocity.sqrMagnitude - cruiseSpeed * cruiseSpeed;
        float b = 2f * Vector3.Dot(relativePosition, targetVelocity);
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
            if (TrajectorySampleCount < TrajectoryCapacity)
            {
                TrajectorySampleCount++;
            }
            else
            {
                trajectoryStart = (trajectoryStart + 1) % TrajectoryCapacity;
            }
            UpdateTrajectoryRenderer();
        }

        if (WriteTelemetry && elapsed >= nextTelemetryTime)
        {
            WriteTelemetrySample("");
            nextTelemetryTime = elapsed + 0.1f;
        }
    }

    private void WriteTelemetrySample(string hitCollider)
    {
        string directory = System.IO.Path.GetDirectoryName(TelemetryPath);
        if (!string.IsNullOrEmpty(directory)) System.IO.Directory.CreateDirectory(directory);
        string existingHeader = null;
        if (System.IO.File.Exists(TelemetryPath))
        {
            using (var reader = new System.IO.StreamReader(TelemetryPath)) existingHeader = reader.ReadLine();
        }
        if (existingHeader != TelemetryHeader)
        {
            System.IO.File.WriteAllText(TelemetryPath, TelemetryHeader + "\n");
        }
        System.IO.File.AppendAllText(TelemetryPath, string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            "{0},{1:F3},{2},{3:F3},{4:F3},{5:F3},{6:F3},{7:F3},{8:F3},{9:F3},{10:F3},{11:F3},{12:F3},{13:F3},{14:F3},{15:F3},{16:F3},{17:F3},{18:F3},{19}\n",
            telemetryId, elapsed, Phase, transform.position.x, transform.position.y, transform.position.z,
            Velocity.magnitude, Vector3.Distance(transform.position, sampledTargetPosition),
            Vector3.Angle(Velocity, aimPoint - transform.position), currentTurnRate,
            sampledTargetPosition.x, sampledTargetPosition.y, sampledTargetPosition.z,
            aimPoint.x, aimPoint.y, aimPoint.z,
            targetVelocity.x, targetVelocity.y, targetVelocity.z, hitCollider));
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
                    : current.Phase == MissileFlightPhase.RearArc
                        ? new Color(1f, 0.6f, 0f)
                        : current.Phase == MissileFlightPhase.Homing ? Color.cyan : Color.gray;
                Gizmos.DrawLine(previous.Position, current.Position);
            }
        }

        if (ShowGuidance && (target != null || followLastKnownPosition))
        {
            Gizmos.color = Color.white;
            Gizmos.DrawWireSphere(sampledTargetPosition, 0.12f);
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
        if (WriteTelemetry) WriteTelemetrySample(GetHierarchyPath(hit.collider.transform));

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

    private static string GetHierarchyPath(Transform value)
    {
        string path = value.name;
        while (value.parent != null)
        {
            value = value.parent;
            path = value.name + "/" + path;
        }
        return path;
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