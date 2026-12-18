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

    public struct ElbowHintState
    {
        private bool initialized;
        private Vector3 previousDirection;
        private Vector3 poleDirection;

        // 沿手方向的变化平行输运上一帧极点，避免跨竖直时的硬切换。
        public Vector3 Advance(
            Vector3 upperArmPosition,
            Vector3 handDirection,
            Vector3 characterForward,
            Vector3 characterRight,
            float armLength)
        {
            if (armLength <= 0f || !float.IsFinite(armLength))
            {
                throw new InvalidOperationException("右臂长度必须为正，才能计算肘部提示。");
            }
            if (!IsFinite(upperArmPosition) || !IsFinite(handDirection) || !IsFinite(characterForward) || !IsFinite(characterRight))
            {
                throw new InvalidOperationException("肘部提示输入必须是有限值。");
            }

            Vector3 direction = handDirection.sqrMagnitude < 1e-10f ? characterForward : handDirection.normalized;
            if (direction.sqrMagnitude < 1e-10f)
            {
                throw new InvalidOperationException("手方向与角色朝向都为零向量，无法计算肘部提示。");
            }
            direction.Normalize();

            Vector3 pole;
            if (!initialized || Vector3.Dot(previousDirection, direction) < -0.999999f)
            {
                pole = ChooseInitialPole(direction, characterForward, characterRight);
            }
            else
            {
                pole = Quaternion.FromToRotation(previousDirection, direction) * poleDirection;
                pole = Vector3.ProjectOnPlane(pole, direction);
                if (pole.sqrMagnitude < 1e-10f) pole = ChooseInitialPole(direction, characterForward, characterRight);
            }
            poleDirection = pole.normalized;
            previousDirection = direction;
            initialized = true;
            Vector3 side = Vector3.Cross(poleDirection, direction).normalized;
            return upperArmPosition
                + direction * (armLength * 0.4f)
                + poleDirection * (armLength * 0.5f)
                + side * (armLength * 0.25f);
        }

        // 只在首次采样或方向跳变近对跖时选择初始极点。
        private static Vector3 ChooseInitialPole(Vector3 direction, Vector3 characterForward, Vector3 characterRight)
        {
            Vector3 candidate = Vector3.ProjectOnPlane(Vector3.down, direction);
            if (candidate.sqrMagnitude < 1e-10f) candidate = Vector3.ProjectOnPlane(characterForward, direction);
            if (candidate.sqrMagnitude < 1e-10f) candidate = Vector3.ProjectOnPlane(characterRight, direction);
            if (candidate.sqrMagnitude < 1e-10f) candidate = Vector3.Cross(direction, Vector3.right);
            if (candidate.sqrMagnitude < 1e-10f) candidate = Vector3.Cross(direction, Vector3.up);
            if (candidate.sqrMagnitude < 1e-10f) throw new InvalidOperationException("无法为手方向选择稳定的肘部极点。");
            return candidate.normalized;
        }
    }

    private const float ArmWeightBlendDuration = 0.08f;
    private const float MaxTwistRate = 720f;
    private const float MaxTwistStepDegrees = 24f;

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
    private AimYawState aimYawState;
    private ElbowHintState elbowHintState;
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

    // 每帧更新腰部目标和右臂目标，并让约束权重跟随开火层。
    public void Update()
    {
        Update(Time.deltaTime);
    }

    // 使用指定帧时长推进瞄准，供运行时和确定性采样共用。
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
            ResetState();
            return;
        }

        Vector3 aimPoint = agent.AttackTargetPosition;
        Vector3 characterForward = root.forward;
        Vector3 aimDirection = aimPoint - root.position;
        if (aimDirection.sqrMagnitude < 1e-6f)
        {
            aimDirection = characterForward;
        }
        aimDirection.Normalize();

        float aimYaw = ComputeAimYaw(characterForward, aimDirection);
        if (!float.IsFinite(aimYaw))
        {
            throw new InvalidOperationException("瞄准方向与角色朝向无法形成有限偏航角。");
        }

        float minTwist = agent.Data.FiringData.TwistLimits.x;
        float maxTwist = agent.Data.FiringData.TwistLimits.y;
        aimYawState.Advance(aimYaw, minTwist, maxTwist, ComputeTwistStep(deltaTime));
        float appliedTwist = aimYawState.AppliedTwist;

        Vector3 waistDirection = Quaternion.Euler(0f, appliedTwist, 0f) * characterForward;
        aimTarget.position = spine.position + waistDirection * agent.Data.FiringData.AimDistance;

        Vector3 handDirection = aimPoint - rightUpperArm.position;
        if (handDirection.sqrMagnitude < 1e-6f)
        {
            handDirection = characterForward;
        }
        handDirection.Normalize();
        handTarget.position = rightUpperArm.position + handDirection * (armLength * agent.Data.FiringData.HandReachRatio);

        float aimResidual = Mathf.Abs(Mathf.DeltaAngle(appliedTwist, aimYaw));
        float targetWeight = ComputeRightArmWeight(aimResidual, aimPoint.y - rightUpperArm.position.y, armLength);
        rightArmWeight = Mathf.MoveTowards(rightArmWeight, targetWeight, deltaTime / ArmWeightBlendDuration);
        armConstraint.weight = weight * rightArmWeight;
        armConstraint.data.targetPositionWeight = 1f;
        armConstraint.data.targetRotationWeight = 0f;
        armConstraint.data.hintWeight = 0.6f;
        UpdateElbowHint(handDirection, characterForward);
    }

    // 只从水平投影计算偏航，避免目标高度被误算进腰部扭转。
    public static float ComputeAimYaw(Vector3 characterForward, Vector3 aimDirection)
    {
        if (!IsFinite(characterForward) || !IsFinite(aimDirection))
        {
            throw new InvalidOperationException("角色朝向和瞄准方向必须是有限值。");
        }
        Vector3 horizontalForward = Vector3.ProjectOnPlane(characterForward, Vector3.up);
        if (horizontalForward.sqrMagnitude < 1e-10f)
        {
            throw new InvalidOperationException("角色朝向没有可用于偏航计算的水平分量。");
        }
        Vector3 horizontalAim = Vector3.ProjectOnPlane(aimDirection, Vector3.up);
        if (horizontalAim.sqrMagnitude < 1e-10f) return 0f;
        return Vector3.SignedAngle(horizontalForward, horizontalAim, Vector3.up);
    }

    // 计算一帧允许的腰部追赶角，限制长帧时的单次跳变。
    public static float ComputeTwistStep(float deltaTime)
    {
        if (!float.IsFinite(deltaTime) || deltaTime < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "帧时长必须为非负有限值。");
        }
        return Mathf.Min(MaxTwistRate * deltaTime, MaxTwistStepDegrees);
    }

    // 推进目标偏航并在可达区间重锚，避免腰部累计角度卡在旧目标上。
    public static float AdvanceAimYaw(
        float previousAimYaw,
        float aimYaw,
        ref float unwrappedAimYaw,
        float minTwist,
        float maxTwist)
    {
        if (!float.IsFinite(previousAimYaw) || !float.IsFinite(aimYaw) || !float.IsFinite(unwrappedAimYaw))
        {
            throw new InvalidOperationException("偏航角必须是有限值。");
        }
        if (minTwist > maxTwist)
        {
            throw new InvalidOperationException("腰部限幅下界不能大于上界。");
        }

        unwrappedAimYaw += Mathf.DeltaAngle(previousAimYaw, aimYaw);
        bool crossedWrap = Mathf.Abs(aimYaw - previousAimYaw) > 180f;
        if (!crossedWrap && aimYaw >= minTwist && aimYaw <= maxTwist)
        {
            unwrappedAimYaw = aimYaw;
        }

        return Mathf.Clamp(unwrappedAimYaw, minTwist, maxTwist);
    }

    // 根据残差和高低差计算右臂 IK 接管比例。
    public static float ComputeRightArmWeight(float aimResidualDegrees, float verticalOffset, float armLength)
    {
        if (armLength <= 0f || !float.IsFinite(armLength))
        {
            throw new InvalidOperationException("右臂长度必须为正，才能计算瞄准权重。");
        }
        if (!float.IsFinite(aimResidualDegrees) || !float.IsFinite(verticalOffset))
        {
            throw new InvalidOperationException("瞄准残差和高低差必须是有限值。");
        }

        float residual = Mathf.InverseLerp(1f, 4f, Mathf.Abs(aimResidualDegrees));
        float vertical = Mathf.InverseLerp(armLength * 0.05f, armLength * 0.15f, Mathf.Abs(verticalOffset));
        return Mathf.Max(residual, vertical);
    }

    // 解析骨骼局部空间中最接近世界方向的主轴。
    public static MultiAimConstraintData.Axis ResolveAxis(Transform bone, Vector3 worldDirection)
    {
        if (bone == null)
        {
            throw new ArgumentNullException(nameof(bone));
        }
        if (!IsFinite(worldDirection) || worldDirection.sqrMagnitude < 1e-10f)
        {
            throw new InvalidOperationException("主轴方向必须是有限非零向量。");
        }

        Vector3 localDirection = bone.InverseTransformDirection(worldDirection.normalized);
        float x = Mathf.Abs(localDirection.x);
        float y = Mathf.Abs(localDirection.y);
        float z = Mathf.Abs(localDirection.z);
        float maximum = Mathf.Max(x, Mathf.Max(y, z));
        float second = Mathf.Max(Mathf.Min(x, y), Mathf.Min(Mathf.Max(x, y), z));
        if (maximum < 1e-6f || maximum - second < 1e-4f)
        {
            throw new InvalidOperationException("主轴方向与多个局部轴近似等值，无法稳定解析。");
        }

        if (maximum == x)
        {
            return localDirection.x >= 0f ? MultiAimConstraintData.Axis.X : MultiAimConstraintData.Axis.X_NEG;
        }
        if (maximum == y)
        {
            return localDirection.y >= 0f ? MultiAimConstraintData.Axis.Y : MultiAimConstraintData.Axis.Y_NEG;
        }
        return localDirection.z >= 0f ? MultiAimConstraintData.Axis.Z : MultiAimConstraintData.Axis.Z_NEG;
    }

    // 计算右臂两段骨骼的总长度。
    public static float ComputeArmLength(Transform upperArm, Transform lowerArm, Transform hand)
    {
        if (upperArm == null || lowerArm == null || hand == null)
        {
            throw new ArgumentNullException("右臂骨链不能为空。");
        }
        return ComputeArmLength(upperArm.position, lowerArm.position, hand.position);
    }

    // 按位置计算右臂两段骨骼的总长度。
    public static float ComputeArmLength(Vector3 upperArmPosition, Vector3 lowerArmPosition, Vector3 handPosition)
    {
        if (!IsFinite(upperArmPosition) || !IsFinite(lowerArmPosition) || !IsFinite(handPosition))
        {
            throw new InvalidOperationException("右臂骨链位置必须是有限值。");
        }

        float length = Vector3.Distance(upperArmPosition, lowerArmPosition)
            + Vector3.Distance(lowerArmPosition, handPosition);
        if (length <= 0f || !float.IsFinite(length))
        {
            throw new InvalidOperationException("右臂骨链长度为非法值，无法建立瞄准 IK。");
        }
        return length;
    }

    // 使用新状态计算一次肘部提示位置。
    public static Vector3 ComputeElbowHintPosition(
        Vector3 upperArmPosition,
        Vector3 handDirection,
        Vector3 characterForward,
        float armLength)
    {
        return ComputeElbowHintPosition(upperArmPosition, handDirection, characterForward, Vector3.right, armLength);
    }

    // 使用角色右方向计算一次肘部提示位置。
    public static Vector3 ComputeElbowHintPosition(
        Vector3 upperArmPosition,
        Vector3 handDirection,
        Vector3 characterForward,
        Vector3 characterRight,
        float armLength)
    {
        ElbowHintState state = new ElbowHintState();
        return state.Advance(upperArmPosition, handDirection, characterForward, characterRight, armLength);
    }

    private void UpdateElbowHint(Vector3 handDirection, Vector3 characterForward)
    {
        elbowHint.position = elbowHintState.Advance(
            rightUpperArm.position,
            handDirection,
            characterForward,
            root.right,
            armLength);
    }

    private void ResetState()
    {
        armConstraint.weight = 0f;
        rightArmWeight = 0f;
        aimYawState.Reset();
        elbowHintState = default;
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
            throw new InvalidOperationException("机娘模型的 Avatar 不是有效的 Humanoid，无法按骨骼名取 Spine / 右臂。");
        }

        root = agent.Rigidbody.transform;
        spine = GetBone(animator, HumanBodyBones.Spine);
        rightUpperArm = GetBone(animator, HumanBodyBones.RightUpperArm);
        rightLowerArm = GetBone(animator, HumanBodyBones.RightLowerArm);
        rightHand = GetBone(animator, HumanBodyBones.RightHand);
        armLength = ComputeArmLength(rightUpperArm, rightLowerArm, rightHand);

        GameObject rigObject = new GameObject("UpperBodyAim");
        rigObject.transform.SetParent(animator.transform, false);
        Rig rig = rigObject.AddComponent<Rig>();
        spineConstraint = CreateSpineConstraint(rig, spine);
        armConstraint = CreateArmConstraint(rig, rightUpperArm, rightLowerArm, rightHand);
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

    private MultiAimConstraint CreateSpineConstraint(Rig rig, Transform spineBone)
    {
        GameObject holder = new GameObject("SpineAim");
        holder.transform.SetParent(rig.transform, false);
        MultiAimConstraint aimConstraint = holder.AddComponent<MultiAimConstraint>();

        MultiAimConstraintData aimData = aimConstraint.data;
        aimData.constrainedObject = spineBone;
        aimData.aimAxis = ResolveAxis(spineBone, root.forward);
        aimData.worldUpType = MultiAimConstraintData.WorldUpType.None;
        aimData.limits = new Vector2(-180f, 180f);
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

    private TwoBoneIKConstraint CreateArmConstraint(Rig rig, Transform upperArm, Transform lowerArm, Transform hand)
    {
        GameObject holder = new GameObject("RightArmAim");
        holder.transform.SetParent(rig.transform, false);
        TwoBoneIKConstraint arm = holder.AddComponent<TwoBoneIKConstraint>();

        TwoBoneIKConstraintData armData = arm.data;
        armData.root = upperArm;
        armData.mid = lowerArm;
        armData.tip = hand;
        armData.target = handTarget;
        armData.hint = elbowHint;
        armData.targetPositionWeight = 1f;
        armData.targetRotationWeight = 0f;
        armData.hintWeight = 0.6f;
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

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}