using System;
using UnityEngine;

[Serializable]
public class MechaManeuverData
{
    [field: SerializeField] public MechaDashData DashData { get; private set; } = new MechaDashData();

    [field: SerializeField] public MechaSprintData SprintData { get; private set; } = new MechaSprintData();
}
