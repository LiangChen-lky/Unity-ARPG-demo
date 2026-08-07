using System;
using Animancer;
using UnityEngine;

[Serializable]
public class PlayerAimMoveData
{
    // 锁定移动（PlayerAimMoveState）固定档位速度：当前与 Walk 档一致。
    [field: SerializeField]
    [field: Range(0f, 1f)]
    public float SpeedModifier { get; private set; } = 0.225f;

    // 锁定移动八向 Strafe 混合树：参数为本地移动方向，与未锁定档位动画解耦。
    [field: SerializeField] public MixerTransition2D StrafeAnimation { get; private set; }
}