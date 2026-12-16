using System;
using UnityEngine;

[Serializable]
public class MechaStopData
{
    [field: SerializeField] public AnimationMotionData WalkMotion { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData RunMotion { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData ManeuverMotion { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData ManeuverMotionBack { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData ManeuverMotionLeft { get; private set; } = new AnimationMotionData();

    [field: SerializeField] public AnimationMotionData ManeuverMotionRight { get; private set; } = new AnimationMotionData();

    public AnimationMotionData GetManeuverMotion(MechaQuadrant quadrant)
    {
        switch (quadrant)
        {
            case MechaQuadrant.F: return ManeuverMotion;
            case MechaQuadrant.R: return ManeuverMotionRight;
            case MechaQuadrant.B: return ManeuverMotionBack;
            case MechaQuadrant.L: return ManeuverMotionLeft;
            default:
                throw new ArgumentOutOfRangeException(nameof(quadrant), quadrant, null);
        }
    }
}
