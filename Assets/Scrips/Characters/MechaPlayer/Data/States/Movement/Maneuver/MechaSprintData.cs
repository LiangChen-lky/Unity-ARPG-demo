using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaSprintData
{
    [field: SerializeField] public float Speed { get; private set; } = 8.5f;

    // 换向按键空档的宽限：连续无移动输入超过该时长才退出冲刺。
    [field: SerializeField, Min(0f)] public float ExitInputGrace { get; private set; } = 0.12f;

    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();
}
