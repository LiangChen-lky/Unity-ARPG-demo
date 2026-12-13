using UnityEngine;

[RequireComponent(typeof(MechaPlayer))]
public class MechaDebugHud : MonoBehaviour
{
    [field: Header("Debug HUD")]
    [field: SerializeField] public bool ShowHud { get; private set; } = true;

    private static readonly Rect PanelRect = new Rect(12f, 12f, 460f, 250f);

    private MechaPlayer player;

    private GUIStyle style;

    private void Awake()
    {
        player = GetComponent<MechaPlayer>();
    }

    private void OnGUI()
    {
        if (!ShowHud)
        {
            return;
        }

        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label);
            style.fontSize = 16;
            style.normal.textColor = Color.white;
        }

        // 深色底衬。
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(PanelRect, Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.Label(PanelRect, BuildText(), style);
    }

    // 读数只来自本帧意图与刚体，只读不写。
    private string BuildText()
    {
        Vector3 velocity = player.Rigidbody.linearVelocity;
        Vector3 horizontalVelocity = new Vector3(velocity.x, 0f, velocity.z);
        MechaIntent intent = player.RuntimeData.Intent;

        return "水平速度 : " + horizontalVelocity.magnitude.ToString("0.00") + " m/s\n"
            + "垂直速度 : " + velocity.y.ToString("0.00") + " m/s\n"
            + "档位请求 : " + DescribeGear(intent.Gear) + "\n"
            + "档位速度 : " + player.RuntimeData.HorizontalSpeed.ToString("0.00") + " m/s\n"
            + "油门     : " + (intent.ThrottleHeld ? "按住" : "松开") + "\n"
            + "垂直意图 : " + DescribeVerticalIntent(intent.Vertical) + "\n"
            + "垂直政策 : " + player.RuntimeData.VerticalPolicy + "\n"
            + "机体高度 : " + player.Rigidbody.position.y.ToString("0.000") + "\n"
            + "贴地     : " + (player.Thruster.IsGrounded ? "是" : "否") + "\n"
            // 拼接状态与生命值显示。
            + "状态     : " + player.MovementStateMachine.CurrentStateName + "\n"
            + "生命     : " + player.Stats.CurrentHealth.ToString("0") + "/" + player.Stats.MaxHealth.ToString("0")
            + (player.IsDown ? "（倒地）" : "");
    }

    private static string DescribeGear(MoveGear gear)
    {
        switch (gear)
        {
            case MoveGear.Idle:
                return "待机";

            case MoveGear.Walk:
                return "走";

            case MoveGear.Run:
                return "跑";

            default:
                return gear.ToString();
        }
    }

    private static string DescribeVerticalIntent(VerticalIntent vertical)
    {
        switch (vertical)
        {
            case VerticalIntent.Ascend:
                return "上升";

            case VerticalIntent.Descend:
                return "下压";

            default:
                return "无";
        }
    }
}
