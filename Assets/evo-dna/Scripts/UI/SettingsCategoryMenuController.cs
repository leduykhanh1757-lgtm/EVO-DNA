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
                Debug.LogError($"[SettingsCategoryMenuController] Binding {i} chưa gán Category hoặc Content Page.", this);
                continue;
            }

            binding.category.Initialize(this);
        }

        ApplySelection(GetInitialCategory());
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
