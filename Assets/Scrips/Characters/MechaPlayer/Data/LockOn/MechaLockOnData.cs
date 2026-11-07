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
    public float SwitchViewportAdvantage { get; private set; } = 0.05f;

    [field: Tooltip("换目标瞬间直接吃掉的偏差比例：0 不吸附，0.45 表示一帧内转掉 45% 的角度差；是切换吸引力的主旋钮。")]
    [field: SerializeField, Range(0f, 1f)]
    public float SwitchSnapRatio { get; private set; } = 0.45f;

    [field: Tooltip("换目标后抢过相机的时长（秒）：这段时间内即使玩家在动也跟随，之后完全交还输入。")]
    [field: SerializeField, Min(0f)]
    public float SwitchSnapDuration { get; private set; } = 0.08f;

    [field: Tooltip("鼠标静止多久后恢复相机跟随（秒）：越小松手越跟手。")]
    [field: SerializeField, Min(0f)]
    public float FollowResumeDelay { get; private set; } = 0.06f;

    [field: Tooltip("判定视角输入的最小每帧位移（像素）：越大越不容易被手抖打断跟随，越小越不会把慢速瞄准误判成静止。")]
    [field: SerializeField, Min(0f)]
    public float LookMotionThreshold { get; private set; } = 2f;

    [field: Tooltip("相机跟随死区（度）：目标与画面中心夹角小于该值就停止推进，保留一点余量避免持续微抖；过大会看着像没对准。")]
    [field: SerializeField, Range(0f, 30f)]
    public float FollowDeadZone { get; private set; } = 0.6f;

    [field: Tooltip("相机跟随的收敛时间（秒）：越小吸附越快越硬，越大越软。")]
    [field: SerializeField, Min(0.01f)]
    public float FollowSmoothTime { get; private set; } = 0.12f;

    [field: Tooltip("锁定期间水平轴的加速度（秒）：越小越不会被拖动阻力卡住，只在锁定态生效，解锁后还原场景配置。")]
    [field: SerializeField, Min(0.01f)]
    public float LockedAxisAccelTime { get; private set; } = 0.2f;
}
