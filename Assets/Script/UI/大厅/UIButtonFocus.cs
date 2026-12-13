using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 按钮悬停 Focus 动画（挂在按钮节点上，DOTween 驱动）：
///   · 移入：Normal 层淡出缩小，Focus 层淡入弹起（OutBack），两层交叉过渡，不是突然切换
///   · 移出：Focus 层淡出缩回，Normal 层平滑淡回，结束后 Focus 自动隐藏
///   · 按钮本体悬停时弹性放大（buttonScale，1 = 不放大）
///   · Normal / Focus 节点留空自动在子物体里找 "Normal" / "Focus"（含深层）；
///     只有 Focus 没有 Normal 的按钮同样兼容
///   · 动画用非缩放时间（暂停菜单里也能流畅切换），OnDisable 自动杀动画并复位
/// </summary>
[DisallowMultipleComponent]
public class UIButtonFocus : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Header("节点（留空自动查找子物体里的 Normal / Focus）")]
    public GameObject normalObject;
    public GameObject focusObject;

    [Header("过渡动画")]
    [Tooltip("进入 Focus 的过渡时间（秒）")]
    public float enterDuration = 0.18f;

    [Tooltip("退回 Normal 的过渡时间（秒）")]
    public float exitDuration = 0.12f;

    [Tooltip("悬停时按钮本体放大的倍率（1 = 不放大）")]
    public float buttonScale = 1.06f;

    // ---------------- 运行时 ----------------

    CanvasGroup normalGroup;   // 淡入淡出载体（没有就自动补）
    CanvasGroup focusGroup;
    RectTransform normalRect;
    RectTransform focusRect;
    RectTransform selfRect;

    Vector3 baseScale = Vector3.one;
    Sequence seq;
    bool focused;
    bool cached;

    void Awake()
    {
        selfRect = transform as RectTransform;
        if (selfRect != null) baseScale = selfRect.localScale;

        Cache();
        ResetVisuals();
    }

    void OnDisable()
    {
        // 面板关闭 / 对象失活时杀掉动画并复位，防止下次打开卡在中间态
        KillSeq();
        ResetVisuals();
        focused = false;
    }

    void OnDestroy()
    {
        KillSeq();
    }

    // ---------------- 事件入口 ----------------

    public void OnPointerEnter(PointerEventData eventData) { FocusIn(); }

    public void OnPointerExit(PointerEventData eventData) { FocusOut(); }

    /// <summary>进入 Focus（悬停 / 手柄选中时可手动调用）</summary>
    public void FocusIn()
    {
        if (focused) return;
        focused = true;

        Cache();
        KillSeq();

        // Focus 层亮起：从 85% 弹入
        if (focusObject != null && !focusObject.activeSelf) focusObject.SetActive(true);
        if (focusRect != null) focusRect.localScale = Vector3.one * 0.85f;

        seq = DOTween.Sequence().SetUpdate(true);

        if (focusGroup != null)
            seq.Join(focusGroup.DOFade(1f, enterDuration).SetEase(Ease.OutQuad));
        if (focusRect != null)
            seq.Join(focusRect.DOScale(1f, enterDuration).SetEase(Ease.OutBack));

        // Normal 层淡出缩小（稍快一点，交叉感更强）
        if (normalGroup != null)
            seq.Join(normalGroup.DOFade(0f, enterDuration * 0.6f).SetEase(Ease.OutQuad));
        if (normalRect != null)
            seq.Join(normalRect.DOScale(0.92f, enterDuration * 0.6f).SetEase(Ease.OutQuad));

        // 按钮本体弹性放大
        if (selfRect != null && !Mathf.Approximately(buttonScale, 1f))
            seq.Join(selfRect.DOScale(baseScale * buttonScale, enterDuration).SetEase(Ease.OutBack));

        // 过渡完成后 Normal 层省渲染
        seq.OnComplete(() =>
        {
            if (normalObject != null) normalObject.SetActive(false);
        });
    }

    /// <summary>退出 Focus</summary>
    public void FocusOut()
    {
        if (!focused) return;
        focused = false;

        Cache();
        KillSeq();

        // Normal 层先显示出来再淡入
        if (normalObject != null && !normalObject.activeSelf) normalObject.SetActive(true);

        seq = DOTween.Sequence().SetUpdate(true);

        if (focusGroup != null)
            seq.Join(focusGroup.DOFade(0f, exitDuration).SetEase(Ease.InQuad));
        if (focusRect != null)
            seq.Join(focusRect.DOScale(0.9f, exitDuration).SetEase(Ease.InQuad));

        if (normalGroup != null)
            seq.Join(normalGroup.DOFade(1f, exitDuration).SetEase(Ease.OutQuad));
        if (normalRect != null)
            seq.Join(normalRect.DOScale(1f, exitDuration).SetEase(Ease.OutBack));

        if (selfRect != null && !Mathf.Approximately(buttonScale, 1f))
            seq.Join(selfRect.DOScale(baseScale, exitDuration).SetEase(Ease.OutQuad));

        // 退完后 Focus 层省渲染
        seq.OnComplete(() =>
        {
            if (focusObject != null) focusObject.SetActive(false);
        });
    }

    // ---------------- 内部 ----------------

    void Cache()
    {
        if (cached) return;
        cached = true;

        if (normalObject == null)
        {
            Transform t = FindDeepChild(transform, "Normal");
            if (t != null) normalObject = t.gameObject;
        }

        if (focusObject == null)
        {
            Transform t = FindDeepChild(transform, "Focus");
            if (t != null) focusObject = t.gameObject;
        }

        normalRect = normalObject != null ? normalObject.transform as RectTransform : null;
        focusRect = focusObject != null ? focusObject.transform as RectTransform : null;
        normalGroup = GetOrAddGroup(normalObject);
        focusGroup = GetOrAddGroup(focusObject);
    }

    static CanvasGroup GetOrAddGroup(GameObject go)
    {
        if (go == null) return null;
        CanvasGroup group = go.GetComponent<CanvasGroup>();
        return group != null ? group : go.AddComponent<CanvasGroup>();
    }

    /// <summary>复位到常态：Normal 显示、Focus 隐藏、按钮原始缩放</summary>
    void ResetVisuals()
    {
        if (normalObject != null)
        {
            normalObject.SetActive(true);
            if (normalGroup != null) normalGroup.alpha = 1f;
            if (normalRect != null) normalRect.localScale = Vector3.one;
        }

        if (focusObject != null)
        {
            if (focusGroup != null) focusGroup.alpha = 0f;
            if (focusRect != null) focusRect.localScale = Vector3.one;
            focusObject.SetActive(false);
        }

        if (selfRect != null) selfRect.localScale = baseScale;
    }

    void KillSeq()
    {
        if (seq != null && seq.IsActive()) seq.Kill();
        seq = null;
    }

    // ---------------- 工具 ----------------

    /// <summary>在深层子物体里按名字找节点</summary>
    public static Transform FindDeepChild(Transform parent, string childName)
    {
        if (parent == null) return null;

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == childName) return child;

            Transform found = FindDeepChild(child, childName);
            if (found != null) return found;
        }
        return null;
    }
}
