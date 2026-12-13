#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using EvoDNA.UI;
using EvoDNA.Systems;

/// <summary>
/// Edit-mode preview for Pause Menu, confirmation popups and all four Settings pages.
/// Preview objects are temporary and are not included in builds or saved scenes.
/// </summary>
public sealed class GameHUDScenePreviewEditor : EditorWindow
{
    private const string PreviewObjectName = "EvoDNA_UI_LAYOUT_PREVIEW";
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

    private int selectedSettingsPage;
    private bool useGameplayBackdrop;
    private string previewDescription = "Chưa tạo Preview.";

    [MenuItem("EVO-DNA/UI Preview/Settings & Pause — Layout Editor")]
    private static void OpenWindow()
    {
        GetWindow<GameHUDScenePreviewEditor>("EVO-DNA UI Preview");
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("EVO-DNA — UI Layout Preview", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Preview sử dụng trực tiếp các hàm dựng UI trong GameHUDManager.cs và dùng Rectangle 11 làm overlay nền. Không cần Play Mode. " +
            "Sau khi tạo, mở Hierarchy và chọn từng đối tượng con để chỉnh RectTransform, Image, Text và Slider trong Inspector.",
            MessageType.Info);

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Settings Preview", EditorStyles.boldLabel);
        useGameplayBackdrop = EditorGUILayout.ToggleLeft("Mô phỏng background Gameplay (bỏ chọn = Main Menu)", useGameplayBackdrop);
        selectedSettingsPage = EditorGUILayout.Popup("Trang cần xem", selectedSettingsPage,
            new[] { "Màn hình & Hiển thị", "Đồ họa", "Âm thanh", "Điều khiển" });

        if (GUILayout.Button("Tạo / Cập nhật Settings Preview", GUILayout.Height(36)))
            BuildSettingsPreview(selectedSettingsPage, useGameplayBackdrop);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Màn hình & Hiển thị")) BuildSettingsPreview(0, useGameplayBackdrop);
            if (GUILayout.Button("Đồ họa")) BuildSettingsPreview(1, useGameplayBackdrop);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Âm thanh")) BuildSettingsPreview(2, useGameplayBackdrop);
            if (GUILayout.Button("Điều khiển")) BuildSettingsPreview(3, useGameplayBackdrop);
        }

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Pause / Popup Preview", EditorStyles.boldLabel);
        if (GUILayout.Button("Preview Pause Menu", GUILayout.Height(30)))
            BuildPausePreview(false, false);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Popup Game mới")) BuildPausePreview(true, false);
            if (GUILayout.Button("Popup Thoát game")) BuildPausePreview(false, true);
        }

        EditorGUILayout.Space(8);
        if (GUILayout.Button("Chọn Preview trong Hierarchy và Focus Scene View")) FocusPreview();
        if (GUILayout.Button("Xóa Preview")) RemovePreview();

        EditorGUILayout.HelpBox(previewDescription, MessageType.None);
        EditorGUILayout.HelpBox(
            "Gợi ý: mở rộng EvoDNA_UI_LAYOUT_PREVIEW → SettingsScreen → SettingsContentFrame → Page_... " +
            "để chọn đúng thành phần. Các object có thể chỉnh bằng Rect Transform trong Inspector. " +
            "Sau khi hoàn tất, gửi ảnh Inspector để cập nhật thông số vào code runtime.",
            MessageType.Warning);
    }

    private static GameObject CreatePreviewCanvas(out SceneView sceneView)
    {
        sceneView = SceneView.lastActiveSceneView;
        if (sceneView == null || sceneView.camera == null)
        {
            EditorUtility.DisplayDialog("UI Preview", "Hãy mở Scene View trước rồi thử lại.", "OK");
            return null;
        }

        RemovePreview();
        GameObject root = new GameObject(PreviewObjectName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(root, "Create EVO-DNA UI Preview");
        root.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
        root.transform.SetPositionAndRotation(
            sceneView.camera.transform.position + sceneView.camera.transform.forward * 2.0f,
            sceneView.camera.transform.rotation);
        root.transform.localScale = Vector3.one * 0.001f;

        RectTransform rt = root.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(1920f, 1080f);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);

        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = sceneView.camera;
        canvas.pixelPerfect = false;
        canvas.sortingOrder = 32000;

        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.referencePixelsPerUnit = 100f;
        return root;
    }

    private static GameHUDManager CreatePreviewManager(GameObject root)
    {
        GameHUDManager manager = root.AddComponent<GameHUDManager>();
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        FieldInfo fontField = typeof(GameHUDManager).GetField("defaultFont", PrivateInstance);
        fontField?.SetValue(manager, font);

        // Settings builder refreshes labels through GameFlowManager.Instance.
        // Point that singleton at a temporary preview-only instance to avoid creating scene objects.
        GameFlowManager flow = root.AddComponent<GameFlowManager>();
        FieldInfo flowInstance = typeof(GameFlowManager).GetField("instance", PrivateStatic);
        flowInstance?.SetValue(null, flow);
        return manager;
    }

    private static void BuildSettingsPreview(int page, bool gameplayBackdrop)
    {
        GameObject root = CreatePreviewCanvas(out SceneView sceneView);
        if (root == null) return;

        try
        {
            // Backdrop proxy makes the translucent settings overlay easier to judge in Scene View.
            GameObject backdrop = new GameObject(gameplayBackdrop ? "Backdrop_Gameplay_Preview" : "Backdrop_MainMenu_Preview",
                typeof(RectTransform), typeof(Image));
            backdrop.transform.SetParent(root.transform, false);
            RectTransform brt = backdrop.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            Image bimg = backdrop.GetComponent<Image>();
            bimg.color = gameplayBackdrop ? new Color(0.10f, 0.13f, 0.14f, 1f) : new Color(0.16f, 0.18f, 0.18f, 1f);
            bimg.raycastTarget = false;

            GameHUDManager manager = CreatePreviewManager(root);
            InvokeRequired(manager, "BuildSettingsScreen");
            GameObject settings = GetPrivateGameObject(manager, "settingsRoot");
            if (settings == null) throw new MissingFieldException("Không tìm thấy settingsRoot sau khi BuildSettingsScreen().");
            settings.SetActive(true);
            settings.transform.SetAsLastSibling();
            InvokeRequired(manager, "SelectSettingsPage", Mathf.Clamp(page, 0, 3));

            Selection.activeGameObject = root;
            sceneView.FrameSelected();
            sceneView.Repaint();
            EditorWindow.GetWindow<SceneView>().Repaint();
        }
        catch (Exception ex)
        {
            RemovePreview();
            Debug.LogException(ex);
            EditorUtility.DisplayDialog("Settings Preview", "Không thể dựng Settings Preview. Xem Console để biết lỗi.", "OK");
        }
    }

    private static void BuildPausePreview(bool newGamePopup, bool exitPopup)
    {
        GameObject root = CreatePreviewCanvas(out SceneView sceneView);
        if (root == null) return;
        try
        {
            GameHUDManager manager = CreatePreviewManager(root);
            InvokeRequired(manager, "BuildPauseMenuScreen");
            GameObject pause = GetPrivateGameObject(manager, "pauseMenuRoot");
            if (pause != null) pause.SetActive(true);

            // BuildPauseMenuScreen() already creates both confirmation popups.
            if (newGamePopup)
            {
                GameObject popup = GetPrivateGameObject(manager, "newGameConfirmPopupRoot");
                if (popup == null) throw new MissingFieldException("Không tìm thấy newGameConfirmPopupRoot.");
                popup.SetActive(true); popup.transform.SetAsLastSibling();
            }
            else if (exitPopup)
            {
                GameObject popup = GetPrivateGameObject(manager, "exitConfirmPopupRoot");
                if (popup == null) throw new MissingFieldException("Không tìm thấy exitConfirmPopupRoot.");
                popup.SetActive(true); popup.transform.SetAsLastSibling();
            }

            Selection.activeGameObject = root;
            sceneView.FrameSelected();
            sceneView.Repaint();
        }
        catch (Exception ex)
        {
            RemovePreview();
            Debug.LogException(ex);
            EditorUtility.DisplayDialog("Pause Preview", "Không thể dựng Preview. Xem Console để biết lỗi.", "OK");
        }
    }

    private static void InvokeRequired(object target, string methodName, params object[] args)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, PrivateInstance);
        if (method == null) throw new MissingMethodException(target.GetType().Name, methodName);
        method.Invoke(target, args);
    }

    private static GameObject GetPrivateGameObject(GameHUDManager manager, string fieldName)
    {
        FieldInfo field = typeof(GameHUDManager).GetField(fieldName, PrivateInstance);
        return field != null ? field.GetValue(manager) as GameObject : null;
    }

    private static void FocusPreview()
    {
        GameObject root = GameObject.Find(PreviewObjectName);
        if (root == null)
        {
            EditorUtility.DisplayDialog("UI Preview", "Chưa có Preview. Hãy tạo Preview trước.", "OK");
            return;
        }
        Selection.activeGameObject = root;
        SceneView.lastActiveSceneView?.FrameSelected();
    }

    private static void RemovePreview()
    {
        GameObject root = GameObject.Find(PreviewObjectName);
        if (root != null) Undo.DestroyObjectImmediate(root);
    }
}
#endif
