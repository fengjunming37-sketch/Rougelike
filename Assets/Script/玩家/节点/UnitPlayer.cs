using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class UnitNode
{
    [Tooltip("列表/UI 里显示的名字；留空时自动使用节点物体名")]
    public string NodeName;

    [Tooltip("该节点当前的 Sprite（由 SpriteRenderer 同步，一般不用手改）")]
    public Sprite NodeSprite;

    [Tooltip("要参与换装的节点：从层级里把节点物体拖进来")]
    public Transform NodeTransform;

    [Tooltip("节点类型：决定 Spriteview 里显示哪一类部件（None = 显示全部）")]
    public UnitNodeType NodeType = UnitNodeType.None;

    [Tooltip("该节点的颜色：会应用到 SpriteRenderer.color，可用于换色")]
    public Color NodeColor = Color.white;

    // 是否已经从渲染器读取过初始颜色（避免覆盖原角色配色）
    [SerializeField, HideInInspector] private bool colorInitialized;

    [System.NonSerialized] public SpriteRenderer spriteRenderer;

    public bool HasSprite => NodeSprite != null;

    /// <summary>取节点的 SpriteRenderer（带缓存）</summary>
    public SpriteRenderer GetRenderer()
    {
        if (NodeTransform == null)
        {
            spriteRenderer = null;
            return null;
        }

        if (spriteRenderer == null || spriteRenderer.transform != NodeTransform)
        {
            spriteRenderer = NodeTransform.GetComponent<SpriteRenderer>();
        }
        return spriteRenderer;
    }

    /// <summary>替换该节点的 Sprite（同时更新数据与场景里的 SpriteRenderer）</summary>
    public void SetSprite(Sprite sprite)
    {
        NodeSprite = sprite;

        SpriteRenderer sr = GetRenderer();
        if (sr != null) sr.sprite = sprite;
    }

    /// <summary>设置该节点的颜色（同时更新数据与场景里的 SpriteRenderer）</summary>
    public void SetColor(Color color)
    {
        NodeColor = color;
        colorInitialized = true;

        SpriteRenderer sr = GetRenderer();
        if (sr != null) sr.color = color;
    }

    /// <summary>
    /// 同步颜色：
    /// 第一次（还没记录过颜色）从渲染器读取，之后把 NodeColor 应用回渲染器。
    /// 这样不会覆盖角色原本的配色。
    /// </summary>
    public void SyncColor()
    {
        SpriteRenderer sr = GetRenderer();
        if (sr == null) return;

        if (!colorInitialized)
        {
            NodeColor = sr.color;
            colorInitialized = true;
        }
        else
        {
            sr.color = NodeColor;
        }
    }
}

/// <summary>
/// 角色换装节点的持有者。
/// 节点由使用者在检查器里手动添加：
///   unitNodes = 换装节点（可替换部件）
///   bodyNodes = 身体节点（Body / Head / Eyes / Hair 等基础部件）
/// 脚本不会自动扫描层级。
/// </summary>
public class UnitPlayer : MonoBehaviour
{
    [Header("节点数据（手动添加）")]
    [Tooltip("点 + 添加条目，然后把要换装的节点物体从层级拖到 Node Transform")]
    public List<UnitNode> unitNodes = new List<UnitNode>();

    [Tooltip("Awake 时自动同步节点名 / 当前 Sprite（只同步已有条目，不增删）")]
    public bool syncOnAwake = true;

    [Header("身体节点（手动添加）")]
    [Tooltip("身体相关节点（Body / Head / Eyes / Hair 等），和上面换装节点分开管理")]
    public List<UnitNode> bodyNodes = new List<UnitNode>();

    void Awake()
    {
        if (syncOnAwake) SyncNodes();
    }

    // 检查器里拖动 / 修改时，自动补全名字和当前 Sprite
    void OnValidate()
    {
        if (unitNodes == null) unitNodes = new List<UnitNode>();
        if (bodyNodes == null) bodyNodes = new List<UnitNode>();

        ValidateNodeList(unitNodes);
        ValidateNodeList(bodyNodes);
    }

    void ValidateNodeList(List<UnitNode> list)
    {
        if (list == null) return;

        for (int i = 0; i < list.Count; i++)
        {
            UnitNode node = list[i];
            if (node == null || node.NodeTransform == null) continue;

            if (string.IsNullOrEmpty(node.NodeName))
                node.NodeName = node.NodeTransform.name;

            SpriteRenderer sr = node.GetRenderer();
            if (sr != null) node.NodeSprite = sr.sprite;
            node.SyncColor();
        }
    }

    /// <summary>
    /// 同步所有已添加条目的名称、Sprite 与颜色（unitNodes + bodyNodes，不增删节点）。
    /// 注意：不会自动扫描层级，节点必须手动添加到列表里。
    /// </summary>
    [ContextMenu("同步节点数据")]
    public void SyncNodes()
    {
        SyncNodeList(unitNodes, "unitNodes");
        SyncNodeList(bodyNodes, "bodyNodes");
    }

    /// <summary>只同步身体节点（bodyNodes）</summary>
    [ContextMenu("同步身体节点数据")]
    public void SyncBodyNodes()
    {
        SyncNodeList(bodyNodes, "bodyNodes");
    }

    void SyncNodeList(List<UnitNode> list, string listName)
    {
        if (list == null) return;

        HashSet<Transform> used = new HashSet<Transform>();

        for (int i = 0; i < list.Count; i++)
        {
            UnitNode node = list[i];
            if (node == null) continue;

            if (node.NodeTransform == null)
            {
                Debug.LogWarning($"{name} : {listName}[{i}] 没有指定 Node Transform，已跳过", this);
                continue;
            }

            if (!used.Add(node.NodeTransform))
            {
                Debug.LogWarning($"{name} : 节点「{node.NodeTransform.name}」在 {listName} 里重复添加（{listName}[{i}]）", this);
            }

            if (string.IsNullOrEmpty(node.NodeName))
                node.NodeName = node.NodeTransform.name;

            SpriteRenderer sr = node.GetRenderer();
            if (sr == null)
            {
                Debug.LogWarning($"{name} : 节点「{node.NodeTransform.name}」上没有 SpriteRenderer", this);
                continue;
            }

            node.NodeSprite = sr.sprite;
            node.SyncColor();
        }
    }

    /// <summary>已配置好的有效节点数量</summary>
    public int ValidNodeCount
    {
        get
        {
            int count = 0;
            if (unitNodes == null) return 0;
            for (int i = 0; i < unitNodes.Count; i++)
            {
                if (unitNodes[i] != null && unitNodes[i].NodeTransform != null) count++;
            }
            return count;
        }
    }

    /// <summary>按名字查找第一个节点</summary>
    public UnitNode GetNode(string nodeName)
    {
        if (unitNodes == null) return null;
        return unitNodes.Find(n => n != null && n.NodeName == nodeName);
    }

    /// <summary>按名字查找所有同名节点（如 Back、Front、P_Head 会有重名）</summary>
    public List<UnitNode> GetNodes(string nodeName)
    {
        if (unitNodes == null) return new List<UnitNode>();
        return unitNodes.FindAll(n => n != null && n.NodeName == nodeName);
    }

    /// <summary>按 Transform 反查节点</summary>
    public UnitNode GetNode(Transform nodeTransform)
    {
        if (unitNodes == null) return null;
        return unitNodes.Find(n => n != null && n.NodeTransform == nodeTransform);
    }

    /// <summary>取出所有已经指定了 Transform 的节点（供 UI 列表使用）</summary>
    public List<UnitNode> GetValidNodes()
    {
        return CollectValid(unitNodes);
    }

    /// <summary>取出所有已经指定了 Transform 的身体节点</summary>
    public List<UnitNode> GetValidBodyNodes()
    {
        return CollectValid(bodyNodes);
    }

    /// <summary>换装节点 + 身体节点的全部有效节点</summary>
    public List<UnitNode> GetAllValidNodes()
    {
        List<UnitNode> list = GetValidNodes();
        list.AddRange(GetValidBodyNodes());
        return list;
    }

    /// <summary>按名字查找身体节点</summary>
    public UnitNode GetBodyNode(string nodeName)
    {
        if (bodyNodes == null) return null;
        return bodyNodes.Find(n => n != null && n.NodeName == nodeName);
    }

    /// <summary>按 Transform 反查身体节点</summary>
    public UnitNode GetBodyNode(Transform nodeTransform)
    {
        if (bodyNodes == null) return null;
        return bodyNodes.Find(n => n != null && n.NodeTransform == nodeTransform);
    }

    /// <summary>有效身体节点数量</summary>
    public int ValidBodyNodeCount
    {
        get { return CollectValid(bodyNodes).Count; }
    }

    // ---------------- 外观同步（UI 展示模特用） ----------------

    struct LookPair
    {
        public SpriteRenderer from;
        public SpriteRenderer to;
    }

    UnitPlayer lookSource;
    readonly List<LookPair> lookPairs = new List<LookPair>();

    /// <summary>
    /// 把另一个角色的外观照搬过来：皮肤、衣服、武器、盾等所有部件的图和颜色。
    /// 按节点路径一一对应，两边要用同一套骨架。只改有变化的部件，可以每帧调用。
    /// </summary>
    public void CopyLookFrom(UnitPlayer source)
    {
        if (source == null || source == this) return;

        if (lookSource != source)
        {
            lookSource = source;
            BuildLookPairs(source.transform, "");
        }

        for (int i = 0; i < lookPairs.Count; i++)
        {
            SpriteRenderer from = lookPairs[i].from;
            SpriteRenderer to = lookPairs[i].to;
            if (from == null || to == null) continue;

            if (to.enabled != from.enabled) to.enabled = from.enabled;
            if (to.sprite == from.sprite && to.color == from.color) continue;

            // 登记过的节点走节点接口，节点数据一起更新
            UnitNode node = GetNode(to.transform) ?? GetBodyNode(to.transform);
            if (node != null)
            {
                node.SetSprite(from.sprite);
                node.SetColor(from.color);
            }
            else
            {
                to.sprite = from.sprite;
                to.color = from.color;
            }
        }
    }

    void BuildLookPairs(Transform parent, string parentPath)
    {
        if (parentPath.Length == 0) lookPairs.Clear();

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            string path = parentPath.Length == 0 ? child.name : parentPath + "/" + child.name;

            SpriteRenderer from = child.GetComponent<SpriteRenderer>();
            if (from != null)
            {
                Transform match = transform.Find(path);
                SpriteRenderer to = match != null ? match.GetComponent<SpriteRenderer>() : null;
                if (to != null) lookPairs.Add(new LookPair { from = from, to = to });
            }

            BuildLookPairs(child, path);
        }
    }

    static List<UnitNode> CollectValid(List<UnitNode> source)
    {
        List<UnitNode> list = new List<UnitNode>();
        if (source == null) return list;

        for (int i = 0; i < source.Count; i++)
        {
            UnitNode node = source[i];
            if (node != null && node.NodeTransform != null) list.Add(node);
        }
        return list;
    }
}
