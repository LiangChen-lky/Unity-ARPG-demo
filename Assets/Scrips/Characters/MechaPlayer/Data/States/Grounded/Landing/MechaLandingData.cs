using System;
using UnityEngine;

[Serializable]
public class MechaLandingData
{
    [field: SerializeField] public float HardFallDistance { get; private set; } = 3f;

    [field: SerializeField] public float LightLandDuration { get; private set; } = 0.15f;

    [field: SerializeField] public float HardLandDuration { get; private set; } = 0.45f;
}
