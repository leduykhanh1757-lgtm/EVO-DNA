#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using EvoDNA.Audio;

namespace EvoDNA.EditorTools
{
    /// <summary>
    /// Tự động tạo và đồng bộ toàn bộ AudioClip trong Assets/evo-dna/Audio/ vào
    /// Assets/evo-dna/Resources/EvoDNA_AudioLibrary.asset để AudioManager tự tải ở mọi Scene & bản Build.
    /// </summary>
    [InitializeOnLoad]
    public static class EvoDnaAudioSetup
    {
        private const string ResourcesDir = "Assets/evo-dna/Resources";
        private const string LibraryAssetPath = "Assets/evo-dna/Resources/EvoDNA_AudioLibrary.asset";
        private const string AudioRootPath = "Assets/evo-dna/Audio";

        static EvoDnaAudioSetup()
        {
            EditorApplication.delayCall += EnsureAudioLibrarySyncedSilent;
        }

        private static void EnsureAudioLibrarySyncedSilent()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                return;
            }

            AudioLibrary lib = AssetDatabase.LoadAssetAtPath<AudioLibrary>(LibraryAssetPath);
            if (lib == null || lib.ambLabDarkHum == null || lib.pistolFire == null || lib.doorMetalOpen == null)
            {
                SyncAudioLibrary(logSummary: false);
            }
        }

        [MenuItem("Evo-DNA/Âm thanh: Đồng Bộ Thư Viện Audio (AudioLibrary)", false, 25)]
        public static void Menu_SyncAudioLibrary()
        {
            SyncAudioLibrary(logSummary: true);
        }

        public static AudioLibrary SyncAudioLibrary(bool logSummary)
        {
            if (!AssetDatabase.IsValidFolder(ResourcesDir))
            {
                Directory.CreateDirectory(ResourcesDir);
                AssetDatabase.Refresh();
            }

            AudioLibrary lib = AssetDatabase.LoadAssetAtPath<AudioLibrary>(LibraryAssetPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<AudioLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryAssetPath);
            }

            // 1. BGM / Ambient
            lib.bgmMainMenu = LoadClip("BGM/BGM_MainMenu_Drone");
            lib.ambLabDarkHum = LoadClip("BGM/AMB_Lab_DarkHum");
            lib.bgmChaseTense = LoadClip("BGM/BGM_Chase_Tense");
            lib.bgmSafeRoomCalm = LoadClip("BGM/BGM_SafeRoom_Calm");
            lib.bgmBossSubjectZero = LoadClip("BGM/BGM_Boss_SubjectZero");

            // 2. Player
            lib.footstepsConcrete = LoadClips("SFX/Player/SFX_Step_Concrete_01", "SFX/Player/SFX_Step_Concrete_02");
            lib.footstepMetal = LoadClip("SFX/Player/SFX_Step_Metal_01");
            lib.footstepWater = LoadClip("SFX/Player/SFX_Step_Water_01");
            lib.footstepBrokenGlass = LoadClip("SFX/Player/SFX_Step_BrokenGlass");
            lib.jumpLand = LoadClip("SFX/Player/SFX_Jump_Land");
            lib.heartbeatLoop = LoadClip("SFX/Player/SFX_Player_Heartbeat_Loop");
            lib.panting = LoadClip("SFX/Player/SFX_Player_Panting");
            lib.cough = LoadClip("SFX/Player/SFX_Player_Cough");
            lib.earRing = LoadClip("SFX/Player/SFX_Player_EarRing");
            lib.playerHurt = LoadClips("SFX/Player/SFX_Player_Hurt_01", "SFX/Player/SFX_Player_Hurt_02");
            lib.medkitUse = LoadClip("SFX/Player/SFX_Item_Medkit_Use");
            lib.playerDeathSting = LoadClip("SFX/Player/SFX_Player_Death_Sting");

            // 3. Combat
            lib.knifeSwing = LoadClip("SFX/Combat/SFX_Knife_Swing");
            lib.knifeHitFlesh = LoadClip("SFX/Combat/SFX_Knife_HitFlesh");
            lib.knifeBreak = LoadClip("SFX/Combat/SFX_Knife_Break");
            lib.pistolFire = LoadClip("SFX/Combat/SFX_Pistol_Fire");
            lib.pistolDryFire = LoadClip("SFX/Combat/SFX_Pistol_DryFire");
            lib.pistolReload = LoadClip("SFX/Combat/SFX_Pistol_Reload");

            // 4. Flashlight (ưu tiên giữ âm thanh bản gốc + bổ sung UV Hum)
            lib.flashlightClick = LoadClip("SFX/Flashlight/Flashlight_Click") ?? LoadClip("SFX/Flashlight/SFX_Flashlight_Click");
            lib.flashlightDepleted = LoadClip("SFX/Flashlight/Flashlight_Depleted") ?? LoadClip("SFX/Flashlight/SFX_Flashlight_Die");
            lib.flashlightUvHum = LoadClip("SFX/Flashlight/SFX_Flashlight_UV_Hum");

            // 5. DNA
            lib.dnaAbsorbCharge = LoadClip("SFX/DNA/SFX_DNA_Absorb_Charge");
            lib.dnaDash = LoadClip("SFX/DNA/SFX_DNA_Dash");
            lib.dnaCloak = LoadClip("SFX/DNA/SFX_DNA_Cloak");

            // 6. Interaction
            lib.doorMetalOpen = LoadClip("SFX/Interaction/SFX_Door_Metal_Open");
            lib.doorMetalClose = LoadClip("SFX/Interaction/SFX_Door_Metal_Close");
            lib.doorLabSlide = LoadClip("SFX/Interaction/SFX_Door_LabSlide");
            lib.doorLockedRattle = LoadClip("SFX/Interaction/SFX_Door_Locked_Rattle");
            lib.keypadBeep = LoadClip("SFX/Interaction/SFX_Keypad_Beep");
            lib.keypadGranted = LoadClip("SFX/Interaction/SFX_Keypad_Granted");
            lib.keypadDenied = LoadClip("SFX/Interaction/SFX_Keypad_Denied");
            lib.keypadAlarmLoop = LoadClip("SFX/Interaction/SFX_Keypad_Alarm_Loop");
            lib.fusePlace = LoadClip("SFX/Interaction/SFX_Fuse_Place");
            lib.itemPickup = LoadClip("SFX/Interaction/SFX_Item_Pickup");
            lib.docPageTurn = LoadClip("SFX/Interaction/SFX_Doc_PageTurn");
            lib.lockerOpenClose = LoadClip("SFX/Interaction/SFX_Locker_OpenClose");
            lib.propDragLoop = LoadClip("SFX/Interaction/SFX_Prop_Drag_Loop");
            lib.propMetalDrop = LoadClip("SFX/Interaction/SFX_Prop_MetalDrop");
            lib.chemicalBreak = LoadClip("SFX/Interaction/Chemical_Break");
            lib.generatorLoop = LoadClip("SFX/Interaction/SFX_Generator_Loop");
            lib.elevatorMove = LoadClip("SFX/Interaction/SFX_Elevator_Move");
            lib.elevatorBell = LoadClip("SFX/Interaction/SFX_Elevator_Bell");
            lib.intercomChime = LoadClip("SFX/Interaction/SFX_Intercom_Chime");
            lib.trapElectricArc = LoadClip("SFX/Interaction/SFX_Trap_ElectricArc");
            lib.trapGasHiss = LoadClip("SFX/Interaction/SFX_Trap_GasHiss");

            // 7. Monster
            lib.crawlerIdleLoop = LoadClip("SFX/Monster/SFX_Crawler_Idle_Loop");
            lib.crawlerAlert = LoadClip("SFX/Monster/SFX_Crawler_Alert");
            lib.crawlerAttack = LoadClip("SFX/Monster/SFX_Crawler_Attack");
            lib.crawlerDeath = LoadClip("SFX/Monster/SFX_Crawler_Death");
            lib.infiltratorWhisper = LoadClip("SFX/Monster/SFX_Infiltrator_Whisper");
            lib.bossRoar = LoadClip("SFX/Monster/SFX_Boss_Roar");
            lib.bossAcidSpit = LoadClip("SFX/Monster/SFX_Boss_AcidSpit");

            // 8. UI
            lib.uiClick = LoadClip("SFX/UI/SFX_UI_Click");
            lib.uiHover = LoadClip("SFX/UI/SFX_UI_Hover");
            lib.uiBagOpen = LoadClip("SFX/UI/SFX_UI_Bag_Open");
            lib.uiObjective = LoadClip("SFX/UI/SFX_UI_Objective");
            lib.uiSaveGame = LoadClip("SFX/UI/SFX_UI_SaveGame");

            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();

            if (logSummary)
            {
                Debug.Log($"[Evo-DNA Audio] Đã đồng bộ hoàn tất thư viện âm thanh tại '{LibraryAssetPath}'! Bấm Play là toàn bộ BGM & SFX tự động chạy.");
            }

            return lib;
        }

        private static AudioClip LoadClip(string relativePathWithoutExt)
        {
            string[] exts = { ".mp3", ".wav", ".ogg", ".flac", ".aiff" };
            for (int i = 0; i < exts.Length; i++)
            {
                string fullPath = $"{AudioRootPath}/{relativePathWithoutExt}{exts[i]}";
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(fullPath);
                if (clip != null) return clip;
            }
            return null;
        }

        private static AudioClip[] LoadClips(params string[] relativePathsWithoutExt)
        {
            List<AudioClip> list = new List<AudioClip>(relativePathsWithoutExt.Length);
            for (int i = 0; i < relativePathsWithoutExt.Length; i++)
            {
                AudioClip c = LoadClip(relativePathsWithoutExt[i]);
                if (c != null) list.Add(c);
            }
            return list.ToArray();
        }
    }
}
#endif
