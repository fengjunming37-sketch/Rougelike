using UnityEngine;

/// <summary>
/// 挂在 UI 元素上（血条、名字、飘字），让它每帧跟着一个场景物体走。
/// 要求：本物体在某个 Canvas 下，锚点居中（Anchor Min = Max = 0.5）。
/// 目标跑到主相机背后时自动隐藏（只关 CanvasGroup 的 alpha，不关物体，避免打断别的逻辑）。
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class UIFollowWorld : MonoBehaviour
{
    [Tooltip("要跟随的场景物体")]
    public Transform target;

    [Tooltip("世界坐标偏移，比如头顶 (0, 1.2, 0)")]
    public Vector3 worldOffset = new Vector3(0f, 1f, 0f);

    [Tooltip("屏幕上再额外偏移（UI 像素，按 Canvas 缩放后）")]
    public Vector2 uiOffset;

    [Tooltip("留空 = Camera.main（主相机）")]
    public Camera worldCamera;

    RectTransform rect;
    RectTransform parentRect;
    CanvasGroup group;

    void Awake()
    {
        rect = (RectTransform)transform;
        parentRect = rect.parent as RectTransform;
        group = GetComponent<CanvasGroup>();
    }

    void LateUpdate()
    {
        if (target == null || parentRect == null) return;

        bool visible = UICameraUtil.WorldToUILocal(target.position + worldOffset, parentRect, out Vector2 local, worldCamera);
        if (visible) rect.localPosition = local + uiOffset;
        if (group != null) group.alpha = visible ? 1f : 0f;
    }
}
