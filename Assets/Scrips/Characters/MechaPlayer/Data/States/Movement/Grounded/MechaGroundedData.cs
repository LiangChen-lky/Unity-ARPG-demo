using System;
using UnityEngine;

[Serializable]
public class MechaGroundedData
{
    [field: SerializeField] public MechaIdleData IdleData { get; private set; } = new MechaIdleData();

    [field: SerializeField] public MechaWalkData WalkData { get; private set; } = new MechaWalkData();

    [field: SerializeField] public MechaRunData RunData { get; private set; } = new MechaRunData();

    [field: SerializeField] public MechaLandingData LandingData { get; private set; } = new MechaLandingData();
}
