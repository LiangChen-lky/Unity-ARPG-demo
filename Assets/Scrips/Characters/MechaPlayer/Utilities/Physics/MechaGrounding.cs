using System;
using UnityEngine;

/// <summary>
/// 机娘的贴地探测与浮空力：垂直高度轴的「地面侧」依赖。
/// 刻意不做成状态——设计 §4.1 否决了 Grounded/Airborne 状态二分，贴地要在任何时候都能查询，
/// 而不是某个状态的所有物；推力器在每物理步探一次，本步的读数就固定下来。
/// </summary>
public class MechaGrounding
{
    // 探针从胶囊的世界包围盒中心向下打：这个中心既是探测原点，也是浮空高度的量取基准
    // （与 ARPG Float 读 ColliderCenterInLocalSpace.y 同构；目标高度不再单独序列化）。
    private readonly CapsuleCollider capsule;
    private readonly Rigidbody body;
    private readonly MechaGroundingData data;

    private RaycastHit groundHit;

    // 本物理步的贴地判定，由 Probe 写入；同一步内推力器与表现层都可以读。
    public bool IsGrounded { get; private set; }

    public MechaGrounding(CapsuleCollider capsule, Rigidbody body, MechaGroundingData data)
    {
        // 贴地探测从胶囊包围盒中心向下打，缺胶囊就没有探测原点，直接失败而不是每物理步在 Raycast 里炸。
        if (capsule == null)
        {
            throw new MissingComponentException(nameof(MechaGrounding) + " 需要 CapsuleCollider 作为浮空高度的量取基准。");
        }

        // 目标高度（胶囊局部中心 Y × 缩放）必须落在探针射程内，否则射线打空后浮空力会放手。
        float floatHeight = capsule.center.y * capsule.transform.lossyScale.y;
        if (floatHeight >= data.GroundRayDistance)
        {
            throw new InvalidOperationException(nameof(MechaGrounding) + " 的胶囊中心高度(" + floatHeight +
                ") 必须小于 GroundRayDistance(" + data.GroundRayDistance + ")，否则探针够不着地面。");
        }

        this.capsule = capsule;
        this.body = body;
        this.data = data;
    }

    // 每物理步探测一次地面，把本步是否贴地作为返回值交给调用方，判定只在这一处产生。
    // 判定只有一件事：探针够不够得着地面（射程由 GroundRayDistance 限定），也就是机体是否处在地面效应范围内。
    // 刻意不拿目标高度做比较：目标一旦低于当前高度就会先把自己判成「不贴地」，浮空分支再也进不来，机体原地悬停。
    public bool Probe()
    {
        bool hit = Physics.Raycast(capsule.bounds.center, Vector3.down, out groundHit, data.GroundRayDistance,
            data.GroundLayer, QueryTriggerInteraction.Ignore);

        IsGrounded = hit;

        return IsGrounded;
    }

    // 把胶囊中心压到目标高度：竖直速度由这里直接写入（不是叠一个推力），
    // 所以贴地时别处写的竖直分量必然被本帧覆盖——这正是「垂直速度的唯一所有者」的含义。
    // 公式与 ARPG 的 PlayerGroundedState.Float() 同源：速度 = 刚度 × 高度误差；
    // 目标高度取重算后的 capsule.center.y（× lossyScale.y），与 StepHeightPercentage 联动。
    // 前置条件：本步 Probe() 判为贴地；否则读到的 groundHit 是上一物理步的陈旧命中。
    // 贴地与否不在两个方法里各判一次——Probe 是唯一判定者，这里只消费它的结果。
    public void ApplyFloatForce()
    {
        float floatHeight = capsule.center.y * capsule.transform.lossyScale.y;
        float distanceToFloatPoint = floatHeight - groundHit.distance;
        Vector3 currentVerticalVelocity = new Vector3(0f, body.linearVelocity.y, 0f);
        Vector3 floatForce = new Vector3(0f, data.GroundReachForce * distanceToFloatPoint, 0f);

        body.AddForce(floatForce - currentVerticalVelocity, ForceMode.VelocityChange);
    }
}
