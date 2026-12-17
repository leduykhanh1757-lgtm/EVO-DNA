using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shows exactly one settings page and selects exactly one category item.
/// Put this component on the SettingsCategoryMenu parent.
/// </summary>
[DisallowMultipleComponent]
public sealed class SettingsCategoryMenuController : MonoBehaviour
{
    [Serializable]
    private class CategoryPageBinding
    {
        public SettingsCategoryItem category;
        public GameObject contentPage;
    }

    [Header("Category -> Content page")]
    [SerializeField] private List<CategoryPageBinding> bindings = new List<CategoryPageBinding>();

    [Header("Initial selection")]
    [SerializeField, Min(0)] private int initialPageIndex;

    private SettingsCategoryItem currentSelection;

    private void Awake()
    {
        InitializeMenu();
    }

    private void OnEnable()
    {
        // Re-apply the current page when the settings screen is opened again.
        if (bindings != null && bindings.Count > 0)
            ApplySelection(currentSelection != null ? currentSelection : GetInitialCategory());
    }

    private void InitializeMenu()
    {
        EnsureBindingsPopulated();

        if (bindings == null || bindings.Count == 0)
        {
            Debug.LogError("[SettingsCategoryMenuController] Chưa cấu hình Bindings.", this);
            return;
        }

        for (int i = 0; i < bindings.Count; i++)
        {
            CategoryPageBinding binding = bindings[i];

            if (binding == null || binding.category == null || binding.contentPage == null)
            {
                Debug.LogWarning($"[SettingsCategoryMenuController] Binding {i} chưa gán đủ Category hoặc Content Page.", this);
                continue;
            }

            binding.category.Initialize(this);
        }

        ApplySelection(GetInitialCategory());
    }

    private void EnsureBindingsPopulated()
    {
        if (bindings == null) bindings = new List<CategoryPageBinding>();

        // Tự động tìm & ghép các mục còn thiếu (Đồ họa, Âm thanh, Điều khiển, Màn hình) nếu bị thiếu reference trong Scene
        Transform canvasRoot = transform.root;
        SettingsCategoryItem[] allItems = GetComponentsInChildren<SettingsCategoryItem>(true);

        for (int i = 0; i < allItems.Length; i++)
        {
            SettingsCategoryItem item = allItems[i];
            if (item == null) continue;

            CategoryPageBinding existing = null;
            for (int b = 0; b < bindings.Count; b++)
            {
                if (bindings[b] != null && bindings[b].category == item)
                {
                    existing = bindings[b];
                    break;
                }
            }

            if (existing != null && existing.contentPage != null) continue;

            GameObject matchedPage = FindMatchingContentPage(canvasRoot, item.name);
            if (matchedPage == null) continue;

            if (existing != null)
            {
                existing.contentPage = matchedPage;
            }
            else
            {
                bindings.Add(new CategoryPageBinding { category = item, contentPage = matchedPage });
            }
        }
    }

    private static GameObject FindMatchingContentPage(Transform root, string categoryName)
    {
        if (root == null || string.IsNullOrEmpty(categoryName)) return null;
        string lower = categoryName.ToLowerInvariant();
        string targetPageKey =
            (lower.Contains("display") || lower.Contains("screen") || lower.Contains("hien") || lower.Contains("manhinh")) ? "page_display" :
            (lower.Contains("graphic") || lower.Contains("dohoa")) ? "page_graphics" :
            (lower.Contains("audio") || lower.Contains("sound") || lower.Contains("amthanh")) ? "page_audio" :
            (lower.Contains("control") || lower.Contains("dieukhien")) ? "page_controls" :
            string.Empty;

        if (string.IsNullOrEmpty(targetPageKey)) return null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].name.ToLowerInvariant().Contains(targetPageKey))
            {
                return all[i].gameObject;
            }
        }
        return null;
    }

    private SettingsCategoryItem GetInitialCategory()
    {
        int index = Mathf.Clamp(initialPageIndex, 0, bindings.Count - 1);
        return bindings[index] != null ? bindings[index].category : null;
    }

    public void Select(SettingsCategoryItem category)
    {
        if (category == null)
            return;

        bool isRegistered = false;
        foreach (CategoryPageBinding binding in bindings)
        {
            if (binding != null && binding.category == category)
            {
                isRegistered = true;
                break;
            }
        }

        if (!isRegistered)
        {
            Debug.LogWarning($"[SettingsCategoryMenuController] {category.name} chưa được khai báo trong Bindings.", category);
            return;
        }

        ApplySelection(category);
    }

    private void ApplySelection(SettingsCategoryItem category)
    {
        if (category == null)
            return;

        currentSelection = category;

        foreach (CategoryPageBinding binding in bindings)
        {
            if (binding == null || binding.category == null || binding.contentPage == null)
                continue;

            bool selected = binding.category == category;
            binding.category.SetSelected(selected);
            binding.contentPage.SetActive(selected);
        }

        Debug.Log($"[SettingsCategoryMenuController] Selected category: {category.name}", this);
    }
}
