using UnityEngine;
using UnityEngine.InputSystem;

public class EnemyAiToggleHud : MonoBehaviour
{
    [SerializeField] private bool startAiEnabled;
    [SerializeField] private Key toggleKey = Key.F1;

    private const float LabelWidth = 176f;
    private const float LabelHeight = 32f;
    private const float Margin = 16f;

    private bool aiEnabled;
    private GUIStyle labelStyle;

    public bool IsAiEnabled => aiEnabled;

    private void Start()
    {
        // 开局同步场景内所有敌人的决策开关。
        SetAiEnabled(startAiEnabled);
    }

    private void Update()
    {
        // 通过键盘快捷键切换敌人 AI 开关。
        if (Keyboard.current != null && Keyboard.current[toggleKey].wasPressedThisFrame)
        {
            ToggleAi();
        }
    }

    private void OnGUI()
    {
        if (labelStyle == null)
        {
            labelStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 15,
                alignment = TextAnchor.MiddleCenter
            };
        }

        string label = (aiEnabled ? "敌人 AI：开" : "敌人 AI：关") + " [" + toggleKey + "]";
        Rect rect = new Rect(Screen.width - LabelWidth - Margin, Margin, LabelWidth, LabelHeight);

        // 右上角显示当前敌人 AI 状态与快捷键提示。
        Color previousColor = GUI.backgroundColor;
        GUI.backgroundColor = aiEnabled ? new Color(0.3f, 0.85f, 0.45f, 0.9f) : new Color(0.85f, 0.45f, 0.3f, 0.9f);
        GUI.Box(rect, label, labelStyle);
        GUI.backgroundColor = previousColor;
    }

    public void ToggleAi()
    {
        SetAiEnabled(!aiEnabled);
    }

    public void SetAiEnabled(bool enabled)
    {
        aiEnabled = enabled;

        // 批量同步场上所有敌人的决策开关。
        MechaEnemy[] enemies = FindObjectsByType<MechaEnemy>(FindObjectsInactive.Include);
        for (int i = 0; i < enemies.Length; i++)
        {
            enemies[i].AiEnabled = aiEnabled;
        }
    }
}
