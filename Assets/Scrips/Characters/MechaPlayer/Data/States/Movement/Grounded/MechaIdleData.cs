using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaIdleData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();
}
