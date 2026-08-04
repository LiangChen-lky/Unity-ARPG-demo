using UnityEngine;

// 挂在可被镜头锁定的对象上，只描述“它能否被锁定”和“锁定应看向哪里”，
// 不关心谁在锁定、也不引用战斗或玩家系统。
public class Targetable : MonoBehaviour
{
    // 锁定相机实际看向的点；一般指向胸口或头部的子物体，缺省时退回自身。
    [SerializeField] private Transform lockPoint;

    // 目标当前是否可被锁定；死亡、隐身等失效由外部组合根置为 false（见第二批）。
    private bool isAvailable = true;

    // 锁定相机的 LookAt 目标；未配置 lockPoint 时使用对象自身 Transform。
    public Transform LockPoint => lockPoint != null ? lockPoint : transform;

    // 同时要求对象处于激活状态，避免锁定到被禁用的目标。
    public bool IsAvailable => isAvailable && isActiveAndEnabled;

    public void SetAvailable(bool available)
    {
        isAvailable = available;
    }
}
