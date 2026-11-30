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

    [field: Tooltip("换目标后被拉过去的时长（秒）：越小冲得越猛，越大越绵；是切换力度感的主旋钮。")]
    [field: SerializeField, Min(0.01f)]
    public float SwitchPullSmoothTime { get; private set; } = 0.1f;

    [field: Tooltip("换目标牵引的阻尼：1 是不回弹直接停在目标上，越小回弹越明显；0.6 有轻微过冲。")]
    [field: SerializeField, Range(0.1f, 1f)]
    public float SwitchPullDamping { get; private set; } = 0.6f;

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

    [field: Header("机位跟随（AC6 chrTransChaseRate）")]
    [field: Tooltip("静止时的位置跟随率（每帧收敛比）：照 AC6 chrTransChaseRateForNormal=0.3。")]
    [field: SerializeField, Range(0.01f, 1f)]
    public float PivotBaseRate { get; private set; } = 0.3f;

    [field: Tooltip("满速时从跟随率里减掉的量：照 AC6 ChaseRateDecreaseBySpeedMaxX=0.3，即满速归零。")]
    [field: SerializeField, Range(0f, 0.9f)]
    public float PivotSpeedDecrease { get; private set; } = 0.3f;

    [field: Tooltip("降权饱和速度（m/s）：AC6 是 250，按身高比 0.167 缩到 41.8。")]
    [field: SerializeField, Min(5f)]
    public float PivotMaxSpeed { get; private set; } = 41.8f;

    [field: Tooltip("阻尼时长上限（秒）：满速时率趋零会让阻尼趋于无穷，必须有上限，否则角色冲出画面。")]
    [field: SerializeField, Min(0.1f)]
    public float PivotMaxDampTime { get; private set; } = 1f;
}
