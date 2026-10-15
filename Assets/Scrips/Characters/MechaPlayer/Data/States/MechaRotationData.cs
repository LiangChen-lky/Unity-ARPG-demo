using System;
using UnityEngine;

[Serializable]
public class MechaRotationData
{
    [field: Tooltip("转向到位所需时间，越小越跟手。阻尼按该时长收敛，不再是恒速转。")]
    [field: SerializeField]
    public float TargetRotationReachTime { get; private set; } = 0.14f;
}
