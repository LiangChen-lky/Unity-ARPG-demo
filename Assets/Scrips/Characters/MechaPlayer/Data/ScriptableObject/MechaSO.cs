using UnityEngine;

[CreateAssetMenu(fileName = "Mecha", menuName = "Custom/Character/Mecha")]
public class MechaSO : ScriptableObject
{
    [field: SerializeField] public MechaHorizontalData HorizontalData { get; private set; } = new MechaHorizontalData();

    [field: SerializeField] public MechaVerticalData VerticalData { get; private set; } = new MechaVerticalData();

    [field: SerializeField] public MechaLocomotionAnimData LocomotionAnimData { get; private set; } = new MechaLocomotionAnimData();
}
