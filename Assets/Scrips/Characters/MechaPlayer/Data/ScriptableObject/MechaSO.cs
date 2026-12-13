using UnityEngine;

[CreateAssetMenu(fileName = "Mecha", menuName = "Custom/Character/Mecha")]
public class MechaSO : ScriptableObject
{
    [field: SerializeField] public MechaInputData InputData { get; private set; } = new MechaInputData();

    [field: SerializeField] public MechaRotationData RotationData { get; private set; } = new MechaRotationData();

    [field: SerializeField] public MechaGroundedData GroundedData { get; private set; } = new MechaGroundedData();

    [field: SerializeField] public MechaAirborneData AirborneData { get; private set; } = new MechaAirborneData();

    [field: SerializeField] public MechaManeuverData ManeuverData { get; private set; } = new MechaManeuverData();

    [field: SerializeField] public MechaStopData StopData { get; private set; } = new MechaStopData();

    [field: SerializeField] public MechaVerticalData VerticalData { get; private set; } = new MechaVerticalData();

    [field: SerializeField] public MechaFiringData FiringData { get; private set; } = new MechaFiringData();

    [field: SerializeField] public MechaLockOnData LockOnData { get; private set; } = new MechaLockOnData();

    [field: Header("Health")]
    [field: SerializeField, Min(1f)] public float MaxHealth { get; private set; } = 300f;
}
