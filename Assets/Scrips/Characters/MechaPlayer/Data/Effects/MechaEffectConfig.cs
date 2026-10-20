using System;
using UnityEngine;

[Serializable]
public class MechaEffectConfig
{
    [field: SerializeField] public GameObject Prefab { get; private set; }

    [field: SerializeField] public Vector3 PositionOffset { get; private set; }

    [field: SerializeField] public Vector3 EulerOffset { get; private set; }

    [field: SerializeField] public float Scale { get; private set; } = 1f;

    [field: SerializeField] public bool FollowAnchor { get; private set; } = true;

    [field: SerializeField] public float Lifetime { get; private set; } = 2f;
}
