using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaFallData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();
}
