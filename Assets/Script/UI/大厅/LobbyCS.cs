using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Lobby 界面主控：接入入口按钮 + 通过 UIcol 对象池开关面板。
///
/// 配置（检查器）：
///   每条 entry = 按钮 + 面板预制体
///   按钮留空时按 nodeName 在子树里自动查找；节点没 Button 组件会自动补一个
///
/// 点击行为：
///   面板未打开（包括被面板自己的关闭按钮关掉）→ UIcol.Spawn 生成（UIPanelBase 自动 Show）
///   面板已打开 → UIcol.Recycle 回收（UIPanelBase 自动 Hide）
///
/// 需要额外点击逻辑时，直接在按钮的 Button.onClick 里挂，不必走本脚本。
/// </summary>
public class LobbyCS : MonoBehaviour
{
    [System.Serializable]
    public class Entry
    {
        [Tooltip("按钮节点名（按钮字段留空时按这个名字在子树里找）")]
        public string nodeName;

        [Tooltip("入口按钮")]
        public Button button;

        [Tooltip("点击后要开关的面板预制体（不配置则点击只打 TODO 日志）")]
        public GameObject panelPrefab;

        [System.NonSerialized] public GameObject instance;
        [System.NonSerialized] public UnityEngine.Events.UnityAction cachedHandler;
    }

    [Header("入口配置")]
    public Entry[] entries = new Entry[]
    {
        new Entry { nodeName = "PveBtn"   },
        new Entry { nodeName = "HeroBtn"  },
        new Entry { nodeName = "PvpBtn"   },
        new Entry { nodeName = "CardBtn"  },
        new Entry { nodeName = "StoreBtn" },
    };

    [Header("悬停 Focus 动画")]
    [Tooltip("悬停时按钮本体放大的倍率（1 = 不放大）")]
    public float hoverButtonScale = 1.05f;

    [Tooltip("Focus 弹入动画时长（秒）")]
    public float focusAnimTime = 0.15f;

    void Start()
    {
        BindAll();
    }

    [ContextMenu("接入按钮")]
    public void BindAll()
    {
        foreach (Entry e in entries)
        {
            if (e == null) continue;
            BindEntry(e);
        }
    }

    void BindEntry(Entry e)
    {
        // 1. 按钮留空时按 nodeName 在子树里找
        if (e.button == null && !string.IsNullOrEmpty(e.nodeName))
        {
            Transform t = UIButtonFocus.FindDeepChild(transform, e.nodeName);
            // 兼容 StoreBtm 这种历史拼写
            if (t == null && e.nodeName == "StoreBtn")
            {
                t = UIButtonFocus.FindDeepChild(transform, "StoreBtm");
            }
            if (t != null)
            {
                e.button = t.GetComponent<Button>();
                // 节点没 Button 组件就补一个（表现交给 Focus，transition 关掉）
                if (e.button == null)
                {
                    e.button = t.gameObject.AddComponent<Button>();
                    e.button.transition = Selectable.Transition.None;
                }
            }
        }

        if (e.button == null)
        {
            Debug.LogWarning($"[Lobby] 没找到按钮「{e.nodeName}」", this);
            return;
        }

        // 2. 点击回调：开关面板（缓存 handler 才能正确 Remove，重复 BindAll 不会叠加）
        if (e.cachedHandler == null)
        {
            Entry captured = e;
            e.cachedHandler = () => OnClickEntry(captured);
        }
        e.button.onClick.RemoveListener(e.cachedHandler);
        e.button.onClick.AddListener(e.cachedHandler);

        // 3. 悬停 Focus 动画
        UIButtonFocus focus = e.button.GetComponent<UIButtonFocus>();
        if (focus == null) focus = e.button.gameObject.AddComponent<UIButtonFocus>();
        focus.buttonScale = hoverButtonScale;
        focus.enterDuration = focusAnimTime;
    }

    void OnClickEntry(Entry e)
    {
        if (e.panelPrefab == null)
        {
            Debug.Log($"[Lobby] {e.nodeName} 未配置面板预制体，TODO", this);
            return;
        }

        if (UIcol.Instance == null)
        {
            Debug.LogWarning("[Lobby] 场景里没有 UIcol", this);
            return;
        }

        // 面板可能被自己的关闭按钮隐藏了（没走回收），所以看实际有没有显示，不能只看 instance 在不在
        bool isOpen = e.instance != null && e.instance.activeInHierarchy;

        if (e.instance != null)
        {
            UIcol.Instance.Recycle(e.instance);
            e.instance = null;
        }

        // 已打开 → 上面回收完就算关闭；未打开 → 生成
        if (!isOpen) e.instance = UIcol.Instance.Spawn(e.panelPrefab);
    }
}

