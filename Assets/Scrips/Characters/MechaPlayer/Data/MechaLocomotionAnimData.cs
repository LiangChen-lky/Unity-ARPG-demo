using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaLocomotionAnimData
{
    [Header("地面循环（BBB 右脚套）")]
    [field: SerializeField] public ClipTransition IdleAnimation { get; private set; } = new ClipTransition();

    [field: SerializeField] public ClipTransition WalkAnimation { get; private set; } = new ClipTransition();

    [field: SerializeField] public ClipTransition RunAnimation { get; private set; } = new ClipTransition();

    [Header("停步（BBB 右脚套 + 烘焙位移）")]
    [field: SerializeField] public AnimationMotionData WalkStopMotion { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData RunStopMotion { get; private set; } = new AnimationMotionData();
}
