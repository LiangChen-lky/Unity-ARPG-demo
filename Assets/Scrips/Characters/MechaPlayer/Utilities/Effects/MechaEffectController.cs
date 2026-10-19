using System;
using UnityEngine;

[RequireComponent(typeof(MechaPlayer))]
public class MechaEffectController : MonoBehaviour
{
    [field: SerializeField] public Transform EffectRoot { get; private set; }

    private MechaPlayer mecha;
    private MechaMovementStateMachine stateMachine;

    private MechaSO Data => mecha.Data;

    private void Awake()
    {
        mecha = GetComponent<MechaPlayer>();

        if (EffectRoot == null)
        {
            throw new InvalidOperationException(nameof(MechaEffectController) + " 没有指定 EffectRoot。");
        }
    }

    // 状态机在 MechaPlayer.Awake 里构造，同物体上两组件 Awake 顺序不保证，故首次接线放 Start。
    private void Start()
    {
        stateMachine = mecha.MovementStateMachine;
        Subscribe();
    }

    // 停用期间不收状态事件；Start 之前启用时状态机还没接线，留给 Start 补。
    private void OnEnable()
    {
        Subscribe();
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    private void Subscribe()
    {
        if (stateMachine == null)
        {
            return;
        }

        stateMachine.StateEntered += OnStateEntered;
    }

    private void Unsubscribe()
    {
        if (stateMachine == null)
        {
            return;
        }

        stateMachine.StateEntered -= OnStateEntered;
    }

    private void OnStateEntered(IState state)
    {
        if (state is MechaDashState)
        {
            Play(Data.ManeuverData.DashData.Effect);
            return;
        }

        if (state is MechaLightLandingState)
        {
            Play(Data.GroundedData.LandingData.LightEffect);
            return;
        }

        if (state is MechaHardLandingState)
        {
            Play(Data.GroundedData.LandingData.HardEffect);
        }
    }

    private void Play(MechaEffectConfig effect)
    {
        // 没配 prefab 视为该状态不需要特效。
        if (effect.Prefab == null)
        {
            return;
        }

        if (effect.FollowAnchor)
        {
            GameObject attached = Instantiate(effect.Prefab, EffectRoot);
            attached.transform.SetLocalPositionAndRotation(effect.PositionOffset, Quaternion.Euler(effect.EulerOffset));
            attached.transform.localScale = Vector3.one * effect.Scale;
            return;
        }

        Vector3 position = EffectRoot.position + EffectRoot.rotation * effect.PositionOffset;
        Quaternion rotation = EffectRoot.rotation * Quaternion.Euler(effect.EulerOffset);
        GameObject spawned = Instantiate(effect.Prefab, position, rotation);
        spawned.transform.localScale = Vector3.one * effect.Scale;
    }
}
