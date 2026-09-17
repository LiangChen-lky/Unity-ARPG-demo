using UnityEngine;

/// <summary>
/// 推力器：速度的唯一写入者（设计 B）。
/// 垂直：M0 只有贴地吸附；不贴地分支留给 M2。
/// 水平：连续候选或绑定的 MechaMotionCurve 采样；曲线优先。
/// </summary>
public class MechaThruster
{
    private readonly Rigidbody body;
    private readonly MechaGrounding grounding;

    private bool hasContinuousHorizontal;
    private Vector3 continuousHorizontalVelocity;
    private MechaMotionCurve boundCurve;

    public bool IsGrounded => grounding.IsGrounded;

    public MechaThruster(Rigidbody body, MechaGrounding grounding)
    {
        this.body = body;
        this.grounding = grounding;
    }

    // --- 连续水平：状态只提议，本帧 PhysicsUpdate 再落笔 ---

    public void SetContinuousHorizontalVelocity(Vector3 velocityXZ)
    {
        velocityXZ.y = 0f;
        continuousHorizontalVelocity = velocityXZ;
        hasContinuousHorizontal = true;
    }

    // Idle 进场：水平立刻归零（保留竖直），避免 Stop 保险/曲线尾速留下微滑。
    public void ClearHorizontalVelocity()
    {
        ApplyHorizontalVelocity(Vector3.zero);
        hasContinuousHorizontal = false;
    }

    // --- 曲线：Stopping / Dash / Land Enter 绑定；Exit 或打断时解绑 ---

    public void BindCurve(MechaMotionCurve curve)
    {
        boundCurve = curve;
    }

    public void UnbindCurve()
    {
        boundCurve = null;
    }

    // --- 每物理步：先垂直，再水平（曲线优先于连续候选）---

    public void PhysicsUpdate()
    {
        if (grounding.Probe())
        {
            grounding.ApplyFloatForce();
        }

        // 一次性动作期间走跑输入已被状态挡住或打断。
        if (boundCurve != null && boundCurve.TrySample(body.rotation, out MechaHorizontalSample sample))
        {
            if (!Mathf.Approximately(sample.DeltaYaw, 0f))
            {
                body.MoveRotation(body.rotation * Quaternion.Euler(0f, sample.DeltaYaw, 0f));
            }

            ApplyHorizontalVelocity(sample.VelocityXZ);
            hasContinuousHorizontal = false;
            return;
        }

        if (!hasContinuousHorizontal)
        {
            return;
        }

        ApplyHorizontalVelocity(continuousHorizontalVelocity);
        hasContinuousHorizontal = false;
    }

    // 真正写入刚体水平速度：只改 XZ，保留竖直（贴地/重力由垂直分支写）。
    // 与 SetContinuous… 对称：Set = 提议候选，Apply = 落笔。
    private void ApplyHorizontalVelocity(Vector3 velocityXZ)
    {
        Vector3 velocity = body.linearVelocity;
        velocity.x = velocityXZ.x;
        velocity.z = velocityXZ.z;
        body.linearVelocity = velocity;
    }
}
