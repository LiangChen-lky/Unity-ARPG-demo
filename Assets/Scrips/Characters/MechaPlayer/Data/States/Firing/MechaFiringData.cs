using System;
using Animancer;
using UnityEngine;
using UnityEngine.Animations.Rigging;

[Serializable]
public class MechaFiringData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: Tooltip("开火层只影响这些骨骼；留空会让开火剪辑覆盖移动动画的腿部。")]
    [field: SerializeField]
    public AvatarMask UpperBodyMask { get; private set; }

    [field: Tooltip("无锁定时的瞄准点距摄像机的米数。")]
    [field: SerializeField]
    public float AimDistance { get; private set; } = 10f;

    [field: Tooltip("对准轴：应选与发射手臂同侧的躯干侧向。")]
    [field: SerializeField]
    public MultiAimConstraintData.Axis AimAxis { get; private set; } = MultiAimConstraintData.Axis.X_NEG;

    [field: Tooltip("腰部扭转限幅（度）；超出部分由左臂 IK 补。")]
    [field: SerializeField]
    public Vector2 TwistLimits { get; private set; } = new Vector2(-90f, 90f);

    [field: Tooltip("左臂 IK 目标距肩部的米数；越近越保留弯肘。")]
    [field: SerializeField]
    public float HandTargetDistance { get; private set; } = 1f;

    [field: Tooltip("开火剪辑的归一化进度：到这里才真正射出子弹，用来对齐抬枪动作。")]
    [field: Range(0f, 0.99f)]
    [field: SerializeField]
    public float ShootTime { get; private set; } = 0.35f;
}
