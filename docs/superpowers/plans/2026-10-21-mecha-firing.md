# 机娘射击（单发）实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 让机娘在移动 / 飞行 / 降落中都能单发射击，且不干预任何运动事实。

**Architecture:** 射击是组合根 `MechaPlayer` 下的一个普通 C# 控制器，直接订阅 `MechaActions.Fire.started`（事件型输入），在 Animancer layer 1 播一次开火剪辑，冷却期间拒绝再触发。开火门限通过订阅移动状态机既有的 `StateEntered` 事件维护一个 `isBlocked` 标记（Dash 与停步为 true），移动状态类、`StateMachine` 基类、输入层全部零改动。

**Tech Stack:** Unity 6000.5.3f1、C#、Input System、Animancer 8.2.2 Pro、NUnit EditMode 测试

**设计依据：** `docs/superpowers/specs/2026-10-21-mecha-firing-design.md`

---

## 文件结构

| 文件 | 动作 | 职责 |
|---|---|---|
| `Assets/Scrips/Characters/MechaPlayer/Data/Firing/MechaFiringData.cs` | 新建 | 开火参数：剪辑、冷却 |
| `Assets/Scrips/Characters/MechaPlayer/Firing/MechaFiringController.cs` | 新建 | 订阅输入、门限、冷却、播放 |
| `Assets/Scrips/Characters/MechaPlayer/Data/ScriptableObject/MechaSO.cs` | 改 | 加 `FiringData` 字段 |
| `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs` | 改 | 构造、驱动、生命周期 |
| `Assets/InputActions/Character/Player/PlayerInputAction.inputactions` | 改 | Mecha map 加 `Fire` |
| `Assets/Animations/Characters/Mecha/MechaUpperBody.mask` | 新建 | 上半身遮罩（Editor 内建） |
| `Assets/Tests/Editor/MechaFiringTests.cs` | 新建 | 纯计算 + 资产配平测试 |
| `AGENTS.md` | 改 | 登记 `Fire` 与事件型输入例外 |

---

## Task 1: 输入动作 `Fire`

**Files:**
- Modify: `Assets/InputActions/Character/Player/PlayerInputAction.inputactions`
- Regenerate: `Assets/InputActions/Character/Player/PlayerInputAction.cs`

- [ ] **Step 1: 在 Mecha map 的 actions 数组末尾加 `Fire`**

在 Mecha map 的 `"actions": [...]` 里，`Descend` 那一项之后加（注意 id 用新生成的 GUID，可从任意 GUID 生成器取）：

```json
{
    "name": "Fire",
    "type": "Button",
    "id": "3f7c1d92-5a44-4e21-9b8f-1c6d2e7a0b53",
    "expectedControlType": "",
    "processors": "",
    "interactions": "",
    "initialStateCheck": false
}
```

- [ ] **Step 2: 在 Mecha map 的 bindings 数组末尾加绑定**

在 `Descend` 的 `<Gamepad>/buttonEast` 那条之后（Mecha map 的最后一条 binding 后面）加：

```json
{
    "name": "",
    "id": "8b21c4e7-0d95-4f38-a6b2-7e3d9c1f5a84",
    "path": "<Mouse>/leftButton",
    "interactions": "",
    "processors": "",
    "groups": "",
    "action": "Fire",
    "isComposite": false,
    "isPartOfComposite": false
}
```

- [ ] **Step 3: 在 Unity 内重新生成 C# 类**

选中 `PlayerInputAction.inputactions` → Inspector 里勾选 `Generate C# Class` → `Apply`。

预期：`PlayerInputAction.cs` 里出现 `m_Mecha_Fire` 字段与 `public InputAction @Fire => m_Wrapper.m_Mecha_Fire;`。

- [ ] **Step 4: 验证生成结果**

Run: `grep -n "m_Mecha_Fire\|Mecha/Fire" Assets/InputActions/Character/Player/PlayerInputAction.cs`
Expected: 至少 3 行命中（字段声明、FindAction、属性）

- [ ] **Step 5: Commit**

```bash
git add Assets/InputActions/Character/Player/PlayerInputAction.inputactions Assets/InputActions/Character/Player/PlayerInputAction.cs
git commit -m "输入：Mecha 映射新增 Fire 动作，绑定鼠标左键"
```

---

## Task 2: `MechaFiringData`

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/Data/Firing/MechaFiringData.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/ScriptableObject/MechaSO.cs`

- [ ] **Step 1: 新建 `MechaFiringData.cs`**

```csharp
using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaFiringData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: Tooltip("没有配置剪辑时使用的冷却秒数；配了剪辑则以剪辑时长为准。")]
    [field: SerializeField]
    public float Cooldown { get; private set; } = 0.3f;
}
```

- [ ] **Step 2: 在 `MechaSO` 加字段**

在 `MechaSO.cs` 的 `VerticalData` 之后加：

```csharp
    [field: SerializeField] public MechaFiringData FiringData { get; private set; } = new MechaFiringData();
```

- [ ] **Step 3: 编译验证**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: `0 Error(s)`

- [ ] **Step 4: Commit**

```bash
git add Assets/Scrips/Characters/MechaPlayer/Data/Firing Assets/Scrips/Characters/MechaPlayer/Data/ScriptableObject/MechaSO.cs
git commit -m "数据：新增 MechaFiringData 并挂到 MechaSO"
```

---

## Task 3: 上半身 `AvatarMask`

**Files:**
- Create: `Assets/Animations/Characters/Mecha/MechaUpperBody.mask`

- [ ] **Step 1: 在 Unity 内创建 AvatarMask**

`Assets` 右键 → `Create` → `Avatar Mask`，命名 `MechaUpperBody`，放到 `Assets/Animations/Characters/Mecha/`（目录不存在则新建）。

- [ ] **Step 2: 配置遮罩**

选中该 mask，在 Inspector 的 `Humanoid` 折叠面板里：

- 勾选：`Head`、`Neck`、`Spine`、`Chest`、`Left Shoulder`、`Left Upper Arm`、`Left Lower Arm`、`Left Hand`、`Right Shoulder`、`Right Upper Arm`、`Right Lower Arm`、`Right Hand`
- **全部取消**：`Root`、`Hips`、`Left Upper Leg`、`Left Lower Leg`、`Left Foot`、`Left Toes`、`Right Upper Leg`、`Right Lower Leg`、`Right Foot`、`Right Toes`

- [ ] **Step 3: 验证遮罩只含上半身**

Run: `grep -c "m_Enabled: 0" Assets/Animations/Characters/Mecha/MechaUpperBody.mask`
Expected: 至少 10（腿部与 Root 全部未勾选）

- [ ] **Step 4: Commit**

```bash
git add Assets/Animations/Characters/Mecha/MechaUpperBody.mask Assets/Animations/Characters/Mecha/MechaUpperBody.mask.meta
git commit -m "动画：新增机娘上半身 AvatarMask"
```

---

## Task 4: `MechaFiringController`

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/Firing/MechaFiringController.cs`

- [ ] **Step 1: 新建控制器**

```csharp
using System;
using Animancer;
using UnityEngine;
using UnityEngine.InputSystem;

public class MechaFiringController
{
    private const int FiringLayerIndex = 1;

    private readonly MechaPlayer mecha;
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly MechaFiringData firingData;
    private readonly AnimancerLayer firingLayer;

    private AnimancerState firingState;
    private float cooldownRemaining;
    private bool isBlocked;

    public MechaFiringController(MechaPlayer mecha)
    {
        this.mecha = mecha;
        mechaActions = mecha.Input.MechaActions;
        firingData = mecha.Data.FiringData;

        if (firingData.UpperBodyMask == null)
        {
            throw new InvalidOperationException(
                nameof(MechaFiringData) + " 没有指定 " + nameof(MechaFiringData.UpperBodyMask) + "，开火会覆盖移动动画的腿部。");
        }

        // 层不存在时索引器按需新建；GetLayer 只取不建，越界会直接抛。
        firingLayer = mecha.Animancer.Layers[FiringLayerIndex];
        firingLayer.Mask = firingData.UpperBodyMask;
    }

    public void Enable()
    {
        mechaActions.Fire.started += OnFireStarted;
        mecha.MovementStateMachine.StateEntered += OnMovementStateEntered;
    }

    public void Disable()
    {
        mechaActions.Fire.started -= OnFireStarted;
        mecha.MovementStateMachine.StateEntered -= OnMovementStateEntered;
    }

    public void Update()
    {
        if (cooldownRemaining <= 0f)
        {
            return;
        }

        cooldownRemaining -= Time.deltaTime;
    }

    // 曲线动作与停步期间不开火：这两类状态占用了本步的位移权。
    private void OnMovementStateEntered(IState state)
    {
        isBlocked = state is MechaDashState || state is MechaStoppingState;
    }

    private void OnFireStarted(InputAction.CallbackContext context)
    {
        if (cooldownRemaining > 0f)
        {
            return;
        }

        if (isBlocked)
        {
            return;
        }

        PlayFiringAnimation();
    }

    private void PlayFiringAnimation()
    {
        if (firingData.Animation != null && firingData.Animation.Clip != null)
        {
            firingState = firingLayer.Play(firingData.Animation, firingData.Animation.FadeDuration, FadeMode.FromStart);
            cooldownRemaining = firingState.Length;
            return;
        }

        cooldownRemaining = firingData.Cooldown;
    }
}
```

- [x] **Step 2: 遮罩挂在 `MechaFiringData` 上（2026-10-21 修订）**

初版计划把 `UpperBodyMask` 放在 `MechaPlayer` 上，用户裁决改为挂在 `MechaFiringData`：
遮罩与开火剪辑是同一个开火动作的两个参数，分开放会让两者失配且不报错；且遮罩是角色级共享资产，
不是每实例配置（与 `GroundingData` 的定位不同——后者要按场景实例调胶囊）。挂在 `MechaFiringData`
上还能让 CharacterModelSwitcher 换 `MechaSO` 时一并换遮罩。

`MechaFiringData` 里 `Animation` 之后加：

```csharp
    [field: Tooltip("开火层只影响这些骨骼；留空会让开火剪辑覆盖移动动画的腿部。")]
    [field: SerializeField]
    public AvatarMask UpperBodyMask { get; private set; }
```

`MechaPlayer` 不再有 `UpperBodyMask` 字段。

- [ ] **Step 3: 编译验证**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: `0 Error(s)`（此时 `MechaPlayer.FiringController` 还没接，编译应通过）

- [ ] **Step 4: Commit**

```bash
git add Assets/Scrips/Characters/MechaPlayer/Firing Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs
git commit -m "射击：新增 MechaFiringController 与上半身遮罩字段"
```

---

## Task 5: 组合根接线

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs`

- [ ] **Step 1: 加字段与构造**

在 `MechaPlayer.cs` 的 `MovementStateMachine` 属性之后加：

```csharp
    public MechaFiringController FiringController { get; private set; }
```

在 `Awake` 的 `MovementStateMachine = new MechaMovementStateMachine(this);` 之后加：

```csharp
        FiringController = new MechaFiringController(this);
```

- [ ] **Step 2: 加生命周期驱动**

在 `Start` 之后新增：

```csharp
    private void OnEnable()
    {
        FiringController?.Enable();
    }

    private void OnDisable()
    {
        FiringController?.Disable();
    }
```

在 `Update` 的 `MovementStateMachine.Update();` 之后加：

```csharp
        FiringController.Update();
```

- [ ] **Step 3: 编译验证**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: `0 Error(s)`

- [ ] **Step 4: Commit**

```bash
git add Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs
git commit -m "射击：组合根接线，驱动开火控制器"
```

---

## Task 6: 场景配置

**Files:**
- Modify: `Assets/Scenes/MechaSandbox.unity`
- Modify: `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`

- [ ] **Step 1: 给 `Mecha.asset` 配置开火剪辑与遮罩（2026-10-21 修订）**

遮罩已从 `MechaPlayer` 挪到 `MechaFiringData`，所以场景文件**不再需要改**，两样都在同一张资产里配。

选中 `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`，在 `Firing Data` 里：

- `Animation` → `Clip` 拖入 `Assets/Model/Characters/Player/blackrockshooter_skill.fbx` 里的 `shoot_s1_start`
- `Animation` → `Fade Duration` 填 `0.05`
- `Upper Body Mask` 拖入 `Assets/Animations/Characters/Mecha/MechaUpperBody.mask`
- `Cooldown` 填 `0.3`

- [ ] **Step 2: 验证资产已写入**

Run: `grep -n "FiringData\|UpperBodyMask" Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`
Expected: `FiringData` 与 `UpperBodyMask` 都有命中；`MechaSandbox.unity` 不应出现 `UpperBodyMask`

- [ ] **Step 4: Commit**

```bash
git add Assets/Scenes/MechaSandbox.unity Assets/ScriptableObjects/Characters/Mecha/Mecha.asset
git commit -m "场景与资产：接线开火剪辑与上半身遮罩"
```

---

## Task 7: 测试

**Files:**
- Create: `Assets/Tests/Editor/MechaFiringTests.cs`

- [ ] **Step 1: 写测试**

```csharp
using Animancer;
using NUnit.Framework;
using UnityEditor;

public class MechaFiringTests
{
    private const string MechaAssetPath = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";

    [Test]
    public void MechaAssetAuthorsFiringData()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null);
        Assert.That(mecha.FiringData, Is.Not.Null);
        Assert.That(mecha.FiringData.Cooldown, Is.GreaterThan(0f), "冷却必须为正，否则可无限连发。");
    }

    [Test]
    public void FiringClipIsConfiguredAndSingleShot()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null);

        ClipTransition animation = mecha.FiringData.Animation;
        Assert.That(animation, Is.Not.Null);
        Assert.That(animation.Clip, Is.Not.Null, "开火剪辑缺失：开火将只走冷却不播动画。");
        Assert.That(animation.Clip.length, Is.GreaterThan(0f));
    }

    [Test]
    public void UpperBodyMaskIsConfiguredAndExcludesLegs()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null);

        AvatarMask mask = mecha.FiringData.UpperBodyMask;
        Assert.That(mask, Is.Not.Null, "没有指定上半身遮罩，开火会覆盖移动动画的腿部。");
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Body), Is.True);
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm), Is.True);
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm), Is.True);
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg), Is.False, "腿部必须被遮罩排除。");
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg), Is.False, "腿部必须被遮罩排除。");
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Root), Is.False, "Root 必须被遮罩排除。");
    }
}
```

- [ ] **Step 2: 跑测试**

Run: `& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . -testPlatform EditMode -testFilter MechaFiringTests -logFile -`
Expected: 3 passed

- [ ] **Step 3: 跑架构护栏**

Run: `-testFilter MechaArchitectureTests`
Expected: 6 passed（确认 `MoveRotation` 与 `linearVelocity` 的归属没被破坏）

- [ ] **Step 4: Commit**

```bash
git add Assets/Tests/Editor/MechaFiringTests.cs Assets/Tests/Editor/MechaFiringTests.cs.meta
git commit -m "测试：新增开火数据与遮罩配平用例"
```

---

## Task 8: 文档

**Files:**
- Modify: `AGENTS.md`

- [ ] **Step 1: Input 段登记 `Fire` 与例外**

在 `AGENTS.md` 的 `### Input` 段，把 Mecha map 的动作列表改为：

```markdown
  `Player` (legacy stack) and `Mecha` (`Movement`, `WalkToggle`, `Throttle`,
  `Ascend`, `Descend`, `Fire`).
```

并在该段末尾加：

```markdown
- Event-style inputs are subscribed by their consumer, not routed through
  `MechaIntent`: `MechaFiringController` subscribes `Fire.started`, and
  `PlayerLockOnController` subscribes `LockOn.started`. `MechaIntent` carries
  levels only.
```

- [ ] **Step 2: Mecha 段补开火层说明**

在 `### Mecha Character` 段的 bullet 列表末尾加：

```markdown
- Firing is not a movement state and does not touch motion facts. It plays on
  Animancer layer 1 with `MechaUpperBodyMask`; movement stays on layer 0.
  Fire gating subscribes `MechaMovementStateMachine.StateEntered` and blocks
  only `MechaDashState` / `MechaStoppingState` — no `CanFire` property exists.
```

- [ ] **Step 3: File Organization 树补两行**

在 `File Organization` 代码块里，`MechaPlayer/` 下补 `Firing/` 目录（2026-10-21 修订：
控制器从 `Utilities/Firing/` 移到 `MechaPlayer/Firing/`——它是订阅事件、自带状态的控制器，
不是被组合根按固定节奏调用的工具，将来还要升级成与移动状态机平行的 `MechaFiringStateMachine`）：

```text
|   |   |   |   |-- Data/                   # Mecha*Data, States/, Firing/, ScriptableObject/MechaSO
|   |   |   |   |-- Firing/                 # MechaFiringController（将来是 MechaFiringStateMachine）
|   |   |   |   `-- Utilities/              # Input, Motion, Velocity, Colliders, Effects, Debug
```

- [ ] **Step 4: Commit**

```bash
git add AGENTS.md
git commit -m "文档：登记 Fire 输入与开火层约定"
```

---

## Task 9: Play 验收

**Files:** 无（手测）

- [ ] **Step 1: 跑动中开火**

进入 Play，按住 W 跑动，点鼠标左键。
Expected: 上身播 `shoot_s1_start`，腿部继续跑动动画，不中断。

- [ ] **Step 2: 飞行中开火**

按 Space 起飞，保持飞行中按左键。
Expected: 开火正常，飞行循环不受影响。

- [ ] **Step 3: 降落中开火**

从高处落下时按左键。
Expected: 开火正常。

- [ ] **Step 4: Dash 与停步被拦**

跑动中按 Throttle 进 Dash，立刻按左键。
Expected: 无开火反应。松开移动键进入停步，再按左键，同样无反应。

- [ ] **Step 5: 冷却生效**

快速连点左键 5 次。
Expected: 只有第一下开火，0.33 s 内其余无效。

---

## 自检

**Spec 覆盖：**

| Spec 条目 | 对应任务 |
|---|---|
| §4.1 控制器 | Task 4 |
| §4.2 数据类 + MechaSO | Task 2 |
| §4.3 门限（StateEntered 方案） | Task 4（`OnMovementStateEntered`） |
| §4.4 组合根接线 | Task 5 |
| §4.5 输入资产 | Task 1 |
| §5 动画 layer 1 + mask | Task 3、Task 4、Task 6 |
| §6 不做的事 | 全计划未涉及 |
| §7 验证 | Task 7、Task 9 |
| §8 待办文档 | Task 8 |