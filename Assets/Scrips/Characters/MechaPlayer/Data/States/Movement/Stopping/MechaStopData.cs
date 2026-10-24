using System;
using UnityEngine;

[Serializable]
public class MechaStopData
{
    [field: SerializeField] public AnimationMotionData WalkMotion { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData RunMotion { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData ManeuverMotion { get; private set; } = new AnimationMotionData();
}
