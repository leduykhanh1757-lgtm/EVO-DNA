using UnityEngine;

namespace EvoDNA.Audio
{
    /// <summary>
    /// Kho lưu trữ tập trung toàn bộ AudioClip của Evo-DNA.
    /// Lưu tại Assets/evo-dna/Resources/EvoDNA_AudioLibrary.asset để tự tải ở cả Editor lẫn bản Build .exe.
    /// </summary>
    [CreateAssetMenu(fileName = "EvoDNA_AudioLibrary", menuName = "Evo-DNA/Audio Library")]
    public class AudioLibrary : ScriptableObject
    {
        [Header("1. Nhạc nền & Không khí (BGM / Ambient)")]
        public AudioClip bgmMainMenu;
        public AudioClip ambLabDarkHum;
        public AudioClip bgmChaseTense;
        public AudioClip bgmSafeRoomCalm;
        public AudioClip bgmBossSubjectZero;

        [Header("2. Nhân vật & Sinh tồn (Player)")]
        public AudioClip[] footstepsConcrete;
        public AudioClip footstepMetal;
        public AudioClip footstepWater;
        public AudioClip footstepBrokenGlass;
        public AudioClip jumpLand;
        public AudioClip heartbeatLoop;
        public AudioClip panting;
        public AudioClip cough;
        public AudioClip earRing;
        public AudioClip[] playerHurt;
        public AudioClip medkitUse;
        public AudioClip playerDeathSting;

        [Header("3. Vũ khí & Chiến đấu (Combat)")]
        public AudioClip knifeSwing;
        public AudioClip knifeHitFlesh;
        public AudioClip knifeBreak;
        public AudioClip pistolFire;
        public AudioClip pistolDryFire;
        public AudioClip pistolReload;

        [Header("4. Đèn Pin (Flashlight)")]
        public AudioClip flashlightClick;
        public AudioClip flashlightDepleted;
        public AudioClip flashlightUvHum;

        [Header("5. Năng lực DNA (DNA)")]
        public AudioClip dnaAbsorbCharge;
        public AudioClip dnaDash;
        public AudioClip dnaCloak;

        [Header("6. Cửa, Giải đố & Môi trường (Interaction)")]
        public AudioClip doorMetalOpen;
        public AudioClip doorMetalClose;
        public AudioClip doorLabSlide;
        public AudioClip doorLockedRattle;
        public AudioClip keypadBeep;
        public AudioClip keypadGranted;
        public AudioClip keypadDenied;
        public AudioClip keypadAlarmLoop;
        public AudioClip fusePlace;
        public AudioClip itemPickup;
        public AudioClip docPageTurn;
        public AudioClip lockerOpenClose;
        public AudioClip propDragLoop;
        public AudioClip propMetalDrop;
        public AudioClip chemicalBreak;
        public AudioClip generatorLoop;
        public AudioClip elevatorMove;
        public AudioClip elevatorBell;
        public AudioClip intercomChime;
        public AudioClip trapElectricArc;
        public AudioClip trapGasHiss;

        [Header("7. Quái vật & Boss (Monster)")]
        public AudioClip crawlerIdleLoop;
        public AudioClip crawlerAlert;
        public AudioClip crawlerAttack;
        public AudioClip crawlerDeath;
        public AudioClip infiltratorWhisper;
        public AudioClip bossRoar;
        public AudioClip bossAcidSpit;

        [Header("8. Giao diện UI (UI)")]
        public AudioClip uiClick;
        public AudioClip uiHover;
        public AudioClip uiBagOpen;
        public AudioClip uiObjective;
        public AudioClip uiSaveGame;
    }
}
