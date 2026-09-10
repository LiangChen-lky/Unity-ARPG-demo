using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MagicaCloth2;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class Unity6MigrationBehaviorTests
{
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
    private const string PlayerAnimatorControllerPath =
        "Assets/Animations/Characters/Player/PlayerAnimatorController.controller";

    private static readonly string[] DirectionalDodgeStateNames =
    {
        "Dodge Forward",
        "Dodge Backward",
        "Dodge Left",
        "Dodge Right"
    };

    private static readonly string[] DirectionalDodgeClipPaths =
    {
        "Assets/Animations/Characters/Player/Clip/Movement/Grounded/Dodge Forward.anim",
        "Assets/Animations/Characters/Player/Clip/Movement/Grounded/Dodge Backward.anim",
        "Assets/Animations/Characters/Player/Clip/Movement/Grounded/Dodge Left.anim",
        "Assets/Animations/Characters/Player/Clip/Movement/Grounded/Dodge Right.anim"
    };

    [UnityTearDown]
    public IEnumerator ExitPlayModeAfterTest()
    {
        if (EditorApplication.isPlaying)
        {
            yield return new ExitPlayMode();
        }
    }

    [Test]
    [Category("Unity6Migration")]
    public void PlayerInputActionsFollowComponentLifecycle()
    {
        GameObject owner = new GameObject("PlayerInput Lifecycle Test");
        owner.SetActive(false);

        try
        {
            PlayerInput playerInput = owner.AddComponent<PlayerInput>();
            playerInput.EnsureInitialized();

            Assert.That(playerInput.InputAction, Is.Not.Null);
            Assert.That(playerInput.PlayerActions.enabled, Is.False);

            owner.SetActive(true);
            Assert.That(playerInput.PlayerActions.enabled, Is.True);

            owner.SetActive(false);
            Assert.That(playerInput.PlayerActions.enabled, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(owner);
        }
    }

    [Test]
    [Category("Unity6Migration")]
    public void SampleSceneMaterialsUseSupportedShadersWithoutCompileErrors()
    {
        string[] materialPaths = AssetDatabase.GetDependencies(SampleScenePath, true)
            .Where(path => path.EndsWith(".mat"))
            .ToArray();

        Assert.That(materialPaths, Is.Not.Empty);

        foreach (string materialPath in materialPaths)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            Assert.That(material, Is.Not.Null, materialPath);
            Assert.That(material.shader, Is.Not.Null, materialPath);
            Assert.That(material.shader.isSupported, Is.True,
                $"Unsupported shader '{material.shader.name}' on {materialPath}");
            Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False,
                $"Shader '{material.shader.name}' has compile errors on {materialPath}");
        }
    }

    [Test]
    [Category("Unity6Migration")]
    public void DirectionalDodgeAnimationsHaveStatesAndTransitionEvents()
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
            PlayerAnimatorControllerPath);
        Assert.That(controller, Is.Not.Null, PlayerAnimatorControllerPath);

        AnimatorStateMachine movementStateMachine = controller.layers
            .SelectMany(layer => layer.stateMachine.stateMachines)
            .Select(stateMachine => stateMachine.stateMachine)
            .Single(stateMachine => stateMachine.name == "Movement");

        string[] stateNames = movementStateMachine.states
            .Select(state => state.state.name)
            .ToArray();
        CollectionAssert.IsSubsetOf(DirectionalDodgeStateNames, stateNames);

        foreach (string clipPath in DirectionalDodgeClipPaths)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            Assert.That(clip, Is.Not.Null, clipPath);
            Assert.That(
                clip.events.Any(animationEvent => animationEvent.functionName ==
                    nameof(PlayerAnimationEventTrigger.TriggerOnMovementStateAnimationTransitionEvent)),
                Is.True,
                $"{clipPath} must contain the movement transition event.");
        }
    }

    [UnityTest]
    [Category("Unity6Migration")]
    public IEnumerator SampleSceneSupportsPlayerInputPhysicsAndMagicaClothLifecycle()
    {
        // 玩家状态机的 PlayerMovementState.Enter 会打印当前状态类名（项目既有调试日志），
        // LogAssert.NoUnexpectedReceived() 会把这类正常输出误判为失败；而 LogAssert.Expect 需要
        // 预先知道状态序列（运行时动态，无法枚举），故改为自行收集 Warning 及以上级别的日志。
        // Log 级别的状态日志予以容忍，严格性不降低：Error/Exception 仍由测试框架自动判定失败。
        List<string> unexpectedLogs = new List<string>();
        void CaptureUnexpectedLog(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Log)
            {
                unexpectedLogs.Add($"{type}: {condition}");
            }
        }

        Application.logMessageReceived += CaptureUnexpectedLog;

        yield return new EnterPlayMode();

        AsyncOperation loadOperation = SceneManager.LoadSceneAsync(SampleScenePath, LoadSceneMode.Single);
        while (!loadOperation.isDone)
        {
            yield return null;
        }

        for (int i = 0; i < 10; i++)
        {
            yield return null;
        }

        Player player = Object.FindAnyObjectByType<Player>();
        Assert.That(player, Is.Not.Null);
        Assert.That(player.Input.PlayerActions.enabled, Is.True);
        Assert.That(player.Rigidbody, Is.Not.Null);

        // v2：布料组件改为 MagicaCloth，用 IsValid()（= MagicaManager.IsPlaying() &&
        // Process.IsValid() && TeamId>0）轮询等待初始化完成；场景 4 条 v2 布料中
        // SideHair 未激活，Exclude 后仍为 3 条，与原断言范围一致
        MagicaCloth[] clothComponents = Object.FindObjectsByType<MagicaCloth>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None)
            .Where(cloth => cloth.isActiveAndEnabled)
            .ToArray();
        Assert.That(clothComponents, Is.Not.Empty);

        // 编辑器失焦时播放循环会被节流，重布料（Dress 16 根骨骼、网格化连接）建布与注册 TeamId
        // 可能远超 60 帧，故按墙上时间给足预算，避免测试因环境节流而假失败。
        float clothReadyDeadline = Time.realtimeSinceStartup + 15f;
        while (Time.realtimeSinceStartup < clothReadyDeadline && clothComponents.Any(cloth => !cloth.IsValid()))
        {
            yield return null;
        }

        foreach (MagicaCloth cloth in clothComponents)
        {
            Assert.That(cloth.IsValid(), Is.True, cloth.name);
            cloth.enabled = false;
        }

        yield return null;

        foreach (MagicaCloth cloth in clothComponents)
        {
            Assert.That(cloth.enabled, Is.False, cloth.name);
            cloth.enabled = true;
        }

        // 与首次建布同理：re-enable 后布料仍需重新建布并注册 TeamId，
        // 固定等 2 帧在编辑器失焦节流时同样会假失败，故按墙上时间轮询到全部就绪。
        float clothReenableDeadline = Time.realtimeSinceStartup + 15f;
        while (Time.realtimeSinceStartup < clothReenableDeadline && clothComponents.Any(cloth => !cloth.IsValid()))
        {
            yield return null;
        }

        foreach (MagicaCloth cloth in clothComponents)
        {
            Assert.That(cloth.IsValid(), Is.True, cloth.name);
        }

        // v2 的 MagicaManager 是静态类，无 v1 的 enabled 开关与网格管理 API；
        // 改为以全局时间缩放读写往返验证管理器在 PlayMode 下可用（Set 内部 Clamp01，1f 不变）
        Assert.That(MagicaManager.IsPlaying(), Is.True);
        MagicaManager.SetGlobalTimeScale(1f);
        Assert.That(MagicaManager.GetGlobalTimeScale(), Is.EqualTo(1f));

        Keyboard keyboard = null;
        float movedDistance = 0f;
        float dashSpeed = 0f;
        float jumpSpeed = 0f;

        try
        {
            keyboard = InputSystem.AddDevice<Keyboard>("Unity6MigrationTestKeyboard");
            Vector3 movementStart = player.Rigidbody.position;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            InputSystem.Update();
            yield return null;
            for (int i = 0; i < 5; i++)
            {
                yield return new WaitForFixedUpdate();
            }

            movedDistance = Vector3.ProjectOnPlane(
                player.Rigidbody.position - movementStart,
                Vector3.up).magnitude;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
            InputSystem.Update();
            yield return new WaitForFixedUpdate();
            dashSpeed = Vector3.ProjectOnPlane(player.Rigidbody.linearVelocity, Vector3.up).magnitude;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.Space));
            InputSystem.Update();
            yield return new WaitForFixedUpdate();
            jumpSpeed = player.Rigidbody.linearVelocity.y;
        }
        finally
        {
            if (keyboard != null && keyboard.added)
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        Assert.That(movedDistance, Is.GreaterThan(0.01f), "W did not move the player.");
        Assert.That(dashSpeed, Is.GreaterThan(1f), "Shift did not produce dash velocity.");
        Assert.That(jumpSpeed, Is.GreaterThan(0.1f), "Space did not produce upward velocity.");

        // 迁移不变式：整个流程不得产生 Warning/Error/Exception 级输出（Log 级状态日志已在上面容忍）
        Application.logMessageReceived -= CaptureUnexpectedLog;
        Assert.That(unexpectedLogs, Is.Empty,
            "Unexpected log output: " + string.Join("; ", unexpectedLogs));

        yield return new ExitPlayMode();
    }

    [Test]
    [Explicit("Run for Unity 6 migration validation or CI release checks.")]
    [Category("Unity6MigrationBuild")]
    public void WindowsPlayerBuildSucceeds()
    {
        string outputDirectory = Path.GetFullPath(Path.Combine("Temp", "Unity6MigrationBuild"));
        string executablePath = Path.Combine(outputDirectory, "ARPGDemo.exe");
        string[] enabledScenes = EditorBuildSettings.scenes
            .Where(scene => scene.enabled)
            .Select(scene => scene.path)
            .ToArray();

        Assert.That(enabledScenes, Does.Contain(SampleScenePath),
            $"{SampleScenePath} must be enabled in Build Settings before migration validation.");

        try
        {
            Directory.CreateDirectory(outputDirectory);
            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = enabledScenes,
                locationPathName = executablePath,
                target = BuildTarget.StandaloneWindows64,
                options = UnityEditor.BuildOptions.Development
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);

            Assert.That(
                report.summary.result,
                Is.EqualTo(UnityEditor.Build.Reporting.BuildResult.Succeeded));
            Assert.That(File.Exists(executablePath), Is.True);
        }
        finally
        {
            if (Directory.Exists(outputDirectory))
            {
                Directory.Delete(outputDirectory, true);
            }
        }
    }

}
