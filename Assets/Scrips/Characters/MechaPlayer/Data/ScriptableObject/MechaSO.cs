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

    // 贴地/浮空参数：由推力器（经 MechaGrounding）消费；默认尺寸与 StepHeight 也在这里调。
    [field: SerializeField] public MechaGroundingData GroundingData { get; private set; } = new MechaGroundingData();

    // 离地垂直积分：Flight / Fall（及日后 DashGate）由 Thruster 按 VerticalPolicy 消费。
    [field: SerializeField] public MechaVerticalData VerticalData { get; private set; } = new MechaVerticalData();

    // 地面 Idle/Walk/Run 循环与停步：由各移动状态 Play；停步槽为 AnimationMotionData。
    [field: SerializeField] public MechaLocomotionAnimData LocomotionAnimData { get; private set; } = new MechaLocomotionAnimData();

#if UNITY_EDITOR
    // 尺寸字段在本 SO 上改，不会触发 MechaPlayer.OnValidate——必须在这里把场景里引用本资产的胶囊重算掉。
    private void OnValidate()
    {
        MechaCapsuleSizing.ApplyToPlayersUsing(this);
    }
#endif
}
