using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 按钮悬停 Focus 动画（挂在按钮节点上，任何按钮开箱即用）：
///   · 鼠标移入：Focus 节点激活并播放弹出动画（缩放弹入 + 淡入），按钮本体可轻微放大
///   · 鼠标移出：Focus 播放退出动画（缩小淡出）后自动隐藏
///   · Focus 节点留空 = 自动找子物体里名为 "Focus" 的节点（含深层子物体）
///   · 纯代码缓动，不依赖 Animator / DOTween；FocusIn / FocusOut 也可外部手动调用
/// </summary>
[DisallowMultipleComponent]
public class UIButtonFocus : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Header("Focus 节点")]
    [Tooltip("悬停时弹出的 Focus 节点；留空自动找子物体里名为 \"Focus\" 的节点（含深层）")]
    public GameObject focusObject;

    [Header("Focus 弹出动画")]
    [Tooltip("弹入时间（秒）")]
    public float inDuration = 0.15f;

    [Tooltip("弹出时间（秒）")]
    public float outDuration = 0.1f;

    [Tooltip("弹入起始缩放（0.6 = 从 60% 弹出来）")]
    public float inStartScale = 0.6f;

    [Tooltip("弹出过冲倍率（1.08 = 弹到 108% 再回落到 100%）")]
    public float overshoot = 1.08f;

    [Header("按钮本体")]
    [Tooltip("悬停时按钮本体放大的倍率（1 = 不放大）")]
    public float buttonScale = 1.05f;

    [Tooltip("按钮本体放大 / 缩回的时间（秒）")]
    public float buttonScaleTime = 0.12f;

    // ---------------- 运行时 ----------------

    CanvasGroup focusGroup;    // Focus 的淡入淡出载体（没有就自动补，不动其它表现）
    RectTransform focusRect;
    RectTransform selfRect;
    Coroutine focusRoutine;
    Coroutine scaleRoutine;
    Vector3 baseScale = Vector3.one;
    bool focused;
    bool cached;

    void Awake()
    {
        selfRect = transform as RectTransform;
        if (selfRect != null) baseScale = selfRect.localScale;

        CacheFocus();
        if (focusObject != null) focusObject.SetActive(false);
    }

    void OnDisable()
    {
        // 面板被关掉时也要复位，防止下次打开按钮卡在放大 / Focus 常亮
        if (focusRoutine != null) { StopCoroutine(focusRoutine); focusRoutine = null; }
        if (scaleRoutine != null) { StopCoroutine(scaleRoutine); scaleRoutine = null; }

        if (focusObject != null) focusObject.SetActive(false);
        if (selfRect != null) selfRect.localScale = baseScale;
        focused = false;
    }

    void CacheFocus()
    {
        if (cached) return;
        cached = true;

        if (focusObject == null)
        {
            Transform t = FindDeepChild(transform, "Focus");
            if (t != null) focusObject = t.gameObject;
        }

        if (focusObject == null) return;

        focusRect = focusObject.transform as RectTransform;
        focusGroup = focusObject.GetComponent<CanvasGroup>();
        if (focusGroup == null) focusGroup = focusObject.AddComponent<CanvasGroup>();
    }

    // ---------------- 事件入口 ----------------

    public void OnPointerEnter(PointerEventData eventData) { FocusIn(); }

    public void OnPointerExit(PointerEventData eventData) { FocusOut(); }

    /// <summary>进入 Focus（悬停 / 手柄选中时可手动调用）</summary>
    public void FocusIn()
    {
        if (focused) return;
        focused = true;

        CacheFocus();

        if (focusObject != null && !focusObject.activeSelf) focusObject.SetActive(true);

        if (focusRoutine != null) StopCoroutine(focusRoutine);
        focusRoutine = StartCoroutine(FocusAnim(true));

        if (buttonScale != 1f)
        {
            if (scaleRoutine != null) StopCoroutine(scaleRoutine);
            scaleRoutine = StartCoroutine(ScaleAnim(true));
        }
    }

    /// <summary>退出 Focus</summary>
    public void FocusOut()
    {
        if (!focused) return;
        focused = false;

        if (focusRoutine != null) StopCoroutine(focusRoutine);
        focusRoutine = StartCoroutine(FocusAnim(false));

        if (buttonScale != 1f)
        {
            if (scaleRoutine != null) StopCoroutine(scaleRoutine);
            scaleRoutine = StartCoroutine(ScaleAnim(false));
        }
    }

    // ---------------- 动画 ----------------

    IEnumerator FocusAnim(bool into)
    {
        if (focusRect == null || focusGroup == null) yield break;

        float duration = Mathf.Max(0.01f, into ? inDuration : outDuration);
        float t = 0f;

        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / duration);

            if (into)
            {
                focusGroup.alpha = k;
                float scale = Mathf.LerpUnclamped(inStartScale, 1f, EaseOutBack(k));
                focusRect.localScale = Vector3.one * scale;
            }
            else
            {
                focusGroup.alpha = 1f - k;
                float scale = Mathf.Lerp(1f, inStartScale, k);
                focusRect.localScale = Vector3.one * scale;
            }

            yield return null;
        }

        if (into)
        {
            focusGroup.alpha = 1f;
            focusRect.localScale = Vector3.one;
        }
        else
        {
            focusGroup.alpha = 0f;
            if (focusObject != null) focusObject.SetActive(false);
        }

        focusRoutine = null;
    }

    IEnumerator ScaleAnim(bool grow)
    {
        if (selfRect == null) yield break;

        float duration = Mathf.Max(0.01f, buttonScaleTime);
        float t = 0f;
        Vector3 from = selfRect.localScale;
        Vector3 to = baseScale * (grow ? buttonScale : 1f);

        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / duration);
            selfRect.localScale = Vector3.Lerp(from, to, 1f - (1f - k) * (1f - k));   // EaseOutQuad
            yield return null;
        }

        selfRect.localScale = to;
        scaleRoutine = null;
    }

    /// <summary>缓出带回弹；overshoot 控制回弹幅度（1 = 无回弹）</summary>
    float EaseOutBack(float k)
    {
        float c1 = (overshoot - 1f) * 10f;
        float c3 = c1 + 1f;
        float km = k - 1f;
        return 1f + c3 * km * km * km + c1 * km * km;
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
