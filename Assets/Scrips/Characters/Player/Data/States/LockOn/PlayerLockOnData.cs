using System;
using UnityEngine;

[Serializable]
public class PlayerLockOnData
{
    // 以玩家为中心的搜索半径；只有落在该球体内的 Targetable 才会进入候选。
    [field: SerializeField, Min(0.1f)] public float SearchRadius { get; private set; } = 12f;

    // 锁定后目标超出该距离即自动解除；应大于 SearchRadius，避免刚锁定就因抖动脱锁。
    [field: SerializeField, Min(0.1f)] public float ReleaseRadius { get; private set; } = 16f;

    // 可锁定对象所在层；搜索时用它过滤无关碰撞体。
    [field: SerializeField] public LayerMask TargetLayerMask { get; private set; }

    // 目标到屏幕中心的最大视口距离（0.5 为半屏）；超过该值视为不在视野中心，排除出候选。
    [field: SerializeField, Range(0.05f, 1.5f)] public float MaximumViewportDistance { get; private set; } = 0.6f;
}
