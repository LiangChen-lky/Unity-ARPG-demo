using System;
using UnityEngine;

public class MechaThruster
{
    private readonly Rigidbody body;
    private readonly MechaGrounding grounding;
    private readonly MechaVerticalData verticalData;

    private bool hasHorizontalForThisStep;
    private Vector3 horizontalForThisStep;

    public bool IsGrounded => grounding.IsGrounded;

    public MechaThruster(Rigidbody body, MechaGrounding grounding, MechaVerticalData verticalData)
    {
        this.body = body;
        this.grounding = grounding;
        this.verticalData = verticalData ?? throw new ArgumentNullException(nameof(verticalData));
    }

    public void SetHorizontalVelocity(Vector3 velocityXZ)
    {
        velocityXZ.y = 0f;
        horizontalForThisStep = velocityXZ;
        hasHorizontalForThisStep = true;
    }

    // 提交零水平，保留竖直分量。
    public void ClearHorizontalVelocity()
    {
        SetHorizontalVelocity(Vector3.zero);
    }

    // 写入竖直速度，保留水平分量。
    public void SetVerticalVelocity(float y)
    {
        Vector3 velocity = body.linearVelocity;
        velocity.y = y;
        body.linearVelocity = velocity;
    }

    // 进 Dash 族时清一次垂速；之后贴地保高、离地按重力下落。
    public void ClearVerticalVelocity()
    {
        SetVerticalVelocity(0f);
    }

    public void PhysicsUpdate(MechaVerticalPolicy policy, VerticalIntent vertical)
    {
        // 每步探测一次地面，结果供本步其余分支读。
        bool grounded = grounding.CheckGround();
        ApplyVertical(policy, vertical, grounded);

        if (!hasHorizontalForThisStep)
        {
            return;
        }

        ApplyHorizontalVelocity(horizontalForThisStep);
        hasHorizontalForThisStep = false;
    }

    private void ApplyVertical(MechaVerticalPolicy policy, VerticalIntent vertical, bool grounded)
    {
        switch (policy)
        {
            case MechaVerticalPolicy.GroundFloat:
                if (grounded)
                {
                    grounding.ApplyFloatForce();
                }

                break;

            case MechaVerticalPolicy.FlightControl:
                ApplyFlightControl(vertical);
                break;

            case MechaVerticalPolicy.Ballistic:
                ApplyBallistic();
                break;

            case MechaVerticalPolicy.DashGate:
                ApplyDashGate(vertical, grounded);
                break;

            default:
                throw new InvalidOperationException(
                    nameof(MechaThruster) + " 未处理政策 " + policy + "。");
        }
    }

    private void ApplyDashGate(VerticalIntent vertical, bool grounded)
    {
        float dt = Time.fixedDeltaTime;
        Vector3 velocity = body.linearVelocity;

        if (vertical == VerticalIntent.Ascend)
        {
            velocity.y = Mathf.MoveTowards(
                velocity.y,
                verticalData.AscendSpeed,
                verticalData.VerticalAcceleration * dt);
            body.linearVelocity = velocity;
            return;
        }

        // 离地按弹道下落，贴地保高。
        if (!grounded)
        {
            ApplyBallistic();
            return;
        }

        velocity.y = 0f;
        body.linearVelocity = velocity;
    }

    private void ApplyFlightControl(VerticalIntent vertical)
    {
        float dt = Time.fixedDeltaTime;
        Vector3 velocity = body.linearVelocity;

        if (vertical == VerticalIntent.Ascend)
        {
            velocity.y = Mathf.MoveTowards(
                velocity.y,
                verticalData.AscendSpeed,
                verticalData.VerticalAcceleration * dt);
        }
        else if (vertical == VerticalIntent.Descend)
        {
            velocity.y = Mathf.MoveTowards(
                velocity.y,
                -verticalData.DescendSpeed,
                verticalData.VerticalAcceleration * dt);
        }
        else
        {
            velocity.y += verticalData.Gravity * dt;
        }

        body.linearVelocity = velocity;
    }

    private void ApplyBallistic()
    {
        float dt = Time.fixedDeltaTime;
        Vector3 velocity = body.linearVelocity;
        velocity.y += verticalData.Gravity * dt;

        float minVy = -verticalData.GlideSpeed;
        if (velocity.y < minVy)
        {
            velocity.y = minVy;
        }

        body.linearVelocity = velocity;
    }

    private void ApplyHorizontalVelocity(Vector3 velocityXZ)
    {
        Vector3 velocity = body.linearVelocity;
        velocity.x = velocityXZ.x;
        velocity.z = velocityXZ.z;
        body.linearVelocity = velocity;
    }
}
