using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Akar seluruh UI game: Canvas, EventSystem, dan semua layar (menu utama, HUD, preview musuh,
// modal gate, jeda, tutorial, hasil run). Semua isi dibangun dari kode saat Awake.
//
// Tidak perlu setup manual: jika scene punya RunManager tetapi belum ada GameUI, objek ini
// dibuat otomatis saat Play. Untuk mengubah pengaturan di Inspector, pakai menu
// MathGate/Setup/6. Game UI (scene terbuka) supaya objeknya tersimpan di scene.
//
// UI hanya mendengarkan event dari RunManager, GateSelectionRoom, BattleManager, dan PlayerStats.
// Logika game tidak dipindah ke sini.
[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
public class GameUI : MonoBehaviour
{
    [Header("References (dicari otomatis jika kosong)")]
    [SerializeField] private RunManager runManager;
    [SerializeField] private GateSelectionRoom gateRoom;
    [SerializeField] private BattleManager battle;
    [SerializeField] private EnemySpawner spawner;
    [SerializeField] private ThreatEstimator threatEstimator;
    [SerializeField] private PlayerStats playerStats;
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private PlayerMotor playerMotor;

    [Header("Flow")]
    // Jika aktif, run tidak dimulai otomatis. Pemain menekan "Mulai" di menu utama.
    [SerializeField] private bool showMainMenu = true;
    // Panel OnGUI lama (RunStatusPanel) disembunyikan karena sudah digantikan HUD dan layar hasil.
    [SerializeField] private bool hideLegacyRunPanel = true;
    // CombatDebugPanel (OnGUI) menutupi panel kiri, jadi hanya tampil saat AI Debug Mode (F1) aktif.
    [SerializeField] private bool combatDebugFollowsF1 = true;
    // Jeda sebelum layar menang/kalah muncul, supaya momen terakhir pertempuran terlihat.
    [SerializeField] private float resultDelay = 1.2f;
    // Di menu utama kamera pindah ke close-up MC di Safezone (MenuCameraShowcase di kamera utama).
    [SerializeField] private bool menuCameraShowcase = true;
    // Health bar di atas kepala tiap musuh selama pertempuran.
    [SerializeField] private bool enemyHealthBars = true;
    // Crosshair auto-target dan lock-on di atas musuh yang sedang dibidik MC.
    [SerializeField] private bool lockOnReticle = true;
    // Mode Dungeon: penanda arah portal Goal setelah ronde bersih. Mati = pemain mencari portal sendiri
    // (kartu "Tahan E" di dekat portal tetap muncul).
    [SerializeField] private bool showGoalIndicator = true;
    // Penanda arah ke grup musuh terdekat setelah beberapa detik tanpa pertempuran, plus titik merah di atas
    // musuh terakhir (EnemyGroupWaypoint).
    [SerializeField] private bool showEnemyWaypoint = true;
    [SerializeField] private string playerActionMap = "Player";

    [Header("Tutorial")]
    // Petunjuk singkat yang muncul sekali di momen pertama (Safezone, pertempuran, dst.).
    [SerializeField] private bool contextualHints = true;
    // Jika aktif, petunjuk yang sudah dilihat diingat antar sesi (PlayerPrefs). Matikan untuk demo.
    [SerializeField] private bool rememberHintsAcrossSessions = false;

    [Header("Text")]
    [SerializeField] private string gameTitle = "MATH GATE";
    [SerializeField] private string gameSubtitle = "Pilih gate. Hitung risikonya. Bertahan sampai ronde terakhir.";
    [SerializeField] private string creditLine = "Game Cerdas - Midterm Kelompok 12";

    private MainMenuScreen mainMenu;
    private EnemyHealthBars healthBars;
    private LockOnReticle reticle;
    private DamageFeedback damageFeedback;
    private RoundAnnouncement announcement;
    private MenuCameraShowcase showcase;
    private HudPanel hud;
    private EnemyPreviewPanel enemyPreview;
    private GateInfoModal gateModal;
    private HintToast hints;
    private VaultRewardCard rewardCard;
    // Stat MC saat pintu vault terbuka. Kartu hadiah memakai ini sebagai nilai "sebelum", karena hadiah sudah
    // masuk ke stat saat event Looted dikirim.
    private StatSnapshot vaultBaseline;
    private bool hasVaultBaseline;
    private PauseScreen pause;
    private TutorialScreen tutorial;
    private SettingsScreen settings;
    private ModeSelectScreen modeSelect;
    private GoalIndicator goalIndicator;
    private EnemyGroupWaypoint enemyWaypoint;
    private ZoneIndicator zoneIndicator;
    private BossHealthBar bossBar;
    private Minimap minimap;
    private ResultScreen result;

    private InputActionMap playerMap;
    private bool gameplayInputAllowed = true;
    private float timeScaleBeforePause = 1f;
    private Coroutine pendingResult;
    private CombatDebugPanel combatDebugPanel;
    private bool started;

    public static GameUI Current { get; private set; }

    public RunManager Run => runManager;
    public HudPanel Hud => hud;
    public bool IsAnnouncing => announcement != null && announcement.IsPlaying;
    public GateSelectionRoom GateRoom => gateRoom;
    public BattleManager Battle => battle;
    public EnemySpawner Spawner => spawner;
    public ThreatEstimator Threat => threatEstimator;
    public PlayerStats Stats => playerStats;
    public PlayerHealth Health => playerHealth;

    public string GameTitle => gameTitle;
    public string GameSubtitle => gameSubtitle;
    public string CreditLine => creditLine;

    public bool IsMainMenuOpen => mainMenu != null && mainMenu.IsVisible;
    public bool IsPaused { get; private set; }
    public bool IsTutorialOpen => tutorial != null && tutorial.IsVisible;
    public bool IsSettingsOpen => settings != null && settings.IsVisible;

    public bool IsModeSelectOpen => modeSelect != null && modeSelect.IsVisible;
    public bool IsResultOpen => result != null && result.IsVisible;

    public RunState State => runManager != null ? runManager.State : RunState.Idle;

    // ---------- Bootstrap otomatis ----------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        EnsureExists();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureExists();
    }

    private static void EnsureExists()
    {
        if (FindAnyObjectByType<GameUI>(FindObjectsInactive.Include) != null)
            return;

        if (FindAnyObjectByType<RunManager>() == null)
            return;

        new GameObject("GameUI").AddComponent<GameUI>();
    }

    // ---------- Lifecycle ----------

    private void Awake()
    {
        Current = this;

        ResolveReferences();

        // Harus sebelum RunManager.Start supaya run tidak langsung dimulai di belakang menu.
        if (showMainMenu && runManager != null)
            runManager.StartOnPlay = false;

        if (hideLegacyRunPanel)
        {
            RunStatusPanel legacy = FindAnyObjectByType<RunStatusPanel>();

            if (legacy != null)
                legacy.enabled = false;
        }

        if (combatDebugFollowsF1)
            combatDebugPanel = FindAnyObjectByType<CombatDebugPanel>();

        playerMap = InputSystem.actions != null ? InputSystem.actions.FindActionMap(playerActionMap) : null;

        EnsureEventSystem();
        BuildCanvas();

        if (menuCameraShowcase && showMainMenu)
            SetupShowcase();
    }

    private void OnEnable()
    {
        if (runManager != null)
        {
            runManager.StateChanged += HandleRunStateChanged;
            runManager.RoundStarted += HandleRoundStarted;
            runManager.RoundCleared += HandleRoundCleared;
        }

        if (gateRoom != null)
        {
            gateRoom.PortalFocused += HandlePortalFocused;
            gateRoom.PortalUnfocused += HandlePortalUnfocused;
            gateRoom.SelectionOpened += HandleSelectionOpened;
            gateRoom.GateChosen += HandleGateChosen;
        }

        if (playerStats != null)
            playerStats.StatsChanged += HandleStatsChanged;

        DungeonVault.Changed += HandleVaultChanged;
    }

    private void OnDisable()
    {
        if (runManager != null)
        {
            runManager.StateChanged -= HandleRunStateChanged;
            runManager.RoundStarted -= HandleRoundStarted;
            runManager.RoundCleared -= HandleRoundCleared;
        }

        if (gateRoom != null)
        {
            gateRoom.PortalFocused -= HandlePortalFocused;
            gateRoom.PortalUnfocused -= HandlePortalUnfocused;
            gateRoom.SelectionOpened -= HandleSelectionOpened;
            gateRoom.GateChosen -= HandleGateChosen;
        }

        if (playerStats != null)
            playerStats.StatsChanged -= HandleStatsChanged;

        DungeonVault.Changed -= HandleVaultChanged;

        // Jangan tinggalkan game dalam keadaan beku atau tanpa input.
        if (IsPaused)
        {
            Time.timeScale = timeScaleBeforePause;
            AudioListener.pause = false;
            IsPaused = false;
        }

        if (playerMap != null && !playerMap.enabled)
            playerMap.Enable();
    }

    private void OnDestroy()
    {
        if (Current == this)
            Current = null;
    }

    private void Start()
    {
        started = true;

        if (showMainMenu && runManager != null)
        {
            // Pengaman jika run sudah terlanjur dimulai sebelum GameUI sempat mematikan StartOnPlay.
            if (runManager.State != RunState.Idle)
                runManager.StopRun();

            ShowMainMenu();
        }
        else
        {
            RefreshPanels();
        }

        ApplyInputGate(true);
    }

    private void Update()
    {
        if (!started)
            return;

        if (!ControllerBindings.BlocksMenuInput && !KeyboardBindings.BlocksMenuInput)
        {
            if (CancelPressed())
                HandleCancel();
            else if (BackPressed())
                HandleBack();
        }

        ApplyInputGate(false);

        // MC sudah berdiri di gate saat kartu belum boleh tampil: buka sekarang jika gate itu masih aktif.
        if (deferredPortal != null && gateRoom != null)
        {
            if (gateRoom.ActivePortal != deferredPortal)
                deferredPortal = null;
            else if (State == RunState.Preparing && !IsPaused && !IsMainMenuOpen && !IsAnnouncing)
                HandlePortalFocused(deferredPortal);
        }

        if (combatDebugPanel != null && combatDebugPanel.enabled != AIDebugSettings.Enabled)
            combatDebugPanel.enabled = AIDebugSettings.Enabled;
    }

    private static bool CancelPressed()
    {
        // Tombol Jeda (default Esc dan Menu) bisa diubah di Pengaturan > Keyboard dan Pengaturan > Kontroler.
        InputAction pauseAction = ControllerBindings.PauseAction;
        return pauseAction != null && pauseAction.WasPressedThisFrame();
    }

    // Kembali (default B): hanya di menu. Menutup layar teratas, atau melanjutkan game dari menu jeda.
    // Saat bermain, di menu utama, dan di layar hasil tidak melakukan apa-apa.
    private static bool BackPressed()
    {
        InputAction backAction = ControllerBindings.BackAction;
        return backAction != null && backAction.WasPressedThisFrame();
    }

    private void HandleBack()
    {
        if (IsModeSelectOpen)
            CloseModeSelect();
        else if (IsSettingsOpen)
            CloseSettings();
        else if (IsTutorialOpen)
            CloseTutorial();
        else if (IsPaused)
            Resume();
    }

    private void HandleCancel()
    {
        if (IsModeSelectOpen)
        {
            CloseModeSelect();
            return;
        }

        if (IsSettingsOpen)
        {
            CloseSettings();
            return;
        }

        if (IsTutorialOpen)
        {
            CloseTutorial();
            return;
        }

        if (IsMainMenuOpen || IsResultOpen)
            return;

        // Esc menutup peta penuh dulu sebelum membuka menu jeda.
        if (minimap != null && minimap.IsExpanded)
        {
            minimap.SetExpanded(false);
            return;
        }

        if (IsPaused)
        {
            Resume();
            return;
        }

        if (CanPause())
            Pause();
    }

    private bool CanPause()
    {
        RunState state = State;
        return state == RunState.Preparing || state == RunState.Battle || state == RunState.RoundCleared;
    }

    // ---------- Aksi dari tombol ----------

    // Tombol MULAI: pilih mode dulu.
    public void OpenModeSelect()
    {
        modeSelect.Show();
    }

    public void CloseModeSelect()
    {
        modeSelect.Hide();

        if (IsMainMenuOpen)
            mainMenu.FocusFirst();
    }

    // Satu-satunya cara memulai run (menu Mulai Run, Retry, Main lagi).
    public void StartGame()
    {
        if (showcase != null)
            showcase.End();

        modeSelect.Hide();
        mainMenu.Hide();
        result.Hide();
        CancelPendingResult();
        announcement.Stop();
        rewardCard.Stop();

        if (runManager != null)
            runManager.StartRun();

        RefreshPanels();
    }

    public void Pause()
    {
        if (IsPaused)
            return;

        IsPaused = true;
        timeScaleBeforePause = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        AudioListener.pause = true;

        gateModal.Hide();
        pause.Show();
    }

    public void Resume()
    {
        if (!IsPaused)
            return;

        IsPaused = false;
        Time.timeScale = timeScaleBeforePause;
        AudioListener.pause = false;

        pause.Hide();
        tutorial.Hide();
        settings.Hide();

        // Jika MC masih berdiri di depan gate, kartunya dibuka lagi.
        if (gateRoom != null && gateRoom.ActivePortal != null)
            HandlePortalFocused(gateRoom.ActivePortal);
    }

    public void RestartRun()
    {
        Resume();
        StartGame();
    }

    public void BackToMainMenu()
    {
        Resume();
        CancelPendingResult();
        announcement.Stop();
        rewardCard.Stop();

        if (runManager != null)
            runManager.StopRun();

        result.Hide();
        gateModal.Hide();
        hints.Hide();
        ShowMainMenu();
        RefreshPanels();
    }

    // MC dipindah ke Safezone lalu kamera beralih ke mode showcase.
    private void ShowMainMenu()
    {
        if (gateRoom != null)
            gateRoom.TeleportToSafezone();

        mainMenu.Show();

        if (showcase != null && playerMotor != null)
            showcase.Begin(playerMotor.transform, playerMotor);
    }

    private void SetupShowcase()
    {
        TopDownCameraFollow follow = FindAnyObjectByType<TopDownCameraFollow>();
        Camera cam = follow != null ? follow.GetComponent<Camera>() : Camera.main;

        if (cam == null)
            return;

        showcase = cam.GetComponent<MenuCameraShowcase>();

        if (showcase == null)
            showcase = cam.gameObject.AddComponent<MenuCameraShowcase>();
    }

    public void OpenTutorial()
    {
        tutorial.Open(0);
    }

    public void CloseTutorial()
    {
        tutorial.Hide();

        // Kembalikan fokus keyboard ke layar di bawahnya.
        if (IsPaused)
            pause.FocusFirst();
        else if (IsMainMenuOpen)
            mainMenu.FocusFirst();
    }

    public void OpenSettings()
    {
        settings.Show();
    }

    public void CloseSettings()
    {
        settings.Hide();

        // Kembalikan fokus keyboard ke layar di bawahnya.
        if (IsPaused)
            pause.FocusFirst();
        else if (IsMainMenuOpen)
            mainMenu.FocusFirst();
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------- Event game ----------

    private void HandleRunStateChanged(RunState state)
    {
        if (state != RunState.Preparing)
            gateModal.Hide();

        if (state == RunState.Victory || state == RunState.Defeat)
        {
            CancelPendingResult();
            pendingResult = StartCoroutine(ShowResultAfterDelay(state));
        }

        if (state == RunState.Preparing)
        {
            enemyPreview.Refresh();
            // Safezone run utama hanya dikunjungi di awal run dan tepat sebelum boss floor (gate buff).
            if (runManager == null || runManager.BuffGateOffered)
                ShowHint("safezone", () => "Pilih <b>satu dari tiga gate buff</b>. Gate buff hanya dibuka di awal run dan tepat sebelum boss floor. " +
                                           "Dekati gate untuk membaca efeknya, <b>tahan " + ControlHints.Glyph(PadAction.Interact) + "</b> untuk memilih.");
        }
        else if (state == RunState.Battle)
        {
            ShowHint("battle", () => "<b>" + ControlHints.Move + "</b> bergerak  |  <b>Tahan " + ControlHints.Glyph(PadAction.Attack) +
                               "</b> menembak  |  <b>" + ControlHints.Glyph(PadAction.CycleTarget) + "</b> ganti target  |  <b>" +
                               ControlHints.Glyph(PadAction.AuraBurst) + "</b> Aura Burst");
        }
        else if (state == RunState.RoundCleared)
        {
            if (runManager != null && runManager.OpenPortal != null && runManager.CurrentStage == StageType.BossArena)
                ShowHint("cleared_boss", () => "Boss kalah! Portal keluar muncul di tengah arena. Berdiri di portal lalu <b>tahan " +
                                              ControlHints.Glyph(PadAction.Interact) + "</b> untuk kembali ke Safezone.");
            else if (runManager != null && runManager.Mode == GameMode.Dungeon)
                ShowHint("cleared_dungeon", () => "Floor bersih! Portal Goal terbuka. Berdiri di portal lalu <b>tahan " +
                                                 ControlHints.Glyph(PadAction.Interact) + "</b> untuk " +
                                                 (runManager.GoalLeadsToSafezone ? "kembali ke Safezone." : "langsung turun ke floor berikutnya."));
            else
                ShowHint("cleared", () => "Ronde bersih! HP pulih sebagian, lalu kamu kembali ke Safezone untuk memilih gate berikutnya.");
        }

        RefreshPanels();
    }

    // Pengumuman megah saat ronde bersih. Overlay lain disembunyikan selama pengumuman.
    private void HandleRoundCleared(int round)
    {
        if (runManager == null)
            return;

        bool final = runManager.IsFinalRound;

        // Getaran perayaan: 3 detik sangat kuat saat menang di ronde terakhir, 2 detik di ronde sebelumnya.
        GamepadRumble.RoundCleared(final);
        float battleTime = battle != null ? Time.time - battle.BattleStartTime : 0f;
        string hp = playerHealth != null
            ? "HP tersisa " + Mathf.CeilToInt(playerHealth.CurrentHealth) + " / " + Mathf.CeilToInt(playerHealth.MaxHealth)
            : string.Empty;

        string kicker = final ? "SEMUA RONDE SELESAI" : runManager.RoundLabel(round).ToUpperInvariant().Replace("/", " / ");
        bool bossFloor = runManager.CurrentStage == StageType.BossArena;
        string title = final ? "KEMENANGAN!" : bossFloor ? "BOSS KALAH!" : runManager.IsEndless ? "FLOOR BERSIH!" : "RONDE BERSIH!";
        string subtitle = (bossFloor ? "Boss dikalahkan dalam <b>" : "Musuh dikalahkan dalam <b>") + UIKit.FormatTime(battleTime) + "</b>" +
                          (hp.Length > 0 ? "   |   " + hp : string.Empty) +
                          (final ? string.Empty
                              : runManager.OpenPortal != null ? (bossFloor ? "   |   portal keluar terbuka" : "   |   portal Goal terbuka")
                              : "   |   kembali ke Safezone...");

        gateModal.Hide();
        hints.Hide();
        announcement.Play(kicker, title, subtitle, final ? UIKit.Accent : new Color(0.45f, 0.9f, 0.55f), final ? 3.4f : 2.8f);
        RefreshPanels();
    }

    private void HandleRoundStarted(int round)
    {
        hud.FlashRound(round, runManager != null ? runManager.TotalRounds : 0, runManager != null ? runManager.CurrentWave : null);
    }

    // Gate yang difokus saat kartunya belum boleh tampil (mis. pengumuman ronde masih jalan). Dibuka di Update begitu boleh.
    private GatePortal deferredPortal;

    private void HandlePortalFocused(GatePortal portal)
    {
        deferredPortal = null;

        if (portal == null || !portal.IsOpen)
            return;

        if (State != RunState.Preparing || IsPaused || IsMainMenuOpen || IsAnnouncing)
        {
            deferredPortal = portal;
            return;
        }

        gateModal.Open(portal.Gate);
        enemyPreview.SetCompareGate(portal.Gate);

        ShowHint("gate", () => "<color=" + UIKit.BuffHex + ">Hijau</color> = buff, <color=" + UIKit.TradeOffHex +
                         ">merah</color> = trade-off. Perhatikan perubahan <b>Ancaman</b> di panel kiri.");
    }

    private void HandlePortalUnfocused(GatePortal portal)
    {
        if (deferredPortal == portal)
            deferredPortal = null;

        gateModal.Hide();
        enemyPreview.SetCompareGate(null);
    }

    private void HandleSelectionOpened()
    {
        enemyPreview.SetCompareGate(null);
        enemyPreview.Refresh();
    }

    private void HandleGateChosen(MathGateData gate)
    {
        gateModal.Hide();
        enemyPreview.SetCompareGate(null);
        hud.RefreshBuild();
    }

    // Langkah vault Mode Dungeon. Langkah kecil memakai toast kecil di HUD, pintu terkunci memakai kartu kontekstual
    // di HUD (selama MC dekat pintu, jadi event DoorLocked tidak perlu ditampilkan lagi), dan hadiah chest memakai
    // kartu hadiah yang meluncur ke baris Vault.
    private void HandleVaultChanged(DungeonVault vault, VaultEvent vaultEvent)
    {
        if (hud == null)
            return;

        switch (vaultEvent)
        {
            case VaultEvent.KeyFound:
                hud.ShowVaultToast("Kunci vault!", "Cari pintu vault yang terkunci");
                break;
            case VaultEvent.DoorOpened:
                hasVaultBaseline = playerStats != null;

                if (hasVaultBaseline)
                    vaultBaseline = playerStats.GetSnapshot();

                hud.ShowVaultToast("Vault terbuka!", "Buka chest di dalamnya");
                break;
            case VaultEvent.Looted:
                rewardCard.Play(vault, hasVaultBaseline, vaultBaseline);
                hasVaultBaseline = false;
                break;
        }
    }

    private void HandleStatsChanged()
    {
        enemyPreview.Refresh();
        hud.RefreshBuild();
    }

    private IEnumerator ShowResultAfterDelay(RunState ending)
    {
        yield return new WaitForSecondsRealtime(resultDelay);

        // Tunggu pengumuman "KEMENANGAN!" selesai dulu.
        while (IsAnnouncing)
            yield return null;

        pendingResult = null;
        gateModal.Hide();
        hints.Hide();
        result.ShowResult(ending);
        RefreshPanels();
    }

    private void CancelPendingResult()
    {
        if (pendingResult != null)
        {
            StopCoroutine(pendingResult);
            pendingResult = null;
        }
    }

    // Pesan berupa fungsi supaya petunjuk tombol di dalamnya ikut berganti saat skema kontrol berubah.
    private void ShowHint(string key, System.Func<string> message)
    {
        if (!contextualHints || IsMainMenuOpen || IsAnnouncing)
            return;

        hints.ShowOnce(key, message, rememberHintsAcrossSessions);
    }

    // ---------- Visibilitas & input ----------

    private void RefreshPanels()
    {
        RunState state = State;
        bool inGame = !IsMainMenuOpen && state != RunState.Idle;
        bool ended = state == RunState.Victory || state == RunState.Defeat;

        bool announcing = IsAnnouncing;

        hud.SetVisible(inGame && !IsResultOpen && !announcing);
        bool combat = inGame && !announcing &&
                      (state == RunState.Battle || state == RunState.RoundCleared || state == RunState.Defeat);
        healthBars.SetVisible(enemyHealthBars && combat);
        reticle.SetVisible(lockOnReticle && combat);
        damageFeedback.SetVisible(combat);
        enemyPreview.SetVisible(inGame && state == RunState.Preparing);
        goalIndicator.ShowMarker = showGoalIndicator;
        // Portal Goal dungeon atau portal keluar boss arena setelah floor bersih, atau kartu "Tahan E" portal Lanjut di Safezone.
        bool goalPortal = state == RunState.RoundCleared && runManager != null && runManager.OpenPortal != null;
        bool continuePortal = state == RunState.Preparing && gateRoom != null && gateRoom.ContinuePortal != null;
        goalIndicator.SetVisible(inGame && !announcing && (goalPortal || continuePortal));
        // Waypoint grup musuh hanya untuk Exterminate. Objective lain punya penanda sendiri.
        // Dibaca dari RunManager, karena state Battle diumumkan sebelum ObjectiveRunner membuat objective-nya.
        bool exterminate = runManager == null || runManager.CurrentObjective == ObjectiveType.Exterminate;
        enemyWaypoint.SetVisible(showEnemyWaypoint && inGame && !announcing && state == RunState.Battle && exterminate);
        // Penanda zona selalu tampil selama ronde Hold Zone.
        bool holdZone = runManager != null && runManager.CurrentObjective == ObjectiveType.HoldZone;
        zoneIndicator.SetVisible(inGame && !announcing && state == RunState.Battle && holdZone);
        // Health bar boss hanya di boss floor. Isinya tampil sendiri selama ada boss hidup.
        bool bossFloor = runManager != null && runManager.CurrentFloorType != FloorType.Normal;
        bossBar.SetVisible(combat && bossFloor && !IsResultOpen);
        // Minimap hanya selama MC berada di dungeon. Di arena (boss floor) disembunyikan.
        minimap.SetVisible(combat && runManager != null && runManager.Mode == GameMode.Dungeon);

        if (!inGame || ended)
            gateModal.Hide();
    }

    private void ApplyInputGate(bool force)
    {
        if (playerMap == null)
            return;

        bool allowed = !IsMainMenuOpen && !IsPaused && !IsTutorialOpen && !IsSettingsOpen && !IsResultOpen && !IsModeSelectOpen;

        // Skrip gameplay meng-Enable action-nya sendiri di OnEnable, jadi saat input harus mati
        // map dicek ulang setiap frame.
        if (!allowed && playerMap.enabled)
            playerMap.Disable();
        else if (allowed && (force || !gameplayInputAllowed))
            playerMap.Enable();

        gameplayInputAllowed = allowed;
    }

    // ---------- Build ----------

    private void ResolveReferences()
    {
        if (runManager == null) runManager = FindAnyObjectByType<RunManager>();
        if (gateRoom == null) gateRoom = FindAnyObjectByType<GateSelectionRoom>();
        if (battle == null) battle = FindAnyObjectByType<BattleManager>();
        if (spawner == null) spawner = FindAnyObjectByType<EnemySpawner>();
        if (threatEstimator == null) threatEstimator = FindAnyObjectByType<ThreatEstimator>();
        if (playerStats == null) playerStats = FindAnyObjectByType<PlayerStats>();
        if (playerHealth == null) playerHealth = FindAnyObjectByType<PlayerHealth>();
        if (playerMotor == null) playerMotor = FindAnyObjectByType<PlayerMotor>();

        if (runManager == null)
            Debug.LogWarning("GameUI: RunManager tidak ditemukan. Menu utama dan HUD ronde tidak akan berfungsi.", this);
    }

    private static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null)
            return;

        GameObject go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        go.transform.SetParent(null);
    }

    private void BuildCanvas()
    {
        gameObject.layer = 5;

        Canvas canvas = GetComponent<Canvas>();

        if (canvas == null)
            canvas = gameObject.AddComponent<Canvas>();

        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = GetComponent<CanvasScaler>();

        if (scaler == null)
            scaler = gameObject.AddComponent<CanvasScaler>();

        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        if (GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();

        // Urutan = urutan gambar (yang belakang digambar di atas).
        healthBars = CreateScreen<EnemyHealthBars>("EnemyHealthBars", false);
        reticle = CreateScreen<LockOnReticle>("LockOnReticle", false);
        damageFeedback = CreateScreen<DamageFeedback>("DamageFeedback", false);
        goalIndicator = CreateScreen<GoalIndicator>("GoalIndicator", false);
        enemyWaypoint = CreateScreen<EnemyGroupWaypoint>("EnemyGroupWaypoint", false);
        zoneIndicator = CreateScreen<ZoneIndicator>("ZoneIndicator", false);
        hud = CreateScreen<HudPanel>("HUD", false);
        minimap = CreateScreen<Minimap>("Minimap", false);
        bossBar = CreateScreen<BossHealthBar>("BossHealthBar", false);
        enemyPreview = CreateScreen<EnemyPreviewPanel>("EnemyPreview", false);
        gateModal = CreateScreen<GateInfoModal>("GateInfoModal", false);
        hints = CreateScreen<HintToast>("HintToast", false);
        rewardCard = CreateScreen<VaultRewardCard>("VaultRewardCard", false);
        announcement = CreateScreen<RoundAnnouncement>("RoundAnnouncement", false);
        announcement.Finished += RefreshPanels;
        result = CreateScreen<ResultScreen>("ResultScreen", true);
        pause = CreateScreen<PauseScreen>("PauseMenu", true);
        mainMenu = CreateScreen<MainMenuScreen>("MainMenu", true);
        tutorial = CreateScreen<TutorialScreen>("Tutorial", true);
        settings = CreateScreen<SettingsScreen>("Settings", true);
        modeSelect = CreateScreen<ModeSelectScreen>("ModeSelect", true);
    }

    private T CreateScreen<T>(string screenName, bool interactive) where T : UIScreen
    {
        RectTransform screenRect = UIKit.CreateRect(screenName, transform);
        UIKit.Stretch(screenRect);

        T screen = screenRect.gameObject.AddComponent<T>();
        screen.Initialize(this, interactive);
        return screen;
    }
}
