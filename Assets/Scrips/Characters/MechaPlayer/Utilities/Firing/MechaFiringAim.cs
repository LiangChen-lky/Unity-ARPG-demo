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
    private Transform spine;
    private Transform leftUpperArm;
    private float appliedTwist;
    private float unwrappedAimYaw;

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

    // 每帧把腰部目标推到钳制后的方向，并让两个约束的权重跟随开火层权重。
    public void Update()
    {
        float weight = layer.Weight;
        spineConstraint.weight = weight;
        armConstraint.weight = weight;

        if (weight <= 0f)
        {
            appliedTwist = 0f;
            unwrappedAimYaw = 0f;
            return;
        }

        Transform cameraTransform = mecha.MainCameraTransform;
        Vector3 aimPoint = GetAimPoint(cameraTransform);
        Vector3 aimDirection = (aimPoint - mecha.transform.position).normalized;

        // 瞄准轴是躯干左侧（-X），准星相对角色的偏角加 90° 就是腰部要扭的角度。
        Vector3 characterForward = mecha.transform.forward;
        float aimYaw = Vector3.SignedAngle(characterForward, aimDirection, Vector3.up);

        // 连续跟踪准星角：跨 ±180 走短弧累计，避免「准星角 + 90 = 180」时分支歧义拧反。
        unwrappedAimYaw += Mathf.DeltaAngle(unwrappedAimYaw, aimYaw);

        // 再由连续准星角算扭角并钳制：到界就停在同侧。
        float wantedTwist = unwrappedAimYaw + 90f;
        appliedTwist = Mathf.Clamp(wantedTwist, mecha.Data.FiringData.TwistLimits.x, mecha.Data.FiringData.TwistLimits.y);

        Vector3 waistDirection = Quaternion.Euler(0f, appliedTwist - 90f, 0f) * characterForward;
        aimTarget.position = spine.position + waistDirection * mecha.Data.FiringData.AimDistance;

        // 手臂 IK 用真实准星方向，补上腰部到界后剩下的角度。
        Vector3 handDirection = (aimPoint - leftUpperArm.position).normalized;
        handTarget.position = leftUpperArm.position + handDirection * mecha.Data.FiringData.HandTargetDistance;

        // 手骨的手指轴是本地 up（实测与指骨同向仅差 16.7°；forward/right 各差 101°）。
        // 所以要让手指沿瞄准方向，必须把 up 轴对齐 handDirection；forward 取世界 up 在垂直平面的投影，手掌就朝上。
        Vector3 palmForward = Vector3.ProjectOnPlane(Vector3.up, handDirection).normalized;
        if (palmForward.sqrMagnitude < 0.001f)
        {
            palmForward = Vector3.forward;
        }

        handTarget.rotation = Quaternion.LookRotation(palmForward, handDirection);
        elbowHint.position = leftUpperArm.position + handDirection * 0.3f + Vector3.down * 0.6f;
    }

    // 开火与瞄准必须共用同一个瞄准点，否则腰部被限幅钳到界时枪口方向会与准星分叉。
    public Vector3 AimPoint => GetAimPoint(mecha.MainCameraTransform);

    // 有可锁定目标就瞄它，否则取相机前方一段距离上的点。
    private Vector3 GetAimPoint(Transform cameraTransform)
    {
        Targetable lockTarget = mecha.LockOnDriver.LockOnController.CurrentTarget;
        if (lockTarget != null)
        {
            return lockTarget.LockPoint.position;
        }

        return cameraTransform.position + cameraTransform.forward * mecha.Data.FiringData.AimDistance;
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

        spine = GetBone(animator, HumanBodyBones.Spine);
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
            throw new InvalidOperationException("模型没有映射 " + bone + "，瞄准方向取不到。");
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
        // 限幅由 MechaFiringAim 的准星钳制负责；约束放宽，否则钳制后的目标会被它再截断一次。
        aimData.limits = new Vector2(-180f, 180f);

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
        // 位置与朝向都交给 IK：手骨是 IK 的 tip，只解位置时它的朝向会变成解算副产品（实测被拧 43°）。
        armData.targetRotationWeight = 1f;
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
