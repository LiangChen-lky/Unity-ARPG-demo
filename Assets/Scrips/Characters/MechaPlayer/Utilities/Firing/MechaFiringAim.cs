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
