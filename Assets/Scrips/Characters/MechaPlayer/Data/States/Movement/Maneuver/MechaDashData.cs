using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaDashData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: Header("多向冲刺动画")]
    [field: SerializeField] public ClipTransition ForwardRightAnimation { get; private set; } = new ClipTransition();
    [field: SerializeField] public ClipTransition RightAnimation { get; private set; } = new ClipTransition();
    [field: SerializeField] public ClipTransition BackRightAnimation { get; private set; } = new ClipTransition();
    [field: SerializeField] public ClipTransition BackAnimation { get; private set; } = new ClipTransition();
    [field: SerializeField] public ClipTransition BackLeftAnimation { get; private set; } = new ClipTransition();
    [field: SerializeField] public ClipTransition LeftAnimation { get; private set; } = new ClipTransition();
    [field: SerializeField] public ClipTransition ForwardLeftAnimation { get; private set; } = new ClipTransition();

    [field: Tooltip("冲刺峰值速度（m/s）。按角色身高 1.67 m 取 10 身位/秒，与 AC6 QB 的视觉速度感对齐。")]
    [field: SerializeField]
    public float PeakSpeed { get; private set; } = 18f;

    [field: Tooltip("入场速度升到峰值所需秒数；与 DecelDuration 之和超过剪辑时长时按比例压缩。代码内钳制不小于两个物理步。")]
    [field: SerializeField]
    public float AccelDuration { get; private set; } = 0.12f;

    [field: Tooltip("峰值回落到 Sprint 速度所需秒数，末帧恰好落在 Sprint 速度上。")]
    [field: SerializeField]
    public float DecelDuration { get; private set; } = 0.10f;

    [field: Tooltip("冲刺期间速度矢量向输入方向掰弯的侧向加速度（m/s²）。0 表示完全锁定方向。")]
    [field: SerializeField, Min(0f)]
    public float TurnAccel { get; private set; } = 18f;

    [field: Header("特效")]
    [field: SerializeField] public MechaEffectConfig Effect { get; private set; } = new MechaEffectConfig();

    public ClipTransition GetAnimation(MechaOctant octant)
    {
        switch (octant)
        {
            case MechaOctant.F: return Animation;
            case MechaOctant.FR: return ForwardRightAnimation;
            case MechaOctant.R: return RightAnimation;
            case MechaOctant.BR: return BackRightAnimation;
            case MechaOctant.B: return BackAnimation;
            case MechaOctant.BL: return BackLeftAnimation;
            case MechaOctant.L: return LeftAnimation;
            case MechaOctant.FL: return ForwardLeftAnimation;
            default:
                throw new ArgumentOutOfRangeException(nameof(octant), octant, null);
        }
    }
}
