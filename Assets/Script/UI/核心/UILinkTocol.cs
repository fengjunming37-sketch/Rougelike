using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 单条键位绑定配置：
/// 键位 + 要生成的 UI（从 UIcol 池配置里选择，不重复声明预制体）
/// </summary>
[System.Serializable]
public class UIKeyBinding
{
    [Tooltip("触发键位（下拉选择按键）")]
    public KeyCode key = KeyCode.None;

    [Tooltip("要生成的 UI：UIcol 池配置的序号（检查器里下拉选择，-1 表示不生成）")]
    public int poolIndex = -1;

    [Tooltip("勾选后再次按键回收已生成的 UI（开关效果），不勾选则每次按键都生成")]
    public bool toggle = false;

    // 运行时记录本条配置生成的实例（开关模式用）
    [System.NonSerialized] readonly List<GameObject> spawned = new List<GameObject>();

    public List<GameObject> Spawned { get { return spawned; } }

    /// <summary>
    /// 从 UIcol 池配置里读取本条绑定对应的 UI 预制体
    /// </summary>
    public GameObject ResolvePrefab(UIcol col)
    {
        if (col == null || col.poolSettings == null) return null;
        if (poolIndex < 0 || poolIndex >= col.poolSettings.Count) return null;

        UIPoolSetting setting = col.poolSettings[poolIndex];
        return setting != null ? setting.prefab : null;
    }
}

/// <summary>
/// 键位与 UI 的交互（挂在任意常驻物体上，如 UIsystem）
/// 本脚本只负责"按键 -> 生成 / 回收"这一件事；
/// UI 预制体、生成节点、层级排序、对象池全部由 UIcol 管理
/// 检查器里每条绑定：选键位 -> 下拉选择 UIcol 池配置里的 UI
/// </summary>
public class UILinkTocol : MonoBehaviour
{
    [Header("UIcol（对象池管理器，留空则自动查找场景中的 UIcol）")]
    public UIcol uiCol;

    [Header("键位绑定配置（按下按键生成对应 UI）")]
    public List<UIKeyBinding> keyBindings = new List<UIKeyBinding>();

    /// <summary>实际使用的 UIcol</summary>
    public UIcol UiCol { get { return uiCol != null ? uiCol : UIcol.Instance; } }

    void Update()
    {
        foreach (UIKeyBinding binding in keyBindings)
        {
            if (binding == null) continue;
            if (binding.key == KeyCode.None || binding.poolIndex < 0) continue;

            if (Input.GetKeyDown(binding.key))
            {
                TriggerBinding(binding);
            }
        }
    }

    // 按键触发：开关模式下先回收已生成的 UI，否则通过 UIcol 生成
    void TriggerBinding(UIKeyBinding binding)
    {
        UIcol col = UiCol;
        if (col == null)
        {
            Debug.LogWarning($"{name} : 场景中没有 UIcol，无法生成 UI");
            return;
        }

        // 预制体直接读取 UIcol 的池配置
        GameObject prefab = binding.ResolvePrefab(col);
        if (prefab == null)
        {
            Debug.LogWarning($"{name} : 键位 {binding.key} 绑定的 UIcol 池配置无效（poolIndex = {binding.poolIndex}）");
            return;
        }

        binding.Spawned.RemoveAll(go => go == null);
        bool anyShowing = binding.Spawned.Exists(go => go.activeInHierarchy);

        if (binding.toggle && anyShowing)
        {
            // 开关模式：已有显示中的实例，全部回收进池
            foreach (GameObject go in binding.Spawned)
            {
                col.Recycle(go);
            }
            binding.Spawned.Clear();
            return;
        }

        // 生成节点、层级排序、对象池复用全部由 UIcol 处理
        // 被排序规则拒绝时 Spawn 返回 null，不记进列表（否则之后读 activeInHierarchy 会空引用）
        GameObject newUI = col.Spawn(prefab);
        if (newUI != null) binding.Spawned.Add(newUI);
    }

    /// <summary>
    /// 手动触发某条键位绑定（和按键效果一致）
    /// </summary>
    public void Trigger(int index)
    {
        if (index < 0 || index >= keyBindings.Count) return;
        TriggerBinding(keyBindings[index]);
    }

    /// <summary>
    /// 手动触发所有绑定指定键位的配置
    /// </summary>
    public void TriggerKey(KeyCode key)
    {
        foreach (UIKeyBinding binding in keyBindings)
        {
            if (binding != null && binding.key == key)
            {
                TriggerBinding(binding);
            }
        }
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        HashSet<KeyCode> used = new HashSet<KeyCode>();
        foreach (UIKeyBinding binding in keyBindings)
        {
            if (binding == null || binding.key == KeyCode.None) continue;

            if (!used.Add(binding.key))
            {
                Debug.LogWarning($"{name} : 键位 {binding.key} 被多条配置重复使用，请检查键位绑定配置", this);
            }
        }
    }
#endif
}
