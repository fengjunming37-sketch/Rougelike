using UnityEngine;
using UnityEngine.EventSystems;

[ExecuteAlways]
[RequireComponent(typeof(RectTransform))]
public sealed class HeroPageLayout : UIBehaviour
{
    [SerializeField] private RectTransform content;
    private static readonly Vector2 DesignSize = new Vector2(1920f, 1080f);

    protected override void OnEnable()
    {
        base.OnEnable();
        FitContent();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        FitContent();
    }

    private void FitContent()
    {
        if (!content || !isActiveAndEnabled) return;
        Vector2 size = ((RectTransform)transform).rect.size;
        float scale = Mathf.Min(size.x / DesignSize.x, size.y / DesignSize.y);
        if (scale <= 0f) return;

        // Children lay out in design units while the frame fills the viewport.
        content.sizeDelta = size / scale;
        content.localScale = new Vector3(scale, scale, 1f);
    }
}
