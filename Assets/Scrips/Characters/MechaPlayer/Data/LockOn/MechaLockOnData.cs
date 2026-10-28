using System;
using UnityEngine;

[Serializable]
public class MechaLockOnData
{
    [field: Tooltip("可锁定矩形的视口归一化尺寸，以屏幕中心为中心；0.6×0.5 表示屏幕中间 60%×50%。")]
    [field: SerializeField]
    public Vector2 ViewportSize { get; private set; } = new Vector2(0.6f, 0.5f);

    [field: Tooltip("锁定与保持的最大世界距离（米）。")]
    [field: SerializeField, Min(1f)]
    public float MaximumDistance { get; private set; } = 30f;

    [field: Tooltip("可锁定对象所在层；留空会导致锁定永远找不到目标。")]
    [field: SerializeField]
    public LayerMask TargetLayerMask { get; private set; } = 1 << 8;

    [field: Tooltip("切换所需优势：新目标的视口中心距离要比当前近这么多（视口单位）。")]
    [field: SerializeField, Range(0f, 0.5f)]
    public float SwitchViewportAdvantage { get; private set; } = 0.08f;

    [field: Tooltip("鼠标静止多久后恢复相机跟随（秒）。")]
    [field: SerializeField, Min(0f)]
    public float FollowResumeDelay { get; private set; } = 0.15f;

    [field: Tooltip("判定视角输入的最小每帧位移（像素）。")]
    [field: SerializeField, Min(0f)]
    public float LookMotionThreshold { get; private set; } = 1f;

    [field: Tooltip("相机跟随死区（度）：目标偏离画面中心小于该角度时不转。")]
    [field: SerializeField, Range(0f, 30f)]
    public float FollowDeadZone { get; private set; } = 3f;

    [field: Tooltip("相机跟随的收敛时间（秒）。")]
    [field: SerializeField, Min(0.01f)]
    public float FollowSmoothTime { get; private set; } = 0.25f;
}
