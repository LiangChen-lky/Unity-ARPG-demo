using UnityEngine;

/// <summary>
/// M0 阶段的速度/档位读数：把状态机当前的水平与垂直速度、档位、油门、垂直意图、机体高度和状态名画在屏幕上。
/// 用 OnGUI 而不是 Canvas，是为了不引入任何 UI 资产，本轮结束即可整个删除；
/// 它只读不写，不参与任何移动解算，也不订阅任何输入——项目是 Input System 独占后端
/// （activeInputHandler = 1），调试开关做成序列化字段而不是检测按键，避免绕开单一输入所有者。
/// </summary>
[RequireComponent(typeof(MechaPlayer))]
public class MechaDebugHud : MonoBehaviour
{
    [field: Header("Debug HUD")]
    [field: SerializeField] public bool ShowHud { get; private set; } = true;

    // 面板位置与尺寸固定，避免 OnGUI 每帧重新构造。
    private static readonly Rect PanelRect = new Rect(12f, 12f, 460f, 220f);

    private MechaPlayer player;

    // 样式只构造一次，避免 OnGUI 每帧产生分配。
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

        // 深色底衬，保证在亮色地面与天空上也读得清。
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(PanelRect, Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.Label(PanelRect, BuildText(), style);
    }

    // 逐行拼接而不是字符串插值，与项目其余代码的写法保持一致。
    // 读数只来自「本帧意图」与刚体，HUD 只读不写，也不参与任何判定。
    private string BuildText()
    {
        Vector3 velocity = player.Rigidbody.linearVelocity;
        Vector3 horizontalVelocity = new Vector3(velocity.x, 0f, velocity.z);
        MechaIntent intent = player.MovementStateMachine.ReusableData.Intent;

        return "水平速度 : " + horizontalVelocity.magnitude.ToString("0.00") + " m/s\n"
            + "垂直速度 : " + velocity.y.ToString("0.00") + " m/s\n"
            + "档位     : " + DescribeSpeedTier(intent.Tier) + "\n"
            + "油门     : " + (intent.ThrottleHeld ? "按住" : "松开") + "\n"
            + "垂直意图 : " + DescribeVerticalIntent(intent.Vertical) + "\n"
            + "机体高度 : " + player.Rigidbody.position.y.ToString("0.000") + "\n"
            + "贴地     : " + (player.Thruster.IsGrounded ? "是" : "否") + "\n"
            + "状态     : " + player.MovementStateMachine.CurrentStateName;
    }

    // 档位现在是映射层判定好的意图，HUD 只负责翻译成文字，不再自己比阈值。
    private static string DescribeSpeedTier(SpeedTier tier)
    {
        switch (tier)
        {
            case SpeedTier.Idle:
                return "0 Idle";

            case SpeedTier.Walk:
                return "1 Walk";

            case SpeedTier.Run:
                return "2 Run";

            default:
                return "3 Boost";
        }
    }

    // 垂直意图与油门本阶段仍没有物理消费者（升力 / 缓降是 M2 的事），
    // 这两行是它们目前唯一能被观察到的地方：按 Space / 左 Ctrl / Shift 能看到翻转。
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
