using System;
using Animancer;
using UnityEngine;
using UnityEngine.Animations.Rigging;

public class MechaFiringAim
{
    public struct AimYawState
    {
        private float previousAimYaw;
        private float unwrappedAimYaw;
        private float targetTwist;
        private float appliedTwist;

        public float PreviousAimYaw => previousAimYaw;
        public float UnwrappedAimYaw => unwrappedAimYaw;
        public float TargetTwist => targetTwist;
        public float AppliedTwist => appliedTwist;

        // 显式初始化或测试时把当前偏航直接对齐到目标钳制值。
        public void Snap(float aimYaw, float minTwist, float maxTwist)
        {
            Advance(aimYaw, minTwist, maxTwist, float.PositiveInfinity);
        }

        // 把目标偏航的变化限制在单步角内，避免重锚瞬跳。
        public void Advance(float aimYaw, float minTwist, float maxTwist, float maxTwistDeltaDegrees)
        {
            if (maxTwistDeltaDegrees < 0f || float.IsNaN(maxTwistDeltaDegrees))
            {
                throw new ArgumentOutOfRangeException(nameof(maxTwistDeltaDegrees), "单步偏航变化量必须为非负有限值或正无穷。");
            }
            targetTwist = MechaFiringAim.AdvanceAimYaw(previousAimYaw, aimYaw, ref unwrappedAimYaw, minTwist, maxTwist);
            appliedTwist = Mathf.MoveTowards(appliedTwist, targetTwist, maxTwistDeltaDegrees);
            previousAimYaw = aimYaw;
        }

        // 清除跨开火轮次残留的偏航状态。
        public void Reset()
        {
            previousAimYaw = 0f;
            unwrappedAimYaw = 0f;
            targetTwist = 0f;
            appliedTwist = 0f;
        }
    }

    private const float MaxTwistRate = 720f;
    private const float MaxTwistStepDegrees = 24f;
    private readonly IMechaAgent agent;
    private readonly AnimancerLayer layer;
    private readonly Transform aimTarget;
    private readonly Transform handTarget;
    private readonly Transform elbowHint;
    private MultiAimConstraint spineConstraint;
    private TwoBoneIKConstraint armConstraint;
    private Transform spine;
    private Transform leftUpperArm;
    private AimYawState aimYawState;

    public MechaFiringAim(IMechaAgent agent, AnimancerLayer layer)
    {
        this.agent = agent;
        this.layer = layer;

        // 目标是世界空间里的点，挂 Rig 下会跟着角色转，瞄准方向就退化成角色局部固定方向。
        aimTarget = CreateTarget("AimTarget");
        handTarget = CreateTarget("HandTarget");
        elbowHint = CreateTarget("ElbowHint");

        BuildRig(agent.Animancer.Animator);
    }

    // 每帧更新腰部目标并让约束权重跟随开火层。
    public void Update()
    {
        Update(Time.deltaTime);
    }

    // 使用指定帧时长推进偏航限速。
    public void Update(float deltaTime)
    {
        if (!float.IsFinite(deltaTime) || deltaTime < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "帧时长必须为非负有限值。");
        }
        float weight = layer.Weight;
        spineConstraint.weight = weight;
        if (weight <= 0f)
        {
            armConstraint.weight = 0f;
            aimYawState.Reset();
            return;
        }
        armConstraint.weight = weight;
        Transform root = agent.Rigidbody.transform;
        Vector3 aimPoint = agent.AttackTargetPosition;
        Vector3 aimDirection = (aimPoint - root.position).normalized;
        Vector3 characterForward = root.forward;
        float aimYaw = ComputeAimYaw(characterForward, aimDirection);
        aimYawState.Advance(aimYaw, agent.Data.FiringData.TwistLimits.x, agent.Data.FiringData.TwistLimits.y, ComputeTwistStep(deltaTime));
        float appliedTwist = aimYawState.AppliedTwist;
        Vector3 waistDirection = Quaternion.Euler(0f, appliedTwist, 0f) * characterForward;
        aimTarget.position = spine.position + waistDirection * agent.Data.FiringData.AimDistance;
        Vector3 handDirection = (aimPoint - leftUpperArm.position).normalized;
        handTarget.position = leftUpperArm.position + handDirection * agent.Data.FiringData.HandReachRatio;
        Vector3 palmForward = Vector3.ProjectOnPlane(Vector3.up, handDirection).normalized;
        if (palmForward.sqrMagnitude < 0.001f) palmForward = Vector3.forward;
        handTarget.rotation = Quaternion.LookRotation(palmForward, handDirection);
        elbowHint.position = leftUpperArm.position + handDirection * 0.3f + Vector3.down * 0.6f;
    }

    private Transform CreateTarget(string name)
    {
        GameObject targetObject = new GameObject(name);
        targetObject.transform.SetParent(agent.Rigidbody.transform, false);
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

        // 创建躯干与左臂约束。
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
        aimData.aimAxis = MultiAimConstraintData.Axis.X_NEG;
        // 关闭向上修正以免超出扭角限幅。
        aimData.worldUpType = MultiAimConstraintData.WorldUpType.None;
        // 限幅由 MechaFiringAim 的准星钳制负责；约束放宽，否则钳制后的目标会被它再截断一次。
        aimData.limits = new Vector2(-180f, 180f);

        // 运行时 AddComponent 不走编辑器的 Reset()，轴掩码与 upAxis 都是结构体默认值（全 false / X），必须显式写。
        // 只约束竖直轴偏航。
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
        // 启用位置与朝向约束。
        armData.targetRotationWeight = 1f;
        armData.hintWeight = 1f;

        arm.data = armData;
        arm.weight = 0f;
        return arm;
    }

    private static void BuildGraph(Animator animator, Rig rig)
    {
        RigBuilder builder = animator.gameObject.AddComponent<RigBuilder>();
        builder.layers.Add(new RigLayer(rig));

        if (!builder.Build())
        {
            throw new InvalidOperationException("瞄准 Rig 建图失败，检查 Animator 与 Rig 的层级关系。");
        }
    }

    // 只从水平投影计算偏航，避免目标高度被误算进腰部扭转。
    public static float ComputeAimYaw(Vector3 characterForward, Vector3 aimDirection)
    {
        if (!IsFinite(characterForward) || !IsFinite(aimDirection)) throw new InvalidOperationException("角色朝向和瞄准方向必须是有限值。");
        Vector3 horizontalForward = Vector3.ProjectOnPlane(characterForward, Vector3.up);
        if (horizontalForward.sqrMagnitude < 1e-10f) throw new InvalidOperationException("角色朝向没有可用于偏航计算的水平分量。");
        Vector3 horizontalAim = Vector3.ProjectOnPlane(aimDirection, Vector3.up);
        if (horizontalAim.sqrMagnitude < 1e-10f) return 0f;
        return Vector3.SignedAngle(horizontalForward, horizontalAim, Vector3.up);
    }

    // 计算一帧允许的腰部追赶角，限制长帧时的单次跳变。
    public static float ComputeTwistStep(float deltaTime)
    {
        if (!float.IsFinite(deltaTime) || deltaTime < 0f) throw new ArgumentOutOfRangeException(nameof(deltaTime), "帧时长必须为非负有限值。");
        return Mathf.Min(MaxTwistRate * deltaTime, MaxTwistStepDegrees);
    }

    // 推进目标偏航并在可达区间重锚。
    public static float AdvanceAimYaw(float previousAimYaw, float aimYaw, ref float unwrappedAimYaw, float minTwist, float maxTwist)
    {
        if (!float.IsFinite(previousAimYaw) || !float.IsFinite(aimYaw) || !float.IsFinite(unwrappedAimYaw)) throw new InvalidOperationException("偏航角必须是有限值。");
        if (minTwist > maxTwist) throw new InvalidOperationException("腰部限幅下界不能大于上界。");
        unwrappedAimYaw += Mathf.DeltaAngle(previousAimYaw, aimYaw);
        bool crossedWrap = Mathf.Abs(aimYaw - previousAimYaw) > 180f;
        if (!crossedWrap && aimYaw >= minTwist && aimYaw <= maxTwist) unwrappedAimYaw = aimYaw;
        return Mathf.Clamp(unwrappedAimYaw, minTwist, maxTwist);
    }

    private static bool IsFinite(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
}
