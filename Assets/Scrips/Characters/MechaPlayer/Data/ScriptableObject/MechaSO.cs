using UnityEngine;

[CreateAssetMenu(fileName = "Mecha", menuName = "Custom/Character/Mecha")]
public class MechaSO : ScriptableObject
{
    [field: SerializeField] public MechaHorizontalData HorizontalData { get; private set; } = new MechaHorizontalData();

    [field: SerializeField] public MechaVerticalData VerticalData { get; private set; } = new MechaVerticalData();

    [field: SerializeField]
    public MechaAnimData AnimData { get; private set; } = new MechaAnimData();
}
