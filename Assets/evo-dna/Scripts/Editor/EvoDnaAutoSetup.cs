#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;
using EvoDNA.Player;
using EvoDNA.AI;
using EvoDNA.Combat;
using EvoDNA.Interaction;
using EvoDNA.Systems;

namespace EvoDNA.EditorTools
{
    /// <summary>
    /// Công cụ Setup Evo-DNA gọn sạch theo từng bước.
    /// Hiện tại - Bước 1: Gắn Map mới, gọt bỏ mảnh thừa ngoài rìa, sắp xếp lại độ lớn chuẩn 1x cho Map & Player (chưa gắn Quái).
    /// </summary>
    public static class EvoDnaAutoSetup
    {
        private const string EnvironmentFolder = "Assets/evo-dna/Environement";
        private const string PreferredMapPath = "Assets/evo-dna/Environement/Demo_moitruong_0212.fbx";
        private const string BloodTexturePath = "Assets/evo-dna/UI/blood2.png";
        private const float StandardPlayerScale = 1f;
        private const float TargetDoorHeightMeters = 2.35f;

        [MenuItem("Evo-DNA/Bước 1: Gắn Map Mới + Gọt Mảnh Thừa + Căn Tỉ Lệ Player (Bỏ Quái)", false, 1)]
        public static void Step1_SetupMapAndPlayerClean()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Evo-DNA] Vui lòng tắt Play Mode trước khi chạy Bước 1!");
                return;
            }

            // 1. Bỏ Quái vật & các Map demo cũ khỏi Scene (chưa làm quái vội)
            RemoveObjectIfFound("Parasite L Starkie");
            RemoveObjectIfFound("Demo_moitruong_Tang1_1211");
            RemoveObjectIfFound("Demo_moitruong_huhu");

            // 2. Lấy Map mới (Map bạn đang chọn trong Hierarchy, hoặc tự đưa Demo_moitruong_0212.fbx vào Scene)
            GameObject mapRoot = FindOrSpawnNewMap();
            if (mapRoot == null)
            {
                Debug.LogError("[Evo-DNA] Không tìm thấy file Map FBX nào trong 'Assets/evo-dna/Environement/'!");
                return;
            }

            // Đảm bảo FBX nguồn đã bật Collider, tắt Đèn/Camera thừa từ Blender và tính lại Normals sạch
            string sourcePath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(mapRoot);
            if (!string.IsNullOrEmpty(sourcePath))
            {
                EnsureCleanMapImportSettings(sourcePath);
            }

            // 3. Gọt bỏ các mảnh đồ vật/tường bay thừa ngoài rìa & tắt đèn/camera rác bên trong FBX
            int disabledExtras = CleanImportedLightsAndCameras(mapRoot);
            int hiddenOutliers = HideOutlierPieces(mapRoot, out Bounds buildingBounds);

            // 4. Căn lại độ lớn Map về chuẩn 1x (cửa cao ~2.35m -> vừa khít Player cao 1.85m ở Scale = 1)
            NormalizeMapScaleTo1x(mapRoot, ref buildingBounds);

            // 5. Tạo/sắp xếp lại Player_POV sạch sẽ (Scale = 1) và đặt ngay lên mặt sàn Tầng 1
            GameObject playerObj = SetupCleanPlayerAt1x();
            PlacePlayerOnFloor1(playerObj, buildingBounds);

            Selection.activeGameObject = playerObj;
            EditorUtility.SetDirty(mapRoot);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

            Debug.Log($"[Bước 1 Hoàn Tất] Map: '{mapRoot.name}' (Scale: {mapRoot.transform.localScale.y:0.###}) | Đã gọt {hiddenOutliers} mảnh bay thừa + {disabledExtras} đèn/camera rác | Player_POV đã ở chuẩn 1x trên Tầng 1 (đã bỏ Quái). Hãy bấm Ctrl+S và PLAY để đi thử kiểm tra độ lớn!");
        }

        [MenuItem("Evo-DNA/Bước 2: Gắn Hệ Thống Cửa (Phân loại chuẩn Trượt Ngang & Quay 90°)", false, 2)]
        public static void Step2_SetupAllDoorsClassified()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Evo-DNA] Vui lòng tắt Play Mode trước khi chạy Bước 2!");
                return;
            }

            GameObject mapRoot = FindActiveMapInScene();
            if (mapRoot == null)
            {
                Debug.LogWarning("[Evo-DNA] Không tìm thấy Map trong Scene! Hãy chạy Bước 1 trước hoặc chọn object Map trong Hierarchy.");
                return;
            }

            Transform[] allChildren = mapRoot.GetComponentsInChildren<Transform>(true);
            int slidingCount = 0;
            int hingedNormalCount = 0;
            int hingedPasscodeCount = 0;
            int removedWrongCount = 0;
            const float maxSingleDoorExtent = 3.5f;

            for (int i = 0; i < allChildren.Length; i++)
            {
                if (allChildren[i] == null || !allChildren[i].gameObject.activeInHierarchy) continue;

                GameObject go = allChildren[i].gameObject;
                Renderer rend = go.GetComponent<Renderer>();
                if (rend == null) continue;

                bool isCombinedLarge = rend.bounds.extents.x > maxSingleDoorExtent || rend.bounds.extents.z > maxSingleDoorExtent;
                bool isTooSmallToBeDoor = rend.bounds.size.y < 1.15f; // Loại bỏ tay nắm cửa / ổ khóa rời (VD: defaultMaterial.001)

                // 1. Loại trừ tuyệt đối cửa thang máy, cửa tủ, hộc nhà xác, khung cửa tĩnh, tay nắm rời và mesh gộp
                if (DoorController.IsNonRoomDoor(go) || isCombinedLarge || isTooSmallToBeDoor)
                {
                    if (RemoveDoorComponentsFrom(go))
                    {
                        removedWrongCount++;
                    }
                    continue;
                }

                // 2. Nhóm Cửa Trượt Ngang Trái/Phải (labdoor00, electric_door, DoorD_Door)
                if (DoorController.IsSlidingRoomDoor(go))
                {
                    bool isElectricDoor = go.name.ToLowerInvariant().StartsWith("electric_door") ||
                                          (rend.sharedMaterial != null && rend.sharedMaterial.name.ToLowerInvariant().StartsWith("electric_door"));
                    AttachDoorComponents(
                        go,
                        DoorType.Normal,
                        DoorMotionMode.SlideSide,
                        isElectricDoor ? "Cửa Điện Tầng 1" : "Cửa Trượt Phòng Lab",
                        90f,
                        1f,
                        requireFuse: isElectricDoor);
                    slidingCount++;
                    continue;
                }

                // 3. Nhóm Cửa Quay Bản Lề 90° (Thường & Mật mã 97805)
                if (DoorController.IsHingedRoomDoor(go, out bool isPasscode))
                {
                    if (isPasscode)
                    {
                        AttachDoorComponents(go, DoorType.Passcode, DoorMotionMode.RotateHinge, "Cửa Khóa Điện Tử", 90f, 1f, requireFuse: false);
                        hingedPasscodeCount++;
                    }
                    else
                    {
                        AttachDoorComponents(go, DoorType.Normal, DoorMotionMode.RotateHinge, "Cửa Phòng Lab", 90f, 1f, requireFuse: false);
                        hingedNormalCount++;
                    }
                }
            }

            // 4. Tự động ghép đôi các cặp Cửa Đôi Trượt 2 cánh & gắn các tay nắm cửa rời đi theo cánh cửa
            int pairedDoubleCount = PairDoubleSlidingDoors(mapRoot);
            int attachedHandleCount = AutoAttachDetachedDoorHandles(mapRoot);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Bước 2 Hoàn Tất] Trên Map '{mapRoot.name}':\n" +
                      $"   - Cửa TRƯỢT NGANG: {slidingCount} cánh (trong đó ghép đôi thành {pairedDoubleCount} bộ cửa đôi tự trượt tách 2 bên)\n" +
                      $"   - Cửa QUAY 90° THƯỜNG: {hingedNormalCount} cánh\n" +
                      $"   - Cửa QUAY 90° MẬT MÃ (mã '97805'): {hingedPasscodeCount} cánh\n" +
                      $"   - Đã tự động gắn {attachedHandleCount} tay nắm/phụ kiện rời đi liền theo cánh cửa\n" +
                      $"   - Đã dọn bỏ gắn nhầm (tủ/thang máy/khung/tay nắm rời): {removedWrongCount} object.\n" +
                      $"Gợi ý: Nếu cánh cửa trượt đơn nào trượt ngược chiều trái/phải, chọn nó rồi bấm 'Evo-DNA -> Cửa: Đổi sang TRƯỢT NGANG / Đảo Trái-Phải'!");
        }

        [MenuItem("Evo-DNA/Cửa: In danh sách tất cả Object chứa chữ 'Door' trong Map (Kiểm tra)", false, 13)]
        public static void Tool_LogAllDoorLikeObjects()
        {
            GameObject mapRoot = FindActiveMapInScene();
            if (mapRoot == null)
            {
                Debug.LogWarning("[Evo-DNA] Không tìm thấy Map trong Scene!");
                return;
            }

            Transform[] all = mapRoot.GetComponentsInChildren<Transform>(true);
            int found = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null || !all[i].gameObject.activeInHierarchy) continue;
                GameObject go = all[i].gameObject;
                Renderer r = go.GetComponent<Renderer>();
                if (r == null) continue;

                string nLower = go.name.ToLowerInvariant();
                string pLower = go.transform.parent != null ? go.transform.parent.name.ToLowerInvariant() : string.Empty;
                string matName = r.sharedMaterial != null ? r.sharedMaterial.name : "None";
                if (nLower.Contains("door") || pLower.Contains("door") || matName.ToLowerInvariant().Contains("door"))
                {
                    DoorController dc = go.GetComponent<DoorController>();
                    string status = dc != null ? $"[ĐÃ GẮN: {dc.MotionMode}]" : "[CHƯA GẮN]";
                    Debug.Log($"{status} Name='{go.name}' | Parent='{(go.transform.parent != null ? go.transform.parent.name : "")}' | Mat='{matName}'", go);
                    found++;
                }
            }
            Debug.Log($"[Evo-DNA] Tổng cộng tìm thấy {found} Mesh có liên quan đến 'Door' trong Map '{mapRoot.name}'.");
        }

        [MenuItem("Evo-DNA/Bước 3: Gắn Tương Tác (Đồ Nhặt/Di Chuyển + Ẩn Nấp Giường/Tủ/Ống Kính)", false, 3)]
        public static void Step3_SetupPropsAndHidingSpots()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Evo-DNA] Vui lòng tắt Play Mode trước khi chạy Bước 3!");
                return;
            }

            GameObject mapRoot = FindActiveMapInScene();
            if (mapRoot == null)
            {
                Debug.LogWarning("[Evo-DNA] Không tìm thấy Map trong Scene! Hãy chạy Bước 1 trước hoặc chọn object Map trong Hierarchy.");
                return;
            }

            Transform[] allChildren = mapRoot.GetComponentsInChildren<Transform>(true);
            int hidingBedLockerCount = 0;
            int hidingTubeCount = 0;
            int pickablePropCount = 0;
            const float maxSingleExtent = 3.5f;

            for (int i = 0; i < allChildren.Length; i++)
            {
                if (allChildren[i] == null || !allChildren[i].gameObject.activeInHierarchy) continue;

                GameObject go = allChildren[i].gameObject;
                // Không gắn chồng lên cánh cửa đã gắn DoorController
                if (go.GetComponent<DoorController>() != null) continue;

                Renderer rend = go.GetComponent<Renderer>();
                if (rend == null) continue;

                string n = go.name;
                string nLower = n.ToLowerInvariant();
                string matName = rend.sharedMaterial != null ? rend.sharedMaterial.name : string.Empty;
                string matLower = matName.ToLowerInvariant();
                Vector3 sz = rend.bounds.size;
                bool isCombinedLarge = rend.bounds.extents.x > maxSingleExtent || rend.bounds.extents.z > maxSingleExtent;

                // 1. ĐIỂM ẨN NẤP: Tủ Locker
                if (n.StartsWith("SM_Locker_M_Locker") || nLower.StartsWith("hide_locker") || matName == "M_Locker")
                {
                    EnsureColliderForInteraction(go, isCombinedLarge);
                    GetOrAdd<HidingSpot>(go).ConfigureSpot("Tủ Sắt Locker", HidingSpotType.InsideLocker);
                    EditorUtility.SetDirty(go);
                    hidingBedLockerCount++;
                    continue;
                }

                // 2. ĐIỂM ẨN NẤP: Giường bệnh, Giường nhà xác, Bàn mổ
                if (n.StartsWith("SM_Couch") || nLower.StartsWith("hide_bed") ||
                    matName == "M_Mattress" || matName == "M_ouch" || matName == "Bed" ||
                    matName == "Mattress" || matName.StartsWith("MorgueWheelBed") || matName == "MorgueBox_Bed" ||
                    n == "DissectionTable_Main_20" || n == "Object_32" || matLower.Contains("morguetable"))
                {
                    EnsureColliderForInteraction(go, isCombinedLarge);
                    bool isTable = n == "DissectionTable_Main_20" || n == "Object_32" || matLower.Contains("morguetable");
                    GetOrAdd<HidingSpot>(go).ConfigureSpot(isTable ? "Gầm Bàn Mổ" : "Gầm Giường", HidingSpotType.UnderBedOrTable);
                    EditorUtility.SetDirty(go);
                    hidingBedLockerCount++;
                    continue;
                }

                // 3. ĐIỂM ẨN NẤP: Ống Kính Thí Nghiệm Xanh (defaultMaterial.001..020, Tank / Tank_V2 kích cỡ ống đứng vừa người)
                float horizMax = Mathf.Max(sz.x, sz.z);
                bool looksLikeContainmentTube = !isCombinedLarge &&
                    (nLower.StartsWith("defaultmaterial.") || matName == "Tank" || matName == "Tank_V2") &&
                    sz.y >= 1.35f && sz.y <= 4.0f &&
                    horizMax >= 0.45f && horizMax <= 2.4f;

                if (looksLikeContainmentTube)
                {
                    EnsureColliderForInteraction(go, false);
                    GetOrAdd<HidingSpot>(go).ConfigureSpot("Buồng Ống Thí Nghiệm", HidingSpotType.InsideTube);
                    EditorUtility.SetDirty(go);
                    hidingTubeCount++;
                    continue;
                }

                // 4. ĐỒ VẬT NHẶT / DI CHUYỂN (Khi nhặt bằng [E] -> Cất Túi đồ [T] / Đặt xuống [E] / Ném [G hoặc Chuột Trái]; giữ Chuột Trái để kéo vật nặng)
                if (TryClassifyPickableProp(n, nLower, matName, matLower, out string propTitle, out ItemCategory category, out string itemId))
                {
                    if (isCombinedLarge)
                    {
                        EnsureColliderForInteraction(go, true);
                        DraggableProp oldDp = go.GetComponent<DraggableProp>();
                        if (oldDp != null) Object.DestroyImmediate(oldDp);
                        continue;
                    }

                    EnsureColliderForInteraction(go, false);
                    // Gỡ PickupItem cũ nếu có để tránh trùng lặp, dùng DraggableProp hỗ trợ cả Cất Túi + Đặt + Ném
                    PickupItem oldPickup = go.GetComponent<PickupItem>();
                    if (oldPickup != null) Object.DestroyImmediate(oldPickup);

                    GetOrAdd<DraggableProp>(go).ConfigureProp(propTitle, storable: true, category: category, customItemId: itemId);
                    EditorUtility.SetDirty(go);
                    pickablePropCount++;
                }
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Bước 3 Hoàn Tất] Trên Map '{mapRoot.name}':\n" +
                      $"   - Điểm Ẩn Nấp (Giường / Tủ Locker / Bàn mổ): {hidingBedLockerCount} chỗ\n" +
                      $"   - Điểm Ẩn Nấp (Buồng Ống Kính Thí Nghiệm): {hidingTubeCount} buồng\n" +
                      $"   - Đồ Vật Nhặt được (Nhặt/Đặt [E] / Cất Túi [T] / Ném [G/LMB] / Kéo vật nặng [Giữ LMB]): {pickablePropCount} vật thể.\n" +
                      $"Gợi ý: Bấm Ctrl+S rồi bấm PLAY! Bấm [Tab] mở Túi đồ & Tài liệu, bấm [F1] mở Hướng dẫn, [Esc] Tạm dừng.");
        }

        [MenuItem("Evo-DNA/Bước 4: Setup Nhiệm Vụ Khởi Đầu (Súng/Dao/Đèn Pin + Mã 97805 + Cầu Chì & Cửa Điện)", false, 4)]
        public static void Step4_SetupStarterRoomAndFloor1PowerQuest()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Evo-DNA] Vui lòng tắt Play Mode trước khi chạy Bước 4!");
                return;
            }

            // 1. Khóa mặc định Đèn Pin, Dao, Súng trên Player_POV (phải nhặt mới dùng được)
            GameObject playerObj = GameObject.Find("Player_POV");
            if (playerObj != null)
            {
                LockPlayerStarterGear(playerObj);
            }
            else
            {
                Debug.LogWarning("[Evo-DNA] Không tìm thấy Player_POV trong Scene! Hãy chạy Bước 1 trước.");
            }

            // 2. Cập nhật toàn bộ Cửa Mật Mã -> "97805" và khóa nguồn điện cho toàn bộ cửa 'electric_door*'
            DoorController[] allDoors = Object.FindObjectsByType<DoorController>(FindObjectsSortMode.None);
            int passcodeUpdated = 0;
            int electricLocked = 0;

            for (int i = 0; i < allDoors.Length; i++)
            {
                DoorController dc = allDoors[i];
                if (dc == null) continue;

                SerializedObject so = new SerializedObject(dc);
                SerializedProperty typeProp = so.FindProperty("doorType");
                SerializedProperty codeProp = so.FindProperty("correctPasscode");
                SerializedProperty fuseProp = so.FindProperty("requiresFusePower");

                bool isElectric = dc.gameObject.name.ToLowerInvariant().StartsWith("electric_door");
                Renderer r = dc.GetComponent<Renderer>();
                if (!isElectric && r != null && r.sharedMaterial != null && r.sharedMaterial.name.ToLowerInvariant().StartsWith("electric_door"))
                {
                    isElectric = true;
                }

                if (typeProp != null && typeProp.enumValueIndex == (int)DoorType.Passcode && codeProp != null)
                {
                    codeProp.stringValue = "97805";
                    passcodeUpdated++;
                }

                if (isElectric && fuseProp != null)
                {
                    fuseProp.boolValue = true;
                    electricLocked++;
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(dc);
            }

            // 3. Tạo bộ vật phẩm Khởi đầu (Đèn pin, Dao, Súng) gần Player & Bộ Nhiệm vụ Tầng 1 (Cầu Chì, Dây Điện, Hộp Cầu Chì)
            Vector3 anchorPos = playerObj != null ? playerObj.transform.position : Vector3.zero;
            Vector3 forward = playerObj != null ? playerObj.transform.forward : Vector3.forward;
            Vector3 right = playerObj != null ? playerObj.transform.right : Vector3.right;

            GameObject questRoot = GameObject.Find("EvoDNA_Quest_Items");
            if (questRoot == null)
            {
                questRoot = new GameObject("EvoDNA_Quest_Items");
            }

            EnsureStarterPickup(questRoot.transform, "Pickup_DenPin_KhoiDau", "Đèn Pin Chiến Thuật", "gear_flashlight", ItemCategory.Flashlight,
                anchorPos + forward * 1.1f - right * 0.45f + Vector3.up * 0.65f, null, new Color(0.18f, 0.22f, 0.28f, 1f), new Vector3(0.08f, 0.08f, 0.28f));

            EnsureStarterPickup(questRoot.transform, "Pickup_Dao_KhoiDau", "Dao Sinh Tồn", "gear_knife", ItemCategory.Knife,
                anchorPos + forward * 1.1f + Vector3.up * 0.65f, "Assets/evo-dna/wepon/Knife/Model/Knife.prefab", Color.gray, Vector3.one * 2.0f);

            EnsureStarterPickup(questRoot.transform, "Pickup_SungLuc_KhoiDau", "Súng Lục M1911", "gear_handgun", ItemCategory.Handgun,
                anchorPos + forward * 1.1f + right * 0.45f + Vector3.up * 0.65f, "Assets/evo-dna/wepon/Modern Guns - Handgun/_Prefabs/Handgun Black/M1911 Handgun_Black.prefab", Color.black, Vector3.one * 1.2f);

            EnsureStarterPickup(questRoot.transform, "Pickup_CauChi_Tang1", "Cầu Chì Tầng 1", "item_fuse", ItemCategory.Fuse,
                anchorPos + forward * 2.2f - right * 0.4f + Vector3.up * 0.5f, null, new Color(0.92f, 0.72f, 0.12f, 1f), new Vector3(0.14f, 0.08f, 0.26f));

            EnsureStarterPickup(questRoot.transform, "Pickup_DayDien_Tang1", "Cuộn Dây Điện Sửa Chữa", "item_wire", ItemCategory.Wire,
                anchorPos + forward * 2.2f + right * 0.4f + Vector3.up * 0.5f, null, new Color(0.15f, 0.52f, 0.88f, 1f), new Vector3(0.22f, 0.1f, 0.22f));

            EnsureFuseBox(questRoot.transform, "Quest_HopCauChi_Tang1", anchorPos + forward * 2.8f + Vector3.up * 1.25f);

            EditorUtility.SetDirty(questRoot);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

            Debug.Log($"[Bước 4 Hoàn Tất]\n" +
                      $"   - Đã khóa Súng, Dao, Đèn Pin trên Player_POV (phải nhặt mới dùng được) và đặt 3 vật phẩm mẫu trong 'EvoDNA_Quest_Items'.\n" +
                      $"   - Đã đổi mật khẩu cửa khóa điện tử sang '97805' ({passcodeUpdated} cửa).\n" +
                      $"   - Đã khóa nguồn điện theo Cầu Chì cho {electricLocked} cửa Electric Door.\n" +
                      $"   - Đã tạo sẵn Cầu Chì, Dây Điện và Hộp Cầu Chì trong 'EvoDNA_Quest_Items' để bạn kéo đặt vào các phòng Tầng 1.\n" +
                      $"Mẹo: Hãy chọn cánh cửa thoát phòng tỉnh dậy rồi bấm 'Evo-DNA -> Nhiệm vụ: Đổi Cửa Đang Chọn thành Cửa Mật Mã (97805)' nếu nó đang là cửa thường!");
        }

        private const string CustomPropsPrefabPath = "Assets/evo-dna/Prefabs/Dovat su dung_Giang.prefab";

        [MenuItem("Evo-DNA/Bước 5: Chuẩn Hóa Kích Thước & Kích Hoạt Đồ Vật Tự Làm (Cầu Chì, Đèn Pin, USB...)", false, 5)]
        public static void Step5_ActivateAndNormalizeCustomProps()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Evo-DNA] Vui lòng tắt Play Mode trước khi chạy Bước 5!");
                return;
            }

            List<GameObject> targets = CollectCustomPropTargets(spawnIfMissing: true);
            if (targets.Count == 0)
            {
                Debug.LogWarning("[Evo-DNA] Không tìm thấy đồ vật nào trong 'Dovat su dung_Giang' hoặc vùng đang chọn!");
                return;
            }

            int activatedCount = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                GameObject item = targets[i];
                if (item == null) continue;

                // 1. Chỉnh kích thước về tỉ lệ thật 1x (đo theo World Bounds thực tế)
                float targetMeters = GetRecommendedSizeMeters(item.name);
                NormalizeCustomPropSize(item, targetMeters);

                // 2. Gắn Collider vừa khít + tối thiểu 0.22m để dễ ngắm nhặt bằng [E]
                AttachCustomPropCollider(item);

                // 3. Gắn script hoạt động (PickupItem / FuseBoxController / DraggableProp) đúng theo loại đồ vật
                string roleSummary = AttachCustomPropGameplay(item);
                activatedCount++;

                Debug.Log($"[Bước 5] '{item.name}' -> Chuẩn hóa ~{targetMeters:0.##}m | {roleSummary}", item);
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Bước 5 Hoàn Tất] Đã chuẩn hóa kích thước & kích hoạt {activatedCount} đồ vật tự làm!\n" +
                      $"   - Đèn Pin -> Nhặt [E] để mở khóa bấm [Q] (Bật/Tắt) / [V] (UV)\n" +
                      $"   - Cầu Chì -> Nhặt [E] rồi mang tới Cửa Điện bấm [E] giải đố nối dây màu\n" +
                      $"   - USB -> Nhặt [E] rồi mở Túi đồ [Tab] bấm vào USB để đọc dữ liệu giải mã\n" +
                      $"Gợi ý: Muốn rải ngẫu nhiên các món này khắp Tầng 1, bấm tiếp 'Evo-DNA -> Bước 5B: Rải Ngẫu Nhiên Đồ Vật Tự Làm Khắp Tầng 1'!");
        }

        [MenuItem("Evo-DNA/Bước 5B: Rải Ngẫu Nhiên Đồ Vật Tự Làm Khắp Tầng 1", false, 6)]
        public static void Step5B_ScatterCustomPropsOnFloor1()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Evo-DNA] Vui lòng tắt Play Mode trước khi chạy Bước 5B!");
                return;
            }

            GameObject mapRoot = FindActiveMapInScene();
            if (mapRoot == null)
            {
                Debug.LogWarning("[Evo-DNA] Không tìm thấy Map trong Scene! Hãy chạy Bước 1 trước.");
                return;
            }

            List<GameObject> targets = CollectCustomPropTargets(spawnIfMissing: false);
            if (targets.Count == 0)
            {
                Debug.LogWarning("[Evo-DNA] Không tìm thấy đồ vật tự làm trong Scene! Hãy chạy Bước 5 trước.");
                return;
            }

            // Đảm bảo kích thước + script tương tác đã sẵn sàng trước khi rải
            for (int i = 0; i < targets.Count; i++)
            {
                GameObject item = targets[i];
                if (item == null) continue;
                if (item.GetComponent<PickupItem>() == null &&
                    item.GetComponent<FuseBoxController>() == null &&
                    item.GetComponent<DraggableProp>() == null)
                {
                    NormalizeCustomPropSize(item, GetRecommendedSizeMeters(item.name));
                    AttachCustomPropCollider(item);
                    AttachCustomPropGameplay(item);
                }
            }

            Physics.SyncTransforms();

            GameObject playerObj = GameObject.Find("Player_POV");
            Vector3 playerPos = playerObj != null ? playerObj.transform.position : mapRoot.transform.position;
            float floor1Y = DetectFloor1Elevation(mapRoot, playerPos);
            Bounds floor1Bounds = ComputeFloor1HorizontalBounds(mapRoot, floor1Y);

            List<Vector3> usedPositions = new List<Vector3>();
            int placedCount = 0;

            for (int i = 0; i < targets.Count; i++)
            {
                GameObject item = targets[i];
                if (item == null) continue;

                string nLower = item.name.ToLowerInvariant();
                bool keepNearStartRoom = nLower.Contains("denpin") || nLower.Contains("flashlight");

                Vector3 chosenPoint;
                bool found;
                if (keepNearStartRoom)
                {
                    // Đèn Pin giữ gần khu vực phòng khởi đầu (1.0m - 3.6m quanh Player) để người chơi tìm trước khi ra khỏi phòng
                    found = TryFindFloor1SurfacePoint(
                        floor1Bounds, floor1Y, playerPos,
                        minDistFromPlayer: 0.9f, maxDistFromPlayer: 3.6f,
                        usedPositions: usedPositions, minSpacing: 0.8f,
                        out chosenPoint);

                    if (!found)
                    {
                        found = TryFindFloor1SurfacePoint(
                            floor1Bounds, floor1Y, playerPos,
                            minDistFromPlayer: 0.8f, maxDistFromPlayer: 8.0f,
                            usedPositions: usedPositions, minSpacing: 0.8f,
                            out chosenPoint);
                    }
                }
                else
                {
                    // Cầu Chì, USB, Lọ hóa chất... rải ngẫu nhiên khắp các phòng Tầng 1 (cách phòng khởi đầu >= 5m, cách nhau >= 4m)
                    found = TryFindFloor1SurfacePoint(
                        floor1Bounds, floor1Y, playerPos,
                        minDistFromPlayer: 5.0f, maxDistFromPlayer: 999f,
                        usedPositions: usedPositions, minSpacing: 4.0f,
                        out chosenPoint);

                    if (!found)
                    {
                        found = TryFindFloor1SurfacePoint(
                            floor1Bounds, floor1Y, playerPos,
                            minDistFromPlayer: 2.5f, maxDistFromPlayer: 999f,
                            usedPositions: usedPositions, minSpacing: 2.0f,
                            out chosenPoint);
                    }
                }

                if (found)
                {
                    Undo.RecordObject(item.transform, "Scatter Prop Floor 1");
                    Vector3 euler = item.transform.eulerAngles;
                    item.transform.rotation = Quaternion.Euler(euler.x, UnityEngine.Random.Range(0f, 360f), euler.z);
                    PlaceBottomOnPoint(item, chosenPoint + Vector3.up * 0.015f);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(item.transform);
                    EditorUtility.SetDirty(item);

                    usedPositions.Add(chosenPoint);
                    placedCount++;
                    string zoneLabel = keepNearStartRoom ? "Gần Phòng Khởi Đầu" : "Ngẫu nhiên Tầng 1";
                    Debug.Log($"[Bước 5B] Đã đặt '{item.name}' ({zoneLabel}) tại {chosenPoint:F2} — Bấm vào dòng log này để soi vị trí!", item);
                }
                else
                {
                    Debug.LogWarning($"[Bước 5B] Không tìm thấy mặt sàn Tầng 1 đủ thoáng cho '{item.name}'.", item);
                }
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Bước 5B Hoàn Tất] Đã rải {placedCount}/{targets.Count} đồ vật lên mặt sàn/bàn Tầng 1 (cao độ sàn ~{floor1Y:0.##}m).\n" +
                      $"Gợi ý: Bạn có thể bấm vào từng dòng log ở trên để nhảy camera tới xem vị trí từng món, hoặc chạy lại Bước 5B nếu muốn đổi vị trí ngẫu nhiên mới!");
        }

        private const string MonsterCrawlerPrefabPath = "Assets/evo-dna/Prefabs/PF_Monster_Crawler.prefab";

        [MenuItem("Evo-DNA/Bước 6: Bake NavMesh Cho Map (Thông Khung Cửa, Chuẩn 1x)", false, 7)]
        public static void Step6_BakeNavMeshForMap()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Evo-DNA] Vui lòng tắt Play Mode trước khi Bake NavMesh!");
                return;
            }

            GameObject mapRoot = FindActiveMapInScene();
            if (mapRoot == null)
            {
                Debug.LogWarning("[Evo-DNA] Không tìm thấy Map trong Scene! Hãy chạy Bước 1 trước.");
                return;
            }

            // 1. Đảm bảo thông số NavMesh Humanoid trong ProjectSettings chuẩn 1x (không bị thông số 20x cũ)
            EnsureProjectNavMeshSettings1x();

            // 2. Đánh dấu bỏ qua Cửa & Đồ vật di chuyển khỏi lưới Bake tĩnh để NavMesh thông qua mọi khung cửa
            //    (Khi cửa đóng lúc chơi game, NavMeshObstacle trên DoorController sẽ tự cắt lưới chặn quái đi xuyên cửa!)
            int ignoredDoors = MarkTypeIgnoredFromNavMesh<DoorController>(mapRoot);
            int ignoredProps = MarkTypeIgnoredFromNavMesh<DraggableProp>(mapRoot);
            int ignoredPickups = MarkTypeIgnoredFromNavMesh<PickupItem>(mapRoot);
            int ignoredZones = MarkTypeIgnoredFromNavMesh<ObjectiveTriggerZone>(mapRoot);

            // 3. Cấu hình NavMeshSurface ngay trên Map và bấm BuildNavMesh
            NavMeshSurface surface = GetOrAdd<NavMeshSurface>(mapRoot);
            surface.agentTypeID = 0;
            surface.collectObjects = CollectObjects.Children;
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
            EditorUtility.SetDirty(mapRoot);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            int triCount = tri.indices != null ? tri.indices.Length / 3 : 0;

            Selection.activeGameObject = mapRoot;
            Debug.Log($"[Bước 6 Hoàn Tất] Đã Bake NavMesh thành công cho '{mapRoot.name}'!\n" +
                      $"   - Tổng số tam giác NavMesh đi lại được: {triCount} triangles\n" +
                      $"   - Đã miễn trừ khỏi Bake tĩnh: {ignoredDoors} cửa (thông khung cửa), {ignoredProps} đồ nhặt/di chuyển, {ignoredPickups} vật phẩm, {ignoredZones} vùng trigger.\n" +
                      $"Gợi ý: Bật Scene View -> bật mục AI Navigation Overlay để thấy mặt lưới màu xanh dương. Tiếp theo chạy 'Evo-DNA -> Bước 6B: Đặt Quái Vật AI Tuần Tra & Tìm Nhân Vật (Tầng 1)'!");
        }

        [MenuItem("Evo-DNA/Bước 6B: Đặt Quái Vật AI Tuần Tra & Tìm Nhân Vật (Tầng 1)", false, 8)]
        public static void Step6B_SpawnMonsterOnFloor1()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Evo-DNA] Vui lòng tắt Play Mode trước khi đặt Quái Vật!");
                return;
            }

            GameObject mapRoot = FindActiveMapInScene();
            if (mapRoot == null)
            {
                Debug.LogWarning("[Evo-DNA] Không tìm thấy Map trong Scene! Hãy chạy Bước 1 trước.");
                return;
            }

            // Nếu chưa Bake NavMesh thì tự Bake luôn cho chắc chắn
            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            if (tri.indices == null || tri.indices.Length == 0)
            {
                Step6_BakeNavMeshForMap();
            }

            GameObject playerObj = GameObject.Find("Player_POV");
            Vector3 playerPos = playerObj != null ? playerObj.transform.position : mapRoot.transform.position;
            float floor1Y = DetectFloor1Elevation(mapRoot, playerPos);
            Bounds floor1Bounds = ComputeFloor1HorizontalBounds(mapRoot, floor1Y);

            // Tìm vị trí NavMesh sạch trên Tầng 1, cách phòng khởi đầu 10m - 26m để quái tuần tra ngoài hành lang
            Vector3 spawnPos;
            bool foundSpot = TryFindNavMeshSpotOnFloor1(floor1Bounds, floor1Y, playerPos, 10f, 26f, out spawnPos);
            if (!foundSpot)
            {
                foundSpot = TryFindNavMeshSpotOnFloor1(floor1Bounds, floor1Y, playerPos, 6f, 40f, out spawnPos);
            }
            if (!foundSpot)
            {
                spawnPos = playerPos + Vector3.forward * 8f;
                if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, 15f, NavMesh.AllAreas))
                {
                    spawnPos = hit.position;
                }
            }

            GameObject monster = GameObject.Find("Monster_Crawler_Floor1");
            if (monster == null)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MonsterCrawlerPrefabPath);
                if (prefab != null)
                {
                    monster = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
                }
            }

            if (monster == null)
            {
                Debug.LogError($"[Evo-DNA] Không tìm thấy Prefab Quái vật tại '{MonsterCrawlerPrefabPath}'!");
                return;
            }

            Undo.RecordObject(monster.transform, "Place Monster On Floor 1");
            monster.name = "Monster_Crawler_Floor1";
            monster.transform.position = spawnPos;
            monster.transform.rotation = Quaternion.identity;
            monster.transform.localScale = Vector3.one;

            NavMeshAgent agent = GetOrAdd<NavMeshAgent>(monster);
            agent.agentTypeID = 0;
            agent.radius = 0.26f;
            agent.height = 1.8f;
            agent.speed = 3.5f;
            agent.stoppingDistance = 0.85f;

            GetOrAdd<MonsterAI>(monster);

            Selection.activeGameObject = monster;
            EditorUtility.SetDirty(monster);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

            Debug.Log($"[Bước 6B Hoàn Tất] Đã đặt quái vật '{monster.name}' lên lưới NavMesh Tầng 1 tại {spawnPos:F2} (cách Player {Vector3.Distance(spawnPos, playerPos):0.#}m).\n" +
                      $"Gợi ý: Bạn có thể kéo quái tới bất kỳ hành lang màu xanh dương nào trên Tầng 1. Bấm Ctrl+S rồi PLAY để test quái tuần tra, nghe tiếng bước chân/đồ rơi và đuổi theo nhân vật!", monster);
        }

        private static void EnsureProjectNavMeshSettings1x()
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/NavMeshAreas.asset");
            if (assets == null || assets.Length == 0) return;

            SerializedObject so = new SerializedObject(assets[0]);
            SerializedProperty settingsArray = so.FindProperty("m_Settings");
            if (settingsArray != null && settingsArray.arraySize > 0)
            {
                SerializedProperty elem = settingsArray.GetArrayElementAtIndex(0);
                SerializedProperty radius = elem.FindPropertyRelative("agentRadius");
                SerializedProperty height = elem.FindPropertyRelative("agentHeight");
                SerializedProperty climb = elem.FindPropertyRelative("agentClimb");
                SerializedProperty slope = elem.FindPropertyRelative("agentSlope");
                SerializedProperty minRegion = elem.FindPropertyRelative("minRegionArea");
                SerializedProperty manualCell = elem.FindPropertyRelative("manualCellSize");
                SerializedProperty cellSize = elem.FindPropertyRelative("cellSize");

                if (radius != null) radius.floatValue = 0.26f;
                if (height != null) height.floatValue = 1.8f;
                if (climb != null) climb.floatValue = 0.42f;
                if (slope != null) slope.floatValue = 45f;
                if (minRegion != null) minRegion.floatValue = 2.0f;
                if (manualCell != null) manualCell.intValue = 1;
                if (cellSize != null) cellSize.floatValue = 0.08f;

                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(assets[0]);
            }
        }

        private static int MarkTypeIgnoredFromNavMesh<T>(GameObject mapRoot) where T : Component
        {
            T[] comps = mapRoot.GetComponentsInChildren<T>(true);
            int count = 0;
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] == null) continue;
                NavMeshModifier mod = GetOrAdd<NavMeshModifier>(comps[i].gameObject);
                mod.ignoreFromBuild = true;
                EditorUtility.SetDirty(mod);
                count++;
            }
            return count;
        }

        private static bool TryFindNavMeshSpotOnFloor1(
            Bounds floor1Bounds,
            float floor1Y,
            Vector3 playerPos,
            float minDist,
            float maxDist,
            out Vector3 resultPos)
        {
            resultPos = Vector3.zero;
            const int attempts = 400;

            for (int i = 0; i < attempts; i++)
            {
                float x = UnityEngine.Random.Range(floor1Bounds.min.x + 1.0f, floor1Bounds.max.x - 1.0f);
                float z = UnityEngine.Random.Range(floor1Bounds.min.z + 1.0f, floor1Bounds.max.z - 1.0f);
                Vector3 probe = new Vector3(x, floor1Y + 0.2f, z);

                if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) continue;
                if (Mathf.Abs(hit.position.y - floor1Y) > 0.85f) continue;

                float dist = Vector2.Distance(new Vector2(hit.position.x, hit.position.z), new Vector2(playerPos.x, playerPos.z));
                if (dist < minDist || dist > maxDist) continue;

                // Tránh đặt sát mép tường
                if (NavMesh.FindClosestEdge(hit.position, out NavMeshHit edgeHit, NavMesh.AllAreas) && edgeHit.distance < 0.4f)
                {
                    continue;
                }

                // Kiểm tra có khoảng trống đầu (không kẹt gầm bàn/trần thấp)
                if (Physics.CheckCapsule(hit.position + Vector3.up * 0.4f, hit.position + Vector3.up * 1.55f, 0.28f, ~0, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                resultPos = hit.position;
                return true;
            }

            return false;
        }

        private static List<GameObject> CollectCustomPropTargets(bool spawnIfMissing)
        {
            List<GameObject> results = new List<GameObject>();

            // 1. Nếu người dùng đang chọn trực tiếp 1 hoặc nhiều object trong Hierarchy (không phải Map hay Player)
            GameObject[] selected = Selection.gameObjects;
            if (selected != null && selected.Length > 0)
            {
                for (int i = 0; i < selected.Length; i++)
                {
                    GameObject go = selected[i];
                    if (go == null || !go.scene.IsValid() || !go.activeInHierarchy) continue;
                    string lower = go.name.ToLowerInvariant();
                    if (lower.Contains("demo_moitruong") || lower == "player_pov" || lower == "main camera") continue;

                    if (lower.Contains("dovat su dung"))
                    {
                        AddActiveDirectItemChildren(go.transform, results);
                    }
                    else if (go.GetComponentInChildren<Renderer>(false) != null)
                    {
                        if (!results.Contains(go)) results.Add(go);
                    }
                }
            }

            if (results.Count > 0) return results;

            // 2. Tự tìm 'Dovat su dung_Giang' đang có trong Scene
            GameObject packRoot = GameObject.Find("Dovat su dung_Giang");
            if (packRoot == null && spawnIfMissing)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CustomPropsPrefabPath);
                if (prefab != null)
                {
                    packRoot = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
                    if (packRoot != null)
                    {
                        packRoot.name = "Dovat su dung_Giang";
                        GameObject player = GameObject.Find("Player_POV");
                        packRoot.transform.position = player != null ? player.transform.position + Vector3.forward * 1.2f : Vector3.zero;
                    }
                }
            }

            if (packRoot != null)
            {
                AddActiveDirectItemChildren(packRoot.transform, results);
            }

            return results;
        }

        private static void AddActiveDirectItemChildren(Transform root, List<GameObject> results)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child == null || !child.gameObject.activeInHierarchy) continue;
                if (child.GetComponentInChildren<Renderer>(false) == null) continue;
                if (!results.Contains(child.gameObject))
                {
                    results.Add(child.gameObject);
                }
            }
        }

        private static float GetRecommendedSizeMeters(string objectName)
        {
            string n = objectName.ToLowerInvariant();
            if (n.Contains("hop_cauchi") || n.Contains("fusebox")) return 0.28f;
            if (n.Contains("cua_cauchi")) return 0.28f;
            if (n.Contains("denpin") || n.Contains("flashlight")) return 0.26f;
            if (n.Contains("pin_denpin") || n.Contains("battery")) return 0.10f;
            if (n.Contains("cauchi") || n.Contains("fuse")) return 0.20f;
            if (n.Contains("usb")) return 0.13f;
            if (n.Contains("dao") || n.Contains("knife") || n.Contains("scalpel")) return 0.26f;
            if (n.Contains("card") || n.Contains("keycard")) return 0.14f;
            if (n.Contains("tape") || n.Contains("wire") || n.Contains("day")) return 0.20f;
            if (n.Contains("alcohol") || n.Contains("copper") || n.Contains("ferric") || n.Contains("naoh")) return 0.24f;
            return 0.24f;
        }

        private static void NormalizeCustomPropSize(GameObject item, float targetMaxMeters)
        {
            Physics.SyncTransforms();
            if (!TryGetCombinedBounds(item, out Bounds b)) return;

            float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (maxDim < 0.00001f) return;

            float ratio = targetMaxMeters / maxDim;
            Undo.RecordObject(item.transform, "Normalize Prop Size");
            item.transform.localScale *= ratio;
            PrefabUtility.RecordPrefabInstancePropertyModifications(item.transform);
            Physics.SyncTransforms();
        }

        private static void AttachCustomPropCollider(GameObject item)
        {
            // Tắt/gỡ MeshCollider non-convex cũ nếu gây khó bắt raycast, dùng BoxCollider chuẩn vừa khít
            MeshCollider[] meshCols = item.GetComponentsInChildren<MeshCollider>(true);
            for (int i = 0; i < meshCols.Length; i++)
            {
                if (meshCols[i] != null) meshCols[i].enabled = false;
            }

            BoxCollider box = GetOrAdd<BoxCollider>(item);
            box.isTrigger = false;

            if (TryGetCombinedBounds(item, out Bounds worldBounds))
            {
                // Biến đổi 8 góc của World Bounds sang không gian Local của item (an toàn 100% với xoay -90° từ Blender & lệch pivot)
                Vector3 c = worldBounds.center;
                Vector3 ext = worldBounds.extents;
                Bounds localBounds = new Bounds(item.transform.InverseTransformPoint(c), Vector3.zero);
                for (int ix = -1; ix <= 1; ix += 2)
                {
                    for (int iy = -1; iy <= 1; iy += 2)
                    {
                        for (int iz = -1; iz <= 1; iz += 2)
                        {
                            Vector3 corner = c + new Vector3(ext.x * ix, ext.y * iy, ext.z * iz);
                            localBounds.Encapsulate(item.transform.InverseTransformPoint(corner));
                        }
                    }
                }

                float scaleX = Mathf.Max(0.0001f, item.transform.TransformVector(Vector3.right).magnitude);
                float scaleY = Mathf.Max(0.0001f, item.transform.TransformVector(Vector3.up).magnitude);
                float scaleZ = Mathf.Max(0.0001f, item.transform.TransformVector(Vector3.forward).magnitude);

                const float minInteractWorldSize = 0.22f;
                Vector3 finalLocalSize = new Vector3(
                    Mathf.Max(localBounds.size.x, minInteractWorldSize / scaleX),
                    Mathf.Max(localBounds.size.y, minInteractWorldSize / scaleY),
                    Mathf.Max(localBounds.size.z, minInteractWorldSize / scaleZ));

                box.center = localBounds.center;
                box.size = finalLocalSize;
            }

            EditorUtility.SetDirty(box);
        }

        private static string AttachCustomPropGameplay(GameObject item)
        {
            string n = item.name.ToLowerInvariant();

            if (n.Contains("hop_cauchi") || n.Contains("fusebox") || n.Contains("cauchi") || n.Contains("fuse"))
            {
                FuseBoxController oldFbc = item.GetComponent<FuseBoxController>();
                if (oldFbc != null) Object.DestroyImmediate(oldFbc);
                DraggableProp oldDp = item.GetComponent<DraggableProp>();
                if (oldDp != null) Object.DestroyImmediate(oldDp);

                PickupItem p = GetOrAdd<PickupItem>(item);
                p.ConfigureItem("item_fuse", "Hộp Cầu Chì", ItemCategory.Fuse, 1);
                DisablePlaceholderQuestItem("Pickup_CauChi_Tang1");
                DisablePlaceholderQuestItem("Quest_HopCauChi_Tang1");
                EditorUtility.SetDirty(item);
                return "PickupItem: Hộp Cầu Chì (Nhặt [E] -> Mang tới Cửa Điện bấm [E] giải đố nối dây)";
            }

            if (n.Contains("denpin") || n.Contains("flashlight"))
            {
                PickupItem p = GetOrAdd<PickupItem>(item);
                p.ConfigureItem("gear_flashlight", "Đèn Pin Chiến Thuật", ItemCategory.Flashlight, 1);
                DisablePlaceholderQuestItem("Pickup_DenPin_KhoiDau");
                EditorUtility.SetDirty(item);
                return "PickupItem: Đèn Pin (Mở khóa Q/V)";
            }

            if (n.Contains("usb"))
            {
                PickupItem p = GetOrAdd<PickupItem>(item);
                p.ConfigureItem("item_usb", "USB Dữ Liệu Bảo Mật", ItemCategory.USB, 1);
                EditorUtility.SetDirty(item);
                return "PickupItem: USB Dữ Liệu (Đọc trong Túi đồ [Tab])";
            }

            if (n.Contains("dao") || n.Contains("knife") || n.Contains("scalpel"))
            {
                PickupItem p = GetOrAdd<PickupItem>(item);
                p.ConfigureItem("gear_knife", "Dao Phẫu Thuật", ItemCategory.Knife, 1);
                EditorUtility.SetDirty(item);
                return "PickupItem: Dao (Đổi bằng Cuộn chuột hoặc chọn nhanh [1-9])";
            }

            if (n.Contains("card") || n.Contains("keycard"))
            {
                PickupItem p = GetOrAdd<PickupItem>(item);
                p.ConfigureItem("keycard_lab", "Thẻ Từ Phòng Lab", ItemCategory.Keycard, 1);
                EditorUtility.SetDirty(item);
                return "PickupItem: Thẻ Từ";
            }

            if (n.Contains("tape") || n.Contains("wire") || n.Contains("day"))
            {
                PickupItem p = GetOrAdd<PickupItem>(item);
                p.ConfigureItem("item_wire", "Cuộn Dây / Băng Dính Sửa Chữa", ItemCategory.Wire, 1);
                DisablePlaceholderQuestItem("Pickup_DayDien_Tang1");
                EditorUtility.SetDirty(item);
                return "PickupItem: Dây Điện / Băng Dính Sửa Chữa";
            }

            if (n.Contains("pin") || n.Contains("battery"))
            {
                PickupItem p = GetOrAdd<PickupItem>(item);
                p.ConfigureItem("item_battery", "Pin Đèn Pin", ItemCategory.Battery, 1);
                EditorUtility.SetDirty(item);
                return "PickupItem: Pin Đèn Pin";
            }

            if (n.Contains("alcohol") || n.Contains("copper") || n.Contains("ferric") || n.Contains("naoh"))
            {
                DraggableProp dp = GetOrAdd<DraggableProp>(item);
                dp.ConfigureProp($"Lọ Hóa Chất ({item.name})", storable: true, category: ItemCategory.Chemical);
                EditorUtility.SetDirty(item);
                return "DraggableProp: Lọ Hóa Chất (Nhặt / Cất túi [T] / Ném)";
            }

            DraggableProp fallbackDp = GetOrAdd<DraggableProp>(item);
            fallbackDp.ConfigureProp(item.name, storable: true, category: ItemCategory.Tool);
            EditorUtility.SetDirty(item);
            return "DraggableProp: Vật phẩm tương tác (Nhặt / Cất túi [T] / Đặt / Ném)";
        }

        private static void DisablePlaceholderQuestItem(string placeholderName)
        {
            GameObject questRoot = GameObject.Find("EvoDNA_Quest_Items");
            if (questRoot == null) return;
            Transform oldPlaceholder = questRoot.transform.Find(placeholderName);
            if (oldPlaceholder != null && oldPlaceholder.gameObject.activeSelf)
            {
                oldPlaceholder.gameObject.SetActive(false);
                EditorUtility.SetDirty(oldPlaceholder.gameObject);
            }
        }

        private static bool TryGetCombinedBounds(GameObject go, out Bounds combined)
        {
            Renderer[] rends = go.GetComponentsInChildren<Renderer>(false);
            combined = new Bounds(go.transform.position, Vector3.zero);
            if (rends == null || rends.Length == 0) return false;

            combined = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++)
            {
                combined.Encapsulate(rends[i].bounds);
            }
            return true;
        }

        private static float DetectFloor1Elevation(GameObject mapRoot, Vector3 playerPos)
        {
            if (Physics.Raycast(playerPos + Vector3.up * 0.6f, Vector3.down, out RaycastHit hit, 2.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y > 0.75f)
                {
                    return hit.point.y;
                }
            }
            return playerPos.y;
        }

        private static Bounds ComputeFloor1HorizontalBounds(GameObject mapRoot, float floor1Y)
        {
            Renderer[] rends = mapRoot.GetComponentsInChildren<Renderer>(false);
            bool initialized = false;
            Bounds result = new Bounds(mapRoot.transform.position, new Vector3(30f, 3f, 30f));

            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                Bounds b = rends[i].bounds;
                if (b.max.y < floor1Y - 0.8f || b.min.y > floor1Y + 2.6f) continue;

                if (!initialized)
                {
                    result = b;
                    initialized = true;
                }
                else
                {
                    result.Encapsulate(b);
                }
            }

            return result;
        }

        private static bool TryFindFloor1SurfacePoint(
            Bounds floor1Bounds,
            float floor1Y,
            Vector3 playerPos,
            float minDistFromPlayer,
            float maxDistFromPlayer,
            List<Vector3> usedPositions,
            float minSpacing,
            out Vector3 foundPoint)
        {
            foundPoint = Vector3.zero;
            float rayStartY = floor1Y + 2.15f; // Dưới trần Tầng 1 để tia không bắn trúng Tầng 2
            const int maxAttempts = 450;

            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                float x;
                float z;
                if (maxDistFromPlayer < 12f)
                {
                    Vector2 offset = UnityEngine.Random.insideUnitCircle * maxDistFromPlayer;
                    x = playerPos.x + offset.x;
                    z = playerPos.z + offset.y;
                }
                else
                {
                    x = UnityEngine.Random.Range(floor1Bounds.min.x + 1.0f, floor1Bounds.max.x - 1.0f);
                    z = UnityEngine.Random.Range(floor1Bounds.min.z + 1.0f, floor1Bounds.max.z - 1.0f);
                }

                Vector2 deltaPlayer = new Vector2(x - playerPos.x, z - playerPos.z);
                float distPlayer = deltaPlayer.magnitude;
                if (distPlayer < minDistFromPlayer || distPlayer > maxDistFromPlayer) continue;

                Vector3 rayOrigin = new Vector3(x, rayStartY, z);
                if (!Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 3.0f, ~0, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                // Mặt phẳng ngang sạch (sàn hoặc mặt bàn/kệ ở Tầng 1)
                if (hit.normal.y < 0.88f) continue;
                if (hit.point.y < floor1Y - 0.55f || hit.point.y > floor1Y + 1.25f) continue;

                // Tránh đặt lên cửa, Player, hoặc chồng lên vật phẩm khác
                if (hit.collider == null) continue;
                if (hit.collider.GetComponentInParent<DoorController>() != null) continue;
                if (hit.collider.GetComponentInParent<FirstPersonController>() != null) continue;
                if (hit.collider.GetComponentInParent<PickupItem>() != null) continue;

                // Đảm bảo điểm nằm TRONG NHÀ (có trần Tầng 1 phía trên, không văng ra ngoài trời)
                if (!Physics.Raycast(hit.point + Vector3.up * 0.35f, Vector3.up, 5.5f, ~0, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                // Kiểm tra khoảng trống phía trên để không kẹt trong tường / cột / tủ
                if (Physics.CheckSphere(hit.point + Vector3.up * 0.30f, 0.22f, ~0, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                bool tooClose = false;
                for (int u = 0; u < usedPositions.Count; u++)
                {
                    if (Vector3.Distance(usedPositions[u], hit.point) < minSpacing)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose) continue;

                foundPoint = hit.point;
                return true;
            }

            return false;
        }

        private static void PlaceBottomOnPoint(GameObject item, Vector3 targetBottomWorld)
        {
            Physics.SyncTransforms();
            if (TryGetCombinedBounds(item, out Bounds b))
            {
                Vector3 currentBottomCenter = new Vector3(b.center.x, b.min.y, b.center.z);
                item.transform.position += (targetBottomWorld - currentBottomCenter);
            }
            else
            {
                item.transform.position = targetBottomWorld;
            }
        }

        [MenuItem("Evo-DNA/Nhiệm vụ: Đổi Cửa Đang Chọn thành Cửa Mật Mã (97805)", false, 17)]
        public static void Tool_MakeSelectedDoorPasscode97805()
        {
            if (Application.isPlaying) return;

            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length == 0)
            {
                Debug.LogWarning("[Evo-DNA] Hãy chọn cánh cửa phòng khởi đầu trong Scene View trước!");
                return;
            }

            for (int i = 0; i < selected.Length; i++)
            {
                GameObject go = selected[i];
                if (go == null || !go.scene.IsValid()) continue;

                DoorController existing = go.GetComponent<DoorController>();
                DoorMotionMode keepMode = existing != null ? existing.MotionMode : DoorMotionMode.RotateHinge;
                float keepAngle = existing != null ? existing.OpenAngle : 90f;
                float keepSign = existing != null ? existing.SlideDirectionSign : 1f;

                Undo.RecordObject(go, "Make Door Passcode 97805");
                AttachDoorComponents(go, DoorType.Passcode, keepMode, "Cửa Phòng Khởi Đầu", keepAngle, keepSign, requireFuse: false);
                Debug.Log($"[Evo-DNA] Đã đổi '{go.name}' thành Cửa Mật Mã (Mã mở khóa: 97805)!");
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        [MenuItem("Evo-DNA/Nhiệm vụ: Tạo Tài Liệu & Vật Phẩm Sprint 1 (Sổ Blackwood 97805 + Nhật Ký + Băng Gạc)", false, 18)]
        public static void Tool_CreateSprint1DocumentsAndMedical()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Evo-DNA] Vui lòng tắt Play Mode trước khi chạy công cụ này!");
                return;
            }

            GameObject playerObj = GameObject.Find("Player_POV");
            Vector3 anchorPos = playerObj != null ? playerObj.transform.position : Vector3.zero;
            Vector3 forward = playerObj != null ? playerObj.transform.forward : Vector3.forward;
            Vector3 right = playerObj != null ? playerObj.transform.right : Vector3.right;

            GameObject questRoot = GameObject.Find("EvoDNA_Quest_Items");
            if (questRoot == null)
            {
                questRoot = new GameObject("EvoDNA_Quest_Items");
            }

            EnsureDocumentProp(
                questRoot.transform,
                "Doc_SoGhiChep_Blackwood",
                "doc_blackwood_note",
                "Sổ Ghi Chép - Tiến Sĩ Henry Blackwood",
                "NHẬT KÝ PHÒNG THÍ NGHIỆM SƠ CẤP — TẦNG 1\n\n" +
                "Hệ thống phong tỏa khẩn cấp đã tự động khóa cửa phòng bằng mật mã 5 chữ số.\n" +
                "Ghi chú khẩn: Tôi đã viết lại mã mở khóa 97805 trên tấm bảng trắng trong phòng.\n" +
                "Lưu ý: Nhập sai quá 3 lần sẽ hú còi báo động thu hút Kẻ Bò Trườn trong 15m và khóa bàn phím 10 giây.\n\n" +
                "Hãy mang theo Đèn Pin [Q], Dao [Cuộn chuột] và Súng Lục [F] trước khi bước ra hành lang.",
                anchorPos + forward * 1.45f - right * 0.35f + Vector3.up * 0.72f,
                new Color(0.86f, 0.80f, 0.62f, 1f),
                triggerStartQuest: true);

            EnsureDocumentProp(
                questRoot.transform,
                "Doc_NhatKy_BaoVe_Tang1",
                "doc_guard_log_floor1",
                "Nhật Ký Bảo Vệ Tầng 1",
                "BÁO CÁO CA TRỰC AN NINH — KHU VỰC TẦNG 1\n\n" +
                "1. Kẻ Bò Trườn (Crawler) có thính giác cực nhạy: chạy nhanh [Shift] phát tiếng động 14m, bắn súng phát tiếng động 30m. Hãy cúi người [Ctrl] để giảm tiếng ồn xuống 2m.\n" +
                "2. Nếu bị truy đuổi, có thể kéo vật nặng [Giữ Chuột Trái] chắn cửa hoặc chui vào tủ/gầm giường [E] — nhưng tuyệt đối đừng để nó nhìn thấy lúc bạn chui vào!\n" +
                "3. Sau khi hạ gục quái, giữ [Chuột Trái 2s] gần xác phát sáng đỏ để hấp thụ DNA và kích hoạt năng lực bằng phím [X].",
                anchorPos + forward * 1.45f + right * 0.35f + Vector3.up * 0.72f,
                new Color(0.72f, 0.80f, 0.88f, 1f),
                triggerStartQuest: false);

            EnsureStarterPickup(
                questRoot.transform,
                "Pickup_BangGac_KhoiDau",
                "Băng Gạc Y Tế (+25 HP)",
                "item_bandage",
                ItemCategory.Bandage,
                anchorPos + forward * 1.15f - right * 0.75f + Vector3.up * 0.65f,
                null,
                new Color(0.92f, 0.94f, 0.96f, 1f),
                new Vector3(0.18f, 0.08f, 0.14f));

            // Đảm bảo có GameFlowManager sẵn trong Scene để tinh chỉnh Main Menu / Pause dễ dàng
            if (Object.FindFirstObjectByType<GameFlowManager>() == null)
            {
                GameObject flowObj = new GameObject("EvoDNA_GameFlowManager");
                flowObj.AddComponent<GameFlowManager>();
                EditorUtility.SetDirty(flowObj);
            }

            EditorUtility.SetDirty(questRoot);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[Evo-DNA] Đã tạo Sổ Ghi Chép Tiến Sĩ Blackwood (Mã 97805), Nhật Ký Bảo Vệ Tầng 1, Băng Gạc (+25 HP) trong 'EvoDNA_Quest_Items' và kiểm tra EvoDNA_GameFlowManager. Hãy kéo đặt vào vị trí mong muốn rồi Ctrl+S!");
        }

        private static void EnsureDocumentProp(
            Transform parent,
            string objName,
            string docId,
            string docTitle,
            string docContent,
            Vector3 worldPos,
            Color tintColor,
            bool triggerStartQuest)
        {
            Transform existing = parent.Find(objName);
            GameObject go = existing != null ? existing.gameObject : null;
            if (go == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = objName;
                go.transform.SetParent(parent, true);
                go.transform.position = worldPos;
                go.transform.localScale = new Vector3(0.24f, 0.025f, 0.32f);

                Renderer r = go.GetComponent<Renderer>();
                if (r != null)
                {
                    Shader urp = Shader.Find("Universal Render Pipeline/Lit");
                    Material mat = new Material(urp != null ? urp : Shader.Find("Standard"));
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tintColor);
                    else mat.color = tintColor;
                    r.sharedMaterial = mat;
                }
            }

            BoxCollider bc = GetOrAdd<BoxCollider>(go);
            bc.isTrigger = false;
            DocumentItem doc = GetOrAdd<DocumentItem>(go);
            doc.ConfigureDocument(docId, docTitle, docContent, triggerStartQuest);
            EditorUtility.SetDirty(go);
        }

        [MenuItem("Evo-DNA/Nhiệm vụ: Tạo Vùng Kích Hoạt Nhiệm Vụ (ObjectiveTriggerZone)", false, 19)]
        public static void Tool_CreateObjectiveTriggerZone()
        {
            if (Application.isPlaying) return;

            GameObject zone = new GameObject("ObjectiveTriggerZone_New");
            BoxCollider bc = zone.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(3.0f, 2.6f, 3.0f);
            zone.AddComponent<ObjectiveTriggerZone>();

            Vector3 spawnPos = Vector3.zero;
            if (SceneView.lastActiveSceneView != null)
            {
                spawnPos = SceneView.lastActiveSceneView.pivot;
            }
            else
            {
                GameObject player = GameObject.Find("Player_POV");
                if (player != null) spawnPos = player.transform.position + player.transform.forward * 2.5f;
            }

            zone.transform.position = spawnPos;
            Undo.RegisterCreatedObjectUndo(zone, "Create ObjectiveTriggerZone");
            Selection.activeGameObject = zone;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[Evo-DNA] Đã tạo vùng kích hoạt nhiệm vụ 'ObjectiveTriggerZone_New'. Hãy kéo đặt tại lối đi/cầu thang và chỉnh nội dung nhiệm vụ trong Inspector!");
        }

        [MenuItem("Evo-DNA/Nhiệm vụ: Gắn HỘP CẦU CHÌ cho Object Đang Chọn (Mở khóa Electric Door)", false, 18)]
        public static void Tool_MarkSelectedAsFuseBox()
        {
            if (Application.isPlaying) return;

            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length == 0)
            {
                Debug.LogWarning("[Evo-DNA] Hãy chọn object hộp điện/cầu chì trong Scene View trước!");
                return;
            }

            for (int i = 0; i < selected.Length; i++)
            {
                GameObject go = selected[i];
                if (go == null || !go.scene.IsValid()) continue;

                Undo.RecordObject(go, "Add FuseBoxController");
                if (go.GetComponent<Collider>() == null) go.AddComponent<BoxCollider>();
                GetOrAdd<FuseBoxController>(go);
                EditorUtility.SetDirty(go);
                Debug.Log($"[Evo-DNA] Đã gắn Hộp Cầu Chì (FuseBoxController) cho '{go.name}'!");
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        [MenuItem("Evo-DNA/Cửa: Ghép 2 Cửa Đang Chọn Thành Cửa Đôi Trượt Tách 2 Bên", false, 14)]
        public static void Tool_PairSelectedSlidingDoors()
        {
            if (Application.isPlaying) return;

            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length != 2)
            {
                Debug.LogWarning("[Evo-DNA] Hãy giữ Ctrl chọn ĐÚNG 2 cánh cửa (VD: DoorD_Left_1 và DoorD_Right_1) trong Hierarchy rồi bấm menu này!");
                return;
            }

            GameObject a = selected[0];
            GameObject b = selected[1];
            if (a == null || b == null || !a.scene.IsValid() || !b.scene.IsValid()) return;

            Undo.RecordObject(a, "Pair Double Sliding Doors");
            Undo.RecordObject(b, "Pair Double Sliding Doors");

            AttachDoorComponents(a, DoorType.Normal, DoorMotionMode.SlideSide, "Cửa Trượt Đôi", 90f, 1f, requireFuse: false);
            AttachDoorComponents(b, DoorType.Normal, DoorMotionMode.SlideSide, "Cửa Trượt Đôi", 90f, -1f, requireFuse: false);

            DoorController dcA = a.GetComponent<DoorController>();
            DoorController dcB = b.GetComponent<DoorController>();
            dcA.SetPairedDoor(dcB);
            dcB.SetPairedDoor(dcA);

            EditorUtility.SetDirty(a);
            EditorUtility.SetDirty(b);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Evo-DNA] Đã ghép '{a.name}' <-> '{b.name}' thành Cửa Đôi Trượt Tách 2 Bên cùng lúc!");
        }

        [MenuItem("Evo-DNA/Cửa: Đổi Bên Bản Lề Trái ↔ Phải (Cửa Đang Chọn)", false, 14)]
        public static void Tool_FlipSelectedDoorHingeSide()
        {
            if (Application.isPlaying) return;

            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length == 0)
            {
                Debug.LogWarning("[Evo-DNA] Hãy chọn 1 hoặc nhiều cánh cửa quay 90° trong Scene/Hierarchy trước!");
                return;
            }

            int flipped = 0;
            for (int i = 0; i < selected.Length; i++)
            {
                GameObject go = selected[i];
                if (go == null || !go.scene.IsValid()) continue;

                DoorController dc = go.GetComponent<DoorController>();
                if (dc == null) continue;

                Undo.RecordObject(dc, "Flip Door Hinge Side");
                dc.ToggleFlipHingeEdge();
                EditorUtility.SetDirty(dc);
                flipped++;
                Debug.Log($"[Evo-DNA] Đã đổi bên bản lề Trái <-> Phải cho '{go.name}' (FlipHingeEdge = {dc.FlipHingeEdge}, OpenAngle = {dc.OpenAngle}°).", go);
            }

            if (flipped > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            }
            else
            {
                Debug.LogWarning("[Evo-DNA] Không có object nào đang chọn có gắn DoorController!");
            }
        }

        [MenuItem("Evo-DNA/Cửa: Gắn Tay Nắm Rời Đi Theo Cánh Cửa (Chọn Cánh + Tay Nắm)", false, 14)]
        public static void Tool_AttachSelectedHandlesToDoor()
        {
            if (Application.isPlaying) return;

            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length < 2)
            {
                Debug.LogWarning("[Evo-DNA] Hãy giữ Ctrl chọn CẢ Cánh Cửa và Tay Nắm (VD: defaultMaterial.005 + defaultMaterial.001) rồi bấm menu này!");
                return;
            }

            // Tự tìm object to nhất làm Cánh Cửa chính, các object nhỏ hơn làm Tay Nắm / Phụ Kiện đi theo
            GameObject mainDoor = null;
            float maxHeight = -1f;
            for (int i = 0; i < selected.Length; i++)
            {
                GameObject go = selected[i];
                if (go == null || !go.scene.IsValid()) continue;
                Renderer r = go.GetComponentInChildren<Renderer>();
                float h = r != null ? r.bounds.size.y : 0f;
                if (h > maxHeight)
                {
                    maxHeight = h;
                    mainDoor = go;
                }
            }

            if (mainDoor == null) return;

            DoorController dc = mainDoor.GetComponent<DoorController>();
            if (dc == null)
            {
                AttachDoorComponents(mainDoor, DoorType.Normal, DoorMotionMode.RotateHinge, "Cửa Phòng Lab", 90f, 1f, requireFuse: false);
                dc = mainDoor.GetComponent<DoorController>();
            }

            List<Transform> parts = new List<Transform>();
            for (int i = 0; i < selected.Length; i++)
            {
                GameObject go = selected[i];
                if (go == null || go == mainDoor || !go.scene.IsValid()) continue;

                Undo.RecordObject(go, "Remove DoorController from Handle");
                RemoveDoorComponentsFrom(go);
                parts.Add(go.transform);
                EditorUtility.SetDirty(go);
            }

            Undo.RecordObject(dc, "Attach Handles to Door");
            dc.SetAttachedParts(parts.ToArray());
            EditorUtility.SetDirty(dc);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

            Debug.Log($"[Evo-DNA] Đã gắn {parts.Count} tay nắm/phụ kiện đi liền theo cánh cửa '{mainDoor.name}'! Tay nắm sẽ không còn bị bay rời khi mở cửa nữa.");
        }

        [MenuItem("Evo-DNA/Tương tác: Gắn ĐIỂM ẨN NẤP (Ống kính / Tủ / Giường) cho Object Đang Chọn", false, 15)]
        public static void Tool_MarkSelectedAsHidingSpot()
        {
            if (Application.isPlaying) return;

            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length == 0)
            {
                Debug.LogWarning("[Evo-DNA] Hãy chọn Giường / Tủ / Ống thí nghiệm trong Scene View trước!");
                return;
            }

            for (int i = 0; i < selected.Length; i++)
            {
                GameObject go = selected[i];
                if (go == null || !go.scene.IsValid()) continue;

                Undo.RecordObject(go, "Add HidingSpot");
                EnsureColliderForInteraction(go, false);
                HidingSpot hs = GetOrAdd<HidingSpot>(go);

                string nLower = go.name.ToLowerInvariant();
                if (nLower.Contains("bed") || nLower.Contains("couch") || nLower.Contains("table"))
                    hs.ConfigureSpot("Gầm Giường / Bàn", HidingSpotType.UnderBedOrTable);
                else if (nLower.Contains("locker"))
                    hs.ConfigureSpot("Tủ Sắt Locker", HidingSpotType.InsideLocker);
                else
                    hs.ConfigureSpot("Buồng Ống Thí Nghiệm", HidingSpotType.InsideTube);

                EditorUtility.SetDirty(go);
                Debug.Log($"[Evo-DNA] Đã gắn Điểm Ẩn Nấp cho '{go.name}'.");
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        [MenuItem("Evo-DNA/Tương tác: Gắn ĐỒ NHẶT & DI CHUYỂN (Cất túi / Đặt / Ném) cho Object Đang Chọn", false, 16)]
        public static void Tool_MarkSelectedAsPickableProp()
        {
            if (Application.isPlaying) return;

            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length == 0)
            {
                Debug.LogWarning("[Evo-DNA] Hãy chọn vật thể muốn nhặt trong Scene View trước!");
                return;
            }

            for (int i = 0; i < selected.Length; i++)
            {
                GameObject go = selected[i];
                if (go == null || !go.scene.IsValid()) continue;

                Undo.RecordObject(go, "Add Pickable Prop");
                EnsureColliderForInteraction(go, false);
                GetOrAdd<DraggableProp>(go).ConfigureProp(go.name, storable: true, category: ItemCategory.Tool);
                EditorUtility.SetDirty(go);
                Debug.Log($"[Evo-DNA] Đã gắn Đồ Nhặt/Di Chuyển cho '{go.name}'.");
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        [MenuItem("Evo-DNA/Cửa: Đổi Cửa Đang Chọn sang TRƯỢT NGANG (hoặc Đảo Trái <-> Phải)", false, 10)]
        public static void Tool_SetSelectedDoorSlidingOrFlip()
        {
            if (Application.isPlaying) return;

            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length == 0)
            {
                Debug.LogWarning("[Evo-DNA] Hãy chọn cánh cửa trong Scene View trước!");
                return;
            }

            for (int i = 0; i < selected.Length; i++)
            {
                GameObject go = selected[i];
                if (go == null || !go.scene.IsValid()) continue;

                DoorController dc = go.GetComponent<DoorController>();
                float newSign = (dc != null && dc.MotionMode == DoorMotionMode.SlideSide) ? -dc.SlideDirectionSign : 1f;
                Undo.RecordObject(go, "Configure Sliding Door");
                AttachDoorComponents(go, DoorType.Normal, DoorMotionMode.SlideSide, "Cửa Trượt Phòng Lab", 90f, newSign);
                Debug.Log($"[Evo-DNA] '{go.name}' -> Cửa TRƯỢT NGANG (Hướng: {(newSign > 0f ? "Phải (+1)" : "Trái (-1)")}).");
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        [MenuItem("Evo-DNA/Cửa: Đổi Cửa Đang Chọn sang QUAY 90° (hoặc Đảo 90° <-> -90°)", false, 11)]
        public static void Tool_SetSelectedDoorHingedOrFlip()
        {
            if (Application.isPlaying) return;

            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length == 0)
            {
                Debug.LogWarning("[Evo-DNA] Hãy chọn cánh cửa trong Scene View trước!");
                return;
            }

            for (int i = 0; i < selected.Length; i++)
            {
                GameObject go = selected[i];
                if (go == null || !go.scene.IsValid()) continue;

                DoorController dc = go.GetComponent<DoorController>();
                float newAngle = (dc != null && dc.MotionMode == DoorMotionMode.RotateHinge) ? -dc.OpenAngle : 90f;
                Undo.RecordObject(go, "Configure Hinged Door");
                AttachDoorComponents(go, DoorType.Normal, DoorMotionMode.RotateHinge, "Cửa Phòng Lab", newAngle, 1f);
                Debug.Log($"[Evo-DNA] '{go.name}' -> Cửa QUAY BẢN LỀ ({newAngle:+0;-0}°).");
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        [MenuItem("Evo-DNA/Cửa: Gỡ Cửa khỏi Object Đang Chọn", false, 12)]
        public static void Tool_RemoveDoorFromSelected()
        {
            if (Application.isPlaying) return;

            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length == 0) return;

            for (int i = 0; i < selected.Length; i++)
            {
                if (selected[i] != null && RemoveDoorComponentsFrom(selected[i]))
                {
                    Debug.Log($"[Evo-DNA] Đã gỡ DoorController & Trigger khỏi '{selected[i].name}'.");
                }
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        [MenuItem("Evo-DNA/Công cụ: Gọt (Ẩn) nhanh Đồ Vật / Mảnh Thừa Đang Chọn", false, 20)]
        public static void Tool_HideSelectedPieces()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Evo-DNA] Vui lòng tắt Play Mode trước!");
                return;
            }

            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length == 0)
            {
                Debug.LogWarning("[Evo-DNA] Hãy bấm chọn vật thừa trong cửa sổ Scene trước rồi bấm lệnh này!");
                return;
            }

            int count = 0;
            for (int i = 0; i < selected.Length; i++)
            {
                GameObject go = selected[i];
                if (go == null || !go.scene.IsValid()) continue;

                Undo.RecordObject(go, "Hide Selected Piece");
                go.SetActive(false);

                Collider[] cols = go.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < cols.Length; c++)
                {
                    if (cols[c] != null)
                    {
                        Undo.RecordObject(cols[c], "Disable Selected Piece Collider");
                        cols[c].enabled = false;
                    }
                }

                EditorUtility.SetDirty(go);
                Debug.Log($"[Evo-DNA] Đã gọt (ẩn): '{go.name}' (bấm Ctrl+Z nếu muốn hoàn tác).");
                count++;
            }

            if (count > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            }
        }

        // =====================================================================
        // XỬ LÝ CỬA (BƯỚC 2)
        // =====================================================================

        private static GameObject FindActiveMapInScene()
        {
            if (Selection.activeGameObject != null &&
                Selection.activeGameObject.scene.IsValid() &&
                Selection.activeGameObject.GetComponentsInChildren<Renderer>(true).Length >= 5 &&
                Selection.activeGameObject.GetComponent<FirstPersonController>() == null &&
                Selection.activeGameObject.GetComponent<MonsterAI>() == null)
            {
                return Selection.activeGameObject;
            }

            string preferredName = Path.GetFileNameWithoutExtension(PreferredMapPath);
            GameObject byName = GameObject.Find(preferredName);
            if (byName != null) return byName;

            GameObject bestRoot = null;
            int maxRenderers = 4;
            GameObject[] roots = EditorSceneManager.GetActiveScene().GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject r = roots[i];
                if (r == null || r.GetComponent<FirstPersonController>() != null || r.GetComponent<MonsterAI>() != null) continue;
                int count = r.GetComponentsInChildren<Renderer>(true).Length;
                if (count > maxRenderers)
                {
                    maxRenderers = count;
                    bestRoot = r;
                }
            }
            return bestRoot;
        }

        private static void AttachDoorComponents(
            GameObject go,
            DoorType doorType,
            DoorMotionMode mode,
            string title,
            float openAngle,
            float slideSign,
            bool requireFuse = false)
        {
            Transform hinge = go.transform.Find("hinge");
            if (hinge == null) hinge = go.transform.Find("Hinge");
            if (hinge == null) hinge = go.transform;

            // Gắn BoxCollider Trigger mở rộng về 2 phía mặt cửa (~1.6m) để dễ bắt va chạm khi lại gần
            BoxCollider triggerBox = null;
            BoxCollider[] boxes = go.GetComponents<BoxCollider>();
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i] != null && boxes[i].isTrigger)
                {
                    triggerBox = boxes[i];
                    break;
                }
            }
            if (triggerBox == null)
            {
                triggerBox = go.AddComponent<BoxCollider>();
                triggerBox.isTrigger = true;
            }

            // Tính chính xác trục dày mỏng nhất của cánh cửa (dựa theo mesh local bounds) để chỉ mở rộng vùng Trigger về trước/sau cánh cửa
            Vector3 lossy = go.transform.lossyScale;
            float sx = Mathf.Max(0.0001f, Mathf.Abs(lossy.x));
            float sy = Mathf.Max(0.0001f, Mathf.Abs(lossy.y));
            float sz = Mathf.Max(0.0001f, Mathf.Abs(lossy.z));
            const float desiredDepthWorld = 1.6f;

            Vector3 bSize = triggerBox.size;
            float wx = bSize.x * sx;
            float wy = bSize.y * sy;
            float wz = bSize.z * sz;

            if (wx <= wy && wx <= wz)
            {
                bSize.x = Mathf.Max(bSize.x, desiredDepthWorld / sx);
            }
            else if (wy <= wx && wy <= wz)
            {
                bSize.y = Mathf.Max(bSize.y, desiredDepthWorld / sy);
            }
            else
            {
                bSize.z = Mathf.Max(bSize.z, desiredDepthWorld / sz);
            }
            triggerBox.size = bSize;

            DoorController dc = GetOrAdd<DoorController>(go);
            dc.ConfigureDoor(doorType, title, hinge, openAngle, "97805", mode, slideSign, requireFuse);
            EditorUtility.SetDirty(go);
        }

        private static void LockPlayerStarterGear(GameObject playerObj)
        {
            FlashlightController fl = playerObj.GetComponent<FlashlightController>();
            if (fl != null)
            {
                SerializedObject so = new SerializedObject(fl);
                SerializedProperty prop = so.FindProperty("hasFlashlight");
                if (prop != null) prop.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(fl);
            }

            KnifeWeapon knife = playerObj.GetComponent<KnifeWeapon>();
            if (knife != null)
            {
                SerializedObject so = new SerializedObject(knife);
                SerializedProperty prop = so.FindProperty("hasKnife");
                if (prop != null) prop.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(knife);
            }

            HandgunWeapon gun = playerObj.GetComponent<HandgunWeapon>();
            if (gun != null)
            {
                SerializedObject so = new SerializedObject(gun);
                SerializedProperty prop = so.FindProperty("hasHandgun");
                if (prop != null) prop.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(gun);
            }
        }

        private static void EnsureStarterPickup(
            Transform parent,
            string objName,
            string displayName,
            string itemId,
            ItemCategory category,
            Vector3 worldPos,
            string prefabAssetPath,
            Color fallbackColor,
            Vector3 targetScale)
        {
            Transform existing = parent.Find(objName);
            if (existing != null)
            {
                PickupItem pExisting = GetOrAdd<PickupItem>(existing.gameObject);
                pExisting.ConfigureItem(itemId, displayName, category, 1);
                EditorUtility.SetDirty(existing.gameObject);
                return;
            }

            GameObject go = null;
            if (!string.IsNullOrEmpty(prefabAssetPath))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabAssetPath);
                if (prefab != null)
                {
                    go = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
                }
            }

            if (go == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Renderer r = go.GetComponent<Renderer>();
                if (r != null)
                {
                    Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                    if (urpLit == null) urpLit = Shader.Find("Standard");
                    if (urpLit != null)
                    {
                        Material mat = new Material(urpLit);
                        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", fallbackColor);
                        else mat.color = fallbackColor;
                        r.sharedMaterial = mat;
                    }
                }
            }

            go.name = objName;
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.localScale = targetScale;

            if (go.GetComponentInChildren<Collider>(true) == null)
            {
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.size = Vector3.one * 0.25f;
            }

            PickupItem pickup = GetOrAdd<PickupItem>(go);
            pickup.ConfigureItem(itemId, displayName, category, 1);
            EditorUtility.SetDirty(go);
        }

        private static void EnsureFuseBox(Transform parent, string objName, Vector3 worldPos)
        {
            Transform existing = parent.Find(objName);
            if (existing != null)
            {
                GetOrAdd<FuseBoxController>(existing.gameObject);
                return;
            }

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = objName;
            box.transform.SetParent(parent, false);
            box.transform.position = worldPos;
            box.transform.localScale = new Vector3(0.45f, 0.6f, 0.16f);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");
            Renderer boxRend = box.GetComponent<Renderer>();
            if (boxRend != null && urpLit != null)
            {
                Material boxMat = new Material(urpLit);
                Color steel = new Color(0.24f, 0.27f, 0.30f, 1f);
                if (boxMat.HasProperty("_BaseColor")) boxMat.SetColor("_BaseColor", steel);
                else boxMat.color = steel;
                boxRend.sharedMaterial = boxMat;
            }

            // Đèn LED báo trạng thái (Đỏ = Chưa phá/sửa -> Xanh lá = Đã mở khóa điện)
            GameObject led = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            led.name = "StatusLED";
            led.transform.SetParent(box.transform, false);
            led.transform.localPosition = new Vector3(0f, 0.32f, -0.58f);
            led.transform.localScale = new Vector3(0.24f, 0.18f, 0.35f);
            Collider ledCol = led.GetComponent<Collider>();
            if (ledCol != null) Object.DestroyImmediate(ledCol);

            Renderer ledRend = led.GetComponent<Renderer>();
            if (ledRend != null && urpLit != null)
            {
                Material ledMat = new Material(urpLit);
                Color red = new Color(0.95f, 0.18f, 0.15f, 1f);
                if (ledMat.HasProperty("_BaseColor")) ledMat.SetColor("_BaseColor", red);
                else ledMat.color = red;
                ledRend.sharedMaterial = ledMat;
            }

            FuseBoxController fbc = box.AddComponent<FuseBoxController>();
            SerializedObject so = new SerializedObject(fbc);
            SerializedProperty ledProp = so.FindProperty("statusIndicatorRenderer");
            if (ledProp != null) ledProp.objectReferenceValue = ledRend;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(box);
        }

        private static int PairDoubleSlidingDoors(GameObject mapRoot)
        {
            DoorController[] allDoors = mapRoot.GetComponentsInChildren<DoorController>(true);
            List<DoorController> slidingDoors = new List<DoorController>();
            HashSet<DoorController> pairedSet = new HashSet<DoorController>();
            Dictionary<Transform, List<DoorController>> byParent = new Dictionary<Transform, List<DoorController>>();

            for (int i = 0; i < allDoors.Length; i++)
            {
                DoorController dc = allDoors[i];
                if (dc == null || dc.MotionMode != DoorMotionMode.SlideSide) continue;

                slidingDoors.Add(dc);
                if (dc.transform.parent != null)
                {
                    Transform parent = dc.transform.parent;
                    if (!byParent.TryGetValue(parent, out List<DoorController> list))
                    {
                        list = new List<DoorController>();
                        byParent[parent] = list;
                    }
                    list.Add(dc);
                }
            }

            int pairCount = 0;

            // Pass 1: Cặp 2 cánh nằm chung 1 object cha riêng (VD: Door_roomScience -> Door_left + Door_right)
            foreach (KeyValuePair<Transform, List<DoorController>> kv in byParent)
            {
                List<DoorController> list = kv.Value;
                if (list.Count == 2)
                {
                    LinkDoubleDoorPair(list[0], list[1], pairedSet);
                    pairCount++;
                }
            }

            // Pass 2: Cặp cánh đặt tên đối xứng Left <-> Right (VD: DoorD_Left_1 <-> DoorD_Right_1)
            for (int i = 0; i < slidingDoors.Count; i++)
            {
                DoorController a = slidingDoors[i];
                if (pairedSet.Contains(a)) continue;

                string nameA = a.gameObject.name;
                string lowerA = nameA.ToLowerInvariant();
                if (!lowerA.Contains("left")) continue;

                string expectedRightLower = lowerA.Replace("left", "right");
                for (int j = 0; j < slidingDoors.Count; j++)
                {
                    if (i == j) continue;
                    DoorController b = slidingDoors[j];
                    if (pairedSet.Contains(b)) continue;

                    if (b.gameObject.name.ToLowerInvariant() == expectedRightLower)
                    {
                        LinkDoubleDoorPair(a, b, pairedSet);
                        pairCount++;
                        break;
                    }
                }
            }

            // Pass 3: Fallback theo khoảng cách gần sát nhau cùng tầng (2 cánh trượt sát vách chung 1 khung cửa)
            for (int i = 0; i < slidingDoors.Count; i++)
            {
                DoorController a = slidingDoors[i];
                if (pairedSet.Contains(a)) continue;
                Renderer rA = a.GetComponent<Renderer>();
                if (rA == null) continue;

                DoorController bestPartner = null;
                float bestDist = 2.6f;

                for (int j = i + 1; j < slidingDoors.Count; j++)
                {
                    DoorController b = slidingDoors[j];
                    if (pairedSet.Contains(b)) continue;
                    Renderer rB = b.GetComponent<Renderer>();
                    if (rB == null) continue;

                    Vector3 diff = rA.bounds.center - rB.bounds.center;
                    if (Mathf.Abs(diff.y) > 0.6f) continue;

                    float horizDist = new Vector2(diff.x, diff.z).magnitude;
                    if (horizDist < bestDist)
                    {
                        bestDist = horizDist;
                        bestPartner = b;
                    }
                }

                if (bestPartner != null)
                {
                    LinkDoubleDoorPair(a, bestPartner, pairedSet);
                    pairCount++;
                }
            }

            return pairCount;
        }

        private static void LinkDoubleDoorPair(DoorController a, DoorController b, HashSet<DoorController> pairedSet)
        {
            a.SetPairedDoor(b);
            b.SetPairedDoor(a);
            pairedSet.Add(a);
            pairedSet.Add(b);
            EditorUtility.SetDirty(a);
            EditorUtility.SetDirty(b);
        }

        private static int AutoAttachDetachedDoorHandles(GameObject mapRoot)
        {
            DoorController[] allDoors = mapRoot.GetComponentsInChildren<DoorController>(true);
            Renderer[] allRends = mapRoot.GetComponentsInChildren<Renderer>(false);
            if (allDoors.Length == 0 || allRends.Length == 0) return 0;

            List<Renderer> smallCandidates = new List<Renderer>();
            for (int i = 0; i < allRends.Length; i++)
            {
                Renderer r = allRends[i];
                if (r == null) continue;
                GameObject go = r.gameObject;
                if (go.GetComponent<DoorController>() != null) continue;

                Vector3 sz = r.bounds.size;
                // Tay nắm / ổ khóa thường nhỏ (< 0.85m mỗi chiều)
                if (sz.y < 0.85f && sz.x < 0.85f && sz.z < 0.85f && Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z)) > 0.03f)
                {
                    smallCandidates.Add(r);
                }
            }

            int totalAttached = 0;
            HashSet<Transform> claimed = new HashSet<Transform>();

            for (int d = 0; d < allDoors.Length; d++)
            {
                DoorController dc = allDoors[d];
                if (dc == null) continue;
                Renderer doorRend = dc.GetComponent<Renderer>();
                if (doorRend == null) continue;

                Bounds expandedDoor = doorRend.bounds;
                expandedDoor.Expand(0.22f);

                Material doorMat = doorRend.sharedMaterial;
                List<Transform> attached = new List<Transform>();

                for (int c = 0; c < smallCandidates.Count; c++)
                {
                    Renderer cand = smallCandidates[c];
                    if (cand == null || claimed.Contains(cand.transform)) continue;
                    if (cand.transform.IsChildOf(dc.transform)) continue;

                    if (!expandedDoor.Intersects(cand.bounds)) continue;

                    string cName = cand.gameObject.name.ToLowerInvariant();
                    bool sameMat = doorMat != null && cand.sharedMaterial == doorMat;
                    bool looksLikeHandle = sameMat || cName.Contains("handle") || cName.Contains("knob") ||
                                           cName.Contains("lock") || cName.StartsWith("defaultmaterial.");
                    if (!looksLikeHandle) continue;

                    attached.Add(cand.transform);
                    claimed.Add(cand.transform);
                    totalAttached++;
                }

                if (attached.Count > 0)
                {
                    dc.SetAttachedParts(attached.ToArray());
                    EditorUtility.SetDirty(dc);
                }
            }

            return totalAttached;
        }

        private static bool TryClassifyPickableProp(
            string n,
            string nLower,
            string matName,
            string matLower,
            out string title,
            out ItemCategory category,
            out string itemId)
        {
            title = null;
            category = ItemCategory.Tool;
            itemId = string.Empty;

            if (n == "Thuoc" || matName == "M_MedicineBox3" || nLower.Contains("medkit"))
            {
                title = "Hộp Thuốc Hồi Máu";
                category = ItemCategory.Medkit;
                itemId = "medkit_box";
                return true;
            }
            if (nLower.Contains("ethylalcohol") || matLower.Contains("ethylalcohol") || matLower.Contains("alcohol"))
            {
                title = "Lọ Cồn Ethyl";
                category = ItemCategory.Chemical;
                itemId = "chem_ethyl_alcohol";
                return true;
            }
            if (nLower.Contains("phenylhydrazine") || matLower.Contains("phenylhydrazine"))
            {
                title = "Lọ Hóa Chất Phenyl";
                category = ItemCategory.Chemical;
                itemId = "chem_phenyl";
                return true;
            }
            if (n.StartsWith("Vial") || matLower.Contains("naoh") || matLower.Contains("copper") || matLower.Contains("ferric"))
            {
                title = "Ống Hóa Chất Lab";
                category = ItemCategory.SampleVial;
                itemId = "lab_vial";
                return true;
            }
            if (n.StartsWith("Informartion_paper") || nLower.Contains("paper"))
            {
                title = "Tài Liệu Mật";
                category = ItemCategory.Tool;
                itemId = "doc_lab_note";
                return true;
            }
            if (n.StartsWith("SM_Ballons") || matName == "M_Ballons")
            {
                title = "Bình Gas";
                category = ItemCategory.Tool;
                itemId = "prop_gas_tank";
                return true;
            }
            if (n.StartsWith("SM_TrashContainer") || matName == "M_TrashDoorDesk.002")
            {
                title = "Thùng Rác";
                category = ItemCategory.Tool;
                itemId = "prop_trash_bin";
                return true;
            }
            if (n.StartsWith("SM_Chair2") || n.StartsWith("Ghe_bang") || matName == "ChairLeather" || matName == "OfficeChair_Modern")
            {
                title = "Ghế";
                category = ItemCategory.Tool;
                itemId = "prop_chair";
                return true;
            }
            if (n.StartsWith("SM_Drip") || matName == "M_DripChair.001" || matName == "M_DripChair.002")
            {
                title = "Cây Truyền Dịch";
                category = ItemCategory.Tool;
                itemId = "prop_drip_stand";
                return true;
            }
            if (n.StartsWith("Sofa_pillows") || matName == "Pillows_mat" || matName == "Pillow" || matName == "Sofa_Pillows")
            {
                title = "Gối";
                category = ItemCategory.Tool;
                itemId = "prop_pillow";
                return true;
            }
            if (n.StartsWith("SM_Tray"))
            {
                title = "Khay Y Tế";
                category = ItemCategory.Tool;
                itemId = "prop_medical_tray";
                return true;
            }

            return false;
        }

        private static void EnsureColliderForInteraction(GameObject go, bool isCombinedLarge)
        {
            if (isCombinedLarge)
            {
                BoxCollider[] boxes = go.GetComponents<BoxCollider>();
                for (int i = 0; i < boxes.Length; i++) Object.DestroyImmediate(boxes[i]);

                if (go.GetComponent<MeshCollider>() == null)
                {
                    MeshFilter mf = go.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                    }
                }
            }
            else if (go.GetComponent<Collider>() == null)
            {
                go.AddComponent<BoxCollider>();
            }
        }

        private static bool RemoveDoorComponentsFrom(GameObject go)
        {
            DoorController dc = go.GetComponent<DoorController>();
            if (dc == null) return false;

            Object.DestroyImmediate(dc);
            BoxCollider[] boxes = go.GetComponents<BoxCollider>();
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i] != null && boxes[i].isTrigger)
                {
                    Object.DestroyImmediate(boxes[i]);
                }
            }
            EditorUtility.SetDirty(go);
            return true;
        }

        // =====================================================================
        // XỬ LÝ MAP & GỌT MẢNH THỪA
        // =====================================================================

        private static GameObject FindOrSpawnNewMap()
        {
            // 1. Ưu tiên Map đang được chọn trong Hierarchy
            if (Selection.activeGameObject != null &&
                Selection.activeGameObject.scene.IsValid() &&
                Selection.activeGameObject.GetComponentsInChildren<Renderer>(true).Length >= 5 &&
                Selection.activeGameObject.GetComponent<FirstPersonController>() == null &&
                Selection.activeGameObject.GetComponent<MonsterAI>() == null)
            {
                return Selection.activeGameObject;
            }

            // 2. Nếu Demo_moitruong_0212 đã có trong Scene thì dùng luôn
            string preferredName = Path.GetFileNameWithoutExtension(PreferredMapPath);
            GameObject existing = GameObject.Find(preferredName);
            if (existing != null)
            {
                return existing;
            }

            // 3. Chưa có -> tự đưa file FBX mới nhất vào Scene ở (0, 0, 0)
            string fbxPath = File.Exists(PreferredMapPath) ? PreferredMapPath : FindNewestMapFbxPath();
            if (string.IsNullOrEmpty(fbxPath))
            {
                return null;
            }

            EnsureCleanMapImportSettings(fbxPath);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (asset == null)
            {
                return null;
            }

            GameObject spawned = PrefabUtility.InstantiatePrefab(asset) as GameObject;
            if (spawned != null)
            {
                spawned.name = Path.GetFileNameWithoutExtension(fbxPath);
                spawned.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                spawned.transform.localScale = Vector3.one;
            }
            return spawned;
        }

        private static string FindNewestMapFbxPath()
        {
            if (!Directory.Exists(EnvironmentFolder)) return null;

            string[] files = Directory.GetFiles(EnvironmentFolder, "*.fbx", SearchOption.TopDirectoryOnly);
            string newestPath = null;
            System.DateTime newestTime = System.DateTime.MinValue;

            for (int i = 0; i < files.Length; i++)
            {
                string fileName = Path.GetFileName(files[i]).ToLowerInvariant();
                if (fileName.Contains("dovat") || fileName.Contains("tang1_1211") || fileName.Contains("huhu"))
                {
                    continue;
                }

                System.DateTime wt = File.GetLastWriteTimeUtc(files[i]);
                if (wt > newestTime)
                {
                    newestTime = wt;
                    newestPath = files[i].Replace('\\', '/');
                }
            }

            return newestPath;
        }

        private static void EnsureCleanMapImportSettings(string fbxPath)
        {
            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null) return;

            bool changed = false;
            if (!importer.addCollider) { importer.addCollider = true; changed = true; }
            if (importer.importLights) { importer.importLights = false; changed = true; }
            if (importer.importCameras) { importer.importCameras = false; changed = true; }
            if (importer.importNormals != ModelImporterNormals.Calculate)
            {
                importer.importNormals = ModelImporterNormals.Calculate;
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
            }
        }

        private static int CleanImportedLightsAndCameras(GameObject mapRoot)
        {
            int removed = 0;
            Light[] lights = mapRoot.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].gameObject.activeSelf)
                {
                    lights[i].enabled = false;
                    lights[i].gameObject.SetActive(false);
                    removed++;
                }
            }

            Camera[] cams = mapRoot.GetComponentsInChildren<Camera>(true);
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] != null && cams[i].gameObject.activeSelf)
                {
                    cams[i].enabled = false;
                    cams[i].gameObject.SetActive(false);
                    removed++;
                }
            }

            return removed;
        }

        private static int HideOutlierPieces(GameObject mapRoot, out Bounds buildingBounds)
        {
            Renderer[] rends = mapRoot.GetComponentsInChildren<Renderer>(false);
            buildingBounds = new Bounds(mapRoot.transform.position, Vector3.one * 20f);
            if (rends == null || rends.Length < 5)
            {
                if (rends != null && rends.Length > 0)
                {
                    buildingBounds = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) buildingBounds.Encapsulate(rends[i].bounds);
                }
                return 0;
            }

            List<float> xs = new List<float>(rends.Length);
            List<float> ys = new List<float>(rends.Length);
            List<float> zs = new List<float>(rends.Length);
            for (int i = 0; i < rends.Length; i++)
            {
                Vector3 c = rends[i].bounds.center;
                xs.Add(c.x);
                ys.Add(c.y);
                zs.Add(c.z);
            }
            xs.Sort();
            ys.Sort();
            zs.Sort();

            int p10 = Mathf.Clamp((int)(rends.Length * 0.10f), 0, rends.Length - 1);
            int p90 = Mathf.Clamp((int)(rends.Length * 0.90f), 0, rends.Length - 1);

            float coreScale = Mathf.Max(5f, Mathf.Max(xs[p90] - xs[p10], zs[p90] - zs[p10]));
            float yMargin = Mathf.Max(4f, (ys[p90] - ys[p10]) * 0.6f);

            bool[] inMainCluster = new bool[rends.Length];
            Queue<int> queue = new Queue<int>(rends.Length);

            for (int i = 0; i < rends.Length; i++)
            {
                Vector3 c = rends[i].bounds.center;
                if (c.x >= xs[p10] && c.x <= xs[p90] &&
                    c.y >= ys[p10] - yMargin && c.y <= ys[p90] + yMargin &&
                    c.z >= zs[p10] && c.z <= zs[p90])
                {
                    inMainCluster[i] = true;
                    queue.Enqueue(i);
                }
            }

            if (queue.Count == 0)
            {
                inMainCluster[rends.Length / 2] = true;
                queue.Enqueue(rends.Length / 2);
            }

            float gapMargin = coreScale * 0.08f;
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                Bounds expanded = rends[cur].bounds;
                expanded.Expand(gapMargin * 2f);

                for (int j = 0; j < rends.Length; j++)
                {
                    if (!inMainCluster[j] && expanded.Intersects(rends[j].bounds))
                    {
                        inMainCluster[j] = true;
                        queue.Enqueue(j);
                    }
                }
            }

            int hiddenCount = 0;
            bool initialized = false;

            for (int i = 0; i < rends.Length; i++)
            {
                if (inMainCluster[i])
                {
                    if (!initialized)
                    {
                        buildingBounds = rends[i].bounds;
                        initialized = true;
                    }
                    else
                    {
                        buildingBounds.Encapsulate(rends[i].bounds);
                    }
                }
                else
                {
                    GameObject go = rends[i].gameObject;
                    go.SetActive(false);
                    Collider[] cols = go.GetComponentsInChildren<Collider>(true);
                    for (int c = 0; c < cols.Length; c++)
                    {
                        if (cols[c] != null) cols[c].enabled = false;
                    }
                    EditorUtility.SetDirty(go);
                    Debug.Log($"[Evo-DNA] Đã tự gọt mảnh thừa bay ngoài rìa: '{go.name}'");
                    hiddenCount++;
                }
            }

            return hiddenCount;
        }

        private static void NormalizeMapScaleTo1x(GameObject mapRoot, ref Bounds buildingBounds)
        {
            Renderer[] rends = mapRoot.GetComponentsInChildren<Renderer>(false);
            List<float> doorHeights = new List<float>();

            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                string nLower = rends[i].gameObject.name.ToLowerInvariant();
                bool looksLikeDoor = (nLower.Contains("door") && !nLower.Contains("frame") && !nLower.Contains("desk") &&
                                      !nLower.Contains("trash") && !nLower.Contains("lockermed")) ||
                                     nLower == "plane_handlebase_0";
                if (!looksLikeDoor) continue;

                Vector3 sz = rends[i].bounds.size;
                if (sz.y > Mathf.Max(sz.x, sz.z) * 0.9f && sz.y < buildingBounds.size.y * 0.45f)
                {
                    doorHeights.Add(sz.y);
                }
            }

            float ratio = 1f;
            if (doorHeights.Count > 0)
            {
                doorHeights.Sort();
                float medianDoorH = doorHeights[doorHeights.Count / 2];
                if (medianDoorH > 0.1f)
                {
                    ratio = TargetDoorHeightMeters / medianDoorH;
                }
                Debug.Log($"[Evo-DNA] Chiều cao cửa đo được: {medianDoorH:0.##}m -> Căn tỉ lệ Map về chuẩn 1x (x{ratio:0.###}).");
            }
            else if (buildingBounds.size.y > 16f || buildingBounds.size.y < 6f)
            {
                ratio = 11.5f / Mathf.Max(0.1f, buildingBounds.size.y);
            }

            if (ratio < 0.78f || ratio > 1.28f)
            {
                mapRoot.transform.localScale *= ratio;
                Physics.SyncTransforms();

                Renderer[] updated = mapRoot.GetComponentsInChildren<Renderer>(false);
                if (updated.Length > 0)
                {
                    buildingBounds = updated[0].bounds;
                    for (int i = 1; i < updated.Length; i++) buildingBounds.Encapsulate(updated[i].bounds);
                }
            }
        }

        // =====================================================================
        // SẮP XẾP PLAYER_POV CHUẨN 1X
        // =====================================================================

        private static GameObject SetupCleanPlayerAt1x()
        {
            GameObject playerObj = GameObject.Find("Player_POV");

            // Đảm bảo Player_POV luôn là 3D Transform sạch (không dính RectTransform/Canvas)
            if (playerObj != null && (playerObj.GetComponent<RectTransform>() != null || playerObj.GetComponent<Canvas>() != null))
            {
                Camera existingCam = playerObj.GetComponentInChildren<Camera>(true);
                if (existingCam != null) existingCam.transform.SetParent(null, true);
                Object.DestroyImmediate(playerObj);
                playerObj = null;
            }

            if (playerObj == null)
            {
                playerObj = new GameObject("Player_POV");
            }

            playerObj.tag = "Player";
            playerObj.transform.localScale = Vector3.one * StandardPlayerScale;

            CharacterController cc = GetOrAdd<CharacterController>(playerObj);
            cc.height = 1.85f;
            cc.radius = 0.32f;
            cc.center = new Vector3(0f, 0.925f, 0f);
            cc.stepOffset = 0.4f;

            Camera mainCam = Camera.main;
            if (mainCam == null) mainCam = Object.FindFirstObjectByType<Camera>();
            if (mainCam == null)
            {
                GameObject camObj = new GameObject("Main Camera");
                camObj.tag = "MainCamera";
                mainCam = camObj.AddComponent<Camera>();
                camObj.AddComponent<AudioListener>();
            }

            mainCam.transform.SetParent(playerObj.transform, false);
            mainCam.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            mainCam.transform.localRotation = Quaternion.identity;
            mainCam.transform.localScale = Vector3.one;
            mainCam.nearClipPlane = 0.05f;
            mainCam.farClipPlane = 500f;

            Transform flTrans = mainCam.transform.Find("Flashlight_SpotLight");
            GameObject flObj = flTrans != null ? flTrans.gameObject : new GameObject("Flashlight_SpotLight");
            if (flTrans == null) flObj.transform.SetParent(mainCam.transform, false);
            flObj.transform.localPosition = new Vector3(0.12f, -0.08f, 0.15f);
            flObj.transform.localRotation = Quaternion.identity;

            Light spot = GetOrAdd<Light>(flObj);
            spot.type = LightType.Spot;
            spot.range = 20f;
            spot.spotAngle = 55f;
            spot.innerSpotAngle = 25f;
            spot.intensity = 4f;
            spot.shadows = LightShadows.Soft;

            FirstPersonController fpc = GetOrAdd<FirstPersonController>(playerObj);
            SerializedObject fpcSo = new SerializedObject(fpc);
            SerializedProperty scaleProp = fpcSo.FindProperty("playerWorldScale");
            if (scaleProp != null)
            {
                scaleProp.floatValue = StandardPlayerScale;
                fpcSo.ApplyModifiedPropertiesWithoutUndo();
            }

            GetOrAdd<FlashlightController>(playerObj);
            GetOrAdd<FlashlightBattery>(playerObj);
            PlayerHealth health = GetOrAdd<PlayerHealth>(playerObj);
            Texture2D bloodTex = AssetDatabase.LoadAssetAtPath<Texture2D>(BloodTexturePath);
            if (bloodTex != null) health.SetBloodTexture(bloodTex);

            GetOrAdd<DNAAbilitySystem>(playerObj);
            GetOrAdd<KnifeWeapon>(playerObj);
            GetOrAdd<HandgunWeapon>(playerObj);
            GetOrAdd<InteractionRaycast>(playerObj);
            GetOrAdd<InventoryManager>(playerObj);

            PhysicsGrabber oldGrabber = playerObj.GetComponent<PhysicsGrabber>();
            if (oldGrabber != null) Object.DestroyImmediate(oldGrabber);

            EditorUtility.SetDirty(playerObj);
            return playerObj;
        }

        private static void PlacePlayerOnFloor1(GameObject playerObj, Bounds buildingBounds)
        {
            if (playerObj == null) return;

            Physics.SyncTransforms();
            float probeTopY = buildingBounds.min.y + 2.2f;
            Vector3 bestPos = new Vector3(buildingBounds.center.x, buildingBounds.min.y + 0.5f, buildingBounds.center.z);
            bool foundFloor = false;

            // Quét lưới 5x5 quanh tâm Tầng 1 để tìm đúng vị trí mặt sàn trống thoáng (không kẹt trong tường)
            for (int ring = 0; ring <= 4 && !foundFloor; ring++)
            {
                float step = ring * 1.5f;
                for (int dx = -1; dx <= 1 && !foundFloor; dx++)
                {
                    for (int dz = -1; dz <= 1 && !foundFloor; dz++)
                    {
                        if (ring > 0 && dx == 0 && dz == 0) continue;

                        Vector3 origin = new Vector3(buildingBounds.center.x + dx * step, probeTopY, buildingBounds.center.z + dz * step);
                        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 3.2f, ~0, QueryTriggerInteraction.Ignore))
                        {
                            if (hit.normal.y > 0.75f)
                            {
                                Vector3 capBottom = hit.point + Vector3.up * 0.45f;
                                Vector3 capTop = hit.point + Vector3.up * 1.65f;
                                if (!Physics.CheckCapsule(capBottom, capTop, 0.30f, ~0, QueryTriggerInteraction.Ignore))
                                {
                                    bestPos = hit.point + Vector3.up * 0.08f;
                                    foundFloor = true;
                                }
                            }
                        }
                    }
                }
            }

            playerObj.transform.position = bestPos;
            EditorUtility.SetDirty(playerObj);
        }

        private static void RemoveObjectIfFound(string objectName)
        {
            GameObject go = GameObject.Find(objectName);
            if (go != null)
            {
                Object.DestroyImmediate(go);
            }
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T comp = go.GetComponent<T>();
            return comp != null ? comp : go.AddComponent<T>();
        }
    }
}
#endif
