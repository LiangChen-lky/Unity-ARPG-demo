using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaSprintData
{
    [field: SerializeField] public float Speed { get; private set; } = 8.5f;

    [field: SerializeField, Min(0f)] public float ExitInputGrace { get; private set; } = 0.12f;

    [field: SerializeField, Min(0.01f)] public float BlendSmoothTime { get; private set; } = 0.1f;

    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: SerializeField] public MixerTransition2D DirectionalMixer { get; private set; } = new MixerTransition2D();
}
