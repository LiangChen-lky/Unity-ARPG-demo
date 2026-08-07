using System;
using Animancer;
using UnityEngine;

[Serializable]
public class PlayerRunData
{
    [field: SerializeField][field: Range(1f, 2f)] public float SpeedModifier { get; private set; } = 1f;

    // 未锁定 Run 档前向动画（BBB Locomotion Jog_Lfoot），转向由代码旋转驱动。
    [field: SerializeField] public ClipTransition Animation { get; private set; }
}
