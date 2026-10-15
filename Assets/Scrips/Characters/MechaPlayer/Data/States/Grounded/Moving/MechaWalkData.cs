using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaWalkData
{
    [field: SerializeField] public float Speed { get; private set; } = 2f;

    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();
}
