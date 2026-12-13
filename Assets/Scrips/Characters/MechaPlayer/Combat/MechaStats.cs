using System;
using UnityEngine;

public class MechaStats : MonoBehaviour
{
    public event Action Died;

    public float MaxHealth { get; private set; }
    public float CurrentHealth { get; private set; }
    public bool IsDead => CurrentHealth <= 0f;

    public void Initialize(float maxHealth)
    {
        if (maxHealth <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(maxHealth), "最大生命值必须大于 0。");
        }

        // 初始化生命值。
        MaxHealth = maxHealth;
        CurrentHealth = maxHealth;
    }

    public void TakeDamage(float damage)
    {
        if (damage < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(damage), "伤害不能为负数。");
        }

        if (IsDead)
        {
            return;
        }

        // 结算伤害并广播死亡。
        CurrentHealth = Mathf.Max(CurrentHealth - damage, 0f);

        if (IsDead)
        {
            Died?.Invoke();
        }
    }
}
