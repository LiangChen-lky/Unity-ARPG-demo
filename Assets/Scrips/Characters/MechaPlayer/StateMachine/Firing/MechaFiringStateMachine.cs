using System;
using Animancer;

public class MechaFiringStateMachine : StateMachine
{
    public const int LayerIndex = 1;

    public IMechaAgent Agent { get; }

    public MechaFiringAim FiringAim { get; private set; }

    public MechaFireIdlingState IdlingState { get; }
    public MechaFireShootingState ShootingState { get; }

    public MechaFiringStateMachine(IMechaAgent agent)
    {
        Agent = agent;

        // 遮罩为空时 Animancer 会静默换成默认遮罩（全身），开火剪辑会盖住腿部。
        if (agent.Data.FiringData.UpperBodyMask == null)
        {
            throw new InvalidOperationException(
                nameof(MechaFiringData) + " 没有指定 " + nameof(MechaFiringData.UpperBodyMask) + "，开火会覆盖移动动画的腿部。");
        }

        InitializeLayer();

        IdlingState = new MechaFireIdlingState(this);
        ShootingState = new MechaFireShootingState(this);
    }

    private void InitializeLayer()
    {
        // 层不存在时索引器按需新建；GetLayer 只取不建，越界会直接抛。
        AnimancerLayer layer = Agent.Animancer.Layers[LayerIndex];
        layer.Mask = Agent.Data.FiringData.UpperBodyMask;

        // 约束权重跟随层权重，层必须先归零，否则启动时上半身就被转到准星。
        layer.Weight = 0f;
    }

    public void BuildAim()
    {
        // 构建当前宿主的上半身瞄准约束。
        FiringAim = new MechaFiringAim(Agent, Agent.Animancer.Layers[LayerIndex]);
    }
}
