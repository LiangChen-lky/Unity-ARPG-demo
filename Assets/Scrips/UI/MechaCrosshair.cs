using System;
using UnityEngine;
using UnityEngine.UI;

// 屏幕准星：中心十字常驻并按枪口方向固定，锁定标记跟随当前目标。
[DefaultExecutionOrder(100)]
public class MechaCrosshair : MonoBehaviour
{
    [field: SerializeField] public MechaPlayer Player { get; private set; }

    [field: SerializeField] public Image[] Parts { get; private set; }

    [field: SerializeField] public RectTransform Marker { get; private set; }

    [field: SerializeField] public Color IdleColor { get; private set; } = new Color(0f, 0f, 0f, 0.6f);

    [field: SerializeField] public Color SoftColor { get; private set; } = new Color(1f, 1f, 1f, 0.5f);

    [field: SerializeField] public Color LockedColor { get; private set; } = new Color(1f, 0.8f, 0.2f, 0.9f);

    [field: SerializeField, Min(0.01f)] public float MarkerSmoothTime { get; private set; } = 0.06f;

    [field: SerializeField, Min(0f)] public float MarkerHoldTime { get; private set; } = 0.15f;

    [field: SerializeField, Min(1f)] public float MarkerLockedScale { get; private set; } = 1.15f;

    private Camera viewCamera;
    private Canvas rootCanvas;
    private Image[] markerEdges;
    private Vector2 markerPosition;
    private Vector2 markerVelocity;
    private Vector2 previousWanted;
    private Targetable previousTarget;
    private bool hasPreviousWanted;
    private float holdRemaining;
    private bool hasMarker;
    private float markerScale;

    private void Awake()
    {
        if (Player == null)
        {
            throw new InvalidOperationException(nameof(MechaCrosshair) + " 未接线 " + nameof(MechaPlayer) + "，读不到锁定状态。");
        }

        if (Parts == null || Parts.Length == 0)
        {
            throw new InvalidOperationException(nameof(MechaCrosshair) + " 没有可改色的准星图元。");
        }

        if (Marker == null)
        {
            throw new InvalidOperationException(nameof(MechaCrosshair) + " 未接线 " + nameof(Marker) + "，锁定标记不会显示。");
        }

        viewCamera = Player.MainCameraTransform.GetComponent<Camera>();
        if (viewCamera == null)
        {
            throw new InvalidOperationException(
                nameof(MechaCrosshair) + " 的主相机上没有 " + nameof(Camera) + "，无法把目标投影到屏幕。");
        }

        Canvas parentCanvas = Marker.GetComponentInParent<Canvas>();
        if (parentCanvas == null)
        {
            throw new InvalidOperationException(nameof(MechaCrosshair) + " 的标记不在 Canvas 下，投影没有画布尺寸可用。");
        }

        rootCanvas = parentCanvas.rootCanvas;

        for (int i = 0; i < Parts.Length; i++)
        {
            Parts[i].color = IdleColor;
        }

        // 四角各由一个 L 形括号组成，共八个图元；颜色统一改，缓存在这里避免每帧查找。
        markerEdges = Marker.GetComponentsInChildren<Image>(true);
        if (markerEdges.Length == 0)
        {
            throw new InvalidOperationException(nameof(MechaCrosshair) + " 的 " + nameof(Marker) + " 下没有 Image，锁定标记不会显示。");
        }

        markerPosition = Vector2.zero;
        markerScale = 1f;
        ApplyMarker(IdleColor, 1f);
    }

    // 投影必须晚于 CinemachineBrain 写相机，否则标记会落后一帧。
    private void LateUpdate()
    {
        MechaLockOnController lockOn = Player.LockOnDriver.LockOnController;
        Targetable target = lockOn.CurrentTarget;

        UpdateMarker(target, lockOn.IsLockedOn);
    }

    private void UpdateMarker(Targetable target, bool isLockedOn)
    {
        Vector2 wanted = Vector2.zero;
        Color wantedColor;
        float wantedScale;

        if (target == null)
        {
            previousTarget = null;
            hasPreviousWanted = false;

            // 目标刚离开时先原地停一会，避免贴边徘徊导致标记在目标与中心之间来回飞。
            if (hasMarker && holdRemaining > 0f)
            {
                holdRemaining -= Time.deltaTime;
                ApplyMarker(SoftColor, 1f);
                return;
            }

            hasMarker = false;
            wantedColor = IdleColor;
            wantedScale = 1f;
        }
        else
        {
            hasMarker = true;
            holdRemaining = MarkerHoldTime;
            Vector2 projected = ProjectToCanvas(target.LockPoint.position);
            wantedColor = isLockedOn ? LockedColor : SoftColor;
            wantedScale = isLockedOn ? MarkerLockedScale : 1f;

            // 换目标时两个投影之差不是速度，先断开一帧再重新起算。
            if (target != previousTarget)
            {
                hasPreviousWanted = false;
                previousTarget = target;
            }

            // 平滑追匀速目标会恒定落后「屏幕速度 × 平滑时间」，按本帧位移把目标提前这个量补回来。
            wanted = projected;
            if (hasPreviousWanted && Time.deltaTime > 0f)
            {
                float lookAhead = Mathf.Max(0f, MarkerSmoothTime - Time.deltaTime * 0.5f);
                wanted = projected + (projected - previousWanted) / Time.deltaTime * lookAhead;
            }

            previousWanted = projected;
            hasPreviousWanted = true;
        }

        markerPosition = Vector2.SmoothDamp(markerPosition, wanted, ref markerVelocity, MarkerSmoothTime);
        ApplyMarker(wantedColor, wantedScale);
    }

    private Vector2 ProjectToCanvas(Vector3 worldPosition)
    {
        Vector3 viewport = viewCamera.WorldToViewportPoint(worldPosition);
        // anchoredPosition 是画布单位，必须用画布的 rect 而不是像素尺寸，否则缩放后偏移会随距离放大。
        Rect rect = ((RectTransform)rootCanvas.transform).rect;
        return new Vector2((viewport.x - 0.5f) * rect.width, (viewport.y - 0.5f) * rect.height);
    }

    private void ApplyMarker(Color color, float scale)
    {
        Marker.anchoredPosition = markerPosition;
        markerScale = Mathf.Lerp(markerScale, scale, 1f - Mathf.Exp(-Time.deltaTime / MarkerSmoothTime));
        Marker.localScale = new Vector3(markerScale, markerScale, 1f);

        for (int i = 0; i < markerEdges.Length; i++)
        {
            markerEdges[i].color = color;
        }
    }
}
