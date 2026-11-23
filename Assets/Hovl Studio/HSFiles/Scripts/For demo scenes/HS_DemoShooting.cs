using System.Collections;
using System.Collections.Generic;
using System.Runtime.Serialization.Formatters;
using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class HS_DemoShooting : MonoBehaviour
{
    [Header("Fire rate")]
    private int Prefab;
    [Range(0.0f, 1.0f)]
    public float fireRate = 0.1f;
    private float fireCountdown = 0f;

    public GameObject FirePoint;
    public Camera Cam;

    //How far you can point raycast for projectiles
    public float MaxLength;
    public GameObject[] Prefabs;

    private Ray RayMouse;
    private Vector3 direction;
    private Quaternion rotation;

    //Double-click protection
    private float buttonSaver = 0f;

    //光标被锁定时 position 会冻结，改用 delta 累积一个虚拟光标
    private Vector2 virtualCursor;
    private bool virtualCursorReady;

    //For Camera shake 
    public Animation camAnim;

    //屏幕左上角显示当前弹丸名，OnGUI 不依赖 Canvas 与 TextMeshPro
    void OnGUI()
    {
        if (Prefabs == null || Prefabs.Length == 0)
        {
            return;
        }

        GameObject current = Prefabs[Prefab];
        string label = (Prefab + 1) + " / " + Prefabs.Length + "    " + (current == null ? "(空)" : current.name);

        GUIStyle style = new GUIStyle(GUI.skin.label);
        style.fontSize = 22;
        style.normal.textColor = Color.white;

        Rect box = new Rect(16f, 16f, 520f, 44f);
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(box.x + 12f, box.y + 8f, box.width, box.height), label, style);
    }

    void Start()
    {
        Counter(0);
    }

    //光标锁定时用 delta 累积，未锁定时直接用绝对坐标
    Vector2 ReadPointer(Mouse mouse)
    {
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            virtualCursorReady = false;
            return mouse.position.ReadValue();
        }

        if (!virtualCursorReady)
        {
            virtualCursor = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            virtualCursorReady = true;
        }

        virtualCursor += mouse.delta.ReadValue();
        virtualCursor.x = Mathf.Clamp(virtualCursor.x, 0f, Screen.width);
        virtualCursor.y = Mathf.Clamp(virtualCursor.y, 0f, Screen.height);
        return virtualCursor;
    }

    void Update()
    {
        var mouse = Mouse.current;
        var keyboard = Keyboard.current;
        if (mouse == null || keyboard == null) return;

        //Single shoot
        if (mouse.leftButton.wasPressedThisFrame)
        {
            camAnim.Play(camAnim.clip.name);
            Instantiate(Prefabs[Prefab], FirePoint.transform.position, FirePoint.transform.rotation);
        }

        //Fast shooting
        if (mouse.rightButton.isPressed && fireCountdown <= 0f)
        {
            Instantiate(Prefabs[Prefab], FirePoint.transform.position, FirePoint.transform.rotation);
            fireCountdown = 0;
            fireCountdown += fireRate;
        }
        fireCountdown -= Time.deltaTime;

        //To change projectiles
        if (keyboard.aKey.isPressed && buttonSaver >= 0.4f)// left button
        {
            buttonSaver = 0f;
            Counter(-1);
        }
        if (keyboard.dKey.isPressed && buttonSaver >= 0.4f)// right button
        {
            buttonSaver = 0f;
            Counter(+1);
        }
        buttonSaver += Time.deltaTime;

        //To rotate fire point
        if (Cam != null)
        {
            RaycastHit hit;
            RayMouse = Cam.ScreenPointToRay(ReadPointer(mouse));
            if (Physics.Raycast(RayMouse.origin, RayMouse.direction, out hit, MaxLength))
            {
                RotateToMouseDirection(gameObject, hit.point);
            }
        }
        else
        {
            Debug.Log("No camera");
        }
    }

    // To change prefabs (count - prefab number)
    void Counter(int count)
    {
        Prefab += count;
        if (Prefab > Prefabs.Length - 1)
        {
            Prefab = 0;
        }
        else if (Prefab < 0)
        {
            Prefab = Prefabs.Length - 1;
        }
    }

    //To rotate fire point
    void RotateToMouseDirection(GameObject obj, Vector3 destination)
    {
        direction = destination - obj.transform.position;
        rotation = Quaternion.LookRotation(direction);
        obj.transform.localRotation = Quaternion.Lerp(obj.transform.rotation, rotation, 1);
    }
}
