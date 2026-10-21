using System;
using Animancer;
using UnityEngine;
using UnityEngine.InputSystem;

public class MechaFiringController
{
    private const int FiringLayerIndex = 1;

    private readonly MechaPlayer mecha;
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly MechaFiringData firingData;
    private readonly AnimancerLayer firingLayer;

    private AnimancerState firingState;
    private float cooldownRemaining;
    private bool isBlocked;

    public MechaFiringController(MechaPlayer mecha)
    {
        this.mecha = mecha;
        mechaActions = mecha.Input.MechaActions;
        firingData = mecha.Data.FiringData;

        if (firingData.UpperBodyMask == null)
        {
            throw new InvalidOperationException(
                nameof(MechaFiringData) + " 没有指定 " + nameof(MechaFiringData.UpperBodyMask) + "，开火会覆盖移动动画的腿部。");
        }

        // 层不存在时索引器按需新建；GetLayer 只取不建，越界会直接抛。
        firingLayer = mecha.Animancer.Layers[FiringLayerIndex];
        firingLayer.Mask = firingData.UpperBodyMask;
    }

    public void Enable()
    {
        mechaActions.Fire.started += OnFireStarted;
        mecha.MovementStateMachine.StateEntered += OnMovementStateEntered;
    }

    public void Disable()
    {
        mechaActions.Fire.started -= OnFireStarted;
        mecha.MovementStateMachine.StateEntered -= OnMovementStateEntered;
    }

    public void Update()
    {
        if (cooldownRemaining <= 0f)
        {
            return;
        }

        cooldownRemaining -= Time.deltaTime;
    }

    // 曲线动作与停步期间不开火：这两类状态占用了本步的位移权。
    private void OnMovementStateEntered(IState state)
    {
        isBlocked = state is MechaDashState || state is MechaStoppingState;
    }

    private void OnFireStarted(InputAction.CallbackContext context)
    {
        if (cooldownRemaining > 0f)
        {
            return;
        }

        if (isBlocked)
        {
            return;
        }

        PlayFiringAnimation();
    }

    private void PlayFiringAnimation()
    {
        if (firingData.Animation != null && firingData.Animation.Clip != null)
        {
            firingState = firingLayer.Play(firingData.Animation, firingData.Animation.FadeDuration, FadeMode.FromStart);
            cooldownRemaining = firingState.Length;
            return;
        }

        cooldownRemaining = firingData.Cooldown;
    }
}
