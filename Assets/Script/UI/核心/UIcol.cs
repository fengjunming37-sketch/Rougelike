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
/// 打开规则：生成面板级 UI 时会记录为「当前打开的 UI」；已打开 UI 时，
/// 再生成排序序号更小的面板会被拒绝（Spawn 返回 null），列表条目不受影响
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

    [Header("当前 UI 打开规则")]
    [Tooltip("已打开 UI 时，sortingOrder 更小的 UI 不允许打开（列表条目等子物体不受影响）")]
    public bool blockLowerSortingOrder = true;

    /// <summary>当前打开的 UI（面板级 UI 生成时自动记录）</summary>
    public GameObject CurrentUI { get; private set; }

    /// <summary>当前 UI 的排序序号（开关规则比较用的值，越大越靠前）</summary>
    public int CurrentUIOrder { get; private set; }

    // 已打开的面板级 UI，按生成顺序记录；当前 UI 关闭后自动回退到上一个还开着的
    readonly List<GameObject> openUIs = new List<GameObject>();
    readonly Dictionary<GameObject, int> openUIOrders = new Dictionary<GameObject, int>();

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

    /// <summary>
    /// 计算 UI 的排序序号：池配置的固定 sortingOrder 优先，其次 UIPanelBase 层级，最后读取 Canvas
    /// </summary>
    public int GetUISortingOrder(GameObject prefab)
    {
        if (prefab == null) return 0;

        UIPoolSetting setting = GetPoolSetting(prefab);
        if (setting != null && setting.useCustomSortingOrder)
        {
            return setting.sortingOrder;
        }

        UIPanelBase panel = prefab.GetComponent<UIPanelBase>();
        if (panel != null)
        {
            return GetBaseSortingOrder(panel.Layer);
        }

        Canvas canvas = prefab.GetComponent<Canvas>();
        return canvas != null ? canvas.sortingOrder : 0;
    }

    /// <summary>
    /// 该预制体是否算「面板级 UI」：参与开关规则、并且生成时记录为当前打开的 UI。
    /// 继承 UIPanelBase 的面板、根节点自带 Canvas 的 UI、池配置里指定了 sortingOrder 具体数字的 UI 都算；
    /// NodePanel / SpriteIcon / skinob 这类列表条目没有 Canvas，不参与规则，随便生成。
    /// </summary>
    public bool IsPanelUI(GameObject prefab)
    {
        if (prefab == null) return false;
        if (prefab.GetComponent<UIPanelBase>() != null) return true;
        if (prefab.GetComponent<Canvas>() != null) return true;

        UIPoolSetting setting = GetPoolSetting(prefab);
        return setting != null && setting.useCustomSortingOrder;
    }

    /// <summary>
    /// 检查新 UI 是否允许打开。已打开 UI 时，排序序号更小的 UI 会被拒绝（equal 视为允许）。
    /// 列表条目（非面板级 UI）不受限制。
    /// </summary>
    public bool CanOpenUI(GameObject prefab)
    {
        if (prefab == null) return false;

        RefreshCurrentUI();
        if (!blockLowerSortingOrder || CurrentUI == null) return true;
        if (!IsPanelUI(prefab)) return true;

        return GetUISortingOrder(prefab) >= CurrentUIOrder;
    }

    /// <summary>
    /// 把某个 UI 记录为「当前打开的 UI」。
    /// Spawn 生成面板级 UI 时会自动调用；场景里常驻的面板（不是池生成的）可以在打开时手动调用。
    /// </summary>
    public void MarkCurrentUI(GameObject instance)
    {
        if (instance == null) return;

        int order = GetUISortingOrderOfInstance(instance);

        // 重新生成 / 重新打开时，挪到最后 = 变成当前 UI
        openUIs.Remove(instance);
        openUIs.Add(instance);
        openUIOrders[instance] = order;

        RefreshCurrentUI();
    }

    /// <summary>取消记录某个 UI（关闭 / 回收时调用；Recycle 会自动调用）</summary>
    public void UnmarkCurrentUI(GameObject instance)
    {
        if (instance == null) return;

        openUIs.Remove(instance);
        if (!object.ReferenceEquals(instance, null)) openUIOrders.Remove(instance);

        RefreshCurrentUI();
    }

    /// <summary>清空当前 UI 记录</summary>
    public void ClearCurrentUI()
    {
        openUIs.Clear();
        openUIOrders.Clear();
        CurrentUI = null;
        CurrentUIOrder = 0;
    }

    // 丢掉已关闭 / 已销毁的记录，当前 UI 回退到最近还开着的那个
    void RefreshCurrentUI()
    {
        for (int i = openUIs.Count - 1; i >= 0; i--)
        {
            GameObject ui = openUIs[i];
            if (ui != null && ui.activeInHierarchy) continue;

            if (!object.ReferenceEquals(ui, null)) openUIOrders.Remove(ui);
            openUIs.RemoveAt(i);
        }

        if (openUIs.Count == 0)
        {
            CurrentUI = null;
            CurrentUIOrder = 0;
            return;
        }

        GameObject last = openUIs[openUIs.Count - 1];
        CurrentUI = last;
        CurrentUIOrder = openUIOrders.TryGetValue(last, out int order) ? order : 0;
    }

    // 实例的排序序号：优先按来源 prefab 算（和 CanOpenUI 用同一把尺子），没有来源就直接读组件
    int GetUISortingOrderOfInstance(GameObject instance)
    {
        if (instance == null) return 0;

        if (instanceToSource.TryGetValue(instance, out GameObject prefab) && prefab != null)
        {
            return GetUISortingOrder(prefab);
        }

        UIPanelBase panel = instance.GetComponent<UIPanelBase>();
        if (panel != null) return GetBaseSortingOrder(panel.Layer);

        Canvas canvas = instance.GetComponent<Canvas>();
        return canvas != null ? canvas.sortingOrder : 0;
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
        if (prefab == null) return null;

        if (!CanOpenUI(prefab))
        {
            Debug.LogWarning($"[UIcol] 已打开 {CurrentUI.name}（sortingOrder={CurrentUIOrder}），拒绝打开 sortingOrder={GetUISortingOrder(prefab)} 的 {prefab.name}", this);
            return null;
        }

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

        // 功能①：面板级 UI 生成后记录为「现在打开的 UI」
        if (IsPanelUI(prefab)) MarkCurrentUI(go);

        return go;
    }

    /// <summary>
    /// 生成 UI 并直接取组件，例如 UIcol.Instance.Spawn(nodePanel, content)
    /// </summary>
    public T Spawn<T>(T prefab, Transform parent = null) where T : Component
    {
        GameObject go = Spawn(prefab.gameObject, parent);
        return go != null ? go.GetComponent<T>() : null;
    }

    /// <summary>
    /// 回收 UI 到池中复用；不是本池生成的对象会被 Destroy
    /// </summary>
    public void Recycle(GameObject instance)
    {
        if (instance == null) return;

        // 关掉的正是当前 UI 时，记录跟着清掉（当前 UI 自动回退到上一个还开着的）
        UnmarkCurrentUI(instance);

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

            UnmarkCurrentUI(go);
            pooledInstances.Remove(go);
            instanceToSource.Remove(go);
            Destroy(go);
        }
    }
}
