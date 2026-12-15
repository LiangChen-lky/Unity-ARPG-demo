using UnityEditor;
using UnityEngine;

internal class EnemyPrefabGeneratorWindow : EditorWindow
{
    private GameObject modelPrefab;
    private MechaSO data;
    private EnemySO enemyData;
    private Firearm weaponPrefab;
    private MissileLauncher leftLauncherPrefab;
    private MissileLauncher rightLauncherPrefab;
    private int layer = 8;
    private string outputPath = "Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab";

    [MenuItem("Tools/Characters/Enemy Prefab Generator")]
    private static void Open()
    {
        GetWindow<EnemyPrefabGeneratorWindow>("Enemy Prefab");
    }

    private void OnGUI()
    {
        // 绘制生成参数输入项。
        modelPrefab = (GameObject)EditorGUILayout.ObjectField("模型 Prefab", modelPrefab, typeof(GameObject), false);
        data = (MechaSO)EditorGUILayout.ObjectField("MechaSO", data, typeof(MechaSO), false);
        enemyData = (EnemySO)EditorGUILayout.ObjectField("EnemySO", enemyData, typeof(EnemySO), false);
        weaponPrefab = (Firearm)EditorGUILayout.ObjectField("武器 Prefab", weaponPrefab, typeof(Firearm), false);
        leftLauncherPrefab = (MissileLauncher)EditorGUILayout.ObjectField(
            "左导弹巢（可选）", leftLauncherPrefab, typeof(MissileLauncher), false);
        rightLauncherPrefab = (MissileLauncher)EditorGUILayout.ObjectField(
            "右导弹巢（可选）", rightLauncherPrefab, typeof(MissileLauncher), false);
        layer = EditorGUILayout.IntField("Layer", layer);
        outputPath = EditorGUILayout.TextField("输出路径", outputPath);

        // 按当前参数生成敌人预制体。
        if (GUILayout.Button("生成"))
        {
            EnemyPrefabGenerator.Generate(
                modelPrefab,
                data,
                enemyData,
                weaponPrefab,
                leftLauncherPrefab,
                rightLauncherPrefab,
                layer,
                outputPath);
        }
    }
}
