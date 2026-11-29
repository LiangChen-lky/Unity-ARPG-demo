using System;
using UnityEngine;

[Serializable]
public class MissileTubeData
{
    [field: Tooltip("出膛点：位置与朝向都取自它。")]
    [field: SerializeField] public Transform Muzzle { get; private set; }

    [field: Tooltip("管内弹头的可视对象：出膛隐藏，装填恢复。")]
    [field: SerializeField] public GameObject LoadedVisual { get; private set; }
}

public enum MissileLauncherState
{
    Ready,
    Salvo,
    Cooldown
}

public class MissileLauncher : MonoBehaviour, IMissileLauncher
{
    [field: Tooltip("六根炮管，出膛顺序就是数组顺序。")]
    [field: SerializeField] public MissileTubeData[] Tubes { get; private set; }

    [field: Tooltip("出膛实例用的导弹预制体；换它等于换弹药。")]
    [field: SerializeField] public Missile MissilePrefab { get; private set; }

    [field: Tooltip("相邻两管出膛的间隔（秒）。")]
    [field: SerializeField] public float LaunchInterval { get; private set; } = 0.12f;

    [field: Tooltip("整舱装填时长（秒）：第六发出膛后开始计时。")]
    [field: SerializeField] public float Cooldown { get; private set; } = 4f;

    public MissileLauncherState State { get; private set; } = MissileLauncherState.Ready;

    // 绝对时间线保留长帧余量，微秒容差吸收 deltaTime 的 float 量化误差。
    private double LaunchTime => nextTubeIndex * (double)LaunchInterval;
    private double ReadyTime => (Tubes.Length - 1) * (double)LaunchInterval + Cooldown;

    private const int TubeCount = 6;
    private const double TimeEpsilon = 1e-6;

    private Targetable target;
    private Transform fireOwner;
    private Rigidbody ownerBody;
    private int nextTubeIndex;
    private double elapsed;

    private void Update()
    {
        // 每个发射器实例独立推进自己的齐射和冷却。
        Advance(Time.deltaTime);
    }

    // 由角色侧挂载注入发射者与刚体，之后发射器不再依赖任何角色类型。
    public void Initialize(Transform fireOwner, Rigidbody ownerBody)
    {
        if (Tubes == null || Tubes.Length != TubeCount)
        {
            throw new InvalidOperationException(
                name + " 的 " + nameof(Tubes) + " 必须恰好 " + TubeCount + " 项，当前是 "
                + (Tubes == null ? 0 : Tubes.Length) + " 项。");
        }

        for (int i = 0; i < Tubes.Length; i++)
        {
            if (Tubes[i] == null || Tubes[i].Muzzle == null)
            {
                throw new InvalidOperationException(
                    name + " 的第 " + i + " 管缺少 " + nameof(MissileTubeData.Muzzle) + "。");
            }

            if (Tubes[i].LoadedVisual == null)
            {
                throw new InvalidOperationException(
                    name + " 的第 " + i + " 管缺少 " + nameof(MissileTubeData.LoadedVisual) + "。");
            }
        }

        if (MissilePrefab == null)
        {
            throw new InvalidOperationException(
                name + " 没有指定 " + nameof(MissilePrefab) + "，齐射会没有弹药。");
        }

        if (LaunchInterval <= 0f)
        {
            throw new InvalidOperationException(
                name + " 的 " + nameof(LaunchInterval) + " 必须大于 0，当前是 " + LaunchInterval + "。");
        }

        if (Cooldown < 0f)
        {
            throw new InvalidOperationException(
                name + " 的 " + nameof(Cooldown) + " 不能为负，当前是 " + Cooldown + "。");
        }

        this.fireOwner = fireOwner;
        this.ownerBody = ownerBody;
    }

    // 只有待命才接受新批次，第一发立即出膛。
    public void FireSalvo(Targetable target)
    {
        if (State != MissileLauncherState.Ready)
        {
            return;
        }

        this.target = target;
        nextTubeIndex = 0;
        elapsed = 0f;
        State = MissileLauncherState.Salvo;
        LaunchNext();
    }

    private void Advance(float deltaTime)
    {
        // 同一条绝对时间线依次推进出膛和冷却，不丢弃长帧余量。
        elapsed += deltaTime;

        if (State == MissileLauncherState.Salvo)
        {
            // 按当前应出管数补齐，第六发出膛后立即进入冷却。
            while (State == MissileLauncherState.Salvo && elapsed + TimeEpsilon >= LaunchTime)
            {
                LaunchNext();
            }
        }

        if (State == MissileLauncherState.Cooldown && elapsed + TimeEpsilon >= ReadyTime)
        {
            Reload();
        }
    }

    private void LaunchNext()
    {
        // 每枚实际出膛时才读取一次角色速度。
        MissileTubeData tube = Tubes[nextTubeIndex++];
        Missile missile = Instantiate(MissilePrefab, tube.Muzzle.position, tube.Muzzle.rotation);
        missile.Initialize(target, fireOwner, ownerBody.linearVelocity, tube.Muzzle.forward);
        tube.LoadedVisual.SetActive(false);

        // 第六发只切换阶段，绝对时间继续累计到整舱装填终点。
        if (nextTubeIndex == Tubes.Length)
        {
            State = MissileLauncherState.Cooldown;
        }
    }

    private void Reload()
    {
        // 冷却结束整舱一起恢复填装和待命。
        foreach (MissileTubeData tube in Tubes)
        {
            tube.LoadedVisual.SetActive(true);
        }

        target = null;
        State = MissileLauncherState.Ready;
    }
}
