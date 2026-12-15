using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 首次进入游戏的职业选择面板：
///   · Inspector 里为每个职业配一项（按钮 + 展示预制体 + 职业类型）
///   · 点击职业按钮：关闭其它职业的展示预制体，只显示当前职业，并把选择写入存档
///     （PlayerSaveData.character.careerId，与 PlayerCareer 读取存档的逻辑一致）
///   · BtnToChoose()：确认按钮用——把当前高亮的职业写入存档（未选过时取列表第一项）
/// </summary>
[System.Serializable]
public class FirstCareerPanel
{
    [Tooltip("该按钮对应的职业")]
    public CareerType Career;

    [Tooltip("点击选择该职业的按钮")]
    public Button CareerBtn;

    [Tooltip("该职业的展示对象（CareerPanel/Character 下对应的子物体）")]
    public GameObject CareerPrefab;
}

public class FirstCharacterSelectCS : MonoBehaviour
{
    [Header("职业选择列表（每个职业一项）")]
    public List<FirstCareerPanel> careerPanels = new List<FirstCareerPanel>();

    [Header("可选：显示当前职业名称的文本")]
    public TextMeshProUGUI nameText;

    [Header("可选：选职业时同步切换的展示角色（皮肤面板的 NormalPlayer 上的 PlayerCareer），留空自动在子物体里找")]
    public PlayerCareer targetCareer;

    [Header("流程：职业 → 皮肤")]
    [Tooltip("职业确认按钮（ButtonArea 下的按钮），点击进入皮肤面板")]
    public Button confirmCareerButton;

    [Tooltip("皮肤面板（PlayerStartPanel），留空自动在子物体里找")]
    public PlayerStartPanelCS startPanel;

    [Tooltip("职业选择面板，留空自动按名字找 CareerPanel")]
    public GameObject careerPanelRoot;

    [Header("打开面板时按存档恢复上次的展示（不写存档）")]
    public bool restoreViewFromSave = true;

    /// <summary>当前高亮的职业（未选择时无意义，先看 HasSelection）</summary>
    public CareerType SelectedCareer { get; private set; }

    /// <summary>本局是否点选过职业</summary>
    public bool HasSelection { get; private set; }

    /// <summary>选择职业后触发（参数 = 职业类型）</summary>
    public event Action<CareerType> OnCareerSelected;

    private readonly List<KeyValuePair<Button, UnityAction>> listeners = new List<KeyValuePair<Button, UnityAction>>();

    void Awake()
    {
        RegisterButtons();
        HookConfirmButton();
    }

    void OnEnable()
    {
        // 初始面板状态：先职业选择，皮肤面板等职业确认后再开
        EnsureFlowRefs();
        if (careerPanelRoot != null) careerPanelRoot.SetActive(true);
        if (startPanel != null) startPanel.Hide();

        if (restoreViewFromSave) RestoreView();
        ShowDefaultIfEmpty();
    }

    void OnDestroy()
    {
        for (int i = 0; i < listeners.Count; i++)
        {
            if (listeners[i].Key != null) listeners[i].Key.onClick.RemoveListener(listeners[i].Value);
        }
        listeners.Clear();

        if (confirmCareerButton != null) confirmCareerButton.onClick.RemoveListener(BtnToChoose);
    }

    // ---------------- 流程引用 ----------------

    void HookConfirmButton()
    {
        EnsureFlowRefs();
        if (confirmCareerButton != null)
        {
            confirmCareerButton.onClick.RemoveListener(BtnToChoose);
            confirmCareerButton.onClick.AddListener(BtnToChoose);
        }
    }

    void EnsureFlowRefs()
    {
        if (targetCareer == null) targetCareer = GetComponentInChildren<PlayerCareer>(true);
        if (startPanel == null) startPanel = GetComponentInChildren<PlayerStartPanelCS>(true);
        if (careerPanelRoot == null)
        {
            Transform panel = transform.Find("CareerPanel");
            if (panel != null) careerPanelRoot = panel.gameObject;
        }
    }

    // ---------------- 按钮注册 ----------------

    void RegisterButtons()
    {
        for (int i = 0; i < careerPanels.Count; i++)
        {
            FirstCareerPanel panel = careerPanels[i];
            if (panel == null || panel.CareerBtn == null) continue;

            CareerType career = panel.Career;   // 闭包捕获，不能直接用循环变量引用的可变对象
            UnityAction action = () => SelectCareer(career);
            panel.CareerBtn.onClick.AddListener(action);
            listeners.Add(new KeyValuePair<Button, UnityAction>(panel.CareerBtn, action));
        }
    }

    // ---------------- 选择逻辑 ----------------

    /// <summary>选择职业：只显示该职业的展示预制体，写存档。按钮点击和代码调用都走这里。</summary>
    public void SelectCareer(CareerType career)
    {
        SelectCareer(career, true);
    }

    void SelectCareer(CareerType career, bool save)
    {
        FirstCareerPanel target = null;
        for (int i = 0; i < careerPanels.Count; i++)
        {
            FirstCareerPanel panel = careerPanels[i];
            if (panel == null) continue;

            bool isTarget = panel.Career == career;
            if (isTarget) target = panel;

            // 关键逻辑：关闭其它职业的展示预制体，只显示当前职业
            if (panel.CareerPrefab != null) panel.CareerPrefab.SetActive(isTarget);
        }

        if (target == null)
        {
            Debug.LogWarning($"{name} : 职业 {CareerTypeUtil.GetDisplayName(career)} 没有配置对应的选项", this);
            return;
        }

        ShowCareerName(career);

        SelectedCareer = career;
        HasSelection = true;

        if (save) SaveCareer(career);

        // 换装模特同步切职业（武器外观跟选择一致；不写档，存档上面已经写过了）。
        // 皮肤面板还没打开时模特没初始化，切了也不生效，等面板打开时由 PlayerStartPanelCS 按存档切
        if (targetCareer == null) targetCareer = GetComponentInChildren<PlayerCareer>(true);
        if (targetCareer != null && targetCareer.isActiveAndEnabled) targetCareer.SwitchCareer(career, false);

        OnCareerSelected?.Invoke(career);
    }

    /// <summary>
    /// 确认按钮：把当前高亮的职业写入存档，然后进入皮肤面板（职业 → 皮肤 → 进游戏）。
    /// 还没点选过时，按存档 / 当前激活的展示对象 / 列表第一项的顺序确定一个职业。
    /// </summary>
    public void BtnToChoose()
    {
        CareerType chosen;
        bool has = TryResolveChoice(out chosen);
        if (!has)
        {
            Debug.LogWarning($"{name} : 职业列表为空，无法确认选择", this);
            return;
        }

        SelectCareer(chosen, true);
        GoToSkinPanel();
    }

    // 确定本次要确认的职业：已点选 > 存档 > 当前激活的展示对象 > 列表第一项
    bool TryResolveChoice(out CareerType chosen)
    {
        if (HasSelection)
        {
            chosen = SelectedCareer;
            return true;
        }

        CareerType? saved = GetSavedCareer();
        if (saved.HasValue && HasPanel(saved.Value))
        {
            chosen = saved.Value;
            return true;
        }

        for (int i = 0; i < careerPanels.Count; i++)
        {
            FirstCareerPanel panel = careerPanels[i];
            if (panel != null && panel.CareerPrefab != null && panel.CareerPrefab.activeSelf)
            {
                chosen = panel.Career;
                return true;
            }
        }

        for (int i = 0; i < careerPanels.Count; i++)
        {
            if (careerPanels[i] != null)
            {
                chosen = careerPanels[i].Career;
                return true;
            }
        }

        chosen = default;
        return false;
    }

    // 职业确认后进入皮肤面板
    void GoToSkinPanel()
    {
        EnsureFlowRefs();
        if (careerPanelRoot != null) careerPanelRoot.SetActive(false);
        if (startPanel != null) startPanel.Show();
        else Debug.LogWarning($"{name} : 找不到皮肤面板（PlayerStartPanel），无法进入下一步", this);
    }

    // ---------------- 恢复展示 ----------------

    /// <summary>打开面板时：按存档高亮上次选过的职业；没有存档就保持场景里已激活的那个。</summary>
    void RestoreView()
    {
        CareerType? saved = GetSavedCareer();
        if (saved.HasValue && HasPanel(saved.Value))
        {
            ApplyView(saved.Value);
            return;
        }

        // 无存档：按当前激活的展示对象反推高亮（场景里默认激活的是哪个就显示哪个）
        for (int i = 0; i < careerPanels.Count; i++)
        {
            FirstCareerPanel panel = careerPanels[i];
            if (panel != null && panel.CareerPrefab != null && panel.CareerPrefab.activeSelf)
            {
                ApplyView(panel.Career);
                return;
            }
        }
    }

    // 一个职业都没展示时默认展示列表第一项，避免刚打开面板中间是空的
    void ShowDefaultIfEmpty()
    {
        FirstCareerPanel first = null;
        for (int i = 0; i < careerPanels.Count; i++)
        {
            FirstCareerPanel panel = careerPanels[i];
            if (panel == null || panel.CareerPrefab == null) continue;
            if (panel.CareerPrefab.activeSelf) return;
            if (first == null) first = panel;
        }
        if (first != null) ApplyView(first.Career);
    }

    // 职业名：字体里没有中文字形时（会显示成方块）改用英文名，和按钮文字一致
    void ShowCareerName(CareerType career)
    {
        if (nameText == null) return;

        string display = CareerTypeUtil.GetDisplayName(career);
        bool canShow = nameText.font != null && nameText.font.HasCharacters(display, out uint[] _, true, true);
        nameText.text = canShow ? display : career.ToString();
    }

    /// <summary>只切换展示，不标记选择、不写存档</summary>
    void ApplyView(CareerType career)
    {
        for (int i = 0; i < careerPanels.Count; i++)
        {
            FirstCareerPanel panel = careerPanels[i];
            if (panel != null && panel.CareerPrefab != null)
                panel.CareerPrefab.SetActive(panel.Career == career);
        }

        ShowCareerName(career);
        SelectedCareer = career;
    }

    bool HasPanel(CareerType career)
    {
        for (int i = 0; i < careerPanels.Count; i++)
            if (careerPanels[i] != null && careerPanels[i].Career == career) return true;
        return false;
    }

    // ---------------- 存档 ----------------

    static CareerType? GetSavedCareer()
    {
        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data == null || data.playerSaveDataNow == null) return null;

        PlayerSaveStore.Normalize(data.playerSaveDataNow);
        string id = data.playerSaveDataNow.character.careerId;
        if (string.IsNullOrEmpty(id)) return null;
        return Enum.TryParse(id, out CareerType type) ? type : (CareerType?)null;
    }

    /// <summary>写入存档：PlayerSaveData.character.careerId，与 PlayerCareer 的读取逻辑一致</summary>
    static void SaveCareer(CareerType type)
    {
        PlayerDataCS data = PlayerDataCS.playerDataNow;
        if (data == null || data.playerSaveDataNow == null)
        {
            Debug.LogWarning("FirstCharacterSelectCS : 还没有存档数据（PlayerDataCS 未初始化），本次选择只切换了展示");
            return;
        }

        PlayerSaveStore.Normalize(data.playerSaveDataNow);
        data.playerSaveDataNow.character.careerId = type.ToString();
        data.SavePlayDataNow();
    }
}
