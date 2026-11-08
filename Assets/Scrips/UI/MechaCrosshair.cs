using System;
using UnityEngine;
using UnityEngine.UI;

// 屏幕中心准星：锁定时整体变色。
public class MechaCrosshair : MonoBehaviour
{
    [field: SerializeField] public MechaPlayer Player { get; private set; }

    [field: SerializeField] public Image[] Parts { get; private set; }

    [field: SerializeField] public Color IdleColor { get; private set; } = new Color(0f, 0f, 0f, 0.6f);

    [field: SerializeField] public Color LockedColor { get; private set; } = new Color(1f, 0.8f, 0.2f, 1f);

    private void Awake()
    {
        if (Player == null)
        {
            throw new InvalidOperationException(nameof(MechaCrosshair) + " 未接线 " + nameof(MechaPlayer) + "，读不到锁定状态。");
        }

        if (Parts == null || Parts.Length == 0)
        {
            throw new InvalidOperationException(nameof(MechaCrosshair) + " 没有可改色的准星图元。");
        }

        ApplyColor(IdleColor);
    }

    private void Update()
    {
        // 目标可见才变色；转出画面时准星回白。
        ApplyColor(Player.LockOnDriver.LockOnController.CurrentTarget != null ? LockedColor : IdleColor);
    }

    private void ApplyColor(Color color)
    {
        for (int i = 0; i < Parts.Length; i++)
        {
            Parts[i].color = color;
        }
    }
}
