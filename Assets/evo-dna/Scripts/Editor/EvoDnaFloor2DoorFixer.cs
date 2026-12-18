using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using EvoDNA.Interaction;

namespace EvoDNA.EditorTools
{
    public static class EvoDnaFloor2DoorFixer
    {
        [MenuItem("Evo-DNA/Sửa & Dọn Cửa Tầng 2 (1-Click)")]
        public static void FixFloor2DoorsInActiveScene()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                EditorUtility.DisplayDialog("Evo-DNA", "Chưa mở Scene nào!", "OK");
                return;
            }

            int removedWrongDoors = 0;
            int removedSelfTriggers = 0;
            int cleanedParts = 0;
            int fixedDoors = 0;

            DoorController[] allDoors = Object.FindObjectsByType<DoorController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allDoors.Length; i++)
            {
                DoorController door = allDoors[i];
                if (door == null) continue;
                GameObject go = door.gameObject;

                // 1. Go bo DoorController bi gan nham len root map (Demo_moitruong_0212) hoac vat the khong phai cua
                if (DoorController.IsNonRoomDoor(go))
                {
                    Undo.DestroyObjectImmediate(door);
                    removedWrongDoors++;
                    continue;
                }

                // 2. Xoa BoxCollider isTrigger cu gan truc tiep tren canh cua Tang 2 (de dung DoorTriggerZone tinh)
                if (go.transform.position.y >= 6.0f || go.name == "Object_4.007" || go.name == "Object_10.002" || go.name == "Plane.028_Material.019_0" || go.name == "Plane.001_Door_0")
                {
                    BoxCollider[] boxes = go.GetComponents<BoxCollider>();
                    for (int b = 0; b < boxes.Length; b++)
                    {
                        if (boxes[b] != null && boxes[b].isTrigger)
                        {
                            Undo.DestroyObjectImmediate(boxes[b]);
                            removedSelfTriggers++;
                        }
                    }
                }

                // 3. Don cac attachedParts bi gan nham nam xa canh cua > 0.65m (VD: tay nam troi 2m o Object_10.002)
                Renderer rend = go.GetComponent<Renderer>();
                if (rend != null)
                {
                    SerializedObject so = new SerializedObject(door);
                    SerializedProperty partsProp = so.FindProperty("attachedParts");
                    if (partsProp != null && partsProp.isArray && partsProp.arraySize > 0)
                    {
                        bool changed = false;
                        Bounds doorBounds = rend.bounds;
                        for (int p = partsProp.arraySize - 1; p >= 0; p--)
                        {
                            Transform part = partsProp.GetArrayElementAtIndex(p).objectReferenceValue as Transform;
                            if (part == null || part == go.transform || part.IsChildOf(go.transform))
                            {
                                partsProp.DeleteArrayElementAtIndex(p);
                                changed = true;
                                cleanedParts++;
                                continue;
                            }

                            Renderer pr = part.GetComponentInChildren<Renderer>();
                            Vector3 center = pr != null ? pr.bounds.center : part.position;
                            if (doorBounds.SqrDistance(center) > 0.65f * 0.65f)
                            {
                                partsProp.DeleteArrayElementAtIndex(p);
                                changed = true;
                                cleanedParts++;
                            }
                        }

                        if (changed)
                        {
                            so.ApplyModifiedProperties();
                            EditorUtility.SetDirty(door);
                        }
                    }
                }

                // 4. Cau hinh chuan 4 cua phong Tang 2
                if (go.name == "Object_4.007")
                {
                    Undo.RecordObject(door, "Configure Server Room Lockdown Door");
                    door.ConfigureServerLockdownDoor("Cửa Phòng Server (Phong Tỏa)");
                    EditorUtility.SetDirty(door);
                    fixedDoors++;
                }
                else if (go.name == "Plane.001_Door_0")
                {
                    Undo.RecordObject(door, "Configure Security Room Door");
                    SerializedObject so = new SerializedObject(door);
                    so.FindProperty("doorType").enumValueIndex = (int)DoorType.Normal;
                    so.FindProperty("doorTitle").stringValue = "Cửa Phòng An Ninh";
                    so.FindProperty("requiresServerLockdownLift").boolValue = false;
                    so.ApplyModifiedProperties();
                    EditorUtility.SetDirty(door);
                    fixedDoors++;
                }
                else if (go.name == "Object_10.002")
                {
                    Undo.RecordObject(door, "Configure Archive Room Door");
                    SerializedObject so = new SerializedObject(door);
                    so.FindProperty("doorType").enumValueIndex = (int)DoorType.Keycard;
                    so.FindProperty("doorTitle").stringValue = "Cửa Phòng Lưu Trữ Hồ Sơ";
                    so.FindProperty("requiredKeycardId").stringValue = "keycard_archive";
                    so.FindProperty("requiredKeycardName").stringValue = "Thẻ Từ Phòng Lưu Trữ";
                    so.FindProperty("requiresServerLockdownLift").boolValue = false;
                    so.ApplyModifiedProperties();
                    EditorUtility.SetDirty(door);
                    fixedDoors++;
                }
                else if (go.name == "Plane.028_Material.019_0")
                {
                    Undo.RecordObject(door, "Configure Director Office Door");
                    door.ConfigureSprint3PasscodeDoor(
                        "Cửa Phòng Giám Đốc",
                        "070300",
                        12f,
                        "CP5 - Mở Khóa Phòng Giám Đốc (070300)",
                        isDirectorDoor: true);
                    EditorUtility.SetDirty(door);
                    fixedDoors++;
                }
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);

            EditorUtility.DisplayDialog(
                "Evo-DNA - Đã sửa xong cửa Tầng 2",
                $"Hoàn tất và đã lưu Scene:\n" +
                $"- Gỡ DoorController gắn nhầm (Demo_moitruong_0212...): {removedWrongDoors}\n" +
                $"- Cấu hình chuẩn 4 cửa phòng Tầng 2: {fixedDoors}\n" +
                $"- Dọn trigger BoxCollider cũ lỗi: {removedSelfTriggers}\n" +
                $"- Gỡ phụ kiện dính nhầm xa cửa: {cleanedParts}",
                "OK");
        }
    }
}
