using UnityEngine;

/// <summary>
/// 主相机（场景）和 UI 相机（Canvas: Screen Space - Camera）之间的坐标转换。
///
///   // 血条 / 飘字跟着角色：世界坐标 → UI 父节点下的本地坐标
///   if (UICameraUtil.WorldToUILocal(role.position + Vector3.up, hpBar.parent as RectTransform, out var local))
///       hpBar.localPosition = local;
///
///   // UI 上某个按钮对应的世界坐标（比如从 UI 飞到场景里的特效起点）
///   Vector3 world = UICameraUtil.UIToWorld(iconRect, 0f);
///
/// 世界相机默认用 Camera.main（Tag = MainCamera 的主相机）；
/// UI 相机从 Canvas 自己身上取（Overlay 时为 null，RectTransformUtility 会按屏幕坐标处理），两种模式都能用。
/// </summary>
public static class UICameraUtil
{
    /// <summary>
    /// 某个 UI 元素所在 Canvas 用来渲染/点击的相机；Overlay 模式返回 null。
    /// </summary>
    public static Camera GetUICamera(Component uiElement)
    {
        if (uiElement == null) return null;
        Canvas canvas = uiElement.GetComponentInParent<Canvas>();
        if (canvas == null) return null;
        canvas = canvas.rootCanvas;
        return canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
    }

    /// <summary>
    /// 世界坐标 → 屏幕坐标（像素）。点在主相机背后时返回 false。
    /// </summary>
    public static bool WorldToScreen(Vector3 worldPos, out Vector2 screenPos, Camera worldCamera = null)
    {
        if (worldCamera == null) worldCamera = Camera.main;
        screenPos = Vector2.zero;
        if (worldCamera == null) return false;

        Vector3 sp = worldCamera.WorldToScreenPoint(worldPos);
        screenPos = sp;
        return sp.z >= 0f;
    }

    /// <summary>
    /// 世界坐标 → uiParent 下的本地坐标（赋给子物体的 localPosition / anchoredPosition 用，子物体锚点要居中）。
    /// 点在主相机背后时返回 false，调用方可以把 UI 隐藏。
    /// </summary>
    public static bool WorldToUILocal(Vector3 worldPos, RectTransform uiParent, out Vector2 localPos, Camera worldCamera = null)
    {
        localPos = Vector2.zero;
        if (uiParent == null) return false;
        if (!WorldToScreen(worldPos, out Vector2 screenPos, worldCamera)) return false;

        return RectTransformUtility.ScreenPointToLocalPointInRectangle(
            uiParent, screenPos, GetUICamera(uiParent), out localPos);
    }

    /// <summary>
    /// 屏幕坐标 → uiParent 下的本地坐标（比如鼠标位置放一个 UI 提示框）。
    /// </summary>
    public static bool ScreenToUILocal(Vector2 screenPos, RectTransform uiParent, out Vector2 localPos)
    {
        localPos = Vector2.zero;
        if (uiParent == null) return false;
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(
            uiParent, screenPos, GetUICamera(uiParent), out localPos);
    }

    /// <summary>
    /// UI 元素 → 屏幕坐标（像素）。
    /// </summary>
    public static Vector2 UIToScreen(RectTransform uiElement)
    {
        if (uiElement == null) return Vector2.zero;
        return RectTransformUtility.WorldToScreenPoint(GetUICamera(uiElement), uiElement.position);
    }

    /// <summary>
    /// UI 元素 → 场景世界坐标，落在 z = worldZ 的平面上（2D 场景一般传 0）。
    /// 主相机正交、透视都适用。
    /// </summary>
    public static Vector3 UIToWorld(RectTransform uiElement, float worldZ = 0f, Camera worldCamera = null)
    {
        return ScreenToWorld(UIToScreen(uiElement), worldZ, worldCamera);
    }

    /// <summary>
    /// 屏幕坐标 → 场景世界坐标，落在 z = worldZ 的平面上。
    /// </summary>
    public static Vector3 ScreenToWorld(Vector2 screenPos, float worldZ = 0f, Camera worldCamera = null)
    {
        if (worldCamera == null) worldCamera = Camera.main;
        if (worldCamera == null) return new Vector3(screenPos.x, screenPos.y, worldZ);

        Ray ray = worldCamera.ScreenPointToRay(screenPos);
        var plane = new Plane(Vector3.forward, new Vector3(0f, 0f, worldZ));
        if (plane.Raycast(ray, out float enter)) return ray.GetPoint(enter);

        // 射线和平面平行（相机没朝 z 轴看）时退回到相机前方 worldZ 距离
        Vector3 p = worldCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, Mathf.Abs(worldCamera.transform.position.z - worldZ)));
        p.z = worldZ;
        return p;
    }
}
