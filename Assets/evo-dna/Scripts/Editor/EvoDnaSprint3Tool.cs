#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using EvoDNA.AI;
using EvoDNA.Interaction;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.EditorTools
{
    /// <summary>
    /// Bảng công cụ gọn duy nhất dành cho Sprint 3 (Tầng 2 / Tầng trên):
    /// - Nhân đôi quái Tầng 1 thành Bóng Ma Tàng Hình UV (Infiltrator) tại vị trí đang nhìn trong Scene View.
    /// - Tạo nhanh từng cụm câu đố CĐ4 (Camera CCTV + SR2), CĐ5 (3 Hồ sơ 070300), CĐ6 (Phòng Giám đốc), CĐ7 (3 Tủ Server + Kích hoạt 5s).
    /// - Gắn nhanh chức năng cho cánh cửa đang chọn & Bake NavMesh đa tầng.
    /// </summary>
    public sealed class EvoDnaSprint3Tool : EditorWindow
    {
        private Vector2 scrollPos;

        [MenuItem("Evo-DNA/Sprint 3 - Bảng Setup Tầng 2", false, 1)]
        private static void OpenWindow()
        {
            EvoDnaSprint3Tool win = GetWindow<EvoDnaSprint3Tool>("Evo-DNA Sprint 3");
            win.minSize = new Vector2(400f, 520f);
        }

        private void OnGUI()
        {
            scrollPos = EditorGUILayout.BeginScrollView(scrollPos);

            EditorGUILayout.LabelField("EVO-DNA — SPRINT 3 SETUP (TẦNG 2 / TẦNG TRÊN)", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Mẹo sử dụng: Bay camera trong Scene View tới đúng phòng/hành lang bạn muốn đặt trên Tầng 2 (hoặc Tầng 3), sau đó bấm nút tương ứng — vật thể sẽ tự đặt sát mặt sàn ngay trước mặt bạn.",
                MessageType.Info);

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("1. Quái Bóng Ma Tàng Hình UV (Infiltrator)", EditorStyles.boldLabel);
            if (GUILayout.Button("Nhân Đôi Quái Tầng 1 -> Bóng Ma Tàng Hình (Infiltrator)", GUILayout.Height(34)))
            {
                SpawnInfiltratorFromFloor1Monster();
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("2. Tạo Trọn Bộ Câu Đố Sprint 3 (Kéo vào từng phòng)", EditorStyles.boldLabel);
            if (GUILayout.Button("CĐ4: Tạo Cụm Phòng An Ninh (Camera CCTV + Thẻ Lưu Trữ + SR2)", GUILayout.Height(30)))
            {
                SpawnCd4SecurityRoomBundle();
            }
            if (GUILayout.Button("CĐ5: Tạo Cụm Phòng Lưu Trữ (3 Hồ Sơ E-07, E-03, E-00 -> 070300)", GUILayout.Height(30)))
            {
                SpawnCd5ArchiveFilesBundle();
            }
            if (GUILayout.Button("CĐ6: Tạo Cụm Phòng Giám Đốc (Blackwood + Thẻ Cao Cấp + Nút Gỡ Phong Tỏa)", GUILayout.Height(30)))
            {
                SpawnCd6DirectorOfficeBundle();
            }
            if (GUILayout.Button("CĐ7: Tạo Cụm Phòng Server (3 Tủ Vàng-Xanh-Đỏ + Trạm Kích Hoạt 5s)", GUILayout.Height(30)))
            {
                SpawnCd7ServerRoomBundle();
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("3. Gắn Khóa Cho Cánh Cửa Đang Chọn Trong Scene", EditorStyles.boldLabel);
            if (GUILayout.Button("Biến Cửa Đang Chọn -> Cửa Phòng Lưu Trữ (Thẻ Từ Lưu Trữ - CĐ4)", GUILayout.Height(26)))
            {
                ConfigureSelectedDoorArchiveKeycard();
            }
            if (GUILayout.Button("Biến Cửa Đang Chọn -> Cửa Phòng Giám Đốc (Mật Mã 070300 - CĐ5)", GUILayout.Height(26)))
            {
                ConfigureSelectedDoorDirectorPasscode();
            }
            if (GUILayout.Button("Biến Cửa Đang Chọn -> Cửa Phòng Server (Bị Phong Tỏa - CĐ6)", GUILayout.Height(26)))
            {
                ConfigureSelectedDoorServerLockdown();
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("4. NavMesh Đa Tầng (B1 / Tầng 1 / Tầng trên)", EditorStyles.boldLabel);
            if (GUILayout.Button("Bake NavMesh Toàn Map (Thông Khung Cửa, Đa Tầng)", GUILayout.Height(34)))
            {
                BakeMultiFloorNavMesh();
            }

            if (File.Exists(TeammateTempScenePath))
            {
                EditorGUILayout.Space(12);
                EditorGUILayout.LabelField("5. Đồng Bộ Scene Từ Nhánh feature/stage1-environment", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(
                    "Phát hiện file tạm SampleScene_Teammate_Floor2.unity của bạn cùng nhóm. Bấm nút dưới để gộp phần sửa cửa Tầng 2 của bạn ấy vào SampleScene mà KHÔNG mất phần Sprint 3 đã đặt.",
                    MessageType.Warning);
                if (GUILayout.Button("Gộp Sửa Cửa Tầng 2 Từ Scene Bạn Làm Vào SampleScene", GUILayout.Height(32)))
                {
                    SyncTeammateFloor2DoorsFromTempScene();
                }
                if (GUILayout.Button("Xóa File Tạm SampleScene_Teammate_Floor2.unity (Sau Khi Gộp)", GUILayout.Height(24)))
                {
                    DeleteTeammateTempScene();
                }
            }

            if (File.Exists(UiTempScenePath))
            {
                EditorGUILayout.Space(12);
                EditorGUILayout.LabelField("6. Gộp UI Mới Từ Nhánh feature/ui (HUD, Inventory, GameOver, MiniQuest 1-3)", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(
                    "Phát hiện file tạm SampleScene_UI_Import.unity từ nhánh feature/ui. Bấm nút dưới để nhập toàn bộ Canvas UI mới (GameplayHUD_Canvas, GameOverCanvas, MiniQuest1/2/3Canvas, GameHUD_CanvasManager, ảnh tài liệu) vào SampleScene mà KHÔNG ảnh hưởng Map/Sprint 3.",
                    MessageType.Warning);
                if (GUILayout.Button("Gộp Toàn Bộ UI Mới Từ feature/ui Vào SampleScene (1 Cú Bấm)", GUILayout.Height(34)))
                {
                    ImportUiCanvasesFromTempScene();
                }
                if (GUILayout.Button("Xóa File Tạm SampleScene_UI_Import.unity (Sau Khi Gộp Xong)", GUILayout.Height(24)))
                {
                    DeleteUiTempScene();
                }
            }

            EditorGUILayout.EndScrollView();
        }

        // =====================================================================
        // 1. NHÂN ĐÔI QUÁI TẦNG 1 THÀNH INFILTRATOR TÀNG HÌNH UV
        // =====================================================================

        private static void SpawnInfiltratorFromFloor1Monster()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Sprint 3] Hãy tắt Play Mode trước khi tạo quái!");
                return;
            }

            MonsterAI[] allMonsters = Object.FindObjectsByType<MonsterAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            MonsterAI sourceMonster = null;
            int infiltratorCount = 0;

            for (int i = 0; i < allMonsters.Length; i++)
            {
                if (allMonsters[i] == null) continue;
                if (allMonsters[i].Variant == MonsterVariant.Infiltrator_Floor2)
                {
                    infiltratorCount++;
                }
                else if (sourceMonster == null)
                {
                    sourceMonster = allMonsters[i];
                }
            }

            if (sourceMonster == null && allMonsters.Length > 0)
            {
                sourceMonster = allMonsters[0];
            }

            if (sourceMonster == null)
            {
                Debug.LogError("[Sprint 3] Không tìm thấy con quái nào ở Tầng 1 trong Scene để nhân đôi!");
                return;
            }

            Vector3 spawnPos = GetSceneViewFloorPosition(1.8f);
            GameObject clone = Object.Instantiate(sourceMonster.gameObject, spawnPos, Quaternion.identity);
            clone.name = $"Monster_Infiltrator_{infiltratorCount + 1}";
            clone.SetActive(true);

            Undo.RegisterCreatedObjectUndo(clone, "Spawn Infiltrator Monster");

            MonsterAI ai = clone.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.ConfigureAsInfiltrator(85f);
                // Xóa mảng patrolPoints cũ của Tầng 1 để quái tự quét waypoint tuần tra ở tầng mới
                SerializedObject so = new SerializedObject(ai);
                SerializedProperty pp = so.FindProperty("patrolPoints");
                if (pp != null && pp.isArray)
                {
                    pp.ClearArray();
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                EditorUtility.SetDirty(ai);
            }

            Selection.activeGameObject = clone;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Sprint 3] Đã nhân đôi '{sourceMonster.name}' thành Bóng Ma Tàng Hình '{clone.name}' tại {spawnPos}! Hãy chỉnh vị trí nếu cần rồi Bake NavMesh + Ctrl+S.", clone);
        }

        // =====================================================================
        // 2. CÁC CỤM CÂU ĐỐ SPRINT 3 (CĐ4, CĐ5, CĐ6, CĐ7)
        // =====================================================================

        private static void SpawnCd4SecurityRoomBundle()
        {
            if (Application.isPlaying) return;

            Vector3 basePos = GetSceneViewFloorPosition(2.2f);
            GameObject root = new GameObject("Sprint3_CD4_PhongAnNinh_SR2");
            root.transform.position = basePos;
            Undo.RegisterCreatedObjectUndo(root, "Create CD4 Security Room");

            // 1. Hệ thống Camera Giám Sát + Bàn Màn Hình CCTV
            GameObject monitorDesk = CreateStyledBox("Monitor_CCTV_CD4", root.transform, new Vector3(0f, 0.95f, 0f), new Vector3(0.9f, 0.55f, 0.16f), new Color(0.08f, 0.15f, 0.18f, 1f));
            GameObject screenFace = CreateStyledBox("CCTV_ScreenGlow", monitorDesk.transform, new Vector3(0f, 0f, -0.52f), new Vector3(0.86f, 0.80f, 0.12f), new Color(0.14f, 0.72f, 0.68f, 1f), removeCollider: true, emissive: true);
            _ = screenFace;

            SecurityCameraSystem camSys = root.AddComponent<SecurityCameraSystem>();
            SecurityMonitorInteractable monitorInt = monitorDesk.AddComponent<SecurityMonitorInteractable>();
            monitorInt.Configure(camSys, "Màn Hình Camera Giám Sát Tầng 2 (CĐ4)");

            // Tạo sẵn 3 góc Camera để kéo vào 3 khu vực (Hành lang / Phòng Lưu trữ / Khu Server)
            string[] camNames = { "CAM_01_HanhLang", "CAM_02_PhongLuuTru", "CAM_03_KhuServer" };
            string[] camLabels = { "CAM-01: HÀNH LANG CHÍNH TẦNG 2", "CAM-02: PHÒNG LƯU TRỮ HỒ SƠ", "CAM-03: HÀNH LANG PHÒNG SERVER" };
            Vector3[] camOffsets = { new Vector3(-4f, 2.8f, 4f), new Vector3(0f, 2.8f, 6f), new Vector3(4f, 2.8f, 4f) };

            SecurityCameraNode[] nodes = new SecurityCameraNode[3];
            for (int i = 0; i < 3; i++)
            {
                GameObject camObj = new GameObject(camNames[i]);
                camObj.transform.SetParent(root.transform, false);
                camObj.transform.localPosition = camOffsets[i];
                camObj.transform.localRotation = Quaternion.Euler(22f, 180f, 0f);
                Camera c = camObj.AddComponent<Camera>();
                c.fieldOfView = 72f;
                c.nearClipPlane = 0.15f;
                c.farClipPlane = 45f;
                c.enabled = false;

                // Khối hộp mô phỏng thân camera để dễ nhìn thấy và kéo trong Scene View
                CreateStyledBox("CameraBody_Visual", camObj.transform, Vector3.zero, new Vector3(0.18f, 0.14f, 0.28f), new Color(0.20f, 0.24f, 0.28f, 1f), removeCollider: true);

                nodes[i] = new SecurityCameraNode
                {
                    cameraLabel = camLabels[i],
                    cameraComponent = c,
                    zoneCenter = camObj.transform,
                    detectionRadius = 18f
                };
            }
            camSys.ConfigureCameras(nodes);

            // 2. Thẻ Từ Phòng Lưu Trữ (keycard_archive)
            GameObject keycard = CreateStyledBox("Pickup_TheTu_PhongLuuTru", root.transform, new Vector3(0.85f, 0.85f, 0f), new Vector3(0.18f, 0.02f, 0.12f), new Color(0.18f, 0.78f, 0.96f, 1f), removeCollider: false, emissive: true);
            keycard.AddComponent<PickupItem>().ConfigureItem("keycard_archive", "Thẻ Từ Phòng Lưu Trữ", ItemCategory.Keycard, 1);

            // 3. Trạm Lưu Thủ Công Safe Room SR2
            GameObject sr2 = CreateStyledBox("SafeRoom_SR2_PhongAnNinh", root.transform, new Vector3(-1.05f, 0.88f, 0f), new Vector3(0.46f, 0.34f, 0.32f), new Color(0.14f, 0.36f, 0.30f, 1f));
            CreatePointLight("SR2_WarmLight", sr2.transform, new Vector3(0f, 0.55f, 0f), new Color(0.42f, 0.96f, 0.76f, 1f), 4.5f, 1.1f);
            sr2.AddComponent<SafeRoomSaveStation>().ConfigureStation("SR2 - Phòng An Ninh Tầng 2", 6.0f);

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[Sprint 3] Đã tạo Cụm CĐ4 (Phòng An Ninh + 3 Camera CCTV + Thẻ Lưu Trữ + Safe Room SR2). Hãy kéo 3 object CAM_01/02/03 tới 3 hành lang cần soi!", root);
        }

        private static void SpawnCd5ArchiveFilesBundle()
        {
            if (Application.isPlaying) return;

            Vector3 basePos = GetSceneViewFloorPosition(2.0f);
            GameObject root = new GameObject("Sprint3_CD5_PhongLuuTru_HoSo");
            root.transform.position = basePos;
            Undo.RegisterCreatedObjectUndo(root, "Create CD5 Archive Files");

            CreateDocumentProp(
                "HoSo_MauVat_E07",
                root.transform,
                new Vector3(-0.75f, 0.85f, 0f),
                "doc_archive_e07",
                "Hồ Sơ Mẫu Vật E-07 (Crawler)",
                "PHÒNG LƯU TRỮ HỒ SƠ — PHÂN LOẠI MẬT\n\n" +
                "Mã mẫu vật: E-07 (Kẻ Bò Trườn - Tầng 1)\n" +
                "Đặc tính: Mù một phần, cực kỳ nhạy âm thanh, tốc độ lao đột biến.\n\n" +
                "[GHI CHÚ BẢO MẬT PHÒNG GIÁM ĐỐC]\n" +
                "Cặp chữ số đầu tiên của mật mã 6 số Phòng Giám Đốc ứng với mã hồ sơ này: [ 07 ]");

            CreateDocumentProp(
                "HoSo_MauVat_E03",
                root.transform,
                new Vector3(0f, 0.85f, 0f),
                "doc_archive_e03",
                "Hồ Sơ Mẫu Vật E-03 (Infiltrator)",
                "PHÒNG LƯU TRỮ HỒ SƠ — PHÂN LOẠI MẬT\n\n" +
                "Mã mẫu vật: E-03 (Bóng Ma Sinh Học - Tầng 2)\n" +
                "Đặc tính: Mô da khúc xạ ánh sáng gần như tàng hình trong bóng tối; chỉ lộ rõ nguyên hình dưới tia cực tím UV [V] hoặc ống kính hồng ngoại CCTV.\n\n" +
                "[GHI CHÚ BẢO MẬT PHÒNG GIÁM ĐỐC]\n" +
                "Cặp chữ số thứ hai của mật mã Phòng Giám Đốc ứng với mã hồ sơ này: [ 03 ]");

            CreateDocumentProp(
                "HoSo_MauVat_E00",
                root.transform,
                new Vector3(0.75f, 0.85f, 0f),
                "doc_archive_e00",
                "Hồ Sơ Mẫu Vật E-00 (Subject Zero)",
                "PHÒNG LƯU TRỮ HỒ SƠ — TỐI MẬT\n\n" +
                "Mã mẫu vật: E-00 (Mẫu Vật Số 0 - Giam giữ tại Tầng hầm)\n" +
                "Cảnh báo cấp đỏ: Giáp sinh học kháng đạn thường, chỉ tổn thương sau khi bị làm choáng bởi bẫy điện áp cao hoặc van khí gas.\n\n" +
                "[GHI CHÚ BẢO MẬT PHÒNG GIÁM ĐỐC]\n" +
                "Cặp chữ số cuối cùng: [ 00 ]\n" +
                "Thứ tự ghép mã mở Phòng Giám Đốc: E-07 -> E-03 -> E-00  ==>  070300");

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[Sprint 3] Đã tạo Cụm CĐ5 gồm 3 Hồ sơ E-07, E-03, E-00 (ghép thành mật mã 070300). Hãy rải 3 hồ sơ này trên bàn/kệ trong Phòng Lưu Trữ!", root);
        }

        private static void SpawnCd6DirectorOfficeBundle()
        {
            if (Application.isPlaying) return;

            Vector3 basePos = GetSceneViewFloorPosition(2.0f);
            GameObject root = new GameObject("Sprint3_CD6_PhongGiamDoc");
            root.transform.position = basePos;
            Undo.RegisterCreatedObjectUndo(root, "Create CD6 Director Office");

            // 1. Tài liệu hé lộ sự thật Tiến sĩ Blackwood (SB8)
            CreateDocumentProp(
                "TaiLieu_SuThat_Blackwood_SB8",
                root.transform,
                new Vector3(-0.65f, 0.85f, 0f),
                "doc_director_blackwood_truth",
                "Báo Cáo Tuyệt Mật — Tiến Sĩ Henry Blackwood",
                "BIÊN BẢN TỐI MẬT — DỰ ÁN EVO-DNA (SB8)\n\n" +
                "Ngày 14/11: Hội đồng đã ra lệnh phong tỏa toàn bộ trụ sở khi Mẫu Vật Số 0 thoát khỏi buồng giam Tầng hầm.\n" +
                "Sự thật: Các mẫu ký sinh DNA không phải tai nạn — Blackwood cố tình tiêm biến thể E-00 để tạo ra thế hệ tiến hóa nhân tạo, chấp nhận xóa sổ toàn bộ nhân viên tầng dưới.\n\n" +
                "HƯỚNG DẪN THOÁT HIỂM KHẨN CẤP:\n" +
                "1. Lấy Thẻ Từ Cao Cấp (đang ở trạng thái Chưa Kích Hoạt) trên bàn Giám Đốc.\n" +
                "2. Bấm nút GỠ PHONG TỎA PHÒNG SERVER ngay cạnh bàn.\n" +
                "3. Sang Phòng Server (CĐ7), bật 3 tủ theo đúng thứ tự: VÀNG (Lưu trữ) -> XANH (Mạng) -> ĐỎ (Xác thực), sau đó nạp Thẻ Từ Cao Cấp (5 giây) để mở Cửa Thoát Hiểm chính dưới Tầng hầm.");

            // 2. Thẻ Từ Cao Cấp (Chưa Kích Hoạt)
            GameObject masterCard = CreateStyledBox("Pickup_TheTuCaoCap_ChuaKichHoat", root.transform, new Vector3(0.05f, 0.85f, 0f), new Vector3(0.20f, 0.025f, 0.13f), new Color(1.0f, 0.72f, 0.16f, 1f), removeCollider: false, emissive: true);
            masterCard.AddComponent<PickupItem>().ConfigureItem(
                ServerPuzzleController.MasterCardInactiveId,
                "Thẻ Từ Cao Cấp (Chưa Kích Hoạt)",
                ItemCategory.Keycard,
                1);

            // 3. Nút Gỡ Phong Tỏa Phòng Server (ServerLockdownSwitch)
            GameObject switchBox = CreateStyledBox("NutGoPhongToa_PhongServer", root.transform, new Vector3(0.75f, 0.90f, 0f), new Vector3(0.32f, 0.20f, 0.24f), new Color(0.18f, 0.20f, 0.24f, 1f));
            GameObject ledObj = CreateStyledBox("Lockdown_LED", switchBox.transform, new Vector3(0f, 0.60f, 0f), new Vector3(0.45f, 0.35f, 0.45f), new Color(0.95f, 0.16f, 0.14f, 1f), removeCollider: true, emissive: true);
            Light ledLight = CreatePointLight("Lockdown_Light", switchBox.transform, new Vector3(0f, 0.45f, 0f), new Color(0.95f, 0.16f, 0.14f, 1f), 2.8f, 1.2f);
            switchBox.AddComponent<ServerLockdownSwitch>().ConfigureVisuals(ledObj.GetComponent<Renderer>(), ledLight);

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[Sprint 3] Đã tạo Cụm CĐ6 (Phòng Giám Đốc: Tài liệu Blackwood + Thẻ Từ Cao Cấp + Nút Gỡ Phong Tỏa Phòng Server)!", root);
        }

        private static void SpawnCd7ServerRoomBundle()
        {
            if (Application.isPlaying) return;

            Vector3 basePos = GetSceneViewFloorPosition(2.4f);
            GameObject root = new GameObject("Sprint3_CD7_PhongServer");
            root.transform.position = basePos;
            Undo.RegisterCreatedObjectUndo(root, "Create CD7 Server Room");

            ServerPuzzleController puzzle = root.AddComponent<ServerPuzzleController>();
            ServerRackInteractable[] nodes = new ServerRackInteractable[4];

            // Đặt thứ tự vị trí xáo trộn nhẹ để người chơi phải đọc màu chứ không bấm từ trái sang phải
            nodes[0] = CreateServerRackNode("TuServer_1_Vang_LuuTru", root.transform, new Vector3(-1.35f, 1.0f, 0f), new Vector3(0.68f, 2.0f, 0.65f), new Color(1.0f, 0.84f, 0.14f, 1f), ServerNodeRole.YellowStorage, puzzle);
            nodes[1] = CreateServerRackNode("TuServer_2_Xanh_Mang", root.transform, new Vector3(0.65f, 1.0f, 0f), new Vector3(0.68f, 2.0f, 0.65f), new Color(0.16f, 0.62f, 1.0f, 1f), ServerNodeRole.BlueNetwork, puzzle);
            nodes[2] = CreateServerRackNode("TuServer_3_Do_XacThuc", root.transform, new Vector3(-0.35f, 1.0f, 0f), new Vector3(0.68f, 2.0f, 0.65f), new Color(0.98f, 0.20f, 0.22f, 1f), ServerNodeRole.RedAuth, puzzle);
            nodes[3] = CreateServerRackNode("TramKichHoat_TheTuCaoCap", root.transform, new Vector3(1.85f, 0.65f, 0f), new Vector3(0.55f, 1.3f, 0.50f), new Color(0.24f, 0.92f, 0.78f, 1f), ServerNodeRole.CardActivatorTerminal, puzzle);

            puzzle.RegisterManagedNodes(nodes);

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[Sprint 3] Đã tạo Cụm CĐ7 (Phòng Server: 3 Tủ Vàng/Xanh/Đỏ + Trạm Kích Hoạt Thẻ 5s -> CP6)!", root);
        }

        // =====================================================================
        // 3. CẤU HÌNH CỬA SPRINT 3 CHO CÁNH CỬA ĐANG CHỌN
        // =====================================================================

        private static void ConfigureSelectedDoorArchiveKeycard()
        {
            DoorController dc = EnsureDoorOnSelection();
            if (dc == null) return;
            Undo.RecordObject(dc, "Configure Archive Keycard Door");
            dc.ConfigureKeycardDoor("Cửa Phòng Lưu Trữ Hồ Sơ", dc.transform, dc.MotionMode, dc.OpenAngle, dc.SlideDirectionSign, "keycard_archive", "Thẻ Từ Phòng Lưu Trữ");
            EditorUtility.SetDirty(dc);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Sprint 3] '{dc.name}' -> Cửa Phòng Lưu Trữ (Khóa Thẻ Từ Phòng Lưu Trữ - CĐ4).", dc);
        }

        private static void ConfigureSelectedDoorDirectorPasscode()
        {
            DoorController dc = EnsureDoorOnSelection();
            if (dc == null) return;
            Undo.RecordObject(dc, "Configure Director Passcode Door");
            dc.ConfigureSprint3PasscodeDoor("Cửa Phòng Giám Đốc", "070300", 12f, "CP5 - Mở Cửa Phòng Giám Đốc (070300)", isDirectorDoor: true);
            EditorUtility.SetDirty(dc);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Sprint 3] '{dc.name}' -> Cửa Phòng Giám Đốc (Mật mã 070300, sai 3 lần báo động 12m, mở xong lưu CP5).", dc);
        }

        private static void ConfigureSelectedDoorServerLockdown()
        {
            DoorController dc = EnsureDoorOnSelection();
            if (dc == null) return;
            Undo.RecordObject(dc, "Configure Server Lockdown Door");
            dc.ConfigureServerLockdownDoor("Cửa Phòng Server (Phong Tỏa)");
            EditorUtility.SetDirty(dc);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Sprint 3] '{dc.name}' -> Cửa Phòng Server (Bị phong tỏa cho tới khi bấm nút CĐ6 trong Phòng Giám Đốc).", dc);
        }

        private static DoorController EnsureDoorOnSelection()
        {
            if (Application.isPlaying) return null;
            GameObject go = Selection.activeGameObject;
            if (go == null || !go.scene.IsValid())
            {
                Debug.LogWarning("[Sprint 3] Hãy chọn 1 cánh cửa trong Scene View trước!");
                return null;
            }

            DoorController dc = go.GetComponent<DoorController>();
            if (dc == null)
            {
                dc = Undo.AddComponent<DoorController>(go);
            }
            return dc;
        }

        // =====================================================================
        // 4. BAKE NAVMESH ĐA TẦNG GỌN 1 NÚT
        // =====================================================================

        private static void BakeMultiFloorNavMesh()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Sprint 3] Hãy tắt Play Mode trước khi Bake NavMesh!");
                return;
            }

            GameObject mapRoot = FindActiveMapRoot();
            if (mapRoot == null)
            {
                Debug.LogError("[Sprint 3] Không tìm thấy Map trong Scene!");
                return;
            }

            // Cấu hình Agent chuẩn 1x đa tầng (dốc cầu thang 50°, bậc thang 0.46m)
            SerializedObject navSettingsObj = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("NavMeshProjectSettings"));
            SerializedProperty settingsArr = navSettingsObj.FindProperty("m_Settings");
            if (settingsArr != null && settingsArr.isArray && settingsArr.arraySize > 0)
            {
                SerializedProperty humanoid = settingsArr.GetArrayElementAtIndex(0);
                humanoid.FindPropertyRelative("agentRadius").floatValue = 0.24f;
                humanoid.FindPropertyRelative("agentHeight").floatValue = 1.65f;
                humanoid.FindPropertyRelative("agentSlope").floatValue = 50f;
                humanoid.FindPropertyRelative("agentClimb").floatValue = 0.46f;
                navSettingsObj.ApplyModifiedProperties();
            }

            MarkIgnoredFromNavMesh<DoorController>(mapRoot);
            MarkIgnoredFromNavMesh<DraggableProp>(mapRoot);
            MarkIgnoredFromNavMesh<PickupItem>(mapRoot);
            MarkIgnoredFromNavMesh<ObjectiveTriggerZone>(mapRoot);

            NavMeshSurface surface = mapRoot.GetComponent<NavMeshSurface>();
            if (surface == null) surface = mapRoot.AddComponent<NavMeshSurface>();

            surface.agentTypeID = 0;
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.08f;
            surface.overrideTileSize = true;
            surface.tileSize = 128;
            surface.minRegionArea = 2.0f;
            surface.ignoreNavMeshAgent = true;
            surface.ignoreNavMeshObstacle = true;

            Physics.SyncTransforms();
            surface.BuildNavMesh();

            EditorUtility.SetDirty(surface);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            int totalTris = tri.indices != null ? tri.indices.Length / 3 : 0;
            Debug.Log($"[Sprint 3] Đã Bake NavMesh Đa Tầng thành công cho '{mapRoot.name}' (Tổng: {totalTris} tam giác). Hãy bấm Ctrl+S để lưu Scene!");
        }

        private static void MarkIgnoredFromNavMesh<T>(GameObject mapRoot) where T : Component
        {
            T[] comps = mapRoot.GetComponentsInChildren<T>(true);
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] == null) continue;
                NavMeshModifier mod = comps[i].GetComponent<NavMeshModifier>();
                if (mod == null) mod = comps[i].gameObject.AddComponent<NavMeshModifier>();
                mod.ignoreFromBuild = true;
                mod.overrideArea = false;
                mod.applyToChildren = false;
            }
        }

        private static GameObject FindActiveMapRoot()
        {
            NavMeshSurface existingSurface = Object.FindFirstObjectByType<NavMeshSurface>();
            if (existingSurface != null) return existingSurface.gameObject;

            GameObject byName = GameObject.Find("Demo_moitruong_0212");
            if (byName != null) return byName;

            GameObject best = null;
            int maxRends = 5;
            GameObject[] roots = EditorSceneManager.GetActiveScene().GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] == null || roots[i].GetComponent<FirstPersonController>() != null || roots[i].GetComponent<MonsterAI>() != null) continue;
                int count = roots[i].GetComponentsInChildren<Renderer>(true).Length;
                if (count > maxRends)
                {
                    maxRends = count;
                    best = roots[i];
                }
            }
            return best;
        }

        // =====================================================================
        // HELPERS TẠO VẬT THỂ GỌN TRONG EDITOR
        // =====================================================================

        private static Vector3 GetSceneViewFloorPosition(float forwardDist)
        {
            Vector3 target = Vector3.zero;
            SceneView sv = SceneView.lastActiveSceneView;
            if (sv != null && sv.camera != null)
            {
                target = sv.camera.transform.position + sv.camera.transform.forward * forwardDist;
                if (Physics.Raycast(target + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
                {
                    return hit.point;
                }
                return new Vector3(target.x, sv.pivot.y, target.z);
            }

            FirstPersonController fp = Object.FindFirstObjectByType<FirstPersonController>();
            if (fp != null) return fp.transform.position + fp.transform.forward * 2f;
            return target;
        }

        private static GameObject CreateStyledBox(
            string objName,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Color color,
            bool removeCollider = false,
            bool emissive = false)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = objName;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;

            if (removeCollider)
            {
                Collider c = go.GetComponent<Collider>();
                if (c != null) Object.DestroyImmediate(c);
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && shader != null)
            {
                Material mat = new Material(shader);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                else mat.color = color;

                if (emissive && mat.HasProperty("_EmissionColor"))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", color * 1.2f);
                }
                r.sharedMaterial = mat;
            }

            return go;
        }

        private static Light CreatePointLight(string objName, Transform parent, Vector3 localPos, Color color, float range, float intensity)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            return l;
        }

        private static void CreateDocumentProp(string objName, Transform parent, Vector3 localPos, string docId, string title, string body)
        {
            GameObject sheet = CreateStyledBox(objName, parent, localPos, new Vector3(0.28f, 0.02f, 0.36f), new Color(0.92f, 0.88f, 0.76f, 1f), removeCollider: false, emissive: false);
            sheet.AddComponent<DocumentItem>().ConfigureDocument(docId, title, body, triggerStartQuest: false);
        }

        private static ServerRackInteractable CreateServerRackNode(
            string objName,
            Transform parent,
            Vector3 localPos,
            Vector3 bodyScale,
            Color accentColor,
            ServerNodeRole role,
            ServerPuzzleController controller)
        {
            GameObject rack = CreateStyledBox(objName, parent, localPos, bodyScale, new Color(0.11f, 0.13f, 0.17f, 1f));
            GameObject ledStrip = CreateStyledBox("StatusLED", rack.transform, new Vector3(0f, 0.32f, -0.52f), new Vector3(0.75f, 0.14f, 0.08f), accentColor, removeCollider: true, emissive: true);
            Light ledLight = CreatePointLight("RackLight", rack.transform, new Vector3(0f, 0.32f, -0.75f), accentColor, 3.2f, 0.5f);

            ServerRackInteractable interactable = rack.AddComponent<ServerRackInteractable>();
            interactable.ConfigureNode(role, controller, ledStrip.GetComponent<Renderer>(), ledLight);
            return interactable;
        }

        // =====================================================================
        // 5. ĐỒNG BỘ SỬA CỬA TẦNG 2 TỪ SCENE BẠN CÙNG NHÓM (KHÔNG MẤT SPRINT 3)
        // =====================================================================

        private const string TeammateTempScenePath = "Assets/Scenes/SampleScene_Teammate_Floor2.unity";

        private static void SyncTeammateFloor2DoorsFromTempScene()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Sprint 3] Hãy tắt Play Mode trước khi đồng bộ Scene!");
                return;
            }

            if (!File.Exists(TeammateTempScenePath))
            {
                Debug.LogWarning("[Sprint 3] Không tìm thấy file tạm SampleScene_Teammate_Floor2.unity.");
                return;
            }

            Scene mainScene = EditorSceneManager.GetActiveScene();
            if (!mainScene.IsValid() || !mainScene.path.EndsWith("SampleScene.unity", System.StringComparison.OrdinalIgnoreCase))
            {
                Debug.LogError("[Sprint 3] Vui lòng mở SampleScene.unity làm Scene chính trước khi bấm Gộp!");
                return;
            }

            Dictionary<string, Transform> mainPathMap = BuildScenePathMap(mainScene);
            Scene mateScene = EditorSceneManager.OpenScene(TeammateTempScenePath, OpenSceneMode.Additive);
            if (!mateScene.IsValid())
            {
                Debug.LogError("[Sprint 3] Không mở được SampleScene_Teammate_Floor2.unity!");
                return;
            }

            int addedDoors = 0;
            int updatedDoors = 0;
            int preservedSprint3Doors = 0;
            List<DoorController> mateDoors = new List<DoorController>(32);

            GameObject[] mateRoots = mateScene.GetRootGameObjects();
            for (int i = 0; i < mateRoots.Length; i++)
            {
                if (mateRoots[i] != null)
                {
                    mateDoors.AddRange(mateRoots[i].GetComponentsInChildren<DoorController>(true));
                }
            }

            for (int i = 0; i < mateDoors.Count; i++)
            {
                DoorController srcDoor = mateDoors[i];
                if (srcDoor == null) continue;

                string path = GetHierarchyPath(srcDoor.transform);
                if (!mainPathMap.TryGetValue(path, out Transform dstTrans) || dstTrans == null) continue;

                DoorController dstDoor = dstTrans.GetComponent<DoorController>();
                bool isNew = false;
                if (dstDoor == null)
                {
                    dstDoor = Undo.AddComponent<DoorController>(dstTrans.gameObject);
                    isNew = true;
                    addedDoors++;
                }

                SerializedObject srcSo = new SerializedObject(srcDoor);
                SerializedObject dstSo = new SerializedObject(dstDoor);

                bool isCustomSprint3Locked = !isNew && IsCustomSprint3Door(dstSo);

                // Luôn đồng bộ hình học chuyển động cửa (quay/trượt/bản lề/góc mở)
                CopySerializedProp(srcSo, dstSo, "motionMode");
                CopySerializedProp(srcSo, dstSo, "flipHingeEdge");
                CopySerializedProp(srcSo, dstSo, "openAngle");
                CopySerializedProp(srcSo, dstSo, "slideDirectionSign");
                CopySerializedProp(srcSo, dstSo, "slideWidthRatio");

                // Chỉ copy phân loại khóa nếu cánh cửa bên SampleScene KHÔNG phải cửa khóa Sprint 3 (CĐ4/CĐ5/CĐ6) của mình
                if (!isCustomSprint3Locked)
                {
                    CopySerializedProp(srcSo, dstSo, "doorType");
                    CopySerializedProp(srcSo, dstSo, "doorTitle");
                    CopySerializedProp(srcSo, dstSo, "correctPasscode");
                    CopySerializedProp(srcSo, dstSo, "requiredKeycardId");
                    CopySerializedProp(srcSo, dstSo, "requiredKeycardName");
                    CopySerializedProp(srcSo, dstSo, "requiresFusePower");
                    updatedDoors++;
                }
                else
                {
                    preservedSprint3Doors++;
                }

                // Gắn lại tay nắm rời & cửa đôi nếu bạn ấy có chỉnh
                CopyMappedTransformArray(srcSo, dstSo, "attachedParts", mainPathMap);
                SerializedProperty srcPaired = srcSo.FindProperty("pairedDoor");
                SerializedProperty dstPaired = dstSo.FindProperty("pairedDoor");
                if (srcPaired != null && dstPaired != null && srcPaired.objectReferenceValue is DoorController matePartner && matePartner != null)
                {
                    string partnerPath = GetHierarchyPath(matePartner.transform);
                    if (mainPathMap.TryGetValue(partnerPath, out Transform dstPartnerTrans) && dstPartnerTrans != null)
                    {
                        DoorController dstPartnerDoor = dstPartnerTrans.GetComponent<DoorController>();
                        if (dstPartnerDoor == null) dstPartnerDoor = Undo.AddComponent<DoorController>(dstPartnerTrans.gameObject);
                        dstPaired.objectReferenceValue = dstPartnerDoor;
                    }
                }

                dstSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(dstDoor);

                // Đồng bộ cả vị trí/xoay nếu bạn ấy nắn lại khung cánh cửa bị lệch
                if ((dstTrans.localPosition - srcDoor.transform.localPosition).sqrMagnitude > 0.0001f ||
                    Quaternion.Angle(dstTrans.localRotation, srcDoor.transform.localRotation) > 0.25f)
                {
                    Undo.RecordObject(dstTrans, "Sync Door Transform");
                    dstTrans.localPosition = srcDoor.transform.localPosition;
                    dstTrans.localRotation = srcDoor.transform.localRotation;
                    EditorUtility.SetDirty(dstTrans);
                }
            }

            EditorSceneManager.CloseScene(mateScene, removeScene: true);
            EditorSceneManager.MarkSceneDirty(mainScene);

            Debug.Log(
                $"[Sprint 3 Sync Hoàn Tất] Đã đồng bộ sửa cửa từ SampleScene_Teammate_Floor2.unity vào SampleScene.unity:\n" +
                $"   - Cửa mới gắn thêm: {addedDoors}\n" +
                $"   - Cửa cập nhật góc/bản lề/thông số: {updatedDoors}\n" +
                $"   - Cửa khóa Sprint 3 (CĐ4/CĐ5/CĐ6) được giữ nguyên khóa: {preservedSprint3Doors}\n" +
                $"Gợi ý: Kiểm tra lại cửa Tầng 2 -> bấm 'Bake NavMesh Toàn Map' -> Ctrl+S, rồi bấm nút 'Xóa File Tạm' ở dưới!");
        }

        private static void DeleteTeammateTempScene()
        {
            if (Application.isPlaying) return;
            if (!File.Exists(TeammateTempScenePath)) return;

            AssetDatabase.DeleteAsset(TeammateTempScenePath);
            AssetDatabase.Refresh();
            Debug.Log("[Sprint 3] Đã xóa sạch file tạm SampleScene_Teammate_Floor2.unity!");
        }

        private static bool IsCustomSprint3Door(SerializedObject doorSo)
        {
            SerializedProperty codeProp = doorSo.FindProperty("correctPasscode");
            if (codeProp != null && codeProp.stringValue == "070300") return true;

            SerializedProperty lockdownProp = doorSo.FindProperty("requiresServerLockdownLift");
            if (lockdownProp != null && lockdownProp.boolValue) return true;

            SerializedProperty keyProp = doorSo.FindProperty("requiredKeycardId");
            if (keyProp != null && keyProp.stringValue == "keycard_archive") return true;

            SerializedProperty dirQuestProp = doorSo.FindProperty("triggersDirectorOfficeQuest");
            if (dirQuestProp != null && dirQuestProp.boolValue) return true;

            return false;
        }

        private static void CopySerializedProp(SerializedObject src, SerializedObject dst, string propName)
        {
            SerializedProperty sp = src.FindProperty(propName);
            SerializedProperty dp = dst.FindProperty(propName);
            if (sp == null || dp == null || sp.propertyType != dp.propertyType) return;

            switch (sp.propertyType)
            {
                case SerializedPropertyType.Integer: dp.intValue = sp.intValue; break;
                case SerializedPropertyType.Boolean: dp.boolValue = sp.boolValue; break;
                case SerializedPropertyType.Float: dp.floatValue = sp.floatValue; break;
                case SerializedPropertyType.String: dp.stringValue = sp.stringValue; break;
                case SerializedPropertyType.Enum: dp.enumValueIndex = sp.enumValueIndex; break;
            }
        }

        private static void CopyMappedTransformArray(SerializedObject src, SerializedObject dst, string propName, Dictionary<string, Transform> mainMap)
        {
            SerializedProperty sp = src.FindProperty(propName);
            SerializedProperty dp = dst.FindProperty(propName);
            if (sp == null || dp == null || !sp.isArray || sp.arraySize == 0) return;

            List<Transform> mapped = new List<Transform>(sp.arraySize);
            for (int i = 0; i < sp.arraySize; i++)
            {
                Transform t = sp.GetArrayElementAtIndex(i).objectReferenceValue as Transform;
                if (t == null) continue;
                if (mainMap.TryGetValue(GetHierarchyPath(t), out Transform dstT) && dstT != null)
                {
                    mapped.Add(dstT);
                }
            }

            if (mapped.Count > 0)
            {
                dp.arraySize = mapped.Count;
                for (int i = 0; i < mapped.Count; i++)
                {
                    dp.GetArrayElementAtIndex(i).objectReferenceValue = mapped[i];
                }
            }
        }

        private static Dictionary<string, Transform> BuildScenePathMap(Scene scene)
        {
            Dictionary<string, Transform> map = new Dictionary<string, Transform>(1024);
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] == null) continue;
                Transform[] all = roots[i].GetComponentsInChildren<Transform>(true);
                for (int j = 0; j < all.Length; j++)
                {
                    if (all[j] == null) continue;
                    string p = GetHierarchyPath(all[j]);
                    if (!map.ContainsKey(p)) map[p] = all[j];
                }
            }
            return map;
        }

        private static string GetHierarchyPath(Transform target)
        {
            if (target == null) return string.Empty;
            string path = target.name;
            Transform cur = target.parent;
            while (cur != null)
            {
                path = cur.name + "/" + path;
                cur = cur.parent;
            }
            return path;
        }

        // =====================================================================
        // 6. GỘP TOÀN BỘ CANVAS UI MỚI TỪ NHÁNH feature/ui VÀO SampleScene
        // =====================================================================

        private const string UiTempScenePath = "Assets/Scenes/SampleScene_UI_Import.unity";

        private static bool IsImportableUiRoot(GameObject root)
        {
            if (root == null) return false;
            string n = root.name;
            string lower = n.ToLowerInvariant();

            // Tuyệt đối không đụng vào Map, Nhân vật, Quái vật, Máy phát điện, Thang máy, Cụm Sprint 3
            if (lower.Contains("demo_moitruong") ||
                lower.Contains("firstperson") ||
                lower.Contains("player_pov") ||
                lower.Contains("monster") ||
                lower.Contains("sprint3_") ||
                lower.Contains("generator") ||
                lower.Contains("elevator") ||
                lower.Contains("basement") ||
                lower.Contains("evodna_quest") ||
                lower.Contains("chemical"))
            {
                return false;
            }

            if (root.GetComponent<Canvas>() != null ||
                root.GetComponent<GameHUDManager>() != null ||
                root.GetComponent<VideoPlayer>() != null ||
                root.GetComponent<UnityEngine.EventSystems.EventSystem>() != null)
            {
                return true;
            }

            return lower.Contains("canvas") ||
                   lower.Contains("miniquest") ||
                   lower.Contains("gameover") ||
                   lower.Contains("gamehud") ||
                   lower.Contains("mainmenuvideo");
        }

        private static void ImportUiCanvasesFromTempScene()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[UI Merge] Hãy tắt Play Mode trước khi gộp UI!");
                return;
            }

            if (!File.Exists(UiTempScenePath))
            {
                Debug.LogWarning("[UI Merge] Không tìm thấy file tạm SampleScene_UI_Import.unity.");
                return;
            }

            Scene mainScene = EditorSceneManager.GetActiveScene();
            if (!mainScene.IsValid() || !mainScene.path.EndsWith("SampleScene.unity", System.StringComparison.OrdinalIgnoreCase))
            {
                Debug.LogError("[UI Merge] Vui lòng mở SampleScene.unity làm Scene chính trước khi bấm Gộp!");
                return;
            }

            Scene uiScene = EditorSceneManager.OpenScene(UiTempScenePath, OpenSceneMode.Additive);
            if (!uiScene.IsValid())
            {
                Debug.LogError("[UI Merge] Không mở được SampleScene_UI_Import.unity!");
                return;
            }

            GameObject[] uiRoots = uiScene.GetRootGameObjects();
            GameObject[] mainRoots = mainScene.GetRootGameObjects();

            // 1. Ghi lại các Sprite ảnh xem trước của DocumentItem từ Scene UI theo documentId
            Dictionary<string, Sprite> docPreviewById = new Dictionary<string, Sprite>(System.StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < uiRoots.Length; i++)
            {
                if (uiRoots[i] == null) continue;
                DocumentItem[] uiDocs = uiRoots[i].GetComponentsInChildren<DocumentItem>(true);
                for (int d = 0; d < uiDocs.Length; d++)
                {
                    if (uiDocs[d] == null) continue;
                    SerializedObject dso = new SerializedObject(uiDocs[d]);
                    SerializedProperty idP = dso.FindProperty("documentId");
                    SerializedProperty imgP = dso.FindProperty("documentPreviewImage");
                    if (idP != null && imgP != null && !string.IsNullOrEmpty(idP.stringValue) && imgP.objectReferenceValue is Sprite sp && sp != null)
                    {
                        docPreviewById[idP.stringValue] = sp;
                    }
                }
            }

            // 2. Xóa các bản Canvas/HUD cũ trùng tên trong SampleScene rồi chuyển bản UI mới từ uiScene sang SampleScene
            List<string> importedNames = new List<string>(16);
            List<GameObject> toMove = new List<GameObject>(16);
            HashSet<string> incomingNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < uiRoots.Length; i++)
            {
                GameObject r = uiRoots[i];
                if (!IsImportableUiRoot(r)) continue;
                toMove.Add(r);
                incomingNames.Add(r.name);
            }

            for (int i = 0; i < mainRoots.Length; i++)
            {
                GameObject mr = mainRoots[i];
                if (mr == null) continue;
                if (incomingNames.Contains(mr.name) && IsImportableUiRoot(mr))
                {
                    Undo.DestroyObjectImmediate(mr);
                }
            }

            for (int i = 0; i < toMove.Count; i++)
            {
                GameObject uiObj = toMove[i];
                if (uiObj == null) continue;
                SceneManager.MoveGameObjectToScene(uiObj, mainScene);
                Undo.RegisterCreatedObjectUndo(uiObj, "Import UI Root");
                importedNames.Add(uiObj.name);
            }

            EditorSceneManager.CloseScene(uiScene, removeScene: true);

            // 3. Gắn lại ảnh preview cho các DocumentItem cùng ID trong SampleScene (Sổ tay Blackwood, Nhật ký ca trực...)
            int updatedDocs = 0;
            GameObject[] refreshedRoots = mainScene.GetRootGameObjects();
            for (int i = 0; i < refreshedRoots.Length; i++)
            {
                if (refreshedRoots[i] == null) continue;
                DocumentItem[] docs = refreshedRoots[i].GetComponentsInChildren<DocumentItem>(true);
                for (int d = 0; d < docs.Length; d++)
                {
                    if (docs[d] == null) continue;
                    SerializedObject dso = new SerializedObject(docs[d]);
                    SerializedProperty idP = dso.FindProperty("documentId");
                    SerializedProperty imgP = dso.FindProperty("documentPreviewImage");
                    if (idP != null && imgP != null && !string.IsNullOrEmpty(idP.stringValue) &&
                        docPreviewById.TryGetValue(idP.stringValue, out Sprite sp) && sp != null)
                    {
                        imgP.objectReferenceValue = sp;
                        dso.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(docs[d]);
                        updatedDocs++;
                    }
                }
            }

            // 4. Đảm bảo kết nối lại GeneratorPuzzleUI <-> GeneratorPuzzle & GeneratorInteraction cho MiniQuest 3
            GeneratorPuzzle genPuzzle = Object.FindFirstObjectByType<GeneratorPuzzle>(FindObjectsInactive.Include);
            GeneratorPuzzleUI genUi = Object.FindFirstObjectByType<GeneratorPuzzleUI>(FindObjectsInactive.Include);
            GeneratorInteraction genInteract = Object.FindFirstObjectByType<GeneratorInteraction>(FindObjectsInactive.Include);

            if (genUi != null && genPuzzle != null)
            {
                SerializedObject guiSo = new SerializedObject(genUi);
                SerializedProperty pProp = guiSo.FindProperty("puzzle");
                if (pProp != null && pProp.objectReferenceValue == null)
                {
                    pProp.objectReferenceValue = genPuzzle;
                    guiSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(genUi);
                }
            }

            if (genInteract != null && genUi != null)
            {
                SerializedObject giSo = new SerializedObject(genInteract);
                SerializedProperty uiProp = giSo.FindProperty("generatorPuzzleUI");
                if (uiProp != null)
                {
                    uiProp.objectReferenceValue = genUi;
                    giSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(genInteract);
                }
            }

            // 5. Đảm bảo VideoPlayer ở MainMenu chạy bằng UnscaledGameTime
            VideoPlayer[] vps = Object.FindObjectsByType<VideoPlayer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < vps.Length; i++)
            {
                if (vps[i] != null)
                {
                    vps[i].timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
                    EditorUtility.SetDirty(vps[i]);
                }
            }

            EditorSceneManager.MarkSceneDirty(mainScene);
            Debug.Log(
                $"[UI Merge Hoàn Tất] Đã nhập {importedNames.Count} cụm UI mới từ feature/ui vào SampleScene.unity:\n" +
                $"   - Danh sách: {string.Join(", ", importedNames)}\n" +
                $"   - Ảnh minh họa Tài liệu đã đồng bộ: {updatedDocs}\n" +
                $"Gợi ý: Bấm Ctrl+S lưu SampleScene.unity, chạy Play kiểm tra HUD / Túi đồ / GameOver / MiniQuest 1-2-3, rồi bấm nút 'Xóa File Tạm SampleScene_UI_Import.unity'!");
        }

        private static void DeleteUiTempScene()
        {
            if (Application.isPlaying) return;
            if (!File.Exists(UiTempScenePath)) return;

            AssetDatabase.DeleteAsset(UiTempScenePath);
            AssetDatabase.Refresh();
            Debug.Log("[UI Merge] Đã xóa sạch file tạm SampleScene_UI_Import.unity!");
        }
    }
}
#endif
