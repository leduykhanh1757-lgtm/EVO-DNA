#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using EvoDNA.Player;
using EvoDNA.UI;

namespace EvoDNA.EditorTools
{
    /// <summary>
    /// Công cụ gộp 1-click các đối tượng UI Canvas / Video / Settings / Hotbar từ
    /// Assets/Scenes/SampleScene_UI_Import.unity (nhánh feature/ui) sang
    /// Assets/Scenes/SampleScene.unity (nhánh stage1-environment) mà không mất
    /// Máy phát điện, Đèn Tầng hầm hay Thang máy 3 tầng.
    /// </summary>
    public static class EvoDnaUiSceneMerger
    {
        private const string MainScenePath = "Assets/Scenes/SampleScene.unity";
        private const string UiImportScenePath = "Assets/Scenes/SampleScene_UI_Import.unity";

        [MenuItem("Evo-DNA/Merge: Gộp Tự Động UI từ SampleScene_UI_Import vào SampleScene", false, 30)]
        public static void MergeUiSceneIntoMainScene()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Evo-DNA Merge] Vui lòng tắt Play Mode trước khi gộp Scene!");
                return;
            }

            if (!System.IO.File.Exists(UiImportScenePath))
            {
                Debug.LogWarning($"[Evo-DNA Merge] Không tìm thấy '{UiImportScenePath}'. Có thể bạn đã gộp và xóa file tạm này rồi.");
                return;
            }

            Scene mainScene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            Scene uiScene = EditorSceneManager.OpenScene(UiImportScenePath, OpenSceneMode.Additive);

            GameObject[] mainRoots = mainScene.GetRootGameObjects();
            HashSet<string> existingMainNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool mainHasEventSystem = false;
            GameObject existingHudManagerObj = null;

            for (int i = 0; i < mainRoots.Length; i++)
            {
                GameObject mr = mainRoots[i];
                if (mr == null) continue;
                existingMainNames.Add(mr.name);
                if (mr.GetComponentInChildren<EventSystem>(true) != null) mainHasEventSystem = true;
                if (mr.GetComponent<GameHUDManager>() != null) existingHudManagerObj = mr;
            }

            GameObject[] uiRoots = uiScene.GetRootGameObjects();
            List<string> movedNames = new List<string>();

            for (int i = 0; i < uiRoots.Length; i++)
            {
                GameObject candidate = uiRoots[i];
                if (candidate == null) continue;

                // Bỏ qua EventSystem nếu SampleScene đã có sẵn
                if (candidate.GetComponent<EventSystem>() != null && mainHasEventSystem)
                {
                    continue;
                }

                // Không bao giờ chuyển nhân vật Player_POV, Map, Quái, Đèn hay Thang máy từ scene UI
                // (Lưu ý: KHÔNG lọc chuỗi "player" chung chung để tránh bỏ qua MainMenuVideoPlayer!)
                string lower = candidate.name.ToLowerInvariant();
                if (candidate.GetComponent<FirstPersonController>() != null ||
                    lower == "player_pov" || lower == "pf_player_pov" ||
                    lower.Contains("demo_moitruong") || lower.Contains("monster") ||
                    lower.Contains("elevator") || lower.Contains("generator") || lower.Contains("directional light"))
                {
                    continue;
                }

                bool hasUiComponent =
                    candidate.GetComponentInChildren<Canvas>(true) != null ||
                    candidate.GetComponentInChildren<VideoPlayer>(true) != null ||
                    candidate.GetComponentInChildren<GameHUDManager>(true) != null ||
                    candidate.GetComponentInChildren<AudioSettingsPageController>(true) != null ||
                    candidate.GetComponentInChildren<GraphicsSettingsPageController>(true) != null ||
                    candidate.GetComponentInChildren<ControlsSettingsPageController>(true) != null ||
                    candidate.GetComponentInChildren<SettingsCategoryMenuController>(true) != null ||
                    candidate.GetComponentInChildren<PopupUI>(true) != null;

                bool looksLikeUiName =
                    lower.Contains("canvas") || lower.Contains("hud") || lower.Contains("menu") ||
                    lower.Contains("settings") || lower.Contains("hotbar") || lower.Contains("popup") ||
                    lower.Contains("video") || lower.Contains("ui");

                if (!hasUiComponent && !looksLikeUiName)
                {
                    continue;
                }

                // Nếu trong SampleScene đã có 1 bản cùng tên (hoặc GameHUDManager cũ) -> xóa bản cũ để nhận bản cấu hình đầy đủ của nhánh UI
                if (candidate.GetComponent<GameHUDManager>() != null && existingHudManagerObj != null && existingHudManagerObj != candidate)
                {
                    UnityEngine.Object.DestroyImmediate(existingHudManagerObj);
                    existingHudManagerObj = null;
                }
                else if (existingMainNames.Contains(candidate.name))
                {
                    for (int m = 0; m < mainRoots.Length; m++)
                    {
                        if (mainRoots[m] != null && string.Equals(mainRoots[m].name, candidate.name, StringComparison.OrdinalIgnoreCase))
                        {
                            UnityEngine.Object.DestroyImmediate(mainRoots[m]);
                            mainRoots[m] = null;
                            break;
                        }
                    }
                }

                // Đảm bảo mọi VideoPlayer nền Menu chạy ở UnscaledGameTime để không bị đứng hình khi Time.timeScale = 0
                VideoPlayer[] movedVideos = candidate.GetComponentsInChildren<VideoPlayer>(true);
                for (int v = 0; v < movedVideos.Length; v++)
                {
                    if (movedVideos[v] != null)
                    {
                        movedVideos[v].timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
                        movedVideos[v].isLooping = true;
                        EditorUtility.SetDirty(movedVideos[v]);
                    }
                }

                SceneManager.MoveGameObjectToScene(candidate, mainScene);
                movedNames.Add(candidate.name);
            }

            EditorSceneManager.CloseScene(uiScene, removeScene: true);
            EditorSceneManager.MarkSceneDirty(mainScene);
            EditorSceneManager.SaveScene(mainScene);

            if (movedNames.Count > 0)
            {
                Debug.Log($"[Evo-DNA Merge THÀNH CÔNG] Đã chuyển {movedNames.Count} đối tượng UI từ SampleScene_UI_Import vào SampleScene và lưu lại:\n   - " +
                          string.Join("\n   - ", movedNames) +
                          "\nBạn có thể xóa file tạm 'Assets/Scenes/SampleScene_UI_Import.unity' sau khi bấm Play kiểm tra ổn!");
            }
            else
            {
                Debug.LogWarning("[Evo-DNA Merge] Không tìm thấy đối tượng UI mới nào để chuyển. Hãy mở thử SampleScene_UI_Import để kiểm tra thủ công.");
            }
        }
    }
}
#endif
