using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaRunData
{
    [field: SerializeField] public float Speed { get; private set; } = 5f;

    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();
}
