using System;
using Animancer;
using UnityEngine;

/// <summary>
/// 机娘地面移动动画（Idle / Walk / Run 循环 + Walk/Run 停步）。
/// 由各移动状态 Enter（及 Locomotion 内切档）各自 Animancer.Play；本 Task 只挂右脚套。
/// </summary>
[Serializable]
public class MechaLocomotionAnimData
{
    [Header("地面循环（BBB 右脚套）")]
    [field: SerializeField] public ClipTransition IdleAnimation { get; private set; } = new ClipTransition();

    [field: SerializeField] public ClipTransition WalkAnimation { get; private set; } = new ClipTransition();

    [field: SerializeField] public ClipTransition RunAnimation { get; private set; } = new ClipTransition();

    [Header("停步（BBB 右脚套）")]
    [field: SerializeField] public ClipTransition WalkStopAnimation { get; private set; } = new ClipTransition();

    [field: SerializeField] public ClipTransition RunStopAnimation { get; private set; } = new ClipTransition();
}
