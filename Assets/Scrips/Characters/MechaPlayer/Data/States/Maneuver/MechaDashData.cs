using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaDashData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: SerializeField] public float Speed { get; private set; } = 10f;

    [field: Header("特效")]
    [field: SerializeField] public MechaEffectConfig Effect { get; private set; } = new MechaEffectConfig();
}
