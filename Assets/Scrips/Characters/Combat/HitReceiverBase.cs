using UnityEngine;

// 通用受击表现的默认实现，不是 Enemy 基类，也不处理生命、死亡或 AI。
public class HitReceiverBase : MonoBehaviour, IHitReceiver
{
    public virtual void ReceiveHit(HitContext context)
    {
        Vector3 targetForward = -context.SourceForward;
        targetForward.y = 0f;
        if (targetForward.sqrMagnitude > Mathf.Epsilon)
        {
            transform.forward = targetForward.normalized;
        }
    }
}
