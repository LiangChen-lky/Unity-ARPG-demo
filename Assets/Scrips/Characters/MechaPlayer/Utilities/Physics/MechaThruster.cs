using System;
using UnityEngine;

/// <summary>
/// 推力器：每物理步速度合成与写入的唯一编排点。状态只提交，不直接写速度。
/// 垂直：按 MechaVerticalPolicy 分支（贴地吸附 / 飞行控制 / 弹道缓降 / DashGate 高度门），其中贴地吸附委托 MechaGrounding 落笔。
/// 水平：不区分来源——曲线段的速度由 MechaMovementState 采样后经 SetHorizontalVelocity 提交，
/// 输入段提交的是档位速度；本步没提交就保留惯性（空中段需要）。
/// </summary>
public class MechaThruster
{
    private readonly Rigidbody body;
    private readonly MechaGrounding grounding;
    private readonly MechaVerticalData verticalData;

    // 本物理步的水平候选：状态提交，本步 PhysicsUpdate 落笔。未提交即保留惯性（空中段需要）。
    private bool hasHorizontalForThisStep;
    private Vector3 horizontalForThisStep;

    public bool IsGrounded => grounding.IsGrounded;

    public MechaThruster(Rigidbody body, MechaGrounding grounding, MechaVerticalData verticalData)
    {
        this.body = body;
        this.grounding = grounding;
        this.verticalData = verticalData ?? throw new ArgumentNullException(nameof(verticalData));
    }

    // --- 水平：状态每步提交一个值，本物理步 PhysicsUpdate 再落笔 ---

    public void SetHorizontalVelocity(Vector3 velocityXZ)
    {
        velocityXZ.y = 0f;
        horizontalForThisStep = velocityXZ;
        hasHorizontalForThisStep = true;
    }

    // Idle 进场：提交零水平（本步落笔时归零，保留竖直），避免停步曲线尾速留下微滑。
    public void ClearHorizontalVelocity()
    {
        SetHorizontalVelocity(Vector3.zero);
    }

    // Flight 从贴地切入：保证最小向上速度，尽快离开地面效应射程。
    public void SetVerticalVelocity(float y)
    {
        Vector3 velocity = body.linearVelocity;
        velocity.y = y;
        body.linearVelocity = velocity;
    }

    // --- 每物理步：先 Probe，再按政策写 Y，最后写本步水平 ---

    public void PhysicsUpdate(MechaVerticalPolicy policy, VerticalIntent vertical)
    {
        // 无论哪条政策都探测一次，供 Fall 软着陆与 HUD 读 IsGrounded。
        bool grounded = grounding.Probe();
        ApplyVertical(policy, vertical, grounded);

        if (!hasHorizontalForThisStep)
        {
            return;   // 本步没有提交 → 保留惯性（Flight / Fall 需要）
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
                ApplyDashGate(vertical);
                break;

            default:
                throw new InvalidOperationException(
                    nameof(MechaThruster) + " 未处理政策 " + policy + "。");
        }
    }

    // Dash 高度门：Ascend 复用升力斜坡；否则锁 vy=0 保高度（不积分 Gravity，Descend 忽略）。
    // 进态清垂速由状态 Enter 调 SetVerticalVelocity(0)，本方法只管每步政策。
    private void ApplyDashGate(VerticalIntent vertical)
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
        else
        {
            velocity.y = 0f;
        }

        body.linearVelocity = velocity;
    }

    // Ascend/Descend 只推向目标 vy，不叠重力（与 Fall 的 Gravity 解耦，避免加大下落拖垮升力）。
    // None 兜底仍积分重力，正常应由 Flight→Fall 切走。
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

    // 只受重力与缓降钳；升力由状态切回 Flight 处理，不在 Ballistic 里偷加。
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

    // 真正写入刚体水平速度：只改 XZ，保留竖直（贴地/重力由垂直分支写）。
    private void ApplyHorizontalVelocity(Vector3 velocityXZ)
    {
        Vector3 velocity = body.linearVelocity;
        velocity.x = velocityXZ.x;
        velocity.z = velocityXZ.z;
        body.linearVelocity = velocity;
    }
}
