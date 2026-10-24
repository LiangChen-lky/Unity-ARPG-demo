using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaFlightData
{
    [field: Tooltip("从贴地切入 Flight 时赋予的最小向上速度，用于尽快离开地面效应射程。")]
    [field: SerializeField]
    public float TakeoffVerticalSpeed { get; private set; } = 5f;

    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();
}
