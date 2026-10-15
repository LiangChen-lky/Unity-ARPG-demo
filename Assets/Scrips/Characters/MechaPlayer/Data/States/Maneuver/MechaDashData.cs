using System;
using UnityEngine;

[Serializable]
public class MechaDashData
{
    [field: SerializeField] public AnimationMotionData Motion { get; private set; } = new AnimationMotionData();
}
