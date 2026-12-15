using System;
using Animancer;
using UnityEditor;
using UnityEngine;

internal static class EnemyPrefabGenerator
{
    public static void Generate(
        GameObject modelPrefab,
        MechaSO data,
        EnemySO enemyData,
        Firearm weaponPrefab,
        MissileLauncher leftLauncherPrefab,
        MissileLauncher rightLauncherPrefab,
        int layer,
        string outputPath)
    {
        // 校验必填生成参数。
        if (modelPrefab == null) throw new ArgumentNullException(nameof(modelPrefab));
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (enemyData == null) throw new ArgumentNullException(nameof(enemyData));
        if (string.IsNullOrEmpty(outputPath)) throw new ArgumentException("输出路径不能为空。", nameof(outputPath));

        // 预制体实例化前先按右手骨长规范补齐武器挂点。
        if (weaponPrefab != null)
        {
            CharacterModelSwitcherSocketWriter.EnsureSocket(modelPrefab, weaponPrefab.SocketName);
        }

        GameObject root = new GameObject("Enemy_" + modelPrefab.name);
        try
        {
            root.layer = layer;

            // 配置刚体与碰撞胶囊。
            Rigidbody body = root.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

            CapsuleCollider capsule = root.AddComponent<CapsuleCollider>();

            // 实例化嵌套模型预制体并绑定 Animator。
            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, root.transform);
            model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

            Animator animator = model.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                throw new InvalidOperationException(modelPrefab.name + " 内没有 Animator。");
            }

            AnimancerComponent animancer = root.AddComponent<AnimancerComponent>();
            SerializedObject animancerObject = new SerializedObject(animancer);
            animancerObject.FindProperty("_Animator").objectReferenceValue = animator;
            animancerObject.ApplyModifiedPropertiesWithoutUndo();

            // 装配受击、锁定与共用武器挂载。
            EnemyStats stats = root.AddComponent<EnemyStats>();
            EnemyHitReceiver hitReceiver = root.AddComponent<EnemyHitReceiver>();
            Targetable targetable = root.AddComponent<Targetable>();

            if (weaponPrefab != null)
            {
                MechaWeaponMount weaponMount = root.AddComponent<MechaWeaponMount>();
                SerializedObject weaponMountObject = new SerializedObject(weaponMount);
                weaponMountObject.FindProperty("<WeaponPrefab>k__BackingField").objectReferenceValue = weaponPrefab;
                weaponMountObject.ApplyModifiedPropertiesWithoutUndo();
            }

            if (leftLauncherPrefab != null || rightLauncherPrefab != null)
            {
                MechaMissileMount missileMount = root.AddComponent<MechaMissileMount>();
                SerializedObject missileMountObject = new SerializedObject(missileMount);
                missileMountObject.FindProperty("<LeftLauncherPrefab>k__BackingField").objectReferenceValue = leftLauncherPrefab;
                missileMountObject.FindProperty("<RightLauncherPrefab>k__BackingField").objectReferenceValue = rightLauncherPrefab;
                missileMountObject.ApplyModifiedPropertiesWithoutUndo();
            }

            // 配置 MechaEnemy 序列化引用与身高胶囊参数。
            MechaEnemy enemy = root.AddComponent<MechaEnemy>();
            float height = MeasureHeight(model);
            SerializedObject enemyObject = new SerializedObject(enemy);
            enemyObject.FindProperty("<Data>k__BackingField").objectReferenceValue = data;
            enemyObject.FindProperty("<EnemyData>k__BackingField").objectReferenceValue = enemyData;
            enemyObject.FindProperty("<Stats>k__BackingField").objectReferenceValue = stats;
            enemyObject.FindProperty("<HitReceiver>k__BackingField").objectReferenceValue = hitReceiver;
            enemyObject.FindProperty("<Targetable>k__BackingField").objectReferenceValue = targetable;

            SerializedProperty grounding = enemyObject.FindProperty("<GroundingData>k__BackingField");
            grounding.FindPropertyRelative("defaultHeight").floatValue = height;
            grounding.FindPropertyRelative("defaultYCenter").floatValue = height * 0.5f;
            grounding.FindPropertyRelative("defaultRadius").floatValue = 0.2f;
            enemyObject.ApplyModifiedPropertiesWithoutUndo();

            MechaCapsuleSizing.Apply(capsule, enemy.GroundingData);

            // 在敌人根对象下建立左右导弹挂点。
            EnsureRootSocket(root.transform, "MissileSocket_L", new Vector3(-0.35f, height * 0.9f, 0f));
            EnsureRootSocket(root.transform, "MissileSocket_R", new Vector3(0.35f, height * 0.9f, 0f));

            // 保存为预制体资产。
            PrefabUtility.SaveAsPrefabAsset(root, outputPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }

        AssetDatabase.Refresh();
    }

    private static void EnsureRootSocket(Transform root, string socketName, Vector3 localPosition)
    {
        // 在根层级下创建导弹挂点。
        Transform existing = root.Find(socketName);
        if (existing != null)
        {
            return;
        }

        GameObject socket = new GameObject(socketName);
        socket.transform.SetParent(root, false);
        socket.transform.localPosition = localPosition;
    }

    private static float MeasureHeight(GameObject model)
    {
        // 测量模型所有渲染器的总高度。
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            throw new InvalidOperationException(model.name + " 内没有 Renderer，无法测量身高。");
        }

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        return bounds.size.y;
    }
}
