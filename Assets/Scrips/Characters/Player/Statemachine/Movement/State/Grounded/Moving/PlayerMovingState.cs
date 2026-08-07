using Animancer;
using UnityEngine;

public class PlayerMovingState : PlayerGroundedState
{
    // 八向动画混合树的状态引用；非 null 时本帧要喂参数。
    protected Vector2MixerState _strafeState;

    public PlayerMovingState(PlayerMovementStateMachine stateMachine) : base(stateMachine)
    {
    }

    public override void Update()
    {
        base.Update();

        // 锁定移动（PlayerAimMoveState）参数随目标相对方向连续变化，必须每帧更新；
        // 未锁定移动不播混合树（_strafeState 为 null），自然跳过。
        if (_strafeState != null)
        {
            _strafeState.Parameter = GetLocalMovementDirection();
        }
    }

    /// <summary>
    /// 播放八向 Strafe 混合树（锁定移动专用）：参数为本地移动方向，随目标相对位置连续变化。
    /// </summary>
    protected void PlayStrafeAnimation(MixerTransition2D strafeAnim)
    {
        _strafeState = (Vector2MixerState)stateMachine.Player.Animancer.Play(strafeAnim);
    }

}
