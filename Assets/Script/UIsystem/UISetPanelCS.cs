using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class UISetPanelCS : MonoBehaviour
{
    [Serializable]
    public sealed class SettingsTab
    {
        public string id;
        public Button button;
        public GameObject page;
        public GameObject selectedVisual;
        public GameObject normalVisual;
        public UnityEvent onSelected = new UnityEvent();
    }

    [Serializable]
    public sealed class TabChangedEvent : UnityEvent<int>
    {
    }

    [Header("Containers")]
    [SerializeField] private Transform tabContainer;
    [SerializeField] private Transform pageContainer;

    [Header("Pages")]
    [SerializeField] private List<SettingsTab> tabs = new List<SettingsTab>();
    [SerializeField] private int defaultPageIndex;

    [Header("Fallback Binding")]
    [SerializeField] private bool autoBindByOrder = true;
    [SerializeField] private bool addMissingButtons = true;

    [Header("Behaviour")]
    [SerializeField] private bool selectDefaultOnEnable = true;
    [SerializeField] private TabChangedEvent onTabChanged = new TabChangedEvent();

    private readonly List<BoundButton> boundButtons = new List<BoundButton>();
    private int currentPageIndex = -1;
    private bool initialized;

    private sealed class BoundButton
    {
        public Button button;
        public UnityAction callback;
    }

    public int PageCount => tabs.Count;
    public int CurrentPageIndex => currentPageIndex;

    public string CurrentPageId
    {
        get
        {
            return currentPageIndex >= 0 && currentPageIndex < tabs.Count
                ? tabs[currentPageIndex].id
                : string.Empty;
        }
    }

    public TabChangedEvent OnTabChanged => onTabChanged;

    private void Awake()
    {
        EnsureTabs();
    }

    private void OnEnable()
    {
        EnsureTabs();
        BindButtons();

        if (selectDefaultOnEnable || currentPageIndex < 0)
        {
            ShowPage(defaultPageIndex);
        }
    }

    private void OnDisable()
    {
        UnbindButtons();
    }

    private void OnDestroy()
    {
        UnbindButtons();
    }

    private void OnValidate()
    {
        if (defaultPageIndex < 0)
        {
            defaultPageIndex = 0;
        }
    }

    public void ShowPage(int index)
    {
        EnsureTabs();

        if (index < 0 || index >= tabs.Count)
        {
            return;
        }

        for (var i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            if (tab.page != null)
            {
                tab.page.SetActive(i == index);
            }
        }

        currentPageIndex = index;
        ApplyTabVisuals(index);

        var selectedTab = tabs[index];
        selectedTab.onSelected?.Invoke();
        onTabChanged?.Invoke(index);
    }

    public void ShowPage(string tabId)
    {
        EnsureTabs();

        for (var i = 0; i < tabs.Count; i++)
        {
            if (string.Equals(tabs[i].id, tabId, StringComparison.OrdinalIgnoreCase))
            {
                ShowPage(i);
                return;
            }
        }
    }

    public void SelectNext()
    {
        EnsureTabs();
        if (tabs.Count == 0)
        {
            return;
        }

        ShowPage((currentPageIndex + 1 + tabs.Count) % tabs.Count);
    }

    public void SelectPrevious()
    {
        EnsureTabs();
        if (tabs.Count == 0)
        {
            return;
        }

        ShowPage((currentPageIndex - 1 + tabs.Count) % tabs.Count);
    }

    private void EnsureTabs()
    {
        if (initialized && tabs.Count > 0)
        {
            return;
        }

        ResolveContainers();

        if (tabs.Count == 0 && autoBindByOrder)
        {
            BindTabsByOrder();
        }

        for (var i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            if (tab != null && string.IsNullOrEmpty(tab.id))
            {
                tab.id = tab.button != null ? tab.button.name : $"Page {i}";
            }
        }

        initialized = true;
    }

    private void ResolveContainers()
    {
        if (tabContainer == null)
        {
            tabContainer = transform.Find("SetPageBtn");
        }

        if (pageContainer == null)
        {
            pageContainer = transform.Find("Panel");
        }
    }

    private void BindTabsByOrder()
    {
        if (tabContainer == null || pageContainer == null)
        {
            Debug.LogWarning($"[{nameof(UISetPanelCS)}] Missing SetPageBtn or Panel container on {name}.", this);
            return;
        }

        var count = Mathf.Min(tabContainer.childCount, pageContainer.childCount);
        for (var i = 0; i < count; i++)
        {
            var tabTransform = tabContainer.GetChild(i);
            var pageTransform = pageContainer.GetChild(i);
            var highlight = tabTransform.Find("InnerBorder1");

            tabs.Add(new SettingsTab
            {
                id = tabTransform.name,
                button = GetOrAddButton(tabTransform),
                page = pageTransform.gameObject,
                selectedVisual = highlight != null ? highlight.gameObject : null
            });
        }
    }

    private Button GetOrAddButton(Transform target)
    {
        if (target == null)
        {
            return null;
        }

        var button = target.GetComponent<Button>();
        if (button == null && addMissingButtons)
        {
            button = target.gameObject.AddComponent<Button>();
        }

        if (button != null && button.targetGraphic == null)
        {
            button.targetGraphic = target.GetComponentInChildren<Image>(true);
        }

        return button;
    }

    private void BindButtons()
    {
        UnbindButtons();

        for (var i = 0; i < tabs.Count; i++)
        {
            var button = tabs[i]?.button;
            if (button == null)
            {
                continue;
            }

            var index = i;
            UnityAction callback = () => ShowPage(index);
            button.onClick.AddListener(callback);
            boundButtons.Add(new BoundButton
            {
                button = button,
                callback = callback
            });
        }
    }

    private void UnbindButtons()
    {
        for (var i = 0; i < boundButtons.Count; i++)
        {
            var boundButton = boundButtons[i];
            if (boundButton.button != null && boundButton.callback != null)
            {
                boundButton.button.onClick.RemoveListener(boundButton.callback);
            }
        }

        boundButtons.Clear();
    }

    private void ApplyTabVisuals(int selectedIndex)
    {
        for (var i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            var selected = i == selectedIndex;

            if (tab.selectedVisual != null)
            {
                tab.selectedVisual.SetActive(selected);
            }

            if (tab.normalVisual != null)
            {
                tab.normalVisual.SetActive(!selected);
            }
        }
    }
}
