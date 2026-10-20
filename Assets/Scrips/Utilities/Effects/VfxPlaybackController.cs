using UnityEngine;

// 整棵特效树的播放总控：统一缩放播放速度、整体推迟起播；放在特效 prefab 根节点上。
[DisallowMultipleComponent]
public class VfxPlaybackController : MonoBehaviour
{
    [field: SerializeField] public float SimulationSpeed { get; private set; } = 1f;

    [field: SerializeField] public float StartDelay { get; private set; }

    private ParticleSystem[] systems;
    private float[] baseStartDelays;
    private float[] baseSpeeds;

    private void Awake()
    {
        Initialize();
    }

    private void OnEnable()
    {
        Restart();
    }

    // 只改数值不发车；需要重播时调用 Restart。
    public void Apply()
    {
        Initialize();

        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem.MainModule main = systems[i].main;
            main.simulationSpeed = baseSpeeds[i] * SimulationSpeed;
            main.startDelay = baseStartDelays[i] + StartDelay;
        }
    }

    // 清空后按当前参数重播；各系统自带的先后顺序（StartDelay）之上再叠加整体延迟。
    public void Restart()
    {
        Initialize();

        for (int i = 0; i < systems.Length; i++)
        {
            systems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        Apply();

        for (int i = 0; i < systems.Length; i++)
        {
            systems[i].Play(true);
        }
    }

    // 记录各系统自带的时值与速度；编辑模式下 Awake 不触发，故按需再取一次。
    private void Initialize()
    {
        if (systems != null)
        {
            return;
        }

        systems = GetComponentsInChildren<ParticleSystem>(true);
        baseStartDelays = new float[systems.Length];
        baseSpeeds = new float[systems.Length];

        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem.MainModule main = systems[i].main;
            baseStartDelays[i] = main.startDelay.constant;
            baseSpeeds[i] = main.simulationSpeed;
        }
    }
}
