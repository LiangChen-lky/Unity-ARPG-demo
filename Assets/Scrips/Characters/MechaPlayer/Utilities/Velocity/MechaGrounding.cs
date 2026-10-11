using System;
using UnityEngine;

public class MechaGrounding
{
    private readonly CapsuleCollider capsule;
    private readonly Rigidbody body;
    private readonly MechaGroundingData data;

    private RaycastHit groundHit;

    public bool IsGrounded { get; private set; }

    public MechaGrounding(CapsuleCollider capsule, Rigidbody body, MechaGroundingData data)
    {
        if (capsule == null)
        {
            throw new MissingComponentException(nameof(MechaGrounding) + " 需要 CapsuleCollider 作为浮空高度的量取基准。");
        }

        // 目标高度必须落在探针射程内。
        float floatHeight = capsule.center.y * capsule.transform.lossyScale.y;
        if (floatHeight >= data.GroundRayDistance)
        {
            throw new InvalidOperationException(nameof(MechaGrounding) + " 的胶囊中心高度(" + floatHeight +
                ") 必须小于 GroundRayDistance(" + data.GroundRayDistance + ")，否则探针够不着地面。");
        }

        this.capsule = capsule;
        this.body = body;
        this.data = data;

        // 构造时先探一次地面，IsGrounded 从诞生起就有确定值。
        CheckGround();
    }

    // 向下探测地面，返回本步是否贴地。
    public bool CheckGround()
    {
        bool hit = Physics.Raycast(capsule.bounds.center, Vector3.down, out groundHit, data.GroundRayDistance,
            data.GroundLayer, QueryTriggerInteraction.Ignore);

        IsGrounded = hit;

        return IsGrounded;
    }

    public void ApplyFloatForce()
    {
        float floatHeight = capsule.center.y * capsule.transform.lossyScale.y;
        float distanceToFloatPoint = floatHeight - groundHit.distance;

        Vector3 velocity = body.linearVelocity;
        velocity.y = data.GroundReachForce * distanceToFloatPoint;
        body.linearVelocity = velocity;
    }
}
