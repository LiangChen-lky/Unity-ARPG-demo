using System;
using UnityEngine;

[Serializable]
public class MechaInputData
{
    [field: Tooltip("输入强度低于该值视为走路档，用于区分走与跑。")]
    [field: Range(0f, 1f)]
    [field: SerializeField]
    public float WalkInputThreshold { get; private set; } = 0.5f;
}
