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

    PlayerInput Input { get; }

    MechaWeaponMount WeaponMount { get; }

    MechaInputReader IntentReader { get; }
}
