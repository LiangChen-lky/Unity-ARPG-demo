# 机娘开火上半身转向 实现计划（修订版）

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 开火时把上半身转到「躯干侧向朝准星」，使左臂（发射手）指向摄像机准星，同时下半身与移动动画完全不变。

**Architecture:** 在模型子物体上运行时建一套 Animation Rigging（`RigBuilder` + `Rig` + 一个 `MultiAimConstraint` 约束 `Spine`），由 `MechaFiringAim` 组件持有并在 `LateUpdate` 维护目标点；`MechaFireShootingState.Enter/Exit` 只开关权重。

**Tech Stack:** Unity 6000.5.3f1、C#、Animation Rigging 1.4.1（`manifest.json` 已含）、Animancer 8.2.2 Pro、NUnit EditMode

**状态：** 待用户确认后执行；本文件由 2026-10-23 初稿改写而来，初稿的 8 处判断错误与实测对照见下节。

---

## 修订说明（2026-10-24）

本计划替换 2026-10-23 初稿。初稿的核心判断被实测推翻，逐条对照：

| 初稿 | 实测结论 | 处置 |
|---|---|---|
| 症状＝「动画资产自带左向偏差」 | **资产没有偏差**：裸播 `shoot_s1_attack` t=0 时左手指世界 yaw **6.7°**（正前） | 认知修正 |
| 病根在躯干/手臂朝向 | 病根是 `MechaUpperBody.mask` 的 `Root=False` **把剪辑里的 Hips 转身丢掉了**：Hips 停在 idle 0°（裸播是 96.7°），左手指因此变成 **−104.4°** | 认知修正 |
| Aim Axis = Forward（躯干正面朝目标） | 这条剪辑手臂垂直于躯干，正面朝目标 ⇒ 手臂指侧面。t=0 残差：Forward 116.8° vs **Left(−X) 17.7°** | **改为 X_NEG** |
| 需要在 MechaPlayer 根加 RigBuilder | `RigBuilder` 带 `[RequireComponent(typeof(Animator))]`（`RigBuilder.cs:11`），根上无 Animator（Animator 在模型子物体） | 改挂模型子物体 |
| Rig Layers「+」自动创建 `UpperBody` 子物体 | 只执行 `layers.Add(new RigLayer(null))`（`RigBuilderEditor.cs:24-27`），不建子物体 | 改为代码建 |
| 场景手工搭 Rig | 与 `CharacterModelSwitcher` 冲突：换模型时模型子树整块销毁，每个角色预制件都要各搭一套 | **改为运行时建** |
| `AimTarget` 放 Rig 子物体下 | 约束 source 用场景句柄绑定，目标跟着角色转 ⇒ 瞄准方向恒为角色局部固定方向 | 改挂 Player 根 |
| `AimTarget` 序列化进 `MechaPlayer` | 与既有先例不一致（`MainCameraTransform` 运行时解析 / `EffectRoot` 组件字段 + Awake 抛） | 移入 `MechaFiringAim` |
| Task 3 断言 `MechaSO` 非空 | 空断言，等于没测 | 改为断言 Rig 结构 |
| 背景引用 `shoot_s1_start`（0-10 帧） | 已改为独立资产 `shoot_s1_attack.anim`（0.5 s，`isHumanMotion=True`） | 更新 |

**被否决的方案（记录以免重犯）：**

| 方案 | 否决理由（实测） |
|---|---|
| 躯干 MultiAim + 右臂 TwoBoneIK | 不需要：单约束残差已 3~18°。且实测遮罩后朝前的是**左臂**，右臂是另一侧 |
| 给 Spine/上臂/前臂/手腕各挂一个 MultiAim | 四根骨全挂才把枪口压到 4.2°，但上臂/前臂各偏 88.9°/86.5°、腕弯 90.7°，手臂被拧成几截。MultiAim 是逐骨朝向约束，不是解算链 |
| 换剪辑（`shoot_s14_*` / `shoot_s11_start`） | 那些剪辑手臂天然朝前（≤6°），确实只需转躯干；但会连带换掉整条开火动画表现，本阶段不换 |
| 遮罩打开 `Root` 保住 Hips 转身 | Root 含 Hips，打开会让层 1 覆盖髋部旋转 ⇒ 双腿跟着转 90°，移动动画被破坏 |

---

## 背景：为什么会「朝左」

同一帧 `shoot_s1_attack` t=0，两组对照（真实 playable + 真实遮罩，非手搓）：

| 场景 | Hips 世界偏航 | 左前臂 yaw | 左手指 yaw |
|---|---|---|---|
| 裸播剪辑（无遮罩） | **96.7°** | 7.9° | **6.7°** |
| 当前实际（层 0 idle + 层 1 shoot + `MechaUpperBody.mask`） | **0.0°** | −89.8° | **−104.4°** |

这条剪辑的设计是「**腰转约 90°，手臂垂直于躯干，于是手臂落到正前方**」。遮罩的 `Root=False`（实测 13 位：Root=False、Body=True、双腿=False）把层 1 的 Hips 旋转丢弃，Hips 停在 idle 的 0°，于是只剩「手臂垂直躯干」⇒ 手臂指向角色左侧。

**所以修法不是「把手臂掰到前面」，而是「把躯干侧向转到目标方向」，让那 90° 的手臂自然落到目标上。**

四种 Aim Axis 在 t=0 的残差（用 `SampleAnimation` + 手动补偿 yaw 计算）：

| Aim Axis | 左上臂 | 左前臂 | 左手指 |
|---|---|---|---|
| Forward(+Z) | 109.9° | 102.2° | 116.8° |
| **Left(−X)** | **10.8°** | **3.1°** | **17.7°** |
| Right(+X) | 169.2° | 176.9° | 162.3° |
| Back(−Z) | 70.1° | 77.8° | 63.2° |

⇒ 选 **`Axis.X_NEG`**（Spine 局部 −X）。**一个约束足够，不需要手臂 IK。**

---

## 关键设计决策

### 1. 运行时建 Rig，不落场景/预制件

`RigBuilder` 必须与 `Animator` 同物体，而机娘的 Animator 在模型子物体 `洁塔薇_泛用式_破晓` 上。若把 Rig 手工搭进模型预制件：

- `CharacterModelSwitcherApplier` 的契约是「只动 Player 根下那一坨模型子树 + 重指 2 条跨边界引用（Animator / MechaSO）」，换模型时旧模型（连同 Rig）整块销毁；
- 每个角色预制件都要各自搭一套，切换工具契约要从 2 条引用扩到 3 条。

改成运行时由 `MechaFiringAim.Awake` 建：场景与预制件零改动，切换工具零改动。已实测可行（`Build()` 返回 true、约束 `IsValid()` 为 true）。

### 2. Aim Axis 取躯干左侧（X_NEG），可配

轴向依赖模型骨架朝向，不同角色模型可能不同，因此做成 `MechaFiringAim` 上的序列化字段（默认 `X_NEG`），不写死在构造里。

### 3. 目标点挂 Player 根，不挂 Rig 下

约束的 source 用 `ReadOnlyTransformHandle.Bind`（场景句柄，`WeightedTransformArrayBinder.cs:23`）绑定，每帧从场景 Transform 读位置。目标若是 Rig 子物体，会跟着角色转 ⇒ 瞄准方向变成角色局部固定方向。挂 `Player` 根（与 `CameraLookAt` 同级），由代码每帧写世界坐标。

### 4. 权重写一次即可，不必逐帧

`RigConstraint.m_Weight` 是普通序列化字段（`RigConstraint.cs:18-19`），SyncSceneToStream 作业每帧把它从场景拉到 stream（`RigSyncSceneToStreamJob.cs:202-206`）⇒ `Enter/Exit` 各写一次有效。要做平滑过渡才在 `LateUpdate` 里 lerp，本计划做平滑。

### 5. 腰部扭转要限幅

剪辑原本把 90° 放在 Hips；现在改成只转 Spine，等于**腰部扭 90°**，解剖上偏大。用 `MultiAimConstraintData.limits` 限幅（默认 ±90°），防止目标跑到身后时拧成麻花。

### 6. 遮罩不动

`MechaUpperBody.mask` 保持 `Root=False`。打开 Root 会连带旋转双腿，破坏移动动画。转向由约束在 Spine 上补回来，正是「只转上半身」。

---

## 文件结构

| 文件 | 动作 | 职责 |
|---|---|---|
| `Assets/Scrips/Characters/MechaPlayer/Data/Firing/MechaFiringData.cs` | 改 | 加 `AimBlendTime` / `AimDistance` |
| `Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs` | 新建 | 运行时建 Rig、维护目标点、淡入淡出权重 |
| `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireShootingState.cs` | 改 | `Enter` 开瞄准、`Exit` 关瞄准 |
| `Assets/Scenes/MechaSandbox.unity` | 改 | Player 根加 `MechaFiringAim` 组件 |
| `Assets/Tests/Editor/MechaFiringTests.cs` | 改 | 加 Rig 结构断言 |

---

## Task 1: 数据参数

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/Firing/MechaFiringData.cs`

- [ ] **Step 1: 加两个参数**

在 `UpperBodyMask` 之后追加：

```csharp
[field: Tooltip("瞄准权重淡入淡出的秒数。")]
[field: SerializeField]
public float AimBlendTime { get; private set; } = 0.08f;

[field: Tooltip("无锁定时的瞄准点距摄像机的米数。")]
[field: SerializeField]
public float AimDistance { get; private set; } = 10f;
```

- [ ] **Step 2: 刷新并编译**

Run（MCP）: `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`
Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: `0 Error(s)`

---

## Task 2: MechaFiringAim 组件

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs`

- [ ] **Step 1: 建组件骨架**

```csharp
using System;
using Animancer;
using UnityEngine;
using UnityEngine.Animations.Rigging;

[RequireComponent(typeof(MechaPlayer))]
public class MechaFiringAim : MonoBehaviour
{
    // 剪辑把转身放在 Hips，遮罩把 Hips 挡掉了；这里只转上半身补回来，轴向取躯干左侧。
    [field: Tooltip("被约束的骨骼：躯干。")]
    [field: SerializeField]
    public Transform ConstrainedBone { get; private set; }

    [field: Tooltip("对准轴：应选与发射手臂同侧的躯干侧向。")]
    [field: SerializeField]
    public MultiAimConstraintData.Axis AimAxis { get; private set; } = MultiAimConstraintData.Axis.X_NEG;

    [field: Tooltip("腰部扭转限幅（度），防止目标跑到身后时拧成麻花。")]
    [field: SerializeField]
    public Vector2 TwistLimits { get; private set; } = new Vector2(-90f, 90f);

    private MechaPlayer mecha;
    private MultiAimConstraint constraint;
    private Transform aimTarget;
    private float targetWeight;

    private void Awake()
    {
        mecha = GetComponent<MechaPlayer>();

        if (ConstrainedBone == null)
        {
            throw new InvalidOperationException(nameof(MechaFiringAim) + " 没有指定 " + nameof(ConstrainedBone) + "。");
        }

        // 不读 mecha.Animancer：它由 MechaPlayer.Awake 赋值，同物体两个 Awake 顺序不保证。
        AnimancerComponent animancer = GetComponent<AnimancerComponent>();
        if (animancer == null || animancer.Animator == null)
        {
            throw new InvalidOperationException(nameof(MechaFiringAim) + " 找不到 Animancer 或 Animator。");
        }

        BuildRig(animancer.Animator);
        CreateAimTarget();
    }

    private void LateUpdate()
    {
        if (constraint == null)
        {
            return;
        }

        UpdateAimTarget();

        float blend = mecha.Data.FiringData.AimBlendTime;
        float step = blend > 0f ? Time.deltaTime / blend : 1f;
        constraint.weight = Mathf.MoveTowards(constraint.weight, targetWeight, step);
    }

    public void SetAiming(bool aiming)
    {
        targetWeight = aiming ? 1f : 0f;
    }

    private void BuildRig(Animator animator)
    {
    }

    private void CreateAimTarget()
    {
    }

    private void UpdateAimTarget()
    {
    }
}
```

- [ ] **Step 2: 实现 BuildRig**

```csharp
private void BuildRig(Animator animator)
{
    // RigBuilder 要求同物体有 Animator，而 Animator 在模型子物体上。
    if (!ConstrainedBone.IsChildOf(animator.transform))
    {
        throw new InvalidOperationException(
            nameof(ConstrainedBone) + " 不在 Animator 层级下，约束会绑到错误的骨架上。");
    }

    GameObject rigObject = new GameObject("UpperBodyAim");
    rigObject.transform.SetParent(animator.transform, false);
    Rig rig = rigObject.AddComponent<Rig>();

    GameObject holder = new GameObject("SpineAim");
    holder.transform.SetParent(rigObject.transform, false);
    constraint = holder.AddComponent<MultiAimConstraint>();

    MultiAimConstraintData data = constraint.data;
    data.constrainedObject = ConstrainedBone;
    data.aimAxis = AimAxis;
    data.worldUpType = MultiAimConstraintData.WorldUpType.SceneUp;
    data.limits = TwistLimits;
    constraint.data = data;
    constraint.weight = 0f;

    RigBuilder builder = animator.gameObject.AddComponent<RigBuilder>();
    builder.layers.Add(new RigLayer(rig));
    builder.Build();
}
```

- [ ] **Step 3: 实现 CreateAimTarget / UpdateAimTarget**

```csharp
private void CreateAimTarget()
{
    // 挂 Player 根：挂 Rig 下会跟着角色转，瞄准方向就变成角色局部固定方向。
    aimTarget = new GameObject("AimTarget").transform;
    aimTarget.SetParent(transform, false);

    MultiAimConstraintData data = constraint.data;
    WeightedTransformArray sources = new WeightedTransformArray(1);
    sources[0] = new WeightedTransform(aimTarget, 1f);
    data.sourceObjects = sources;
    constraint.data = data;
}

private void UpdateAimTarget()
{
    // MainCameraTransform 由 MechaPlayer.Awake 解析，本组件可能更早，故延后到用时取。
    Transform cameraTransform = mecha.MainCameraTransform;
    if (cameraTransform == null)
    {
        return;
    }

    aimTarget.position = cameraTransform.position
        + cameraTransform.forward * mecha.Data.FiringData.AimDistance;
}
```

- [ ] **Step 4: 刷新并编译**

Run（MCP）: `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`
Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: `0 Error(s)`，Console 无 error

---

## Task 3: 开火状态接入

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireShootingState.cs`

- [ ] **Step 1: Enter 开瞄准**

在 `OnEnd` 绑定之后追加：

```csharp
        StateMachine.MechaPlayer.FiringAim.SetAiming(true);
```

- [ ] **Step 2: Exit 关瞄准**

在 `Layer.StartFade` 之后追加：

```csharp
        StateMachine.MechaPlayer.FiringAim.SetAiming(false);
```

- [ ] **Step 3: MechaPlayer 暴露组件**

```csharp
public MechaFiringAim FiringAim { get; private set; }
```

在 `ResolveDependencies` 里追加：

```csharp
        FiringAim = GetComponent<MechaFiringAim>();
```

- [ ] **Step 4: 刷新并编译**

Run（MCP）: `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`
Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: `0 Error(s)`

---

## Task 4: 场景配置

**Files:**
- Modify: `Assets/Scenes/MechaSandbox.unity`

- [ ] **Step 1: 加组件**

选中 `Player`（带 `MechaPlayer` 的那个）→ Add Component → `MechaFiringAim`。

- [ ] **Step 2: 填 ConstrainedBone**

把模型层级里的 `Spine` 拖进 `Constrained Bone`。

- [ ] **Step 3: 保存场景**

Expected: `MechaFiringAim` 序列化到场景，`ConstrainedBone` 非空。

---

## Task 5: 测试

**Files:**
- Modify: `Assets/Tests/Editor/MechaFiringTests.cs`

- [ ] **Step 1: 断言瞄准参数配平**

```csharp
[Test]
public void AimParametersAreConfigured()
{
    MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
    Assert.That(mecha, Is.Not.Null);

    Assert.That(mecha.FiringData.AimDistance, Is.GreaterThan(0f), "瞄准距离必须为正。");
    Assert.That(mecha.FiringData.AimBlendTime, Is.GreaterThanOrEqualTo(0f), "淡入淡出时间不能为负。");
}
```

- [ ] **Step 2: 断言场景里的瞄准组件已配好**

```csharp
[Test]
public void SceneHasFiringAimBoundToSpine()
{
    Scene scene = EditorSceneManager.OpenScene(MechaScenePath, OpenSceneMode.Additive);

    try
    {
        MechaFiringAim aim = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            aim = root.GetComponentInChildren<MechaFiringAim>(true);
            if (aim != null)
            {
                break;
            }
        }

        Assert.That(aim, Is.Not.Null, "场景里没有 MechaFiringAim。");
        Assert.That(aim.ConstrainedBone, Is.Not.Null, "ConstrainedBone 未指定，约束会绑空。");
        Assert.That(
            aim.ConstrainedBone.name,
            Is.EqualTo("Spine"),
            "转向应作用在 Spine 上，换骨会让手臂落点变化。");
    }
    finally
    {
        EditorSceneManager.CloseScene(scene, true);
    }
}
```

常量：

```csharp
private const string MechaScenePath = "Assets/Scenes/MechaSandbox.unity";
```

- [ ] **Step 3: 跑测试**

先 `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`，再 `run_tests(mode="EditMode")`，读 `%LOCALAPPDATA%\..\LocalLow\DefaultCompany\ARPG demo\TestResults.xml`。

Expected: `MechaFiringTests` 4 个用例全过；`MechaArchitectureTests` 6 个仍全过。基线已有的 3 个失败（`ForwardPlusToonShaderTests` 1 个 + `Unity6MigrationBehaviorTests` 2 个）不算回归。

---

## Task 6: Play 验收（必须做，数值判据）

- [ ] **Step 1: 静止开火，量左臂指向**

进 Play，不移动，点左键。在开火瞬间读：

```
左手指方向 vs 摄像机前方（水平夹角）
```

Expected: **< 20°**（静态残差实测 17.7°；若明显更大说明 AimAxis 选错，换 `X` / `Z` 再试）。

- [ ] **Step 2: 量躯干与准星的关系**

读 `Spine.forward` 与摄像机前方夹角。

Expected: **≈90°**（躯干是侧向对目标的，不是正面）。若 ≈0°，说明轴向仍取成了 Forward。

- [ ] **Step 3: 下半身不受影响**

跑动中开火，观察腿部动画。

Expected: 腿部照常跑，只有上半身转。若双腿跟着转，说明 Rig 作用到了 Hips 或遮罩被改动。

- [ ] **Step 4: 权重淡入淡出**

观察开火开始/结束的上半身过渡。

Expected: 平滑无跳变；结束后上半身回到移动姿势。

- [ ] **Step 5: 目标跑到身后时限幅生效**

把相机转到角色背后再开火。

Expected: 腰部扭转被 `TwistLimits` 限住，不出现拧成麻花。

- [ ] **Step 6: 换模型后仍工作**

用 Tools → Characters → Character Model Switcher 换一个模型，再开火。

Expected: 仍能瞄准（Rig 在运行时重建，不依赖预制件）。若轴向不对，说明新模型骨架朝向不同，需要调 `AimAxis`。

---

## Task 7: 文档与提交

- [ ] **Step 1: AGENTS.md 登记**

在 `### Mecha Character` 段加：

```markdown
- Firing aim turns the **upper body only**: `MechaFiringAim` builds a runtime
  Animation Rigging rig (`RigBuilder` + `Rig` + one `MultiAimConstraint` on `Spine`)
  because `RigBuilder` requires an `Animator` on its own GameObject and the mecha's
  Animator lives on the model child — building it at runtime keeps the model-swap tool
  unchanged. The aim axis is the **torso side** (`X_NEG`), not forward: the firing clip
  is authored as "hips turned ~90°, arm perpendicular to torso", and
  `MechaUpperBody.mask` (`Root=False`) strips that hip turn, so the constraint re-adds
  it on the spine. `MechaFireShootingState.Enter/Exit` only flips the weight.
```

- [ ] **Step 2: 提交**

```bash
git add Assets/Scrips/Characters/MechaPlayer/Utilities/Firing \
        Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing \
        Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing.meta \
        Assets/Scrips/Characters/MechaPlayer/Data/Firing/MechaFiringData.cs \
        Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs \
        Assets/ScriptableObjects/Characters/Mecha/Mecha.asset \
        Assets/Tests/Editor/MechaFiringTests.cs \
        Assets/Scenes/MechaSandbox.unity \
        docs/superpowers/plans/2026-10-23-mecha-firing-ik-aim.md
git commit -m "射击：上半身转向瞄准，运行时建 MultiAim 约束"
```

---

## 不做的事

- **不做手臂 IK**（TwoBoneIK / 手部 MultiAim）：单约束残差已 3~18°，不需要
- **不换开火剪辑**：本阶段仍用 `shoot_s1_attack`
- **不改 `MechaUpperBody.mask`**：`Root` 必须保持关闭，否则双腿跟着转
- **不改 `CharacterModelSwitcher`**：运行时建 Rig 使其零改动
- **不修 `WeaponAttacking` 挂点**：它挂在 `Right wrist`，但这条剪辑的发射手是**左臂**（裸播左手 yaw 6.7° / 右手 80.4°）。属既有遗留，等真挂枪时一起处理
- **不做锁定敌人**：`AimTarget` 先只跟摄像机，接口留在这里

---

## 自检

| 风险 | 判据 / 应对 |
|---|---|
| Aim Axis 选错 | Task 6 Step 1 的 <20° 判据；不对就轮换 `X`/`X_NEG`/`Z` |
| 腰部扭 90° 观感怪 | `TwistLimits` 限幅；若仍怪，考虑把剪辑的 Hips 转身烘到 Spine（改资产，另开任务） |
| 约束静默不生效 | `MultiAimConstraintData.IsValid()` 要求 constrainedObject 与 source 都非空，否则约束被 `RigUtils.GetConstraints` 丢掉、整条链不建图**且不报错**。Task 2 的两个构造步骤都在 Awake 里按序执行，任何一步抛异常都会暴露 |
| 目标点被动画覆盖 | `AimTarget` 挂 Player 根（非动画层级），约束用场景句柄读取（`WeightedTransformArrayBinder.cs:23`） |
| 组件 Awake 顺序 | `MechaFiringAim.Awake` 不读 `mecha.Animancer`（那是 `MechaPlayer.Awake` 赋的），改 `GetComponent<AnimancerComponent>()`；`MainCameraTransform` 延后到 `LateUpdate` 用时判空。先例：`MechaEffectController` 因此把接线放 `Start` |
| `RigBuilder` 预览场景求值不可靠 | 轴向结论来自 `SampleAnimation` 推算，**运行时行为必须 Task 6 Play 验**，不能只看 EditMode |
| 换模型后轴向变 | Task 6 Step 6 覆盖 |
