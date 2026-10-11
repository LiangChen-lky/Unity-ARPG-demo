/// <summary>
/// 机娘跨状态复用数据：由状态机持有，状态切换时不重置。
/// 本轮起它还承载「本帧意图」——意图虽然每帧重读，但同样是「同一帧内多个状态都要读」的数据，
/// 放在这里与 ARPG 把 MovementInput 放在 PlayerReusableData 上同款。
/// 阻尼用的三个量必须活在这里而不是状态的实例字段上——状态一换就丢的话，
/// 转向会在每次切换时重新起步，看起来就是顿一下。
/// 与 ARPG 的 PlayerReusableData 同款容器；那套 Vector3 + 逐轴 ref 访问器是为逐轴复用的方法服务的，
/// 机娘只转偏航一个轴，用 float 就够。
/// </summary>
public class MechaReusableData
{
    // 本帧意图：映射层在 HandleInput 阶段写入，同一帧的 Update 与 PhysicsUpdate 都吃这一份。
    public MechaIntent Intent { get; set; }

    // 垂直物理政策：各状态 Enter（必要时 Update）设置，Thruster 每物理步消费。
    public MechaVerticalPolicy VerticalPolicy { get; set; } = MechaVerticalPolicy.GroundFloat;

    // 目标朝向角（度，0..360），口径与 Rigidbody.rotation.eulerAngles.y 一致。
    public float TargetRotationAngle { get; set; }

    // 本轮转向已经用掉的时间；smoothTime 靠它逐帧缩短，保证在到位时长内收敛。
    public float DampedTargetRotationPassedTime { get; set; }

    // Mathf.SmoothDampAngle 的当前角速度，由它自己读写。
    // 它必须以 ref 传出，而自动属性不是变量，所以这里只能落到字段 + ref 返回属性。
    private float dampedTargetRotationVelocity;

    public ref float DampedTargetRotationVelocity => ref dampedTargetRotationVelocity;

    // 上一帧是否按住油门：Sprint→DashStop / 落地打断等边沿判定用。
    public bool WasThrottleHeld { get; set; }

    // 切入 Fall 时的机体高度：落地时与当前高度差比较 HardFallDistance。
    public float FallEnterHeight { get; set; }
}
