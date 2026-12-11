using Animancer;
using UnityEngine;

public interface IMechaAgent
{
    MechaSO Data { get; }

    Rigidbody Rigidbody { get; }

    AnimancerComponent Animancer { get; }

    MechaThruster Thruster { get; }

    MechaCurveSampler CurveSampler { get; }

    MechaMovementStateMachine MovementStateMachine { get; }

    MechaRuntimeData RuntimeData { get; }

    Targetable AttackTarget { get; }

    IFirearm Weapon { get; }

    Vector3 AttackTargetPosition { get; }
}
