using System;
using Animancer;
using UnityEngine;

[Serializable]
public class PlayerRunData
{
    [field: SerializeField][field: Range(1f, 2f)] public float SpeedModifier { get; private set; } = 1f;

    // 未锁定 Run 档前向动画（BBB Locomotion Jog_Rfoot），转向由代码旋转驱动。
    [field: SerializeField] public ClipTransition RightFootAnimation { get; private set; }

    // 左足循环动画（BBB Locomotion Jog_Lfoot）：起步动画结束在左足时选用，与 RightFootAnimation（右足）配对，
    // 保证起步到循环的腿相连续。非起步入口（Walk/Sprint/Dodge 等）进入 Run 时 StartsOnRightFoot 为 false 播 LeftFootAnimation，左右足无感知差异。
    [field: SerializeField] public ClipTransition LeftFootAnimation { get; private set; }
}
