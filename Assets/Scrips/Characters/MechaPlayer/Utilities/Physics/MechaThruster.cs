/// <summary>
/// 推力器：垂直速度的唯一所有者（设计 D0 把重力 / 推力 / 阻力都算成它的参数）。
/// M0 只实现「贴地吸附」这一支；不贴地时什么都不做——组合根这时仍关着 PhysX 重力，
/// 真实重力、升力与缓降是 M2 的内容，现在补上会和那个决定互相打架。
/// </summary>
public class MechaThruster
{
    private readonly MechaGrounding grounding;

    // 供 HUD 与后续表现层查询本物理步的贴地结果；写入者仍然只有推力器。
    public bool IsGrounded => grounding.IsGrounded;

    public MechaThruster(MechaGrounding grounding)
    {
        this.grounding = grounding;
    }

    // 每物理步先探测、再按分支写竖直速度。由组合根排在状态机之前调用：
    // 竖直分量归它、水平分量归状态机，两者写入互不覆盖。
    public void PhysicsUpdate()
    {
        // 贴地这一支由接地工具把竖直速度写回目标高度；不贴地的分支留给 M2。
        if (grounding.Probe())
        {
            grounding.ApplyFloatForce();
        }
    }
}
