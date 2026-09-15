using UnityEngine;

/// <summary>
/// 机娘参数资产（设计 §1 判据 1 要求参数可实时拖拽）。
/// 与 PlayerSO 同款形态：一个 SO 资产 + 若干按轴/机制分的 [Serializable] 嵌套组，
/// 而不是每个状态一份参数——机娘的状态目前没有只属于自己、且多到扁平类读不动的参数簇。
/// 两个嵌套组都给默认实例，避免新建资产时字段为空而在运行期才炸。
/// </summary>
[CreateAssetMenu(fileName = "Mecha", menuName = "Custom/Character/Mecha")]
public class MechaSO : ScriptableObject
{
    [field: SerializeField] public MechaHorizontalData HorizontalData { get; private set; } = new MechaHorizontalData();

    // 贴地/浮空参数：Task 5a 只建档，Task 5b 的推力器接手后才被消费。
    [field: SerializeField] public MechaGroundingData GroundingData { get; private set; } = new MechaGroundingData();
}
