# 机娘开火上半身转向 实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 开火时把上半身转到「躯干侧向朝准星」，使左臂（发射手）指向摄像机准星，同时下半身与移动动画完全不变。

**Architecture:** `MechaFiringAim`（普通 C# 类）在 `Start` 时于模型子物体上运行时建一套 Animation Rigging（`RigBuilder` + `Rig` + 一个 `MultiAimConstraint` 约束 `Spine`），每帧把目标点写到摄像机前方、把约束权重直接跟随 Animancer 层权重。`MechaFiringStateMachine` 持有它并由 `MechaPlayer.Update` 驱动，**开火状态类零改动**。

**Tech Stack:** Unity 6000.5.3f1、C#、Animation Rigging 1.4.1（`manifest.json` 已含）、Animancer 8.2.2 Pro、NUnit EditMode

**状态：** 已由 `2026-10-25-mecha-firing-arm-ik.md` 接续实施（本文件的单约束方案已被「Spine 限幅 + 左臂 TwoBoneIK」取代，仅作设计沿革保留）。本文件经历三轮：2026-10-23 初稿 → 2026-10-24 第一版改写 → 2026-10-24 第二版改写（本版，设计定型）。

---

## 修订说明

### 第二轮（2026-10-24 晚）：设计定型

| 第一版改写 | 本版 | 原因 |
|---|---|---|
| `MechaFiringAim` 是 MonoBehaviour，挂 Player 根 | **普通 C# 类**，由 `MechaFiringStateMachine` 持有 | 机娘栈主流是普通类（`MechaThruster` / `MechaCurveSampler`）；MonoBehaviour 只是为了省事，还额外带来两个 Awake 顺序判空 |
| `Awake` 里建 Rig | **`Start` 预建**（`MechaPlayer.Start` → `FiringStateMachine.BuildAim()`） | 依赖全部就绪（零判空），且首发不付建图开销 |
| `LateUpdate` 写目标 + `MoveTowards` 插值权重 | **`Update` 写目标 + `constraint.weight = layer.Weight`** | 见决策 4、决策 8 |
| `AimBlendTime` 参数 + `SetAiming(bool)` | **全部删除** | 淡入淡出用 `Animation.FadeDuration`，一处配置 |
| `MechaFireShootingState.Enter/Exit` 开关权重 | **状态类零改动** | 权重跟随层权重，`Layer.Play` / `StartFade` 已经管好 |
| 先 `RigBuilder.Build()` 再绑 source | **先绑 source 再 `Build()`** | job 在 `Build()` 时创建；`MultiAimConstraintData.IsValid()` 要求 source 非空，顺序反了约束会被静默丢弃 |
| `ConstrainedBone` 序列化在组件字段 | **运行时 `Animator.GetBoneTransform(HumanBodyBones.Spine)` 取骨** | 见下方「本轮主动改动」 |
| 瞄准参数放组件字段 / 独立 `MechaFiringAimData` | **合进 `MechaFiringData`（SO）** | 两个字段都是纯值（枚举 + Vector2），SO 装得下；实测三角色 Spine 局部 −X 与左臂残差 −3.6° / −12.4° / −14.3° 同号同量级 ⇒ `X_NEG` 三者通用，共用一份 SO 安全 |
| 漏掉层权重的初始值 | 状态机构造里 `layer.Weight = 0f` | 删掉 `IdlingState.Enter` 的瞬切后，层默认权重是 1 ⇒ 启动时约束全开 |
| 场景要加组件、填引用 | **场景与预制件零改动** | 普通类 + 自动取骨 |

**本轮主动改动（讨论中未定过，执行前需确认）**：`ConstrainedBone` 不序列化，改运行时取骨。

- 模型是 Humanoid：`Assets/Model/Characters/Player/洁塔薇_泛用式_破晓/洁塔薇_泛用式_破晓.fbx.meta` 里 `animationType: 3` ⇒ `Animator.GetBoneTransform(HumanBodyBones.Spine)` 可用；
- 若把 Spine 存进 `MechaPlayer` 的序列化字段，`CharacterModelSwitcher` 换模型后该引用会指向已销毁的 Transform，切换工具就得从 2 条跨边界引用扩到 3 条 —— 与「运行时建 Rig 让切换工具零改动」的初衷冲突；
- 代价：骨固定为 Spine。但「转向作用在 Spine」本身就是设计意图，换模型时 Humanoid 映射保证同名语义。
- 补强（2026-10-24 追加）：`BuildRig` 除 `isHuman` 外再查 `avatar.isValid`（`isHuman` 只表示 Animation Type 是 Humanoid，必填骨未映射时 `isValid` 为 false 而 `isHuman` 仍为 true）；测试从「只查场景里的机娘」扩成参数化遍历三个角色预制件 —— 实测 `Y Bot` 的 Spine 骨名是 `mixamorig:Spine`，**按名字找会失败**，只有走 Avatar 映射表才跨模型通用。
- 补强（2026-10-24 追加）：瞄准参数不再独立成 `MechaFiringAimData`，直接进 `MechaFiringData`（`MechaSO`）。`ConstrainedBone` 改运行时取骨后，剩下的 `AimAxis` / `TwistLimits` 都是纯值，没有「共享 SO 够不到场景引用」的问题；合并后 `MechaPlayer` 少一个字段，测试也能查真实资产值而不是 `new` 出来的默认值。

### 第一轮（2026-10-24 早）：初稿 8 处错误

| 初稿 | 实测结论 | 处置 |
|---|---|---|
| 症状＝「动画资产自带左向偏差」 | **资产没有偏差**：裸播 `shoot_s1_attack` t=0 时左手指世界 yaw **6.7°**（正前） | 认知修正 |
| 病根在躯干/手臂朝向 | 病根是 `MechaUpperBody.mask` 的 `Root=False` **把剪辑里的 Hips 转身丢掉了**：Hips 停在 idle 0°（裸播是 96.7°），左手指因此变成 **−104.4°** | 认知修正 |
| Aim Axis = Forward（躯干正面朝目标） | 这条剪辑手臂垂直于躯干，正面朝目标 ⇒ 手臂指侧面。t=0 残差：Forward 116.8° vs **Left(−X) 17.7°** | **改为 X_NEG** |
| 需要在 MechaPlayer 根加 RigBuilder | `RigBuilder` 带 `[RequireComponent(typeof(Animator))]`（`RigBuilder.cs:11`），根上无 Animator（Animator 在模型子物体） | 改挂模型子物体 |
| Rig Layers「+」自动创建子物体 | 只执行 `layers.Add(new RigLayer(null))`（`RigBuilderEditor.cs:24-27`），不建子物体 | 改为代码建 |
| 场景手工搭 Rig | 与 `CharacterModelSwitcher` 冲突：换模型时模型子树整块销毁，每个角色预制件都要各搭一套 | **改为运行时建** |
| `AimTarget` 放 Rig 子物体下 | 约束 source 用场景句柄绑定，目标跟着角色转 ⇒ 瞄准方向恒为角色局部固定方向 | 改挂 Player 根 |
| Task 3 断言 `MechaSO` 非空 | 空断言，等于没测 | 改为断言 Rig 结构与场景配置 |
| 背景引用 `shoot_s1_start`（0-10 帧） | 已改为独立资产 `shoot_s1_attack.anim`（0.5 s，`isHumanMotion=True`） | 更新 |

**被否决的方案（记录以免重犯）：**

| 方案 | 否决理由（实测） |
|---|---|
| 躯干 MultiAim + 右臂 TwoBoneIK | 不需要：单约束残差已 3~18°。且实测遮罩后朝前的是**左臂**，右臂是另一侧 |
| 给 Spine/上臂/前臂/手腕各挂一个 MultiAim | 四根骨全挂才把枪口压到 4.2°，但上臂/前臂各偏 88.9°/86.5°、腕弯 90.7°，手臂被拧成几截。MultiAim 是逐骨朝向约束，不是解算链 |
| 换剪辑（`shoot_s14_*` / `shoot_s11_start`） | 那些剪辑手臂天然朝前（≤6°），确实只需转躯干；但会连带换掉整条开火动画表现，本阶段不换 |
| 遮罩打开 `Root` 保住 Hips 转身 | Root 含 Hips，打开会让层 1 覆盖髋部旋转 ⇒ 双腿跟着转 90°，移动动画被破坏 |
| 开火状态机下移为移动状态机的子状态机 | 下移并不消除「开火要看移动状态」这条依赖，只省组合根一行；而反转门限（移动进 Dash/Stop 前问开火）等于把规则从「Dash/Stop 时不能开火」改成「开火时不能 Dash/Stop」，是玩法改动不是重构 |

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

改成运行时由代码建：场景与预制件零改动，切换工具零改动。已实测可行（`Build()` 返回 true、约束 `IsValid()` 为 true）。

### 2. Aim Axis 取躯干左侧（X_NEG），可配

轴向依赖模型骨架朝向，不同角色模型可能不同，因此做成 `MechaFiringData` 上的序列化字段（默认 `X_NEG`），不写死在构造里。

放进共享 `MechaSO` 的前提是实测过三个角色的骨架朝向一致：对 `Y Bot` / `七实_无装甲` / `洁塔薇_泛用式_破晓` 采样 `shoot_s1_attack` t=0，比较 Spine 局部 −X 与左臂方向的水平夹角，残差分别是 **−14.3° / −12.4° / −3.6°**（同号、同量级，模型间差约 11°）。`AimAxis` 是 6 值枚举、每档 90°，本来也无法逐模型微调；真要为某个模型补差，给它单独一份 `MechaSO` 即可（`CharacterModelSwitcherEntry.Data` 已支持按条目指定）。

### 3. 目标点挂 Player 根，不挂 Rig 下

约束的 source 用 `ReadOnlyTransformHandle.Bind`（场景句柄，`WeightedTransformArrayBinder.cs:23`）绑定，每帧从场景 Transform 读位置。目标若是 Rig 子物体，会跟着角色转 ⇒ 瞄准方向变成角色局部固定方向。挂 `Player` 根（与 `CameraLookAt` 同级），由代码每帧写世界坐标。

### 4. 权重直接跟随 Animancer 层权重，不自己插值

`constraint.weight = layer.Weight`。`Weight` 是 `AnimancerNode` 的公开读写属性（`AnimancerNode.cs:331`），`AnimancerLayer` 继承它；层 1 的淡入由 `ShootingState.Enter` 的 `Layer.Play(..., FadeDuration, FromStart)` 完成、淡出由 `ShootingState.Exit` 的 `Layer.StartFade(0f, FadeDuration)` 完成。

好处：约束与动画层**严格同步**，不会出现「约束还在转但动画已回移动姿势」的错位；淡入淡出时长只有一处配置（`Animation.FadeDuration`），不需要 `AimBlendTime`；开火状态类零改动。

代价：仍需每帧把 `layer.Weight` 搬到 `constraint.weight`（Animancer 管层权重，管不到约束权重），所以需要一个每帧通道 —— 由决策 7 提供。

### 5. 腰部扭转要限幅

剪辑原本把 90° 放在 Hips；现在改成只转 Spine，等于**腰部扭 90°**，解剖上偏大。用 `MultiAimConstraintData.limits` 限幅（默认 ±135°），防止目标跑到身后时拧成麻花。

> 2026-10-24 晚修正：原定 ±90°。Play 实测遮罩 `Root=False` 剥掉 Hips 转身后，基础姿势的 Spine 局部 −X 要转约 90° 才能对准正前方，±90 正好卡在边界、相机一偏就 clamp（yaw45 残差 53°、yaw90 残差 82°）。用户定 **±135**：正前与偏 45° 内可对准，超过 45° 开始限幅。
>
> 2026-10-24 晚再修正：`worldUpType` 从 `SceneUp` 改为 `None`。up 修正的旋转发生在限幅**之外**，实测把 135° 限幅放大到 ~160°（yaw90），用户看到「仍然能转到 180°」。关闭后实测 applied 转角严格 ≤135°（yaw0/45/90/135 = 88.6 / 135.0 / 135.0 / 133.1），正前 aimErr 仍 0°；代价是被限幅的极端角度下脊柱会走最短弧、带一点侧倾（观感待 Play 确认）。

### 6. 遮罩不动

`MechaUpperBody.mask` 保持 `Root=False`。打开 Root 会连带旋转双腿，破坏移动动画。转向由约束在 Spine 上补回来，正是「只转上半身」。

### 7. 普通类 + 状态机持有 + Start 预建

`MechaFiringAim` 是普通 C# 类，与 `MechaThruster` / `MechaCurveSampler` 同构（「状态机用到的 Unity 侧资源由组合根构造、子系统取用」）：

- 由 `MechaFiringStateMachine` 持有 —— 归属开火子系统，状态通过 `StateMachine.FiringAim` 取用，不必绕 `MechaPlayer`；
- 由 `MechaPlayer.Start` 调用 `FiringStateMachine.BuildAim()` 预建 —— 此时 `ResolveDependencies()` 早已跑完，`Animancer` / `MainCameraTransform` 必然非空，**两个 Awake 顺序判空全部消失**；同时首发不付建图开销。

普通类没有生命周期，所以每帧 tick 必须有人转发：落在 `MechaFireState.Update()` 这个基类钩子上，两个开火状态都继承同一份实现（淡出期间当前状态是 `IdlingState`，照样 tick）。共享的 `StateMachine.Update()` **不动** —— 移动状态机已经是「基类钩子 + 子类 `base.Update()`」的形态，开火这条照抄即可，两条状态机保持对称。代价是一条纪律：状态重写 `Update()` 时必须调 `base.Update()`。

### 8. 用 Update 通道，不用 LateUpdate

约束在**动画更新阶段**求值：`RigBuilder.Update()` 只调 `SyncLayers()`（`RigBuilder.cs:91-97`），真正求值靠 `Build()` 建的图 —— `AnimationPlayableOutput.Create(graph, ..., animator)` + `graph.Play()`（`RigBuilderUtils.cs:91-97`），output 绑在 Animator 上 ⇒ 由 Animator 的动画更新驱动，即**所有 `Update()` 之后、`LateUpdate()` 之前**。

相机由 `CinemachineBrain.LateUpdate()`（`CinemachineBrain.cs:399-403`）定稿，2.x 的 `UpdateMethod` 没有 Update 档。按「渲染帧上的目标 vs 渲染帧上的相机」比较（frame N）：

| 写在哪 | 目标取自 | 约束读到 | 渲染帧上的误差 |
|---|---|---|---|
| `Update` | 相机 N−1 | 同帧（动画更新 N） | **1 帧** |
| `LateUpdate` 且排在 Brain 之后 | 相机 N | 动画更新 N+1 | **1 帧** |
| `LateUpdate` 但排在 Brain 之前（顺序未钉死） | 相机 N−1 | 动画更新 N+1 | **2 帧** |

⇒ `Update` 与「LateUpdate + 钉死顺序」精度等价，但 **`Update` 不需要任何执行顺序保证**（动画更新永远在 `Update` 之后），也不耦合 Cinemachine。故选 `Update`，`[DefaultExecutionOrder]` 不需要。

### 9. 开火状态机保持平级，不下移

`MechaFireIdlingState.OnFireStarted` 目前读 `MovementStateMachine.CurrentState` 拦 Dash / 停步（`MechaFireIdlingState.cs:22`），即「Dash/Stop 时不能开火」。若把开火状态机下移为移动状态机的子状态机：

- 依赖不会消失，只是从「子窥父」变成「父推子」；
- 若为消除依赖而反转门限（移动进 Dash/Stop 前问开火），规则就变成「开火时不能 Dash/Stop」—— 优先级相反，是玩法改动。

下移的唯一收益是组合根少一行，代价是改共享基类 + 改 AGENTS.md 两处 + 依赖形式变绕。**不下移。**

---

## 文件结构

| 文件 | 动作 | 职责 |
|---|---|---|
| `Assets/Scrips/Characters/MechaPlayer/Data/States/Firing/MechaFiringData.cs` | 改 | 加 `AimDistance` / `AimAxis` / `TwistLimits` |
| `Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs` | 新建 | 建 Rig、写目标点、权重跟随层 |
| `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/MechaFiringStateMachine.cs` | 改 | 持有 `FiringAim`、`BuildAim()`、构造里层权重归零 |
| `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireState.cs` | 改 | `Update()` 里 tick 瞄准（两个状态继承） |
| `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireIdlingState.cs` | 改 | 删 `Layer.StartFade(0f, 0f)` |
| `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs` | 改 | `Start` 建、`Update` tick |
| `Assets/Tests/Editor/MechaFiringTests.cs` | 改 | 加 2 个用例（模型用例参数化覆盖 3 个角色预制件） |

**场景与预制件零改动**（不需要加组件、不需要填任何引用）。

---

## Task 1: 数据参数

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/States/Firing/MechaFiringData.cs`

- [x] **Step 1: 加三个瞄准参数**

在 `UpperBodyMask` 之后追加（`MultiAimConstraintData` 需要 `using UnityEngine.Animations.Rigging;`）：

```csharp
[field: Tooltip("无锁定时的瞄准点距摄像机的米数。")]
[field: SerializeField]
public float AimDistance { get; private set; } = 10f;

[field: Tooltip("对准轴：应选与发射手臂同侧的躯干侧向。")]
[field: SerializeField]
public MultiAimConstraintData.Axis AimAxis { get; private set; } = MultiAimConstraintData.Axis.X_NEG;

[field: Tooltip("腰部扭转限幅（度），防止目标跑到身后时拧成麻花。")]
[field: SerializeField]
public Vector2 TwistLimits { get; private set; } = new Vector2(-135f, 135f);
```

- [x] **Step 2: 刷新并编译**

Run（MCP）: `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`
Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: `0 Error(s)`

---

## Task 2: MechaFiringAim 普通类

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs`

- [x] **Step 1: 建类**

```csharp
using System;
using Animancer;
using UnityEngine;
using UnityEngine.Animations.Rigging;

public class MechaFiringAim
{
    private readonly MechaPlayer mecha;
    private readonly AnimancerLayer layer;
    private readonly Transform aimTarget;
    private readonly MultiAimConstraint constraint;

    public MechaFiringAim(MechaPlayer mecha, AnimancerLayer layer)
    {
        this.mecha = mecha;
        this.layer = layer;

        // 目标是世界空间里的点，挂 Rig 下会跟着角色转，瞄准方向就退化成角色局部固定方向。
        GameObject aimTargetObject = new GameObject("AimTarget");
        aimTargetObject.transform.SetParent(mecha.transform, false);
        aimTarget = aimTargetObject.transform;

        constraint = BuildRig(mecha.Animancer.Animator);
    }

    // 每帧把目标点推到摄像机前方，并让约束权重跟随开火层权重。
    public void Update()
    {
        Transform cameraTransform = mecha.MainCameraTransform;
        aimTarget.position = cameraTransform.position + cameraTransform.forward * mecha.Data.FiringData.AimDistance;

        constraint.weight = layer.Weight;
    }

    private MultiAimConstraint BuildRig(Animator animator)
    {
        Transform spine = ResolveSpine(animator);
        Rig rig = CreateRig(animator);
        MultiAimConstraint aimConstraint = CreateConstraint(rig, spine);

        BuildGraph(animator, rig);
        return aimConstraint;
    }

    // 模型是 Humanoid，按人形骨骼取骨，换模型后自动指向新骨架的 Spine。
    private static Transform ResolveSpine(Animator animator)
    {
        if (!animator.isHuman || !animator.avatar.isValid)
        {
            throw new InvalidOperationException("机娘模型的 Avatar 不是有效的 Humanoid，无法按骨骼名取 Spine。");
        }

        Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        if (spine == null)
        {
            throw new InvalidOperationException("模型没有映射 " + nameof(HumanBodyBones.Spine) + "，瞄准无处施力。");
        }

        return spine;
    }

    // RigBuilder 要求同物体有 Animator，而 Animator 在模型子物体上。
    private static Rig CreateRig(Animator animator)
    {
        GameObject rigObject = new GameObject("UpperBodyAim");
        rigObject.transform.SetParent(animator.transform, false);
        return rigObject.AddComponent<Rig>();
    }

    private MultiAimConstraint CreateConstraint(Rig rig, Transform spine)
    {
        GameObject holder = new GameObject("SpineAim");
        holder.transform.SetParent(rig.transform, false);
        MultiAimConstraint aimConstraint = holder.AddComponent<MultiAimConstraint>();

        MultiAimConstraintData aimData = aimConstraint.data;
        aimData.constrainedObject = spine;
        aimData.aimAxis = mecha.Data.FiringData.AimAxis;
        // up 修正会在限幅之外再叠加扭转，实测让 135° 限幅实际转到 ~160°，故关闭。
        aimData.worldUpType = MultiAimConstraintData.WorldUpType.None;
        aimData.limits = mecha.Data.FiringData.TwistLimits;

        WeightedTransformArray sources = new WeightedTransformArray(1);
        sources[0] = new WeightedTransform(aimTarget, 1f);
        aimData.sourceObjects = sources;

        aimConstraint.data = aimData;
        aimConstraint.weight = 0f;
        return aimConstraint;
    }

    // source 必须在建图前绑好：job 在 Build 时创建，IsValid 要求 source 非空，否则约束被静默丢弃。
    private static void BuildGraph(Animator animator, Rig rig)
    {
        RigBuilder builder = animator.gameObject.AddComponent<RigBuilder>();
        builder.layers.Add(new RigLayer(rig));

        if (!builder.Build())
        {
            throw new InvalidOperationException("瞄准 Rig 建图失败，检查 Animator 与 Rig 的层级关系。");
        }
    }
}
```

- [x] **Step 2: 刷新并编译**

Run（MCP）: `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`
Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: `0 Error(s)`，Console 无 error。新文件不进 `.csproj` 会报 CS0246 假失败，先刷新再构建。

---

## Task 3: 状态机接入

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/MechaFiringStateMachine.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireState.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing/State/MechaFireIdlingState.cs`

- [x] **Step 1: `MechaFiringStateMachine` 两处**

加 `using Animancer;`，然后加属性：

```csharp
public MechaFiringAim FiringAim { get; private set; }
```

构造里把层初始化抽成 `InitializeLayer()` 并调用：

```csharp
private void InitializeLayer()
{
    // 层不存在时索引器按需新建；GetLayer 只取不建，越界会直接抛。
    AnimancerLayer layer = MechaPlayer.Animancer.Layers[LayerIndex];
    layer.Mask = MechaPlayer.Data.FiringData.UpperBodyMask;

    // 约束权重跟随层权重，层必须先归零，否则启动时上半身就被转到准星。
    layer.Weight = 0f;
}
```

在类末尾加：

```csharp
// 由组合根在 Start 调用：依赖已就绪，且首发不付建图开销。
public void BuildAim()
{
    FiringAim = new MechaFiringAim(MechaPlayer, MechaPlayer.Animancer.Layers[LayerIndex]);
}
```

- [x] **Step 2: `MechaFireState.Update` 里 tick 瞄准**

把基类那个空钩子填上：

```csharp
// 每帧让约束权重跟随开火层权重。
public virtual void Update()
{
    StateMachine.FiringAim.Update();
}
```

`IdlingState` / `ShootingState` 都不重写 `Update()`，直接继承。淡出期间当前状态是 `IdlingState`，继承的是同一份实现，所以淡出全程都在 tick。

**纪律**：将来哪个状态要重写 `Update()`，必须调 `base.Update()`，否则瞄准会静默停摆。

- [x] **Step 3: 删掉 `MechaFireIdlingState.Enter` 的瞬切**

删掉这一行：

```csharp
Layer.StartFade(0f, 0f);
```

原因：`ShootingState.Exit` 已经 `Layer.StartFade(0f, FadeDuration)` 做淡出，而 `ChangeState` 是 `Exit()` → `Enter()` 顺序，这句会把淡出覆盖成瞬切（现在它是死代码）。初始归零已挪到构造里。

- [x] **Step 4: 刷新并编译**

Run（MCP）: `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`
Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: `0 Error(s)`

---

## Task 4: 组合根接入

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs`

- [x] **Step 1: `Start` 预建**

```csharp
private void Start()
{
    FiringStateMachine.BuildAim();

    MovementStateMachine.ChangeState(MovementStateMachine.IdlingState);
    FiringStateMachine.ChangeState(FiringStateMachine.IdlingState);
}
```

- [x] **Step 2: `Update` 加一行 tick**

```csharp
private void Update()
{
    MovementStateMachine.HandleInput();
    MovementStateMachine.Update();
    FiringStateMachine.Update();
}
```

- [x] **Step 3: 刷新并编译**

Run（MCP）: `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`
Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Expected: `0 Error(s)`

---

## Task 5: 测试

**Files:**
- Modify: `Assets/Tests/Editor/MechaFiringTests.cs`

- [x] **Step 1: 断言瞄准参数配平**

```csharp
[Test]
public void AimParametersAreConfigured()
{
    MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
    Assert.That(mecha, Is.Not.Null);

    Assert.That(mecha.FiringData.AimDistance, Is.GreaterThan(1f), "瞄准距离太近会让躯干转角被放大，观感会抖。");
    Assert.That(
        mecha.FiringData.TwistLimits.x,
        Is.LessThan(mecha.FiringData.TwistLimits.y),
        "限幅下界必须小于上界。");
    Assert.That(
        mecha.FiringData.AimAxis,
        Is.EqualTo(MultiAimConstraintData.Axis.X_NEG),
        "Aim Axis 应取躯干左侧。");
}
```

- [x] **Step 2: 断言三个角色模型的 Avatar 都映射了 Spine**

```csharp
[TestCase("Assets/Prefabs/Characters/Players/Y Bot.prefab")]
[TestCase("Assets/Prefabs/Characters/Players/七实_无装甲.prefab")]
[TestCase("Assets/Prefabs/Characters/Players/洁塔薇_泛用式_破晓.prefab")]
public void CharacterModelIsHumanoidWithSpine(string prefabPath)
{
    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
    Assert.That(prefab, Is.Not.Null, "找不到角色预制件：" + prefabPath);

    Animator animator = prefab.GetComponentInChildren<Animator>(true);
    Assert.That(animator, Is.Not.Null, "预制件上没有 Animator。");
    Assert.That(animator.avatar, Is.Not.Null, "Animator 没有指定 Avatar。");
    Assert.That(animator.avatar.isHuman, Is.True, "Avatar 不是 Humanoid。");
    Assert.That(animator.avatar.isValid, Is.True, "Avatar 无效，必填骨没有映射全。");

    bool spineMapped = false;
    foreach (HumanBone bone in animator.avatar.humanDescription.human)
    {
        if (bone.humanName == "Spine" && !string.IsNullOrEmpty(bone.boneName))
        {
            spineMapped = true;
            break;
        }
    }

    Assert.That(spineMapped, Is.True, "Avatar 没有映射 Spine，瞄准无处施力。");
}
```

查的是 Avatar 映射表而不是 GameObject 名字 —— `Y Bot` 的 Spine 骨名是 `mixamorig:Spine`，按名字找会失败。

- [x] **Step 3: 跑测试**

先 `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`，再 `run_tests(mode="EditMode")`，读 `%LOCALAPPDATA%\..\LocalLow\DefaultCompany\ARPG demo\TestResults.xml`。

Expected: `MechaFiringTests` 6 个用例全过（原 2 + 新增 1 + 模型参数化 3）；`MechaArchitectureTests` 6 个仍全过。基线已有的 3 个失败（`ForwardPlusToonShaderTests` 1 个 + `Unity6MigrationBehaviorTests` 2 个）不算回归。

---

## Task 6: Play 验收（必须做，数值判据）

- [ ] **Step 1: 静止开火，量左臂指向**

进 Play，不移动，点左键。在开火瞬间读左手指方向与摄像机前方的水平夹角。

Expected: **< 20°**（静态残差实测 17.7°；若明显更大说明 AimAxis 选错，换 `X` / `Z` 再试）。

- [ ] **Step 2: 量躯干与准星的关系**

读 `Spine.forward` 与摄像机前方夹角。

Expected: **≈90°**（躯干是侧向对目标的，不是正面）。若 ≈0°，说明轴向仍取成了 Forward。

- [ ] **Step 3: 下半身不受影响**

跑动中开火，观察腿部动画。

Expected: 腿部照常跑，只有上半身转。若双腿跟着转，说明 Rig 作用到了 Hips 或遮罩被改动。

- [ ] **Step 4: 淡入淡出跟随 Animancer 层**

观察开火开始与结束的上半身过渡，并在结束后读 `constraint.weight` 与 `layer.Weight`。

Expected: 开火时平滑转过去（时长 = `Animation.FadeDuration`）；打完后层权重与约束权重都回到 **0**，上半身回移动姿势。若结束时是硬切，说明 `IdlingState.Enter` 的瞬切没删干净；若结束后权重停在中间值，说明 tick 通道没接上。

- [ ] **Step 5: 目标跑到身后时限幅生效**

把相机转到角色背后再开火。

Expected: 腰部扭转被 `TwistLimits` 限住，不出现拧成麻花。

- [ ] **Step 6: 换模型后仍工作**

用 Tools → Characters → Character Model Switcher 换一个 Humanoid 模型，再开火。

Expected: 仍能瞄准（骨按 Humanoid 映射自动取，Rig 在运行时重建）。若轴向不对，说明新模型骨架朝向与现有三个差得远 —— 给该模型单独一份 `MechaSO`（`CharacterModelSwitcherEntry.Data` 按条目指定），而不是改共用那份的 `AimAxis`。

- [ ] **Step 7: 连续开火不残留**

快速连点左键数次，然后停手。

Expected: 每次都能重新淡入；停手后权重归零，上半身无残留偏转。

---

## Task 7: 文档与提交

- [ ] **Step 1: AGENTS.md 登记**

在 `### Mecha Character` 段加：

```markdown
- Firing aim turns the **upper body only**: `MechaFiringAim` (a plain class owned by
  `MechaFiringStateMachine`, built from `MechaPlayer.Start`) creates a runtime
  Animation Rigging rig (`RigBuilder` + `Rig` + one `MultiAimConstraint` on the
  Humanoid-mapped `Spine`) because `RigBuilder` requires an `Animator` on its own
  GameObject and the mecha's Animator lives on the model child — building it at
  runtime keeps the model-swap tool unchanged, and taking the bone from the avatar
  keeps the swap from leaving a dangling reference. The aim axis is the **torso
  side** (`X_NEG`), not forward: the firing clip is authored as "hips turned ~90°,
  arm perpendicular to torso", and `MechaUpperBody.mask` (`Root=False`) strips that
  hip turn, so the constraint re-adds it on the spine. The constraint weight simply
  follows `AnimancerLayer.Weight`, so the firing states do not touch it at all.
```

- [ ] **Step 2: 提交**

```bash
git add Assets/Scrips/Characters/MechaPlayer/Utilities/Firing \
        Assets/Scrips/Characters/MechaPlayer/Data/States/Firing \
        Assets/Scrips/Characters/MechaPlayer/StateMachine/Firing \
        Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs \
        Assets/Tests/Editor/MechaFiringTests.cs \
        AGENTS.md \
        docs/superpowers/plans/2026-10-23-mecha-firing-ik-aim.md
git commit -F <仓库外临时文件>
```

`git add` 不要带 `.csproj`；中文 message 写仓库外临时文件再 `git commit -F`。

---

## 不做的事

- **不做手臂 IK**（TwoBoneIK / 手部 MultiAim）：单约束残差已 3~18°，不需要
- **不换开火剪辑**：本阶段仍用 `shoot_s1_attack`
- **不改 `MechaUpperBody.mask`**：`Root` 必须保持关闭，否则双腿跟着转
- **不改 `CharacterModelSwitcher`**：运行时建 Rig + 自动取骨使其零改动
- **不下移开火状态机**：见决策 9
- **不加 `AimBlendTime`**：淡入淡出时长复用 `Animation.FadeDuration`
- **不修 `WeaponAttacking` 挂点**：它挂在 `Right wrist`，但这条剪辑的发射手是**左臂**（裸播左手 yaw 6.7° / 右手 80.4°）。属既有遗留，等真挂枪时一起处理
- **不做逐模型 axis 微调**：`AimAxis` 是 6 值枚举（每档 90°），实测三角色残差同号同量级；某模型真要补差就给单独一份 `MechaSO`，不改代码
- **不做锁定敌人**：`AimTarget` 先只跟摄像机，接口留在这里

---

## 自检

| 风险 | 判据 / 应对 |
|---|---|
| Aim Axis 选错 | Task 6 Step 1 的 <20° 与 Step 2 的 ≈90° 判据；不对就轮换 `X` / `X_NEG` / `Z` |
| 腰部扭 90° 观感怪 | `TwistLimits` 限幅；若仍怪，考虑把剪辑的 Hips 转身烘到 Spine（改资产，另开任务） |
| 约束静默不生效 | `MultiAimConstraintData.IsValid()` 要求 constrainedObject 与 source 都非空，否则约束被 `RigUtils.GetConstraints` 丢掉、整条链不建图**且不报错**。Task 2 已把「绑 source」排在 `Build()` 之前，并对 `Build()` 返回值抛异常 |
| 层权重初始值 | 删掉 `IdlingState.Enter` 的瞬切后，层默认权重是 1 ⇒ 必须在状态机构造里归零，否则启动时上半身就被转到准星。Task 6 Step 4 覆盖 |
| 目标点被动画覆盖 | `AimTarget` 挂 Player 根（非动画层级），约束用场景句柄读取（`WeightedTransformArrayBinder.cs:23`） |
| Aim Axis 跨模型共用 | 实测三角色 Spine 局部 −X 与左臂残差 −3.6° / −12.4° / −14.3°（同号同量级）⇒ 共用一份 SO 的 `X_NEG` 成立；换到轴系差异大的模型由 Task 6 Step 6 暴露，届时给该模型单独一份 `MechaSO` |
| 换模型后骨引用悬空 | 不序列化 Transform，按 Humanoid 映射运行时取骨；Task 5 Step 2 参数化覆盖三个角色预制件（`Y Bot` 骨名 `mixamorig:Spine`，按名查找会失败），Task 6 Step 6 再做 Play 验 |
| `RigBuilder` 预览场景求值不可靠 | 轴向结论来自 `SampleAnimation` 推算，**运行时行为必须 Task 6 Play 验**，不能只看 EditMode |
| 执行顺序 | 用 `Update` 通道，不依赖 `CinemachineBrain` 的执行顺序（决策 8）；因此不需要 `[DefaultExecutionOrder]` |
