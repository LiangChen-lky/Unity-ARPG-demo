using UnityEngine;

// Enemy 只负责把静态配置装配到运行时组件，不直接处理受击或属性计算。
public class Enemy : MonoBehaviour
{
    [field: Header("Data")]
    [field: SerializeField] public EnemySO Data { get; private set; }

    [field: Header("Runtime Components")]
    [field: SerializeField] public EnemyStats Stats { get; private set; }
    [field: SerializeField] public EnemyHitReceiver HitReceiver { get; private set; }
    [field: SerializeField] public Targetable Targetable { get; private set; }

    private void Awake()
    {
        // 组合根在启动时注入初始生命值与受击组件依赖，避免子组件互相查询场景对象。
        Stats.Initialize(Data.MaxHealth);
        HitReceiver.Initialize(Stats);

        // 死亡到不可锁定的桥接放在组合根：EnemyStats 不必认识索敌，Targetable 也不必认识战斗。
        Stats.Died += OnDied;
    }

    private void OnDestroy()
    {
        // 与 Awake 中的订阅配对，避免组合根销毁后仍被属性组件回调。
        Stats.Died -= OnDied;
    }

    // 死亡后立即退出可锁定集合；死亡表现与对象处置留给后续独立批次。
    private void OnDied()
    {
        Targetable.SetAvailable(false);
    }
}
