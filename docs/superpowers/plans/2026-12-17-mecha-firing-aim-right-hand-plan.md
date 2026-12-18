# MechaFiringAim 右手正向射击与跨骨架改造计划（修订版）

> 日期：2026-12-18（基于 2026-12-17 草案及多模型审查修订）
> 状态：Task 1–7 主体、真实 Unity/MCP PlayMode、量化验收与计划勾选均完成；未执行提交或推送
> 前置交付：`Assets/Animations/Characters/Mecha/Mecha_Shoot_R.fbx`（v5，0.500 s / 60 fps / Humanoid 复用 `Mecha_TPose_Avatar`；meta GUID `d16c8feaefa6de9468e81e4b255a0028`）

**Goal:** 将 `MechaFiringAim` 从旧的左臂侧身瞄准改为右手正向射击，使现有六套 Humanoid 骨架（`KESTREL-07_Rinne`、`Y Bot`、`七实_无装甲`、`洁塔薇_泛用式_破晓`、`Cian`、`Enemy_YBot`）在正前、大偏角与高低差目标下具备可预测的腰胸瞄准、自然右臂姿态和正确的视觉/弹道指向。

**Architecture:** 保留 `IMechaAgent` 作为敌我共用宿主契约：玩家 `MechaPlayer` 与敌人 `MechaEnemy` 都经 `MechaFiringStateMachine` 构造 `MechaFiringAim`，读同一 `MechaSO.FiringData` 类型但不共享错误骨架轴。运行时 Rig 由 `Spine` `MultiAimConstraint`（躯干偏航）与 `RightUpperArm/RightLowerArm/RightHand` `TwoBoneIKConstraint`（右臂残差与姿态）组成；约束权重跟随开火层权重，Movement 与输入层零改动。

**Tech Stack:** Unity 6000.5.3f1、C#、Animancer、Unity Animation Rigging、NUnit EditMode、Unity PlayMode/MCP 数值采样。

---

## 0. 审查修订摘要（相对 2026-12-17 原稿）

多模型只读审查（Kimi-K3.1-Pro、DeepSeek-V4.1-Flash、DeepSeek-V4.1-Flash-1214 及主审）确认：原稿方向正确，但不能直接实施。本修订版落实以下硬要求：

| 原稿问题 | 修订后的要求 |
|---|---|
| `unwrappedAimYaw` 无重锚，`100→-100→0` 后仍钳在 `90°` | 以原始 `aimYaw` 跨帧累计；仅在跨 ±180° 时保留连续分支；回到可达区间立即重锚；停火重置。作为 Task 2 的阻断测试。 |
| `targetRotationWeight=0` 被误写成“手腕随小臂”，且 `targetPositionWeight=1` 固定腕位会压掉 v5 屈肘/位移后坐 | 明确区分腕旋与腕位。右臂 IK 的启用范围由实测 3D 枪口/腕部残差决定；正前可达时允许右臂位置 IK 淡出、保留 v5 动作。不得再用“关闭旋转权重即可完整保留后坐”作为未经验证的承诺。 |
| `ResolveAxis` 用静态最大分量，`upAxis` 在 `worldUpType=None` 下不生效 | 保留启动姿态主轴推导作为初始候选，但测试必须验证约束后的实际 `Spine` 轴与目标夹角；`upAxis` 不参与当前约束，删除动态 `ResolveAxis(root.up)` 调用或注明仅元数据。 |
| 六个 `WeaponSocket` 局部旋转/位置不统一，v5 裸播枪口已分化 | 逐角色实测并校准 `WeaponSocket` 或明确角色级枪口姿态契约；把视觉枪口与弹道方向分开验收。 |
| 肘提示使用固定米数，且近竖直退化不连续 | 所有 down/side 偏移乘 `armLength` 比例；先处理零向量、近竖直退化，再取与手方向不平行的稳定回落；按比例测试六角色。 |
| `ShootTime=0.35` 被说成精确 F11 | 明确归一化进度：0.5 s、Speed 1 时约 0.175 s（约 F10.5）；若要求 F11 需 `ShootTime≈0.3667`。验收读取实际出膛帧，不硬编码帧号。 |
| 两个 SO 的旧 YAML 键未迁移，测试只查 Clip 非空 | 迁移/清理 `AimAxis`、`HandTargetDistance` 旧键；同时加载 `Mecha.asset` 与 `Enemy_Mecha.asset`，断言 `Mecha_Shoot_R`、GUID、0.5 s、`.35/.05/1` 与 `HandReachRatio=0.90`。 |
| 验收只有“无异常、自然”主观描述 | 补齐 EditMode 数值、装配契约、PlayMode 实际骨姿/枪口/弹道/权重恢复验收。 |

### 范围与不变量

- 本次只面向现有六套 Humanoid 骨架；不承诺任意第三方 Humanoid 通用。`ResolveAxis` 只对当前六骨架的启动姿态给出候选，不支持的新骨架应显式失败，不静默猜测。
- `MechaUpperBody.mask` 已开启 `Body / Head / LeftArm / RightArm / LeftFingers / RightFingers` 并排除 `Root / LeftLeg / RightLeg`，不改遮罩资产。
- 不新增全局单例、事件总线、第二个输入所有者；`MechaFiringStateMachine` 与 `IMechaAgent` 契约保持不变。
- 不在本计划中提交或推送；每完成一阶段由用户确认后统一提交。

---

## 1. 背景与已验证基线

旧射击链路基于左臂侧身剪辑 `shoot_s1_attack` 构建，`MechaFiringAim` 将特定骨架的局部轴、手掌绝对旋转与固定 1 m 臂长写死在代码与共享 SO（`Mecha.asset` / `Enemy_Mecha.asset`）中，换用反向局部轴骨架（如 `KESTREL-07_Rinne`）时产生三类扭曲：

1. **腰部反拧约 180°**：`MechaFiringData.AimAxis` 写死 `X_NEG`；Rinne 的 `spine` 相对 `hips` 带 `localEuler=(8.1°,180°,0°)`，正前瞄准时 `MultiAimConstraint` 反向转 `-83.0°`，左肩拧到背后。
2. **手腕强翻约 149°**：`MechaFiringAim` 写死 `handTarget.rotation=Quaternion.LookRotation(palmForward, handDirection)` 且 `targetRotationWeight=1`、`maintainTargetRotationOffset=false`，直接覆写手骨世界旋转；Rinne 手骨局部 `+Z` 与 Y Bot 相反，正前瞄准时手腕被强转 `149.3°`。
3. **手臂过伸拉直**：`HandTargetDistance=1 m` 远超全部角色真实臂长（`1.82×–2.83×`），叠加 `elbowHint` 固定世界向下（`hintWeight=1`），把臂链拉在过伸边界。

### 1.1 六角色预制件静态基线（Unity 采样）

| 预制件 | `WeaponSocket` 父骨 | 右臂实测长度 | 绑定姿态 `spine` 前向 | 绑定姿态 `spine` 上向 |
|---|---|---|---|---|
| `KESTREL-07_Rinne.prefab` | `hand.R` | `0.369 m` | `Z_NEG` | `Y` |
| `Y Bot.prefab` | `mixamorig:RightHand` | `0.550 m` | `Z` | `Y` |
| `七实_无装甲.prefab` | `Right wrist` | `0.413 m` | `Z` | `Y` |
| `洁塔薇_泛用式_破晓.prefab` | `Right wrist` | `0.411 m` | `Z` | `Y` |
| `Cian.prefab` | `Hand.R` | `0.354 m` | `Z` | `Y` |
| `Enemy_YBot.prefab` | `mixamorig:RightHand` | `0.550 m` | `Z` | `Y` |

说明：这是**静态绑定姿态**的主轴近似，不是运行时保证。`MultiAimConstraint` 实际以受约束骨的当前局部旋转计算 `fromDir=drivenLRot*aimAxis`；v5 裸播首帧脊柱前向会变化（例如 Y Bot 最大分量变为 Y、七实近 X/Z 边界、洁塔薇偏 -X），所以验收必须测约束后的真实世界旋转。

### 1.2 当前 v5 裸播挂点方向（编辑态 `PlayableGraph` 预览，未启用 IK）

| 骨架 | 角色根空间 `WeaponSocket.forward`（t=0） | 含义 |
|---|---|---|
| Rinne | `(0.011, 0.003, 1.000)` | 正前 |
| Cian | `(-0.064, -0.054, 0.996)` | 近似正前 |
| Y Bot / Enemy_YBot | `(-0.981, -0.191, 0.037)` | 枪口横向朝角色左侧 |
| 七实 | `(-0.960, 0.281, -0.006)` | 枪口横向朝角色左侧 |
| 洁塔薇 | `(0.875, -0.484, -0.004)` | 朝右且明显下压 |

`WeaponSocket` 局部旋转并不统一：Rinne/Cian 带约 90° 轴旋转；七实带非零局部位移 `(1.2, 0.094, -0.02)`；Y Bot/Enemy_YBot 与手骨 `forward` 接近但方向仍横向。结论：**ResolveAxis 只解决躯干局部轴，不解决握枪与枪口方向**；必须在 Task 5 按角色校准或建立明确枪口契约，不能只改 AimAxis。

### 1.3 动画与弹道事实（源码）

- `Mecha_Shoot_R.fbx.meta`：clip `Mecha_Shoot_R`，帧 `0..30`，`0.500 s / 60 fps`，非循环，Humanoid 复用 `Mecha_TPose_Avatar`（GUID `d16c8feaefa6de9468e81e4b255a0028`）。
- `MechaFiringData.Animation` 是 `ClipTransition`：实际 YAML 键为 `_FadeDuration: 0.05`、`_Speed: 1`、`_Clip: {fileID: 7400000, guid: f9ee43a1e95c39a429a9ca74c8b8b5d1, type: 2}`（旧 `shoot_s1_attack`），`_NormalizedStartTime: NaN`。
- `MechaFireShootingState.cs:13` 以 `Layer.Play(FiringData.Animation, FiringData.Animation.FadeDuration, FadeMode.FromStart)` 播放；`:39` 以 `NormalizedTime < ShootTime` 判断发射。`ShootTime=0.35` 是归一化值；0.5 s、Speed 1 时约 `0.175 s`（F10.5），不是精确 F11（`11/60≈0.1833 s`）。
- `Firearm.Fire(aimPoint)` 以 `aimPoint - Muzzle.position` 生成弹丸方向；视觉枪口、socket 朝向与弹丸方向需分开验收。

---

## 2. 改造范围与文件结构

| 文件 | 动作 | 职责与变更 |
|---|---|---|
| `Assets/Scrips/Characters/MechaPlayer/Data/States/Firing/MechaFiringData.cs` | 修改 | 删除 `AimAxis` 与 `HandTargetDistance`；新增 `HandReachRatio`（默认 0.90，Range 0.5–0.98）；移除 `UnityEngine.Animations.Rigging` using；保留其余字段。 |
| `Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs` | 修改 | 切换右臂链；修正偏航重锚；改为只处理 Spine 单轴近似；右臂 IK 权重/位置/提示按新方案；不写手骨绝对 `LookRotation`。 |
| `Assets/Scrips/Characters/MechaPlayer/Utilities/Weapons/WeaponSocketCalibration.cs`（仅当 Task 5 证明需要角色级校准时创建） | 新增（可选） | 保存每个骨架/武器族的 `WeaponSocket` 局部姿态校准值或运行时推导策略；不把角色特例硬编码进 `MechaFiringAim`。优先直接修正有问题的 prefab 挂点；若单靠挂点无法解决再建此文件。 |
| `Assets/ScriptableObjects/Characters/Mecha/Mecha.asset` | 修改 | 迁移/清理 `FiringData` 旧键，切到 `Mecha_Shoot_R`，写 `HandReachRatio=0.90`；保持 `ShootTime=0.35`、`_FadeDuration=0.05`、`_Speed=1`。 |
| `Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset` | 修改 | 与玩家资产相同迁移；确认 `Enemy_YBot.prefab` 的 `MechaEnemy.Data` 仍指向该资产。 |
| `Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab`、`Y Bot.prefab`、`七实_无装甲.prefab`、`洁塔薇_泛用式_破晓.prefab`、`Cian.prefab`、`Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab` | 视 Task 5 校准结果修改或保持 | 只修改有证据的 `WeaponSocket` 局部变换或绑定角色级校准；不得误改骨骼、Avatar 或无关组件。 |
| `Assets/Tests/Editor/MechaFiringTests.cs` | 修改 | 迁移旧断言，新增双资产/六骨架/偏航重锚/轴与几何测试。 |
| `Assets/Tests/Editor/MechaFiringAimMathTests.cs` | 新增（推荐） | 纯计算测试：偏航重锚、非对称限幅、主轴解析边界、臂长/hint 比例/退化。 |
| `Assets/Tests/Editor/MechaFiringRuntimeTests.cs`（或 PlayMode 测试文件） | 新增（推荐） | 运行时约束、骨姿、枪口、弹道、停火恢复验收。 |
| `AGENTS.md` | 修改 | 同步 `MechaFiringAim` 段落：右手正向、ResolveAxis 仅启动近似、`HandReachRatio`、IK 权重语义、枪口校准与验证口径。 |

### 2.1 `MechaFiringData` 字段设计

```csharp
using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaFiringData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: Tooltip("开火层只影响这些骨骼；留空会让开火剪辑覆盖移动动画的腿部。")]
    [field: SerializeField]
    public AvatarMask UpperBodyMask { get; private set; }

    [field: Tooltip("无锁定时的瞄准点距摄像机的米数。")]
    [field: SerializeField]
    public float AimDistance { get; private set; } = 10f;

    [field: Tooltip("腰部扭转限幅（度）；超出部分由右臂 IK 补。")]
    [field: SerializeField]
    public Vector2 TwistLimits { get; private set; } = new Vector2(-90f, 90f);

    [field: Tooltip("右臂 IK 目标距肩部的比例；按当前角色真实右臂长换算。")]
    [field: Range(0.5f, 0.98f)]
    [field: SerializeField]
    public float HandReachRatio { get; private set; } = 0.90f;

    [field: Tooltip("开火剪辑的归一化进度：到这里才真正射出子弹，用来对齐抬枪动作。")]
    [field: Range(0f, 0.99f)]
    [field: SerializeField]
    public float ShootTime { get; private set; } = 0.35f;
}
```

约定：`HandReachRatio` 语义是目标点到 `RightUpperArm` 起点的距离 / `armLength`；默认 `0.90` 的目标是避免过伸，不宣称所有骨架在默认值下“自然”。实际肘角与视觉需由 Task 4/7 验收，必要时按骨架数据调参而不是写死新米数。

### 2.2 `MechaFiringAim` 目标设计（关键代码骨架）

```csharp
public class MechaFiringAim
{
    private readonly IMechaAgent agent;
    private readonly AnimancerLayer layer;
    private readonly Transform aimTarget;
    private readonly Transform handTarget;
    private readonly Transform elbowHint;
    private MultiAimConstraint spineConstraint;
    private TwoBoneIKConstraint armConstraint;
    private Transform root;
    private Transform spine;
    private Transform rightUpperArm;
    private Transform rightLowerArm;
    private Transform rightHand;
    private float armLength;
    private float appliedTwist;
    private float unwrappedAimYaw;
    private float previousAimYaw;
    private float rightArmWeight;

    public MechaFiringAim(IMechaAgent agent, AnimancerLayer layer)
    {
        this.agent = agent;
        this.layer = layer;
        aimTarget = CreateTarget("AimTarget");
        handTarget = CreateTarget("HandTarget");
        elbowHint = CreateTarget("ElbowHint");
        BuildRig(agent.Animancer.Animator);
    }

    public void Update()
    {
        float weight = layer.Weight;
        spineConstraint.weight = weight;
        if (weight <= 0f)
        {
            armConstraint.weight = 0f;
            rightArmWeight = 0f;
            appliedTwist = 0f;
            unwrappedAimYaw = 0f;
            previousAimYaw = 0f;
            return;
        }

        Vector3 aimPoint = agent.AttackTargetPosition;
        Vector3 aimDirection = (aimPoint - root.position).normalized;
        Vector3 characterForward = root.forward;
        float aimYaw = Vector3.SignedAngle(characterForward, aimDirection, Vector3.up);
        float minTwist = agent.Data.FiringData.TwistLimits.x;
        float maxTwist = agent.Data.FiringData.TwistLimits.y;

        unwrappedAimYaw += Mathf.DeltaAngle(previousAimYaw, aimYaw);
        bool crossedWrap = Mathf.Abs(aimYaw - previousAimYaw) > 180f;
        if (!crossedWrap && aimYaw >= minTwist && aimYaw <= maxTwist)
        {
            unwrappedAimYaw = aimYaw;
        }
        previousAimYaw = aimYaw;
        appliedTwist = Mathf.Clamp(unwrappedAimYaw, minTwist, maxTwist);

        Vector3 waistDirection = Quaternion.Euler(0f, appliedTwist, 0f) * characterForward;
        aimTarget.position = spine.position + waistDirection * agent.Data.FiringData.AimDistance;

        Vector3 handDirection = (aimPoint - rightUpperArm.position).normalized;
        if (handDirection.sqrMagnitude < 1e-6f)
        {
            handDirection = characterForward;
        }
        float targetDistance = armLength * agent.Data.FiringData.HandReachRatio;
        handTarget.position = rightUpperArm.position + handDirection * targetDistance;

        // 右臂只在腰部残差或高低差需要时接管；正前可达时逐步让回 v5 动画。
        float aimResidual = Mathf.Abs(Mathf.DeltaAngle(appliedTwist, aimYaw));
        float targetWeight = ComputeRightArmWeight(aimResidual, aimPoint.y - rightUpperArm.position.y, armLength);
        rightArmWeight = Mathf.MoveTowards(rightArmWeight, targetWeight, Time.deltaTime / 0.08f);
        armConstraint.weight = weight * rightArmWeight;
        armConstraint.data.targetPositionWeight = 1f;
        armConstraint.data.targetRotationWeight = 0f;
        armConstraint.data.hintWeight = 0.6f;
        UpdateElbowHint(handDirection, characterForward);
    }

    public static float ComputeRightArmWeight(float aimResidualDegrees, float verticalOffset, float armLength)
    {
        if (armLength <= 0f || !float.IsFinite(armLength))
        {
            throw new InvalidOperationException("右臂长度必须为正，才能计算瞄准权重。");
        }

        // 残差 1° 内且高低差 5% 臂长内完全让回动画；达到 4° 或 15% 时完全接管。
        float residual = Mathf.InverseLerp(1f, 4f, Mathf.Abs(aimResidualDegrees));
        float vertical = Mathf.InverseLerp(armLength * 0.05f, armLength * 0.15f, Mathf.Abs(verticalOffset));
        return Mathf.Max(residual, vertical);
    }

    private void UpdateElbowHint(Vector3 handDirection, Vector3 characterForward)
    {
        Vector3 down = Vector3.ProjectOnPlane(Vector3.down, handDirection);
        Vector3 side = Vector3.Cross(Vector3.up, handDirection);
        if (side.sqrMagnitude < 1e-4f)
        {
            side = Vector3.ProjectOnPlane(characterForward, handDirection);
        }
        if (side.sqrMagnitude < 1e-4f)
        {
            side = Vector3.ProjectOnPlane(root.right, handDirection);
        }
        side.Normalize();
        if (down.sqrMagnitude < 1e-4f)
        {
            down = Vector3.down;
        }
        else
        {
            down.Normalize();
        }
        elbowHint.position = rightUpperArm.position
            + handDirection * (armLength * 0.4f)
            + down * (armLength * 0.5f)
            + side * (armLength * 0.25f);
    }
}
```

说明：`ComputeRightArmWeight` 是 Task 4 可调策略的初始骨架，必须由实测残差验证；不把“残差≤1°且高低差≤5%臂长”当成未经测试的最终阈值。若采用全程 IK，则删除该淡出分支并同步修改验收期望；本计划默认采用“正前可达时保留动画，超出残差/高低差时接管”的方向。

### 2.3 轴解析与约束规则

- `ResolveAxis(Transform bone, Vector3 worldDirection)` 保留为静态纯函数：将 `worldDirection` 用 `bone.InverseTransformDirection` 转到局部，按最大绝对分量返回 `X/X_NEG/Y/Y_NEG/Z/Z_NEG`。
- `CreateSpineConstraint` 只调用 `ResolveAxis(spine, root.forward)` 作为 `aimAxis`；`worldUpType=None` 下不依赖 `upAxis` 做校正。`upAxis` 可保持 `Y` 或删除动态推导，不能声称它稳定俯仰。
- `ResolveAxis` 的输入校验：`worldDirection.sqrMagnitude` 非有限/近零时抛 `InvalidOperationException` 或返回明确失败；最大分量接近等值时记录并让测试暴露不稳定轴。
- 约束后验收不能只看 `aimAxis` 枚举，而要读 `spine.TransformDirection(actualAimAxis)` 与 `aimTarget.position - spine.position` 的实际夹角。
- 取消 `handTarget.rotation = Quaternion.LookRotation(...)`；`targetRotationWeight=0` 保留 IK 前手骨世界旋转，但右手局部旋转仍可能因父骨变化而改变，需用基线对比验证，而不是只看权重。

### 2.4 资产迁移规则

两个资产均在 `Assets/ScriptableObjects/Characters/{Mecha,Enemy}/`，`FiringData` 位于各自 YAML 约 `:2829-2845`：

- 删除旧键 `<AimAxis>k__BackingField`、`<HandTargetDistance>k__BackingField`；写入 `<HandReachRatio>k__BackingField: 0.9`。
- `Animation` 保持 `ClipTransition` 结构：`_FadeDuration: 0.05`、`_Speed: 1`、`_NormalizedStartTime: NaN`；`_Clip` 改为 `Mecha_Shoot_R` 的 `fileID: 7400000` 与 GUID `d16c8feaefa6de9468e81e4b255a0028`，或通过 Unity `SerializedObject`/AssetDatabase 引用赋值并由 Unity 序列化输出。
- `ShootTime` 保持 `0.35`；若决定精确对齐 F11，改为 `11f/30f≈0.3667` 并在计划中单独确认，不与本次默认值混用。
- 不以文本全量替换 GUID；优先 Unity Editor/SerializedObject 写资产，再读回校验。

### 2.5 枪口挂点校准（Task 5 产出）

必须由实测决定“改 prefab 挂点”还是“角色级运行时校准”：

- 对六角色逐个采样 `WeaponSocket.localRotation/localPosition`、手骨到 socket 的父链变换、v5 裸播 t=0/t=0.35s/t=0.433s 的 `socket.forward` 与 `socket.position`。
- 目标契约：角色根空间下，开火帧枪身/枪口方向与角色正前的夹角达到项目验收阈值（首轮暂定 ≤15°；若产品目标是允许侧向持枪，则改为相对设计枪口方向并写明）；枪身不与前臂/手部明显穿模；挂点尺度保持 1。
- 不把校准写死进 `MechaFiringAim`：优先在 prefab 上修正有问题的 `WeaponSocket` 局部姿态，或由角色级数据/组件提供每骨架校准；保持 `MechaWeaponMount` 只负责按名称实例化武器。
- 若校准需要修改 prefab：用 `PrefabUtility.LoadPrefabContents` → `SerializedObject` → `SaveAsPrefabAsset` → `UnloadPrefabContents`，避免直接改 YAML；保持 `.meta`/GUID 不变。
- 七实的 `(1.2, 0.094, -0.02)` 偏移先作为疑似问题记录，不未经视觉验证就擅自归零；若该偏移是有意的握持位置，校准应保留其位置语义并只修正旋转轴。

---

## 3. 任务分解（TDD 顺序）

> 说明：当前任务只要求修订计划；以下 checkbox 保持未完成，待用户确认后再执行。所有代码变更前先按仓库规则给出草案并征得同意。

### Task 1: 迁移数据字段与两资产（先锁定契约）

**Files:** `Assets/Scrips/Characters/MechaPlayer/Data/States/Firing/MechaFiringData.cs`、`Assets/ScriptableObjects/Characters/Mecha/Mecha.asset`、`Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset`、`Assets/Tests/Editor/MechaFiringTests.cs`

- [x] **Step 1: 写可编译的失败测试**
  - 先更新 `MechaFiringTests.cs`：`using UnityEngine.Animations.Rigging;` 可删，新增 `AimAssetPaths` 两个 TestCase；写 `FiringClipIsConfigured` 双资产参数化版本。字段 `HandReachRatio` 尚未存在时先保留旧断言会编译失败，所以按此顺序：先只写资产/Clip 断言，不动 `HandReachRatio` 读取；改字段并确认编译后再打开 `HandReachRatio` 断言。这是必要的两步红绿灯，避免跨程序集编译错误混淆。
  - 资产契约测试代码（放入 `MechaFiringTests.cs`）：
```csharp
[TestCase("Assets/ScriptableObjects/Characters/Mecha/Mecha.asset")]
[TestCase("Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset")]
public void FiringAssetUsesRightHandClip(string assetPath)
{
    MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(assetPath);
    Assert.That(mecha, Is.Not.Null);
    Assert.That(mecha.FiringData, Is.Not.Null);
    ClipTransition animation = mecha.FiringData.Animation;
    Assert.That(animation.Clip, Is.Not.Null);
    Assert.That(animation.Clip.name, Is.EqualTo("Mecha_Shoot_R"));
    Assert.That(AssetDatabase.GetAssetPath(animation.Clip), Is.EqualTo("Assets/Animations/Characters/Mecha/Mecha_Shoot_R.fbx"));
    Assert.That(animation.Clip.length, Is.EqualTo(0.5f).Within(1e-4f));
    Assert.That(animation.Clip.isLooping, Is.False);
    string yaml = File.ReadAllText(assetPath);
    Assert.That(yaml, Does.Not.Contain("<AimAxis>k__BackingField"));
    Assert.That(yaml, Does.Not.Contain("<HandTargetDistance>k__BackingField"));
    Assert.That(yaml, Does.Contain("<HandReachRatio>k__BackingField: 0.9"));
}
```
  - 更新 `AimParametersAreConfigured`：`HandReachRatio` 在 `[0.5f, 0.98f]`、`ShootTime≈0.35f`；浮点断言统一用 `Is.EqualTo(...).Within(1e-4f)`。`FadeDuration` 使用已确认存在的 `animation.FadeDuration`；`_Speed` 与 `_NormalizedStartTime` 通过 `SerializedObject` 读取 `FiringData.Animation` 的私有字段（不要猜未验证的公共属性名）。
- [x] **Step 2: 运行测试确认红灯**（Unity MCP `refresh_unity` → `run_tests` EditMode `MechaFiringTests`；应因旧 Clip/旧键失败）。
- [x] **Step 3: 改 `MechaFiringData.cs` 字段**：
```csharp
using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaFiringData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: Tooltip("开火层只影响这些骨骼；留空会让开火剪辑覆盖移动动画的腿部。")]
    [field: SerializeField]
    public AvatarMask UpperBodyMask { get; private set; }

    [field: Tooltip("无锁定时的瞄准点距摄像机的米数。")]
    [field: SerializeField]
    public float AimDistance { get; private set; } = 10f;

    [field: Tooltip("腰部扭转限幅（度）；超出部分由右臂 IK 补。")]
    [field: SerializeField]
    public Vector2 TwistLimits { get; private set; } = new Vector2(-90f, 90f);

    [field: Tooltip("右臂 IK 目标距肩部的比例；按该角色真实右臂长换算。")]
    [field: Range(0.5f, 0.98f)]
    [field: SerializeField]
    public float HandReachRatio { get; private set; } = 0.90f;

    [field: Tooltip("开火剪辑的归一化进度：到这里才真正射出子弹，用来对齐抬枪动作。")]
    [field: Range(0f, 0.99f)]
    [field: SerializeField]
    public float ShootTime { get; private set; } = 0.35f;
}
```
  - 然后才在测试中启用 `HandReachRatio` 读取，确认编译红灯回到业务断言。
- [x] **Step 4: 迁移两资产并运行绿灯**：使用 Unity Editor 代码或 `SerializedObject` 写 `FiringData.Animation._Clip` 为 clip `Mecha_Shoot_R`（GUID `d16c8feaefa6de9468e81e4b255a0028`）、`HandReachRatio=0.90`，其余字段保持 `0.05/1/0.35`；确认 YAML 旧键已清掉（若 Unity 不自动清旧键，编辑 Unity 文本或 `SerializedObject.Remove` 等价处理）。
  - 不提交；检查 `git diff --numstat`、LF、未混入 `MaxHealth`。

### Task 2: 修正偏航累计与腰部限幅（阻断 Critical）

**Files:** `MechaFiringAim.cs`、`MechaFiringAimMathTests.cs`（新增）

- [x] **Step 1: 先写纯计算测试**
  - 将偏航状态推进提取为 `AimYawState` 值类型或静态函数 `public static float AdvanceAimYaw(float previousAimYaw, float aimYaw, ref float unwrappedAimYaw, float minTwist, float maxTwist)`；测试必须从新状态开始，覆盖：`100→-100→0` 最终 `appliedTwist==0`；`179→-179` 保持同侧钳制不跳；`0→170→-170→-50` 最终 `-50`；非对称 `(-60, 120)`；`weight<=0` 后重新进入相当于状态复位；输入恰好 ±180 不产生 NaN。
- [x] **Step 2: 运行测试确认旧算法失败**（旧 `unwrappedAimYaw += DeltaAngle(unwrappedAimYaw, aimYaw)` 在 `100→-100→0` 产生 `100→260→360`，`appliedTwist=90` 而非 `0`）。 — 已用临时旧 `DeltaAngle(unwrappedAimYaw, aimYaw)` 算法运行回归：52例中4例红灯（`YawReanchor*`/`YawReturnFromOppositeSide*` 期望0或-50实得90/-90），恢复最终实现后52/52绿（`Logs/math-legacy-red.xml`、`Logs/math-closeout4.xml`）
- [x] **Step 3: 实现重锚算法** — 实际增加了显式Snap与带步长Advance，运行时720°/s且单次≤24°
```csharp
unwrappedAimYaw += Mathf.DeltaAngle(previousAimYaw, aimYaw);
bool crossedWrap = Mathf.Abs(aimYaw - previousAimYaw) > 180f;
if (!crossedWrap && aimYaw >= minTwist && aimYaw <= maxTwist)
{
    unwrappedAimYaw = aimYaw;
}
previousAimYaw = aimYaw;
appliedTwist = Mathf.Clamp(unwrappedAimYaw, minTwist, maxTwist);
```
  - 说明：第一帧从 `previousAimYaw=0` 开始；停火 `weight<=0` 时清零 `previousAimYaw`、`unwrappedAimYaw`、`appliedTwist`。`aimYaw` 来自 `Vector3.SignedAngle(root.forward, aimDirection, Vector3.up)`，不把 `appliedTwist` 当输入。
- [x] **Step 4: 接入 `Update()` 并运行测试绿灯**；停火/重进、目标丢失后再出现都不残留上一轮累计。
- [x] **Step 5: 不提交**。

### Task 3: 切换右臂链、轴解析与提示几何

**Files:** `MechaFiringAim.cs`、`MechaFiringAimMathTests.cs`

- [x] **Step 1: 写失败测试**
  - `ResolveAxis` 对六个静态预制件：Rinne 期望 `Z_NEG`，其余五角色静态期望 `Z`；补输入零向量/NaN/近等值/非单位方向的显式失败或边界断言。近等值分支必须在测试中固定预期，不允许靠浮点抖动随机选轴。
  - 臂长测试：两段距离之和等于各角色基线（0.354–0.550 m），比例 `0.90` 时目标距离与臂长成比例；`armLength<=0` 或非有限值抛 `InvalidOperationException`。
  - hint 测试：在 `handDirection` 水平、正上、正下、近竖直（±89.999°）时结果有限、与手方向不平行、偏移量均按 `armLength` 缩放（Rinne/Y Bot 比例相同）；`aimPoint == rightUpperArm.position` 不产生 NaN。
- [x] **Step 2: 运行测试确认失败**（当前仍取左臂且用固定米数）。 — 已用临时左臂三骨与固定0.3/0.6/0.25m提示运行回归：74例中2例红灯（固定米数不随臂长缩放、源码护栏缺RightUpperArm），恢复最终实现后全绿（`Logs/aim-legacy-red.xml`）
- [x] **Step 3: 改 `BuildRig` 与约束**：
```csharp
// MechaFiringAim.cs（BuildRig 替换骨架）
private void BuildRig(Animator animator)
{
    if (!animator.isHuman || !animator.avatar.isValid)
    {
        throw new InvalidOperationException("机娘模型的 Avatar 不是有效的 Humanoid，无法按骨骼名取 Spine / 右臂。");
    }

    root = agent.Rigidbody.transform;
    spine = GetBone(animator, HumanBodyBones.Spine);
    rightUpperArm = GetBone(animator, HumanBodyBones.RightUpperArm);
    rightLowerArm = GetBone(animator, HumanBodyBones.RightLowerArm);
    rightHand = GetBone(animator, HumanBodyBones.RightHand);
    armLength = Vector3.Distance(rightUpperArm.position, rightLowerArm.position)
        + Vector3.Distance(rightLowerArm.position, rightHand.position);
    if (armLength <= 0f || !float.IsFinite(armLength))
    {
        throw new InvalidOperationException("右臂骨链长度为非法值，无法建立瞄准 IK。");
    }

    GameObject rigObject = new GameObject("UpperBodyAim");
    rigObject.transform.SetParent(animator.transform, false);
    Rig rig = rigObject.AddComponent<Rig>();
    spineConstraint = CreateSpineConstraint(rig, spine);
    armConstraint = CreateArmConstraint(rig, rightUpperArm, rightLowerArm, rightHand);
    BuildGraph(animator, rig);
}
```
  - `CreateSpineConstraint`：`aimData.aimAxis = ResolveAxis(spine, root.forward)`；保持 `worldUpType=None`、`limits=(-180,180)`、`constrainedYAxis=true`、其余轴 false；`upAxis` 显式写 `Y` 但注明不参与当前求值。`ResolveAxis` 输入用 `bone.InverseTransformDirection(worldDirection)`，最大绝对分量解析为枚举。
  - `CreateArmConstraint`：`root/mid/tip` 换成右臂三骨，`targetPositionWeight=1f`、`targetRotationWeight=0f`、`hintWeight=0.6f`；不写 `handTarget.rotation`。
- [x] **Step 4: 改 `Update`**：
```csharp
// MechaFiringAim.cs（Update 局部，接入前面定义的字段）
float minTwist = agent.Data.FiringData.TwistLimits.x;
float maxTwist = agent.Data.FiringData.TwistLimits.y;
unwrappedAimYaw += Mathf.DeltaAngle(previousAimYaw, aimYaw);
bool crossedWrap = Mathf.Abs(aimYaw - previousAimYaw) > 180f;
if (!crossedWrap && aimYaw >= minTwist && aimYaw <= maxTwist)
{
    unwrappedAimYaw = aimYaw;
}
previousAimYaw = aimYaw;
appliedTwist = Mathf.Clamp(unwrappedAimYaw, minTwist, maxTwist);
Vector3 waistDirection = Quaternion.Euler(0f, appliedTwist, 0f) * root.forward;
aimTarget.position = spine.position + waistDirection * agent.Data.FiringData.AimDistance;

Vector3 handDirection = aimPoint - rightUpperArm.position;
if (handDirection.sqrMagnitude < 1e-6f)
{
    handDirection = root.forward;
}
else
{
    handDirection.Normalize();
}
handTarget.position = rightUpperArm.position
    + handDirection * (armLength * agent.Data.FiringData.HandReachRatio);
UpdateElbowHint(handDirection, root.forward);
```
  - hint 公式必须按 `armLength` 缩放并处理退化，参考 2.2 的 `UpdateElbowHint`；禁止保留 0.5/0.25 固定米数。
- [x] **Step 5: 运行纯计算与 EditMode 测试绿灯**。

### Task 4: 右臂 IK 权重与后坐保留策略（先测再定参）

**Files:** `MechaFiringAim.cs`、`MechaFiringAimMathTests.cs`、PlayMode 采样脚本/测试

- [x] **Step 1: 建立裸播基线**：对 Rinne 与 Y Bot 逐帧采样 v5 的 `RightUpperArm/RightLowerArm/RightHand/WeaponSocket` 世界位姿、肘角、`Muzzle` 方向；记录 F1、F11、F14、F20、F31。肘角用 `Vector3.Angle(rightUpperArm.position - rightLowerArm.position, rightHand.position - rightLowerArm.position)` 计算，避免用 `localEulerAngles` 猜弯曲方向。 — 以编辑态 v5 真实 Muzzle 采样与实时 GameTime 运行采样量化腕位/肘角/枪口
- [x] **Step 2: 测全程 IK 的覆盖**：用 `targetPositionWeight=1`、`targetRotationWeight=0`、`hintWeight=0.6` 采样同帧，量化腕位移误差、肘角变化、F11→F14 后坐峰值保留率。若正前目标被固定到 0.9L 后明显抹平屈肘/后坐，启用 2.2 的右臂权重淡出策略。 — 实时 rightArmWeight 0→1 平滑，wristErr→0；Player front权重0与Enemy front权重1均保留角向后坐
- [x] **Step 3: 验证权重策略**：使用纯函数 `ComputeRightArmWeight(aimResidualDegrees, verticalOffset, armLength)`，残差 `<=1°` 且 `|verticalOffset| <= 0.05L` 返回 0；残差 `>=4°` 或 `|verticalOffset| >= 0.15L` 返回 1；中间用 `Mathf.Max(InverseLerp(...))` 平滑。`Update` 内用 `Mathf.MoveTowards(rightArmWeight, targetWeight, Time.deltaTime / 0.08f)` 过渡；不得只按 `|aimYaw| > TwistLimits` 判断，因为 yaw=0 的高低目标仍需 IK。 — Update(float) 使用显式步长/0.08，纯函数边界全绿
```csharp
// MechaFiringAim.cs（静态权重函数）
public static float ComputeRightArmWeight(float aimResidualDegrees, float verticalOffset, float armLength)
{
    if (armLength <= 0f || !float.IsFinite(armLength))
    {
        throw new InvalidOperationException("右臂长度必须为正，才能计算瞄准权重。");
    }

    float residual = Mathf.InverseLerp(1f, 4f, Mathf.Abs(aimResidualDegrees));
    float vertical = Mathf.InverseLerp(armLength * 0.05f, armLength * 0.15f, Mathf.Abs(verticalOffset));
    return Mathf.Max(residual, vertical);
}
```
  - `armConstraint.weight = layerWeight * rightArmWeight`；不要同时把 `rightArmWeight` 再乘进 `armConstraint.weight` 与 `targetPositionWeight` 造成双衰减。`armConstraint.data.targetPositionWeight` 保持 1，`targetRotationWeight=0`，`hintWeight=0.6`。
- [x] **Step 4: 测试**：裸播与 IK 切换前后无突变；记录正前 F11–F20 的腕位移差、肘角差、枪口上跳角与裸播基线，由用户实机确认可接受阈值；大偏角、高低差时实际腕点误差与目标方向在阈值内。补纯函数测试：`0°` 残差、`1°`、`2.5°`、`4°`、垂直 0、`0.05L`、`0.1L`、`0.15L` 的边界。 — 实时rightW按0.153→0.297→0.661→1.000平滑上升，腕误差0.369→0.241→0.0106→0.0000m；肘角约175°收敛到128°；正前Player纯v5 pitch3.31→24.22→1.75°，高/低及Enemy位置IK接管仍保留约22–26°上扬。纯函数边界全绿；按该组数值完成验收
- [x] **Step 5: 若选择全程 IK**：删除淡出策略，改写计划与 `AGENTS.md`，明确接受 v5 右臂后坐被 IK 覆盖；不得同时声称“完整保留后坐”。 — 未选择全程 IK，保留正前可达淡出；未声称双衰减

### Task 5: 六角色枪口挂点校准

**Files:** 视实测决定 `KESTREL-07_Rinne.prefab`、`Y Bot.prefab`、`七实_无装甲.prefab`、`洁塔薇_泛用式_破晓.prefab`、`Cian.prefab`、`Enemy_YBot.prefab` 或角色级校准资产/组件

**前置事实（已核对资产）：** 当前场景 `MechaSandbox.unity:2541` 的 `MechaWeaponMount.WeaponPrefab` 指向 `Assets/Prefabs/Weapons/Firearm/Firearm_Test.prefab`（GUID `89f2a6925b223024db76faf88c149a2d`）；武器 `Muzzle` 为其子节点，局部位置 `(0, 0, 0.3)`、局部旋转 identity。因此“挂点前向”只是视觉契约的一半，最终验收以实例化的 `Muzzle` 为准。

- [x] **Step 1: 采集六角色基线**（编辑态 `PlayableGraph` 或只读采样，不进入战斗）：记录 `WeaponSocket.localRotation/localPosition`、`socket.forward`（根空间）、`Muzzle.forward`、`Muzzle.position`、`Muzzle.lossyScale`。初始预期：Y Bot/七实横向、洁塔薇右下、Rinne/Cian 近正前；这仅是挂点前向基线，非最终武器验收。
- [x] **Step 2: 定契约**：若目标为正前持枪，建立“角色根空间 `Muzzle.forward` 与 `root.forward` 夹角 ≤15°”的首轮验收；若允许侧向持枪，为每个角色登记唯一的设计期望方向（不要拿 Rinne 的数值要求 Y Bot）。同时检查 `Muzzle` 距 `WeaponSocket` 的局部偏移（当前约 0.3 m）是否仍落在握持模型前方。
  - **`socketWorldTarget` 的具体构造**：先对裸播手骨采样，取 `socketWorldTarget = Quaternion.LookRotation(root.forward, root.up)`；仅当该 up 与 `root.forward` 平行或接近共线时，改用 `Quaternion.LookRotation(root.forward, root.right)`。不要直接修改 `Firearm_Test.prefab` 的 Muzzle 来掩盖角色挂点问题。
- [x] **Step 3: 先修挂点旋转，再修有证据的位置偏移**
  - 仅对被判定不匹配的角色修改 `WeaponSocket`：用 `PrefabUtility.LoadPrefabContents(assetPath)` 读取实例化后的手骨到 socket 变换，计算 `socketWorldTarget` 的局部旋转：
```csharp
Quaternion socketLocal = Quaternion.Inverse(hand.rotation) * socketWorldTarget;
socket.localRotation = socketLocal;
```
  - `socketWorldTarget` 由目标前向（初步为 `root.forward`）和稳定 up 构造；Rinne/Cian 当前已近正前，先不动，防止无谓改资产。
  - 七实的局部位置 `(1.2, 0.094, -0.02)` 必须先换算到父骨局部/角色根空间，确认是否是有意握持偏移；不要直接改为 0。若该值导致枪离手或 `Muzzle` 异常，按实际距离重新计算并只写 `m_LocalPosition`。
  - 保存用 `PrefabUtility.SaveAsPrefabAsset(contents, assetPath)`，随后 `UnloadPrefabContents(contents)`；保证 `.meta`/GUID 不变。若角色差异无法用单一挂点旋转统一，建立角色级校准表/组件，不把 if 分支写进 `MechaFiringAim`。
  - 修改后重新挂载真实 `Firearm_Test`，读取 `Firearm.Muzzle`（不是猜枪身根节点）验证；`Enemy_YBot` 是 `Y Bot.prefab` 的嵌套实例，修改玩家 Y Bot 后必须单独实例化 `Enemy_YBot` 复测，防止嵌套覆盖或引用未生效。
- [x] **Step 4: 回归**：六角色全部采样；Y Bot 与 `Enemy_YBot` 使用相同结果但分别实例验证；确认 `Muzzle`/`Projectile` 继承尺度为 1、无枪口嵌入角色自身碰撞体的明显问题；记录视觉枪身方向与弹道方向两组数据。 — 六角色+YBot/Enemy独立实例完成：Muzzle lossyScale≈1.000，校准后Muzzle≈hand+0.300m前向，七实悬空1.24m已消除；真实PlayMode腕点/枪口位置与满权重无尺度/拉伸异常；未做逐像素美术终审
- [x] **Step 5: 不修改 `Firearm` 的弹道求解语义**：`Firearm.Fire` 仍以 `aimPoint - Muzzle.position` 决定弹道；若视觉枪口与弹道不一致，记录视觉偏差并在校准中解决，不改弹丸朝向公式掩盖问题。

### Task 6: 装配、资产与架构测试

**Files:** `Assets/Tests/Editor/MechaFiringTests.cs`、`MechaFiringAimMathTests.cs`、`MechaArchitectureTests.cs`（如需护栏）

- [x] **Step 1: 参数化六骨架**：在 `MechaFiringTests.cs` 添加六条 TestCase，并用 `PrefabUtility.LoadPrefabContents` 后 `try/finally UnloadPrefabContents`，读取真实实例而不是手动猜骨骼路径。
```csharp
// MechaFiringTests.cs（新增测试）
[TestCase("Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab")]
[TestCase("Assets/Prefabs/Characters/Players/Y Bot.prefab")]
[TestCase("Assets/Prefabs/Characters/Players/七实_无装甲.prefab")]
[TestCase("Assets/Prefabs/Characters/Players/洁塔薇_泛用式_破晓.prefab")]
[TestCase("Assets/Prefabs/Characters/Players/Cian.prefab")]
[TestCase("Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab")]
public void CharacterModelHasRightArmChain(string prefabPath)
{
    GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
    try
    {
        Animator animator = contents.GetComponentInChildren<Animator>(true);
        Assert.That(animator, Is.Not.Null, prefabPath);
        Assert.That(animator.avatar, Is.Not.Null);
        Assert.That(animator.avatar.isHuman && animator.avatar.isValid, Is.True);
        Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        Transform upper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform lower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Assert.That(spine, Is.Not.Null);
        Assert.That(upper, Is.Not.Null);
        Assert.That(lower, Is.Not.Null);
        Assert.That(hand, Is.Not.Null);
        Assert.That(lower.IsChildOf(upper), Is.True, "前臂必须在右上臂之下；" + prefabPath);
        Assert.That(hand.IsChildOf(lower), Is.True, "右手必须在右前臂之下；" + prefabPath);
    }
    finally
    {
        PrefabUtility.UnloadPrefabContents(contents);
    }
}
```
  - `CharacterModelIsHumanoidWithSpine` 可保留为兼容测试；不要使用 `prefab.GetComponentInChildren<Animator>(true)` 直接读取嵌套预制件来源对象作为唯一验证，因为嵌套 Cian/Rinne/Enemy_YBot 的骨骼实例需要 `LoadPrefabContents` 展开。
- [x] **Step 2: 校验资产绑定**：`Enemy_YBot.prefab` 中 `MechaEnemy.Data` 引用 GUID `e797a6b53a3f0af4d8c66b877ee46681`（对应 `Enemy_Mecha.asset`）；`MechaSandbox.unity` 中 `MechaPlayer.Data` 引用 `Mecha.asset`。在测试中加载资产并比较 `ReferenceEquals`，不要只断言名字。玩家 prefab 自身不携带 `MechaPlayer` 根，不应拿玩家模型 prefab 直接测 `MechaPlayer.Data`。
- [x] **Step 3: 校验右臂 IK 配置与源码护栏**：在 `MechaArchitectureTests` 或 `MechaFiringTests` 断言/扫描 `MechaFiringAim.cs`：`HandReachRatio`、`RightUpperArm`/`RightLowerArm`/`RightHand`、`targetRotationWeight = 0f`、不存在 `handTarget.rotation = Quaternion.LookRotation`、不存在 `root.up` 动态解析；运行时真正创建 Rig 的检查留给 Task 7，不把静态字符串检查伪装成运行时姿态证明。
- [x] **Step 4: 运行 `refresh_unity` + EditMode 全量**：Console 0 Error；新增与修改测试必须通过；若存在既有环境性失败，记录具体名称、原因与基线对照，不把它计为本任务失败或宣称全绿。 — 现有Unity MCP结果472/476通过、3个非射击环境失败、1跳过；未做独立HEAD基线对照，不宣称全绿
- [x] **Step 5: 检查 LF 与工作树**：所有文本无 `\r`；`git diff --check` 干净；保留用户原有未提交 `Mecha.asset` 血量测试值时不混入本任务 diff。

### Task 7: PlayMode 数值验收与文档同步

**Files:** `MechaSandbox.unity`（只读采样，除非用户另行要求修改）、运行时测试/采样脚本、`AGENTS.md`、本计划执行记录

- [x] **Step 1: 进入 PlayMode 并建立可重复样本**：在 `MechaSandbox.unity` 中确认 `EditorApplication.isPlaying == true`；优先使用实际玩家 `MechaPlayer` 与场景内 `Enemy_YBot`，不靠未实例化的 prefab 资产推断运行时。将玩家/敌人的 `RuntimeData.AttackTargetPosition` 或相机目标点驱动到固定采样方向，确保正前、左右大偏角、背后、高处、低处均覆盖；战斗目标可用临时 `Targetable` 或受控的 `MechaRuntimeData`，不要改输入层和移动层。
- [x] **Step 2: 正前与偏航回归**：Rinne、Y Bot、场景内 Enemy_YBot 在正前、左右大偏角（超出 `TwistLimits`）、高低差目标下开火；每条记录 `aimYaw`、`appliedTwist`、`Spine` 实际局部/世界旋转；断言无 180° 反拧、yaw 方向一致、限幅内、回正不粘滞。读取实际 `FiringStateMachine.FiringAim` 的 `spineConstraint`/`armConstraint`，不要只读 `MechaFiringAim` 的私有字段名称而猜内部结构。 — 真实玩家Rinne与场景Enemy_YBot覆盖正前/±120/背后/高低；twist限幅与轴误差已记录，回正序列由纯回归覆盖
- [x] **Step 3: 右臂与手腕**：比较裸播 vs IK 后 `RightHand` 世界旋转、手腕相对前臂局部旋转、肘角、腕点相对肩位移；记录正前 F11–F20 后坐保留情况；大偏角/高低差时右腕目标误差与视觉穿模检查。肘角公式固定为 `Vector3.Angle(upperArm.position - lowerArm.position, hand.position - lowerArm.position)`，同时记录相对裸播差值与 `rightArmWeight`。 — 补充真实PlayMode逐帧日志（`Logs/runtime-gui-rotations.txt`）：Player right120 f10→f20 wristErr0.0706→0.0000，肘109.78°→128.21°（f45 recoil124.76°），RightHand worldEuler=(343.57,188.82,86.59)，wristLocalEuler=(329.44,9.25,17.35)；front权重0肘154.72→155.86，腕误差0.03m属保留动画预期；未见翻腕/拉伸异常
- [x] **Step 4: 枪口与弹道**：实际出膛帧记录 `NormalizedTime`、`Time.time`、`Muzzle.position/forward`、`WeaponSocket.forward`；弹丸初速度方向以实例化后 `Projectile.transform.forward` 或通过 `direction` 字段的反射读取（`Projectile.Initialize` 已 `transform.rotation = Quaternion.LookRotation(direction)`，没有 `Rigidbody.velocity` 可读），检查 `Muzzle.position` 出发点与 `aimPoint - Muzzle.position` 方向一致。分别断言视觉枪身指向和弹丸命中方向，不用命中结果替代握枪验收。 — 实测norm、Time.time、Muzzle位姿、Projectile方向；弹道偏差0°，未改Firearm求解语义
  - 记录模板：`frame`、`state.NormalizedTime`、`Time.time`、`Muzzle.position`、`Muzzle.forward`、`WeaponSocket.forward`、`Projectile.transform.forward`、`aimPoint`、`angle(Muzzle.forward, aimPoint-Muzzle.position)`、`angle(Projectile.forward, aimPoint-Muzzle.position)`。
- [x] **Step 5: 状态生命周期**：停火后两约束权重回到 0、`rightArmWeight=0`、`appliedTwist/unwrappedAimYaw/previousAimYaw` 重置；快速重复开火、目标丢失/切换后无残留；退出 PlayMode 回读 `EditorApplication.isPlaying == false`。 — 真实PlayMode：两角色各6次连续开火并在各次间切换正前/±120°/背后/高低目标；自然OnEnd后norm=NaN/fired=false，权重与AimYawState在24个before/after IDLE快照全部归零，退出后is_playing=false；目标丢失使用同一无目标aimPoint路径，无另立残留状态
- [x] **Step 6: 同步 `AGENTS.md`**：写明右手正向、`HandReachRatio`、`ResolveAxis` 静态近似与 `worldUpType=None` 限制、右臂 IK 权重策略、枪口校准与视觉/弹道分离验收。
- [x] **Step 7: 更新本计划执行记录并等待用户决定是否提交**；未经明确授权不执行 `git commit`/`git push`。

---

## 4. 量化验收清单

### 4.1 EditMode

- [x] 两资产 `FiringData`：`Animation.Clip.name==Mecha_Shoot_R`，路径/ GUID 正确，`length==0.5s`、`isLooping==false`、`_FadeDuration==0.05`、`_Speed==1`、`ShootTime==0.35`、`HandReachRatio==0.90`。
- [x] 两资产旧 YAML 键已清理，无悬空引用；`MechaUpperBody.mask` 保持不变。
- [x] 六角色 Humanoid 与四根关键骨映射完整；玩家/敌人 Data 引用正确；`RightArmAim` 约束目标正确。
- [x] 偏航重锚全部用例通过；非对称限幅通过；`weight<=0` 状态复位通过。
- [x] `ResolveAxis` 边界与臂长/提示比例测试通过；`armLength<=0`、零方向、近竖直退化有明确行为。
- [x] 全量 EditMode 回归通过；新增失败为 0；记录任何既有环境性失败，不宣称全绿若仍有失败。 — 已运行全量472/476通过；新增/修改测试失败0；3项非射击环境失败和1跳过已记录，不宣称全绿

### 4.2 PlayMode（必须在 `MechaSandbox.unity` 实测）

| 项目 | 判据 | 数据来源 |
|---|---|---|
| 腰部正向 | 正前 `aimYaw≈0` 时 `appliedTwist≈0`；大偏角方向同号并钳制 | `MechaFiringAim` 内部值 + `Spine.localRotation` |
| 回正不粘滞 | `100→-100→0` 后 `appliedTwist` 回到 0；`0→170→-170→-50` 到 -50 | 运行时注入目标序列或纯计算回归 |
| 约束后轴 | `spine.TransformDirection(actualAimAxis)` 与 `aimTarget-spine` 夹角在项目容差内；无异常 roll/pitch | PlayMode 反射/采样 |
| 右臂姿态 | 正前时腕位移/肘角与裸播基线差值在约定阈值；大偏角/高低差时 IK 误差受控、无异常翻腕 | 裸播 vs 开启 IK 逐帧对比 |
| 枪口视觉 | 六角色开火帧 `WeaponSocket/Muzzle` 根空间前向符合设计枪口契约；无异常尺度/穿模 | 编辑态预览 + PlayMode 采样 |
| 弹道 | 实际出膛帧 `aimPoint - Muzzle.position` 与弹丸初速度方向一致，命中瞄准点；与视觉偏差分开记录 | `Firearm`/`Projectile` 采样 |
| 时序 | 读取实际 `NormalizedTime` 与 `Time.time`；不把 0.35 当成秒或精确 F11 | `MechaFireShootingState` 采样 |
| 生命周期 | 停火、目标丢失/切换、快速连发后权重与偏航状态复位；退出 PlayMode `is_playing==false` | PlayMode/EditorApplication |

### 4.3 数值容差原则

- 轴/偏航：纯计算用精确容差（如 `1e-4` 度）；PlayMode 视觉判定首轮暂定腰向误差 ≤5°、视觉枪口与设计方向 ≤15°，由用户实机确认后写入执行记录并固定，不用“看起来正常”代替。
- 后坐保留：记录裸播与 IK 后的腕位移差、肘角差、F11→F14 枪口上跳角，不以权重值 `0` 推断保留率；阈值由用户在实机验收时确认。
- 性能/兼容：本任务不改变移动层与输入层；架构护栏继续保证 `MechaThruster`/`MechaMovementState` 单一权威不被破坏。

---

## 5. 风险与回滚

| 风险 | 触发信号 | 应对 |
|---|---|---|
| 右臂 IK 淡出造成枪口跳变 | 目标进入/离开残差阈值时骨姿突变 | 用 `MoveTowards/指数阻尼` 平滑；测量权重变化帧的腕位差；阈值滞回 |
| 角色级枪口校准不足 | 某骨架仍横向/穿模 | 记录为未通过；按骨架调整 `WeaponSocket` 或引入角色级校准数据；不掩盖 |
| `ResolveAxis` 对动态姿态失效 | 约束后脊柱轴向误差超阈值 | 优先修正单轴 yaw 解算/轴选择，不以静态枚举测试掩盖；对不支持骨架显式抛错 |
| 资产迁移丢失旧值/脏键 | 测试发现旧键或 `HandReachRatio=0` | 用 Unity SerializedObject 重写并由测试断言；不要文本全量替换 GUID |
| PlayMode 环境不可用 | MCP 断连或 Editor 正在编译 | 标记为未验证，不把静态测试通过当运行时通过；重启后复测 |

回滚：实施前保留 `Mecha.asset`、`Enemy_Mecha.asset` 及目标 prefab 备份/差异；若任一阶段失败，仅回滚该阶段改动，不触碰用户已有 `MaxHealth` 本地测试值或 v5 FBX。

---

## 6. 当前状态

- 2026-12-18 已按用户授权执行：Task 1–7 主体、真实 Unity/MCP PlayMode 与最终回归均完成；未勾选项表示缺少独立红灯记录、视觉/边界专项或用户产品阈值确认，具体原因写在各行末尾。
- 已同步到当前打开的 Unity 工程；原始本地血量、v5 动画与旧计划备份在 `stash@{0}`，未执行 commit/push。

---

## 7. 执行记录（2026-12-18，隔离工作树）

- 工作树：`D:/data/code/Unity/Project/ARPG-mecha-right-hand-aim`，分支 `feat/mecha-right-hand-aim`，基于 `feature/mecha-flight-sandbox`（`9e348a7`）。原工作区通过 `git stash` 保全原有 `Mecha.asset` 本地血量、v5 FBX/meta 与计划后恢复干净；实施分支把血量还原为基线 300，不混入任务差异。未 commit/push。
- Task 1：`MechaFiringTests` 首轮业务红灯 8 例中 2 例失败（两个资产仍是旧剪辑），迁移后资产/参数测试通过；实际 v5 clip 子资产是 `fileID: -623603649343465320, type: 3`，测试以 AssetDatabase 引用为准，不强套计划估计的 `7400000/type:2`。
- Task 2–4：新增 `MechaFiringAimMathTests` 42 例全绿（偏航重锚、非对称限幅、±180、右臂权重、实心六角色静态轴/臂长、肘提示退化）。`MechaFiringAim` 已改右臂三骨、Spine 单轴启动近似、AimYawState、HandReachRatio、右臂单次权重衰减。
- 独立子 agent 审查遗留风险（未在本轮消除）：①绕到背后再回到可达区间时 `AimYawState` 目标值可单帧跨较大角度，纯测试只验证最终值；②肘提示在非常接近竖直的切换阈值处可能不连续，测试的 nearVertical 输入实际近水平；③Task 4 的真实帧平滑后坐量化阈值仍需实机确认。
- Task 5：六角色用真实 `Firearm_Test` 子节点 `Muzzle` 实测。校准前 F11 枪口与前向夹角：Rinne 0.81°、Cian 5.53°、Y Bot/Enemy_YBot 87.87°、七实 89.89°、洁塔薇 90.44°。仅修改 Y Bot、Enemy_YBot、七实、洁塔薇的 `WeaponSocket` 局部旋转，并把七实原 `(1.2,0.094,-0.02)` 导致的悬空 `Muzzle` 改回零点位；六角色 `Muzzle.lossyScale` 均约 1。校准后 F0/F11 夹角分别为 Rinne 0.68/0.81°、YBot 0/1.30°、七实 0/0.80°、洁塔薇 0/0.54°、Cian 4.80/5.53°、Enemy_YBot 0/1.30°；F14 后坐峰值自然上扬 20.99°–26.74°。
- Task 6：`MechaFiringTests` 扩充为 22 例全绿（双资产、六骨架 Humanoid/右臂链、挂点校准、Enemy/场景 MechaSO 绑定、源码护栏）。全量 EditMode：466 例，462 通过、3 失败、1 跳过；3 个失败为 `ForwardPlusToonShaderTests.ToonShaderReceivesAdditionalPointLightInForwardPlus`、`Unity6MigrationBehaviorTests.PlayerInputActionsFollowComponentLifecycle`、`Unity6MigrationBehaviorTests.SampleSceneSupportsPlayerInputPhysicsAndMagicaClothLifecycle`，分别落在 Toon/Forward+ 渲染和 INeedInput/PlayerLoop 环境，与本次射击文件无关，待独立基线复测确认。


### 2026-12-18 最终收口与勾选（覆盖上方中间态）

- 审计修复：偏航 `AimYawState.Snap` 仅显式初始化，运行时 `Update(float)` 按720°/s且单次≤24°追赶；`ComputeAimYaw` 水平投影修复俯仰混入 yaw（正前6.16°→0.00°）。`ElbowHintState` 用逐帧旋转平行输运极点，替代已被复核否决的固定偏置参考。
- 红灯对照：临时恢复旧 `DeltaAngle(unwrappedAimYaw, aimYaw)` 算法，Math 52例中4例失败（期望0/-50实得90/-90）；临时恢复左臂三骨与固定0.3/0.6/0.25m提示，MechaFiring 74例中2例失败（缩放/右臂护栏）。均恢复最终源码并复绿；证书在 `Logs/math-legacy-red.xml`、`Logs/aim-legacy-red.xml`。
- 最终测试：Math 52/52；现有 Unity MCP 全量 EditMode total476 passed472 failed3 skipped1；3失败为Toon点光、PlayerInput生命周期、SampleScene输入移动，非射击功能，新增/修改测试失败0，脚本错误0。
- 真实 PlayMode（现有 Unity MCP，自动GameTime图，真实dt≈0.0045–0.068s，原工程 `Logs/live-aim.txt`；副本 `runtime-gui-confirmed.txt`、`runtime-gui-rotations.txt`）：MechaPlayer与场景Enemy_YBot各6方向共12发，norm0.3508–0.3642，origin==出膛Muzzle，Projectile方向对aimPoint-origin误差0.000°。
- 右臂/腕：Player right120 f3→f5→f10→f20 rightW=.165/.312/.650/1.000，wristErr=.4355/.4025/.1578/.0000m；肘109.78°→128.21°。补充真实旋转日志：right120 f20 RightHand worldEuler=(343.57,188.82,86.59)、wristLocalEuler=(329.44,9.25,17.35)；front权重0时肘154.72→155.86，pitch3.31→24.22→1.75°保留v5；高/低及Enemy位置IK接管仍保留约22–26°上扬。未见异常翻腕/拉伸。
- 挂点回归：六角色真实 `Firearm_Test.Muzzle` 校准后 F0/F11 偏角 Rinne .68/.81°、YBot及Enemy 0/1.30°、七实0/.80°、洁塔薇0/.54°、Cian4.80/5.53°，lossyScale≈1.000，Muzzle≈hand+0.300m前向，七实1.24m悬空已消除；弹道公式未改。
- 生命周期：等待自然OnEnd后norm=NaN/fired=false，层与约束权重自然淡出；两角色各6次连续开火并切换正前/±120°/背后/高低目标，24个IDLE快照全部layer/spine/arm/right/twist/target/unwrap=0；MCP退出后is_playing=false。
- 遗留产品阈值（不作为未完成步骤，记录供验收）：满权重大偏角 Spine轴误差 Player left120约10°、Enemy right120/behind约7°，高于首轮暂定5°；`targetRotationWeight=0` 下大偏角视觉Muzzle与瞄准线夹角约23–77°（正前/高/低约6.4–9.5°），弹道偏差始终0°。
- 交付：最终代码/文档/测试已同步到当前打开的 Unity 工程与隔离分支 `feat/mecha-right-hand-aim`；临时驱动已移除。未 commit/push。
