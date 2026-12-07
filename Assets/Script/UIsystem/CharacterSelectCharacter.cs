using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 选角界面（CharacterSelect）的角色展示：
/// 把 UnitPlayer 实例生成到 Character 框里，并自动处理三件事——
///   · 尺寸：按 targetHeight 自动缩放 + 居中（UnitPlayer 是世界单位，直接拖进 UI 会小到看不见）
///   · 层级：自动加 SortingGroup，压在面板底图上（SpriteRenderer 不跟 Canvas 自动排序）
///   · 交互：禁用 PlayerMoveCS / Rigidbody2D，只保留 SPUM 待机动画
/// 用法：挂到 CharacterSelect 的 Character 节点上，把 UnitPlayer.prefab 拖到 Unit Player Prefab 字段，
///       运行即显示；换角色调 ApplySkin() / Next() / Prev()。
/// </summary>
public class CharacterSelectCharacter : MonoBehaviour
{
    [Header("角色")]
    [Tooltip("UnitPlayer 预制体（Assets/Prefabs/UnitPlayer/UnitPlayer.prefab）")]
    public UnitPlayer unitPlayerPrefab;

    [Tooltip("生成位置；留空 = 自己（Character 节点）")]
    public Transform characterRoot;

    [Header("展示")]
    [Tooltip("启动时自动生成")]
    public bool showOnAwake = true;

    [Tooltip("角色目标显示高度（UI 像素，Character 框约 422 高，留点边距）")]
    public float targetHeight = 380f;

    [Tooltip("展示时是否朝右（SPUM 素材默认朝左画）")]
    public bool faceRight = true;

    [Header("渲染层级")]
    [Tooltip("SortingGroup 的 sortingOrder；要压住面板底图就填「面板 Canvas 的 order + 1」")]
    public int sortingOrder = 10;

    [Header("皮肤切换（可选）")]
    [Tooltip("皮肤目录；配了之后 Next()/Prev() 按皮肤切换")]
    public PlayerSkinCatalog catalog;

    // 运行时
    UnitPlayer current;
    int skinIndex;

    /// <summary>当前展示的角色</summary>
    public UnitPlayer Current => current;

    void Start()
    {
        if (showOnAwake) Show();
    }

    /// <summary>生成（或重用）角色展示</summary>
    public UnitPlayer Show()
    {
        if (current != null) return current;

        if (unitPlayerPrefab == null)
        {
            Debug.LogWarning($"{name} : 没有指定 UnitPlayer 预制体", this);
            return null;
        }

        Transform root = characterRoot != null ? characterRoot : transform;
        current = Instantiate(unitPlayerPrefab, root);
        current.name = "UnitPlayer_Display";

        // 1. 只做展示：停掉移动 / 物理
        PlayerMoveCS move = current.GetComponent<PlayerMoveCS>();
        if (move != null)
        {
            move.enabled = false;
            move.SetFacing(faceRight);   // 朝向（禁用组件也能改 transform）
        }

        Rigidbody2D rb = current.GetComponent<Rigidbody2D>();
        if (rb != null) rb.simulated = false;

        // 2. 渲染层级（SpriteRenderer 不跟 Canvas 自动排序，SortingGroup 统一接管）
        SortingGroup group = current.GetComponent<SortingGroup>();
        if (group == null) group = current.gameObject.AddComponent<SortingGroup>();
        group.sortingOrder = sortingOrder;

        // 3. 缩放到 Character 框 + 居中
        FitToFrame(root);

        return current;
    }

    /// <summary>套用一套皮肤（换角色外观）</summary>
    public void ApplySkin(PlayerSkin skin)
    {
        if (skin == null) return;
        if (current == null) Show();
        if (current == null) return;

        skin.ApplyTo(current);
    }

    /// <summary>下一个皮肤（配了 catalog 才有效）</summary>
    public void Next() { StepSkin(1); }

    /// <summary>上一个皮肤</summary>
    public void Prev() { StepSkin(-1); }

    void StepSkin(int step)
    {
        if (catalog == null || catalog.Count == 0) return;

        skinIndex = (skinIndex + step + catalog.Count) % catalog.Count;
        ApplySkin(catalog.Get(skinIndex));
    }

    /// <summary>按目标高度缩放角色并居中（基于所有 SpriteRenderer 的包围盒）</summary>
    void FitToFrame(Transform frame)
    {
        if (current == null) return;

        Bounds bounds = GetSpriteBounds(current.gameObject);
        if (bounds.size.y <= 0.0001f) return;

        // 按高度等比缩放（保留 x 的翻转符号）
        float scale = targetHeight / bounds.size.y;
        Vector3 s = current.transform.localScale;
        current.transform.localScale = new Vector3(s.x * scale, s.y * scale, s.z);

        // 重新取包围盒，把角色中心移到框中心（世界坐标直接挪，Unity 自动换算局部值）
        bounds = GetSpriteBounds(current.gameObject);
        Vector3 delta = frame.position - bounds.center;
        current.transform.position += delta;
    }

    static Bounds GetSpriteBounds(GameObject go)
    {
        SpriteRenderer[] renderers = go.GetComponentsInChildren<SpriteRenderer>(true);
        if (renderers.Length == 0)
            return new Bounds(go.transform.position, Vector3.one);

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            b.Encapsulate(renderers[i].bounds);
        return b;
    }

    /// <summary>编辑器里快速预览效果</summary>
    [ContextMenu("生成预览")]
    void PreviewInEditor()
    {
        if (!Application.isPlaying) Show();
    }
}
