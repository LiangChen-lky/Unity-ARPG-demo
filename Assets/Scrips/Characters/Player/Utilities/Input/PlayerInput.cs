using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInput : MonoBehaviour
{
    public PlayerInputAction InputAction { get; private set; }
    public PlayerInputAction.PlayerActions PlayerActions { get; private set; }

    // 机娘的输入映射层要取 Mecha map。这里只增一个访问器，不碰 PlayerActions 与既有绑定，
    // 也不新建第二个 InputActionAsset 实例——「单一输入所有者」的边界靠这一点守住。
    public PlayerInputAction.MechaActions MechaActions { get; private set; }

    private void Awake()
    {
        EnsureInitialized();
    }

    private void OnEnable()
    {
        EnsureInitialized();
        InputAction.Enable();
    }

    private void OnDisable()
    {
        if (InputAction != null)
        {
            InputAction.Disable();
        }
    }

    public void EnsureInitialized()
    {
        if (InputAction != null)
        {
            return;
        }

        InputAction = new PlayerInputAction();
        PlayerActions = InputAction.Player;
        MechaActions = InputAction.Mecha;
    }

    public void DisableActionFor(InputAction action, float seconds)
    {
        StartCoroutine(DisableAction(action, seconds));
    }

    private IEnumerator DisableAction(InputAction action, float seconds)
    {
        action.Disable();

        yield return new WaitForSeconds(seconds);
        
        action.Enable();
    }
}
