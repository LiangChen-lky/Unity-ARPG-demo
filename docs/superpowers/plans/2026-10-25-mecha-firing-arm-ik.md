# 机娘开火瞄准：Spine 限幅 + 左臂 IK 补全 实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 开火时准星在钳制角内由 Spine 约束直接瞄准；超出钳制角时腰部停在 ±135°，剩余角度由左臂 TwoBoneIK 补全，使左臂始终指向准星，且根节点不旋转、不换动画。

**Architecture:** 沿用 `MechaFiringAim`（普通类，`MechaPlayer.Start` 预建、`MechaFireState.Update` tick）在模型子物体上运行时建一套 Animation Rigging：同一个 `Rig` 里先放 Spine `MultiAimConstraint`（`AimAxis=X_NEG`、只约束 Y、`worldUpType=None`、`TwistLimits ±135`），再放左臂 `TwoBoneIKConstraint`（root/mid/tip = Humanoid `LeftUpperArm` / `LeftLowerArm` / `LeftHand`）。两个约束的 weight 都直接跟随 `AnimancerLayer.Weight`；不涉及 Movement、不涉及输入层、不改场景与预制件。

**Tech Stack:** Unity 6000.5.3f1、C#、Animation Rigging 1.4.1、Animancer 8.2.2 Pro、NUnit EditMode、MCP for Unity（refresh_unity / run_tests / execute_code）

**前置状态：** 当前工作区已有未提交的 Spine 单约束实现（Y-only + `worldUpType=None` + `TwistLimits ±135`）；本计划在其上追加左臂 IK。

---

## 关键决策

| 决策 | 取值 | 理由 |
|---|---|---|
| Spine 轴掩码 | 只约束 Y | 纯水平 yaw，避免最短弧在侧向目标上把躯干掰出侧倾 |
| worldUpType | None | up 修正在限幅之外再叠扭转（实测 135°→~160°），必须关闭 |
| 钳制角 | TwistLimits = (-90, 90) | 用户 Play 后定的值（先试 90）；超出部分交给左臂 IK |
| 钳制对象 | 腰部扭角 `appliedTwist`（相对剪辑姿态） | 钳「准星角」会让腰与准星差 90° 的站姿偏置把区间整体挪位，实测左右不对称 |
| 连续展开 | `unwrappedAimYaw += DeltaAngle(unwrappedAimYaw, aimYaw)`，再算扭角 | 直接对「准星角 + 90 = 180°」做 `DeltaAngle` 有 ±180 分支歧义，会随机拧反 |
| 约束自身限幅 | 放宽到 ±180 | 否则 MultiAim 会按「无符号 + 最短弧」二次截断，越界后翻边继续跟 |
| 左臂 IK 目标距离 | HandTargetDistance = 1（可调） | 目标太远会把手臂拉直；1 m 保留一点弯肘 |
| IK 目标点 | 肩 + 瞄准方向 × HandTargetDistance | 方向取自同一个瞄准点（相机前方 AimDistance），只有一处来源 |
| 肘部 hint | 肩 + 瞄准方向×0.3 + 世界下×0.6，每帧写 | 目标不在动画层级下，避免被 Rebind 重置；固定偏移保证肘朝下不反关节 |
| IK 参数 | targetPositionWeight=1、targetRotationWeight=0、hintWeight=1 | 只解位置；手部/枪口朝向本阶段不做 |
| IK 开关 | 一直开，权重跟 layer.Weight | 钳制内目标方向与脊柱 −X 一致，不打架；按条件开关会在边界跳变 |
| 约束顺序 | 先建 SpineAim 再建 LeftArmAim | Rig 按层级顺序求值，手臂 IK 必须解在扭好的躯干上 |
| 运行时默认值 | 全部显式写 | 运行时 AddComponent 不走编辑器 Reset()，TwoBoneIK 的权重/引用默认是零值（同 MultiAim 的轴掩码坑） |

**不做的事：** 不转根节点、不换动画、不改 Movement/输入层、不做手部朝向、不做八向瞄准移动、不删 AimAxis/TwistLimits/AimDistance。

---

## 文件结构

| 文件 | 动作 | 职责 |
|---|---|---|
| `Assets/Scrips/Characters/MechaPlayer/Data/States/Firing/MechaFiringData.cs` | 改 | 加 `HandTargetDistance` |
| `Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs` | 改 | 建双约束、每帧写目标/hint/权重 |
| `Assets/Tests/Editor/MechaFiringTests.cs` | 改 | 断言 `HandTargetDistance > 0` |
| `docs/superpowers/plans/2026-10-23-mecha-firing-ik-aim.md` | 改 | 状态行加一句「2026-10-25 起由本计划接续」 |

**场景与预制件零改动。**

---
## Task 1: 数据字段

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/States/Firing/MechaFiringData.cs`
- Test: `Assets/Tests/Editor/MechaFiringTests.cs`

- [x] **Step 1: 先写断言（会因字段不存在而编译失败）**

在 `MechaFiringTests.AimParametersAreConfigured` 末尾追加：

```csharp
Assert.That(mecha.FiringData.HandTargetDistance, Is.GreaterThan(0f), "手臂 IK 目标距离必须为正。");
```

- [x] **Step 2: 加字段**

追加在 `TwistLimits` 之后：

```csharp
[field: Tooltip("左臂 IK 目标距肩部的米数；越近越保留弯肘。")]
[field: SerializeField]
public float HandTargetDistance { get; private set; } = 1f;
```

- [x] **Step 3: 刷新并编译**

Run（MCP）: `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`
Run: `dotnet build Assembly-CSharp.csproj --no-restore`
Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: 两个程序集 `0 Error(s)`

## Task 2: MechaFiringAim 双约束

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs`

- [x] **Step 1: 整文件替换**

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
    private readonly Transform handTarget;
    private readonly Transform elbowHint;
    private MultiAimConstraint spineConstraint;
    private TwoBoneIKConstraint armConstraint;
    private Transform leftUpperArm;

    public MechaFiringAim(MechaPlayer mecha, AnimancerLayer layer)
    {
        this.mecha = mecha;
        this.layer = layer;

        // 目标是世界空间里的点，挂 Rig 下会跟着角色转，瞄准方向就退化成角色局部固定方向。
        aimTarget = CreateTarget("AimTarget");
        handTarget = CreateTarget("HandTarget");
        elbowHint = CreateTarget("ElbowHint");

        BuildRig(mecha.Animancer.Animator);
    }

    // 每帧把目标点推到摄像机前方，并让两个约束的权重跟随开火层权重。
    public void Update()
    {
        Transform cameraTransform = mecha.MainCameraTransform;
        Vector3 aimPoint = cameraTransform.position + cameraTransform.forward * mecha.Data.FiringData.AimDistance;
        aimTarget.position = aimPoint;

        // 手臂 IK 用短距离目标保留弯肘；方向仍取自同一个瞄准点。
        Vector3 aimDirection = (aimPoint - leftUpperArm.position).normalized;
        handTarget.position = leftUpperArm.position + aimDirection * mecha.Data.FiringData.HandTargetDistance;
        elbowHint.position = leftUpperArm.position + aimDirection * 0.3f + Vector3.down * 0.6f;

        float weight = layer.Weight;
        spineConstraint.weight = weight;
        armConstraint.weight = weight;
    }

    private Transform CreateTarget(string name)
    {
        GameObject targetObject = new GameObject(name);
        targetObject.transform.SetParent(mecha.transform, false);
        return targetObject.transform;
    }

    private void BuildRig(Animator animator)
    {
        if (!animator.isHuman || !animator.avatar.isValid)
        {
            throw new InvalidOperationException("机娘模型的 Avatar 不是有效的 Humanoid，无法按骨骼名取 Spine / 左臂。");
        }

        Transform spine = GetBone(animator, HumanBodyBones.Spine);
        leftUpperArm = GetBone(animator, HumanBodyBones.LeftUpperArm);
        Transform leftLowerArm = GetBone(animator, HumanBodyBones.LeftLowerArm);
        Transform leftHand = GetBone(animator, HumanBodyBones.LeftHand);

        GameObject rigObject = new GameObject("UpperBodyAim");
        rigObject.transform.SetParent(animator.transform, false);
        Rig rig = rigObject.AddComponent<Rig>();

        // 先建躯干约束再建手臂约束：Rig 按层级顺序求值，手臂 IK 必须解在扭好的躯干上。
        spineConstraint = CreateSpineConstraint(rig, spine);
        armConstraint = CreateArmConstraint(rig, leftUpperArm, leftLowerArm, leftHand);

        BuildGraph(animator, rig);
    }

    private static Transform GetBone(Animator animator, HumanBodyBones bone)
    {
        Transform transform = animator.GetBoneTransform(bone);
        if (transform == null)
        {
            throw new InvalidOperationException("模型没有映射 " + bone + "，瞄准无处施力。");
        }

        return transform;
    }

    private MultiAimConstraint CreateSpineConstraint(Rig rig, Transform spine)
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

        // 运行时 AddComponent 不走编辑器的 Reset()，轴掩码与 upAxis 都是结构体默认值（全 false / X），必须显式写。
        // 只约束 Y：躯干绕竖直轴转，避免最短弧在侧向目标上把身体掰歪。
        aimData.constrainedXAxis = false;
        aimData.constrainedYAxis = true;
        aimData.constrainedZAxis = false;
        aimData.upAxis = MultiAimConstraintData.Axis.Y;

        WeightedTransformArray sources = new WeightedTransformArray(1);
        sources[0] = new WeightedTransform(aimTarget, 1f);
        aimData.sourceObjects = sources;

        aimConstraint.data = aimData;
        aimConstraint.weight = 0f;
        return aimConstraint;
    }

    // 腰部钳制到限幅后，剩余角度由左臂 IK 补全。
    private TwoBoneIKConstraint CreateArmConstraint(Rig rig, Transform upperArm, Transform lowerArm, Transform hand)
    {
        GameObject holder = new GameObject("LeftArmAim");
        holder.transform.SetParent(rig.transform, false);
        TwoBoneIKConstraint arm = holder.AddComponent<TwoBoneIKConstraint>();

        // 运行时 AddComponent 不走 Reset()，权重与目标都是默认零值，必须显式写。
        TwoBoneIKConstraintData armData = arm.data;
        armData.root = upperArm;
        armData.mid = lowerArm;
        armData.tip = hand;
        armData.target = handTarget;
        armData.hint = elbowHint;
        armData.targetPositionWeight = 1f;
        armData.targetRotationWeight = 0f;
        armData.hintWeight = 1f;

        arm.data = armData;
        arm.weight = 0f;
        return arm;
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
Run: `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
Expected: 两个程序集 `0 Error(s)`，Console 无 error。
## Task 3: Play 数值验收

**判据（开火中、冻结 `Time.timeScale = 0` 采样）：**

| 项 | 期望 |
|---|---|
| 左臂方向 vs 相机前方（准星 0/45/90/135/180） | **≤ 20°** |
| Spine 局部 euler.y（腰部扭转） | **≤ 135°** |
| 根节点 yaw | 开火前后不变（Movement 未参与） |
| 停火后两个约束 weight | 回到 0，上半身回移动姿势 |
| Console | 无 error |

- [x] **Step 1: 进 Play，量 5 个方向的左臂指向**

用 `execute_code` 反射读 `MechaFiringAim` 的 `aimTarget` / `handTarget` / 两个 constraint，比较 `(LeftHand - LeftUpperArm)` 与 `camera.forward` 的夹角。相机方向用一个挂 Player 根的 dummy 覆盖 `MainCameraTransform`，绕 Y 转 0/45/90/135/180 分别采样；每次先 `Application.runInBackground = true` 再等 200 ms。

- [x] **Step 2: 量腰部扭转与根节点**

读 `Spine.localEulerAngles.y` 与 `Rigidbody.rotation.eulerAngles.y`，确认腰部 ≤135°、根节点不变。

- [x] **Step 3: 停火后归零**

等剪辑播完回到 Idling，读两个 `constraint.weight` 与 `layer.Weight`，应都为 0。

## Task 4: 文档

**Files:**
- Modify: `docs/superpowers/plans/2026-10-23-mecha-firing-ik-aim.md`（状态行加一句指向本计划）
- Modify: `AGENTS.md`（`### Mecha Character` 的 Firing 段补一句：Spine 限幅 + 左臂 TwoBoneIK 补全、权重跟层）

- [x] **Step 1: 写文档**（内容见上）

## Task 5: 提交（需用户单独授权）

- [x] **Step 1: 等用户明确说「提交」后再执行**

```bash
git add Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs \
        Assets/Scrips/Characters/MechaPlayer/Data/States/Firing/MechaFiringData.cs \
        Assets/Tests/Editor/MechaFiringTests.cs \
        AGENTS.md docs/superpowers/plans/2026-10-25-mecha-firing-arm-ik.md
git commit -F <仓库外临时文件>
```

---

## 实施记录（2026-10-25 完成）

- **最终形态**：`AimAxis` 保持 `X_NEG`（侧身站姿）；`MechaFiringAim.Update` 每帧用「连续展开的准星角 + 90°」算腰部目标扭角，`Clamp` 到 `TwistLimits`（当前 ±90），再把钳制后的方向写成 Spine 的虚拟目标；左臂 `TwoBoneIK` 始终瞄准真实准星方向补残差。
- **不开火**（`layer.Weight <= 0`）时提前返回，并清零 `appliedTwist` / `unwrappedAimYaw`。
- **实测**（冻结采样，准星 0→180）：命令扭角 90/120/90… 到界后脊柱四元数逐位相同（不再跟转、不翻边）；左臂 vs 准星残差约 12°。
- **已知限制**：开火剪辑是侧身站姿，腰扭与准星角天然差约 90°，所以「腰 ±90」对应的准星区间偏左；TwoBoneIK 无关节限位，瞄准接近垂直时 hint 退化、肘部可能翻转；右臂随躯干一起摆（躯干转动的必然结果）。

## 自检

| 风险 | 判据 / 应对 |
|---|---|
| 手臂 IK 目标太远导致手臂完全拉直 | `HandTargetDistance` 调到 0.6~1.0 观察肘部弯曲 |
| 肘部翻转 / 反关节 | hint 固定在肩下方；仍翻则把 hint 偏移改到角色后方 |
| 肩部蒙皮拉伸 | Play 看极端角度；必要时把 `targetPositionWeight` 降到 0.8 |
| 约束顺序错（IK 解在未扭躯干上） | 先建 SpineAim 再建 LeftArmAim；Play 看侧向目标是否两段都生效 |
| 运行时默认值零 | TwoBoneIK 的 root/mid/tip/target/hint/weights 全部显式写 |
| 换模型骨名不同 | 全部走 `GetBoneTransform(HumanBodyBones.*)`；`avatar.isValid` 校验 |
| 权重不同步 | 两个 `constraint.weight` 都在同一个 tick 里跟 `layer.Weight` |
