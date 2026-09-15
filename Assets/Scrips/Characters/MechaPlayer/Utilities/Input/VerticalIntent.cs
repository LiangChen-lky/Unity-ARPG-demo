/// <summary>
/// 垂直高度轴的意图（设计 §3.1 的第二条轴）。
/// 做成三值枚举而不是两个 bool，"同时上升与下压"就无法被表达，冲突优先级只需要在映射层存在一处。
/// </summary>
public enum VerticalIntent
{
    /// <summary>不施加垂直意图。</summary>
    None = 0,

    /// <summary>向上：地面时短按是跳、长按是起飞（设计 §3.4），空中给上升推力。</summary>
    Ascend = 1,

    /// <summary>向下：俯冲或降低目标高度。</summary>
    Descend = 2,
}
