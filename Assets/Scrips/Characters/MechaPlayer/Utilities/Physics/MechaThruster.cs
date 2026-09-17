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

    public void SetContinuousHorizontalVelocity(Vector3 velocityXZ)
    {
        velocityXZ.y = 0f;
        continuousHorizontalVelocity = velocityXZ;
        hasContinuousHorizontal = true;
    }

    // Stopping / Dash / Land Enter 时绑定；Exit 或打断时 Unbind。
    public void BindCurve(MechaMotionCurve curve)
    {
        boundCurve = curve;
    }

    public void UnbindCurve()
    {
        boundCurve = null;
    }

    // Idle 进场：水平立刻归零（保留竖直），避免 Stop 保险/曲线尾速留下微滑。
    public void ClearHorizontalVelocity()
    {
        WriteHorizontalVelocity(Vector3.zero);
        hasContinuousHorizontal = false;
    }

    public void PhysicsUpdate()
    {
        if (grounding.Probe())
        {
            grounding.ApplyFloatForce();
        }

        // 曲线优先于连续候选：一次性动作期间走跑输入已被状态挡住或打断。
        if (boundCurve != null && boundCurve.TrySample(body.rotation, out MechaHorizontalSample sample))
        {
            if (!Mathf.Approximately(sample.DeltaYaw, 0f))
            {
                body.MoveRotation(body.rotation * Quaternion.Euler(0f, sample.DeltaYaw, 0f));
            }

            WriteHorizontalVelocity(sample.VelocityXZ);
            hasContinuousHorizontal = false;
            return;
        }

        if (!hasContinuousHorizontal)
        {
            return;
        }

        WriteHorizontalVelocity(continuousHorizontalVelocity);
        hasContinuousHorizontal = false;
    }

    // 只改 XZ，保留竖直分量（贴地吸附 / 重力由垂直分支写）。
    private void WriteHorizontalVelocity(Vector3 velocityXZ)
    {
        Vector3 velocity = body.linearVelocity;
        velocity.x = velocityXZ.x;
        velocity.z = velocityXZ.z;
        body.linearVelocity = velocity;
    }
}
