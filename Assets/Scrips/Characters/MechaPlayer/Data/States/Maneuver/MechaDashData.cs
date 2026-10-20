using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaDashData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: Tooltip("冲刺峰值速度（m/s）。入场由当前速度升到它，末段再回落到 Sprint 速度交棒。")]
    [field: SerializeField]
    public float PeakSpeed { get; private set; } = 18f;

    [field: Tooltip("入场速度升到峰值所需秒数；与 DecelDuration 之和超过剪辑时长时按比例压缩。")]
    [field: SerializeField]
    public float AccelDuration { get; private set; } = 0.08f;

    [field: Tooltip("峰值回落到 Sprint 速度所需秒数，末帧恰好落在 Sprint 速度上。")]
    [field: SerializeField]
    public float DecelDuration { get; private set; } = 0.09f;

    [field: Header("特效")]
    [field: SerializeField] public MechaEffectConfig Effect { get; private set; } = new MechaEffectConfig();
}
