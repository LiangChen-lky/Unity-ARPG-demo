using System;
using UnityEngine;

[Serializable]
public class MechaAirborneData
{
    [field: Tooltip("空中水平移动的统一速度，Flight 与 Fall 共用，不跟走行档。")]
    [field: SerializeField]
    public float AirSpeed { get; private set; } = 5f;

    [field: SerializeField] public MechaFlightData FlightData { get; private set; } = new MechaFlightData();

    [field: SerializeField] public MechaFallData FallData { get; private set; } = new MechaFallData();
}
