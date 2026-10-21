using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaFiringData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: Tooltip("开火层只影响这些骨骼；留空会让开火剪辑覆盖移动动画的腿部。")]
    [field: SerializeField]
    public AvatarMask UpperBodyMask { get; private set; }

    [field: Tooltip("没有配置剪辑时使用的冷却秒数；配了剪辑则以剪辑时长为准。")]
    [field: SerializeField]
    public float Cooldown { get; private set; } = 0.3f;
}
