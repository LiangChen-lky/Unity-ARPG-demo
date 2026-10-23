using System.Collections.Generic;
using UnityEngine;

// 整棵特效树的播放总控：统一缩放播放速度，并把开头一段整体裁掉；放在特效 prefab 根节点上。
[DisallowMultipleComponent]
public class VfxPlaybackController : MonoBehaviour
{
    [field: SerializeField] public float SimulationSpeed { get; private set; } = 1f;

    // 向前裁掉开头多少秒：原本排在这段时间之后的内容会提到第 0 秒。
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
            float speed = baseSpeeds[i] * SimulationSpeed;
            main.simulationSpeed = speed;

            // startDelay 是模拟时间，会随 simulationSpeed 缩放，故乘回去才是真实秒数；
            // 各系统按同一个裁切量前移，排得比裁切量还早的压到 0。
            float trimmed = baseStartDelays[i] - StartDelay * speed;
            main.startDelay = Mathf.Max(0f, trimmed);
        }
    }

    // 清空后按当前参数重播。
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
