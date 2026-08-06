/// <summary>
/// 支持预输入的离散动作类型。
/// 移动这类每帧连续读取的输入不属于离散动作，不参与缓冲。
/// </summary>
public enum PlayerActionType
{
    Attack,
    Dodge
}
