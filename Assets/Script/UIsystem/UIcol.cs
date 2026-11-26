using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 可池化 UI 的回调接口（可选）：实现后会在生成 / 回收时收到通知
/// </summary>
public interface IPoolableUI
{
    void OnSpawned();   // 从池中取出（或首次实例化）时调用
    void OnRecycled();  // 回收到池时调用
}

/// <summary>
/// 单个 UI 的池配置：在检查器里选择 UI 预制体和生成节点
/// </summary>
[System.Serializable]
public class UIPoolSetting
{
    [Tooltip("要池化的 UI 预制体（从 Project 里拖进来）")]
    public GameObject prefab;

    [Tooltip("UI 生成节点：生成时的父节点，留空则用 Spawn 传入的 parent")]
    public Transform spawnNode;

    [Tooltip("预热数量：启动时预先实例化放进池里，0 表示不预热")]
    [Min(0)]
    public int prewarmCount = 0;

    [Header("sortingOrder 具体数字")]
    [Tooltip("勾选后生成时直接应用下面的 sortingOrder 具体数字，覆盖层级自动分配")]
    public bool useCustomSortingOrder = false;

    [Tooltip("sortingOrder 具体数字，越大越靠前显示")]
    public int sortingOrder = 0;
}

/// <summary>
/// 单个 UI 层级的排序配置：在检查器里设置各层级的 sortingOrder
/// </summary>
[System.Serializable]
public class UILayerSetting
{
    [Tooltip("UI 层级")]
    public UILayer layer = UILayer.Normal;

    [Tooltip("该层级的基础 sortingOrder，越大越靠前显示")]
    public int baseSortingOrder = 0;

    [Tooltip("同层级内每显示一个面板递增的步长（用于同层级面板排序），0 表示同层级同排序值")]
    [Min(0)]
    public int orderStep = 10;

    // 运行时堆叠计数：同层级内后显示的面板排序值更大
    [System.NonSerialized] int usedCount;

    /// <summary>分配一个新的排序值（同层级置顶用）</summary>
    public int AllocateOrder()
    {
        int order = baseSortingOrder + usedCount * orderStep;
        usedCount++;
        return order;
    }

    /// <summary>重置同层级堆叠计数</summary>
    public void ResetOrder()
    {
        usedCount = 0;
    }
}

/// <summary>
/// UI 对象池管理器（通用池化接口 + UI 层级排序）
/// 任意 UI prefab 都可池化生成，避免频繁 Instantiate / Destroy
/// 在检查器的 UI 池配置里选择 UI 预制体和生成节点，启动时自动预热
/// 用法：
///   UIcol.Instance.Spawn(prefab);               // 生成到配置的生成节点
///   UIcol.Instance.Spawn(prefab, parent);       // 生成到指定节点
///   UIcol.Instance.Recycle(go);                 // 回收（进池复用，不销毁）
///   UIcol.Instance.ApplyLayerSorting(canvas, UILayer.Popup); // 层级排序
///   UIcol.Instance.WarmUp(prefab, parent, 10);  // 预热
/// 池配置里勾选 useCustomSortingOrder 后，生成时直接套用 sortingOrder 具体数字
/// </summary>
public class UIcol : MonoBehaviour
{
    [Header("UI 池配置（在检查器里选择 UI 预制体和生成节点）")]
    public List<UIPoolSetting> poolSettings = new List<UIPoolSetting>();

    [Header("UI 层级配置（Canvas sortingOrder 排序，越大越靠前）")]
    public List<UILayerSetting> layerSettings = new List<UILayerSetting>
    {
        new UILayerSetting { layer = UILayer.Background, baseSortingOrder = 0 },
        new UILayerSetting { layer = UILayer.Normal,     baseSortingOrder = 100 },
        new UILayerSetting { layer = UILayer.Popup,      baseSortingOrder = 200 },
        new UILayerSetting { layer = UILayer.Top,        baseSortingOrder = 300 },
    };

    static UIcol instance;
    public static UIcol Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindObjectOfType<UIcol>();
            }
            return instance;
        }
        private set { instance = value; }
    }

    // prefab -> 空闲实例队列
    readonly Dictionary<GameObject, Queue<GameObject>> pools = new Dictionary<GameObject, Queue<GameObject>>();
    // 实例 -> 来源 prefab（回收时靠它找到对应的池）
    readonly Dictionary<GameObject, GameObject> instanceToSource = new Dictionary<GameObject, GameObject>();
    // 当前在池中的实例，防止重复回收
    readonly HashSet<GameObject> pooledInstances = new HashSet<GameObject>();

    Transform poolRoot;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        // 回收的对象统一挂到该节点下，不污染界面层级
        poolRoot = new GameObject("UIPoolRoot").transform;
        poolRoot.SetParent(transform, false);

        ApplyPoolSettings();
    }

    // 按检查器配置预热各个 UI 池
    void ApplyPoolSettings()
    {
        foreach (UIPoolSetting setting in poolSettings)
        {
            if (setting == null || setting.prefab == null) continue;
            if (setting.prewarmCount <= 0) continue;

            WarmUp(setting.prefab, setting.spawnNode, setting.prewarmCount);
        }
    }

    /// <summary>
    /// 查找该 prefab 在检查器里配置的生成节点，没有配置则返回 null
    /// </summary>
    public Transform GetSpawnNode(GameObject prefab)
    {
        UIPoolSetting setting = GetPoolSetting(prefab);
        return setting != null ? setting.spawnNode : null;
    }

    /// <summary>
    /// 查找该 prefab 在检查器里的池配置，没有配置则返回 null
    /// </summary>
    public UIPoolSetting GetPoolSetting(GameObject prefab)
    {
        if (prefab == null) return null;

        foreach (UIPoolSetting setting in poolSettings)
        {
            if (setting != null && setting.prefab == prefab)
            {
                return setting;
            }
        }
        return null;
    }

    // 生成后套用池配置里的 sortingOrder 具体数字（勾选 useCustomSortingOrder 才生效）
    void ApplySpawnSorting(GameObject go, GameObject prefab)
    {
        UIPoolSetting setting = GetPoolSetting(prefab);
        if (setting == null || !setting.useCustomSortingOrder) return;

        UIPanelBase panel = go.GetComponent<UIPanelBase>();
        if (panel != null)
        {
            // 面板：设为固定排序值，之后 Show / 置顶也不会被层级分配覆盖
            panel.SetFixedSortingOrder(setting.sortingOrder);
            return;
        }

        // 普通 UI：给根节点加 Canvas 直接套用具体数字
        Canvas canvas = go.GetComponent<Canvas>();
        if (canvas == null) canvas = go.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = setting.sortingOrder;

        if (go.GetComponent<GraphicRaycaster>() == null)
        {
            go.AddComponent<GraphicRaycaster>();
        }
    }

    // ---------------- UI 层级排序（Canvas sortingOrder） ----------------

    /// <summary>
    /// 按层级设置 Canvas 的 sortingOrder（自动开启 overrideSorting）
    /// bringToFront = true 时分配同层级内最新的排序值，压过同层级已显示的面板
    /// </summary>
    public void ApplyLayerSorting(Canvas canvas, UILayer layer, bool bringToFront = true)
    {
        if (canvas == null) return;

        UILayerSetting setting = GetLayerSetting(layer);
        canvas.overrideSorting = true;
        canvas.sortingOrder = bringToFront ? setting.AllocateOrder() : setting.baseSortingOrder;
    }

    /// <summary>
    /// 查询层级的基础 sortingOrder
    /// </summary>
    public int GetBaseSortingOrder(UILayer layer)
    {
        return GetLayerSetting(layer).baseSortingOrder;
    }

    /// <summary>
    /// 重置所有层级的堆叠计数（同层级内重新从基础排序值开始）
    /// </summary>
    public void ResetLayerSorting()
    {
        foreach (UILayerSetting setting in layerSettings)
        {
            if (setting != null) setting.ResetOrder();
        }
    }

    // 取层级配置；检查器里没配的层级按枚举顺序生成默认值
    UILayerSetting GetLayerSetting(UILayer layer)
    {
        foreach (UILayerSetting setting in layerSettings)
        {
            if (setting != null && setting.layer == layer) return setting;
        }

        UILayerSetting def = new UILayerSetting
        {
            layer = layer,
            baseSortingOrder = (int)layer * 100,
            orderStep = 10
        };
        layerSettings.Add(def);
        return def;
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// 生成 UI：池里有空闲实例就复用，没有才实例化 prefab
    /// parent 不传时生成到检查器配置的生成节点
    /// </summary>
    public GameObject Spawn(GameObject prefab, Transform parent = null)
    {
        if (parent == null) parent = GetSpawnNode(prefab);

        GameObject go = TakeFromPool(prefab);
        if (go == null)
        {
            go = Instantiate(prefab, parent);
            instanceToSource[go] = prefab;
        }
        else
        {
            go.transform.SetParent(parent, false);
            go.SetActive(true);
        }

        foreach (IPoolableUI poolable in go.GetComponentsInChildren<IPoolableUI>(true))
        {
            poolable.OnSpawned();
        }

        // 池配置里填了 sortingOrder 具体数字的话，最后套用（覆盖层级自动分配）
        ApplySpawnSorting(go, prefab);
        return go;
    }

    /// <summary>
    /// 生成 UI 并直接取组件，例如 UIcol.Instance.Spawn(nodePanel, content)
    /// </summary>
    public T Spawn<T>(T prefab, Transform parent = null) where T : Component
    {
        return Spawn(prefab.gameObject, parent).GetComponent<T>();
    }

    /// <summary>
    /// 回收 UI 到池中复用；不是本池生成的对象会被 Destroy
    /// </summary>
    public void Recycle(GameObject instance)
    {
        if (instance == null) return;

        if (!instanceToSource.TryGetValue(instance, out GameObject prefab) || prefab == null)
        {
            Destroy(instance);
            return;
        }

        if (!pooledInstances.Add(instance)) return; // 已在池里，忽略重复回收

        foreach (IPoolableUI poolable in instance.GetComponentsInChildren<IPoolableUI>(true))
        {
            poolable.OnRecycled();
        }

        instance.SetActive(false);
        instance.transform.SetParent(poolRoot, false);

        if (!pools.TryGetValue(prefab, out Queue<GameObject> queue))
        {
            queue = new Queue<GameObject>();
            pools[prefab] = queue;
        }
        queue.Enqueue(instance);
    }

    public void Recycle(Component component)
    {
        if (component != null) Recycle(component.gameObject);
    }

    /// <summary>
    /// 一键回收某个父节点下的全部子物体（如刷新列表前把 Content 清空）
    /// </summary>
    public void RecycleChildren(Transform parent)
    {
        if (parent == null) return;

        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Recycle(parent.GetChild(i).gameObject);
        }
    }

    /// <summary>
    /// 预热：提前实例化 count 个进池，避免首次生成时卡顿
    /// </summary>
    public void WarmUp(GameObject prefab, Transform parent, int count)
    {
        for (int i = 0; i < count; i++)
        {
            GameObject go = Instantiate(prefab, parent);
            instanceToSource[go] = prefab;
            Recycle(go);
        }
    }

    public void WarmUp<T>(T prefab, Transform parent, int count) where T : Component
    {
        WarmUp(prefab.gameObject, parent, count);
    }

    /// <summary>
    /// 清空池并销毁所有空闲对象；不传 prefab 则清空全部
    /// </summary>
    public void ClearPool(GameObject prefab = null)
    {
        if (prefab == null)
        {
            foreach (Queue<GameObject> queue in pools.Values)
            {
                DestroyQueue(queue);
            }
            pools.Clear();
            return;
        }

        if (pools.TryGetValue(prefab, out Queue<GameObject> target))
        {
            DestroyQueue(target);
            pools.Remove(prefab);
        }
    }

    // 从池里取一个空闲实例，没有则返回 null
    GameObject TakeFromPool(GameObject prefab)
    {
        if (!pools.TryGetValue(prefab, out Queue<GameObject> queue)) return null;

        while (queue.Count > 0)
        {
            GameObject go = queue.Dequeue();
            if (go == null) continue; // 场景切换等导致被销毁的残留

            pooledInstances.Remove(go);
            return go;
        }
        return null;
    }

    void DestroyQueue(Queue<GameObject> queue)
    {
        while (queue.Count > 0)
        {
            GameObject go = queue.Dequeue();
            if (go == null) continue;

            pooledInstances.Remove(go);
            instanceToSource.Remove(go);
            Destroy(go);
        }
    }
}
