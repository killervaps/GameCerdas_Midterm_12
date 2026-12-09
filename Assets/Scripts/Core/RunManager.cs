using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum RunState
{
    Idle,
    // Di Safezone, memilih gate untuk ronde berikutnya.
    Preparing,
    Battle,
    // Ronde bersih, jeda sebelum kembali ke Safezone.
    RoundCleared,
    Victory,
    Defeat
}

// Panjang run. Classic3 = ronde buatan tangan (Rounds), Endless = wave tanpa akhir dari WaveGenerator.
public enum RunLength
{
    Classic3,
    Endless
}

// Medan pertempuran tiap ronde. Arena = salah satu dari 4 arena buatan tangan, Dungeon = dungeon BSP (Praktikum 10).
// Run utama mengisinya otomatis dari jenis stage floor (StageType), bukan dari menu.
public enum GameMode
{
    Arena,
    Dungeon
}

// Jenis stage satu floor di run utama. Floor biasa di dungeon, boss floor di salah satu arena.
public enum StageType
{
    Dungeon,
    BossArena
}

public enum HealRule
{
    None,
    Partial,
    Full
}

// Alur satu run.
// Safezone (pilih gate) -> teleport ke medan floor -> spawn wave -> pertempuran -> floor bersih -> kembali ke Safezone.
// Run utama hanya satu mode: floor biasa di dungeon, boss floor di arena (GameMode diisi dari StageType floor).
// Arena dan komposisi musuh tiap ronde dibuat PCG dari seed run saat masuk Safezone, posisi musuh saat ronde mulai.
// Menang jika ronde terakhir bersih, kalah jika HP MC habis. Build menumpuk sepanjang run dan di-reset saat run baru.
public class RunManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GateSelectionRoom gateRoom;
    [SerializeField] private EnemySpawner spawner;
    [SerializeField] private BattleManager battle;
    [SerializeField] private PlayerHealth playerHealth;

    [Header("Arena")]
    // Opsional. Jika diisi, arena dipilih acak ber-seed tiap ronde (arena ronde sebelumnya peluangnya dikurangi).
    // Kosong = selalu memakai titik masuk yang sudah diatur di GateSelectionRoom.
    [SerializeField] private ArenaSelector arenaSelector;

    [Header("Mode Dungeon (Praktikum 10)")]
    // Kosong = dicari otomatis. Tanpa DungeonGenerator di scene, Mode Dungeon tidak bisa dipilih.
    [SerializeField] private DungeonGenerator dungeon;
    // Arena buatan tangan dinonaktifkan selama Mode Dungeon dan dinyalakan lagi saat kembali ke Mode Arena atau menu.
    [SerializeField] private bool hideArenasInDungeon = true;
    // Dungeon jauh lebih luas dari arena, jadi jumlah musuh, budget, dan batas Max per role dikali nilai ini.
    [SerializeField, Min(1f)] private float dungeonEnemyMultiplier = 2f;

    [Header("Run")]
    // Struktur run utama: floor, boss floor, gate buff. Kosong = struktur bawaan 11 floor
    // (boss 4, 8, final 11). Asset dibuat lewat MathGate > Run > Create Run Structure.
    [SerializeField] private RunStructure runStructure;
    // Cadangan demo: run Klasik 3 ronde lama di satu mode medan. Mati = run utama.
    [SerializeField] private bool debugClassicRun;
    [SerializeField] private GameMode debugClassicMode = GameMode.Dungeon;
    // Run utama: profil musuh tiap floor.
    [SerializeField] private WaveGenerator endlessWaves = new WaveGenerator();

    [Header("Support (Klasik)")]
    // Classic3: Support disisipkan ke profil ronde mulai ronde ini, minimal satu di ronde pertamanya.
    // Profil yang sudah punya entri Support dipakai apa adanya. Endless diatur di WaveGenerator.
    [SerializeField, Min(1)] private int supportFromRound = 2;
    [SerializeField, Min(0)] private int supportMaxPerRound = 1;
    [SerializeField, Min(0)] private int supportWeight = 1;

    [Header("Rounds (PCG)")]
    // Classic3: satu profil per ronde, urut dari ronde 1. Jumlah profil = jumlah ronde.
    [SerializeField] private EnemyRoundProfile[] rounds = EnemyRoundProfile.Defaults();
    // Challenge 4: biaya tiap role untuk Difficulty Budget. Hanya dipakai profil ronde yang Difficulty Budget-nya > 0.
    [SerializeField] private RoleCost[] roleCosts = RoleCost.Defaults();

    [Header("Objective (PCG)")]
    // Bobot dasar undian objective tiap ronde. Ronde 1 selalu Exterminate, boss floor selalu Boss. Survival dan Hold Zone
    // hanya dipilih di Mode Dungeon. Jika tidak ada calon tersisa, ronde memakai Exterminate.
    [SerializeField, Min(0f)] private float exterminateWeight = 2f;
    [SerializeField, Min(0f)] private float survivalWeight = 1f;
    [SerializeField, Min(0f)] private float holdZoneWeight = 1f;
    // Pengali bobot objective yang sama dengan ronde sebelumnya. 0 = tidak pernah berulang.
    [SerializeField, Range(0f, 1f)] private float objectiveRepeatMultiplier = 0.35f;
    // Objective yang sudah muncul sebanyak ini berturut-turut tidak dipilih lagi ronde berikutnya.
    [SerializeField, Min(1)] private int objectiveMaxStreak = 2;
    // Tambahan bobot per ronde objective itu tidak muncul (maks 4 ronde), supaya yang lama absen lebih mungkin kembali.
    [SerializeField, Min(0f)] private float objectiveFreshnessBonus = 0.35f;

    [Header("Between Rounds")]
    // TODO(desain): aturan heal antar ronde belum diputuskan. Sementara pulih 30% MaxHP.
    [SerializeField] private HealRule healRule = HealRule.Partial;
    [SerializeField, Range(0f, 1f)] private float partialHealRatio = 0.3f;
    // Jeda setelah ronde bersih sebelum MC dikembalikan ke Safezone.
    [SerializeField] private float returnDelay = 2f;

    [Header("Flow")]
    [SerializeField] private bool startOnPlay = true;

    [Header("Debug")]
    [SerializeField] private bool logEvents = true;
    // Auto finish floor: setiap floor selesai sendiri setelah jeda ini, lalu MC langsung kembali ke Safezone tanpa
    // berjalan ke portal. Gate tetap dipilih manual. Bisa juga dinyalakan saat Play lewat Shift+F9 (debug F1).
    [SerializeField] private bool debugAutoFinish;
    [SerializeField, Min(0f)] private float debugAutoFinishDelay = 1f;

    private RunStructure defaultStructure;
    private float stateEnteredTime;
    private Coroutine pendingReturn;
    private WaveData currentWave;
    private WaveData emptyWave;
    private Arena dungeonArena;
    private DungeonGoalPortal openPortal;
    // Portal keluar boss floor di tengah arena, dibuat saat boss kalah dan dihapus saat kembali ke Safezone.
    private DungeonGoalPortal arenaPortal;
    // Objective tiap ronde di run ini, indeks 0 = ronde 1.
    private readonly List<ObjectiveType> objectiveHistory = new List<ObjectiveType>();
    private readonly List<ObjectiveType> objectiveCandidates = new List<ObjectiveType>();
    private readonly List<float> objectiveCandidateWeights = new List<float>();

    public RunState State { get; private set; } = RunState.Idle;

    // Objective ronde saat ini hasil PCG. Saat Preparing, ini objective ronde yang akan dihadapi.
    public ObjectiveType CurrentObjective { get; private set; } = ObjectiveType.Exterminate;

    // Alasan pemilihan objective ronde ini, untuk panel debug PCG.
    public string ObjectiveReason { get; private set; } = string.Empty;

    // Dimulai dari 1.
    public int CurrentRound { get; private set; }

    public RunLength Length => debugClassicRun ? RunLength.Classic3 : RunLength.Endless;

    // Run utama berstruktur floor (RunStructure). False hanya untuk cadangan demo Debug Classic Run.
    // Nama lama dipertahankan supaya kode yang membedakan run utama dan Klasik tidak perlu diubah semua.
    public bool IsEndless => !debugClassicRun;

    public RunStructure Structure
    {
        get
        {
            if (runStructure != null)
                return runStructure;

            if (defaultStructure == null)
                defaultStructure = RunStructure.CreateDefault();

            return defaultStructure;
        }
    }

    // Jenis floor dan stage. Boss floor hanya ada di run utama.
    public FloorType FloorTypeOf(int floor)
    {
        return IsEndless ? Structure.TypeOf(floor) : FloorType.Normal;
    }

    public StageType StageOf(int floor)
    {
        return IsEndless ? Structure.StageOf(floor) : StageType.Dungeon;
    }

    public FloorType CurrentFloorType => FloorTypeOf(CurrentRound);

    public StageType CurrentStage => StageOf(CurrentRound);

    // Run utama: jumlah floor di RunStructure. Classic3: jumlah ronde.
    public int TotalRounds => IsEndless ? Structure.FloorCount : ClassicRounds;

    private int ClassicRounds => rounds != null ? rounds.Length : 0;

    // Floor ini yang terakhir. Bersih = menang dan seluruh skor aman.
    public bool IsFinalRound => CurrentRound >= TotalRounds;

    public WaveGenerator EndlessWaves => endlessWaves;

    // Floor ini boss floor (Boss atau Final Boss).
    public bool IsBossWave => FloorTypeOf(CurrentRound) != FloorType.Normal;

    // Safezone sebelum floor ini membuka gate buff 1 dari 3 (true) atau hanya portal Lanjut (false).
    public bool BuffGateOffered => !IsEndless || Structure.OffersBuffGateBefore(CurrentRound);

    // Setelah floor ini bersih, MC mampir ke Safezone (gate buff floor berikutnya).
    // False = portal Goal langsung membawa MC ke floor berikutnya.
    public bool GoalLeadsToSafezone => !IsEndless || VisitsSafezoneBefore(CurrentRound + 1);

    private bool VisitsSafezoneBefore(int floor)
    {
        return !IsEndless || floor <= 1 || Structure.OffersBuffGateBefore(floor);
    }

    // Boss floor yang sudah bersih di run ini.
    public int BossesDefeated { get; private set; }

    // Mis. "Floor 7/11" atau "Ronde 2/3".
    public string RoundLabel(int round)
    {
        return (IsEndless ? "Floor " : "Ronde ") + round + "/" + TotalRounds;
    }

    // Wave ronde saat ini hasil PCG. Saat Preparing, ini wave yang akan dihadapi setelah memilih gate.
    public WaveData CurrentWave => currentWave;

    public IReadOnlyList<RoleCost> RoleCosts => roleCosts;

    // Difficulty Budget ronde ini (0 = mati) dan total biaya musuh hasil PCG.
    public int CurrentBudget { get; private set; }

    public int CurrentBudgetSpent { get; private set; }

    public EnemyRoundProfile CurrentProfile =>
        IsEndless
            ? (CurrentRound >= 1 ? endlessWaves.ProfileFor(CurrentRound, IsBossWave) : null)
            : rounds != null && CurrentRound >= 1 && CurrentRound <= rounds.Length ? rounds[CurrentRound - 1] : null;

    // Medan floor saat ini. Run utama mengisinya dari StageType setiap floor disiapkan.
    public GameMode Mode { get; private set; } = GameMode.Dungeon;

    public bool DungeonAvailable => dungeon != null && dungeon.GetComponent<Arena>() != null;

    public DungeonGenerator Dungeon => dungeon;

    // Portal Goal yang sedang terbuka (Mode Dungeon, ronde bersih). Dipakai penanda arah di HUD.
    public DungeonGoalPortal OpenPortal => openPortal;

    // Arena ronde saat ini (di Mode Dungeon: dungeon ronde ini). Null jika tidak memakai ArenaSelector.
    public Arena CurrentArena => Mode == GameMode.Dungeon ? dungeonArena : arenaSelector != null ? arenaSelector.Current : null;

    // Dimatikan GameUI saat menu utama dipakai, supaya run baru dimulai dari tombol "Mulai".
    public bool StartOnPlay
    {
        get => startOnPlay;
        set => startOnPlay = value;
    }

    public float RunStartTime { get; private set; }

    public float RunEndTime { get; private set; }

    public bool IsEnded => State == RunState.Victory || State == RunState.Defeat;

    // Run sedang berjalan (Safezone, bertarung, atau floor bersih). Dipakai AuraScore untuk mengamankan skor saat keluar.
    public bool IsInProgress => State == RunState.Preparing || State == RunState.Battle || State == RunState.RoundCleared;

    public float RunDuration => (IsEnded ? RunEndTime : Time.time) - RunStartTime;

    public event Action<RunState> StateChanged;

    // Run baru dimulai, sebelum arena dan wave ronde 1 disiapkan (seed PCG sudah dibuat).
    public event Action RunStarted;

    // Arena dan komposisi ronde berikutnya selesai dibuat (masuk Safezone atau regenerate dari panel debug PCG).
    public event Action<int> RoundPrepared;

    public event Action<int> RoundStarted;

    public event Action<int> RoundCleared;

    public event Action RunWon;

    public event Action RunLost;

    // Run yang masih berjalan ditinggalkan pemain (kembali ke menu atau ulangi run). Dikirim sebelum state berubah,
    // jadi skor run itu masih bisa diamankan.
    public event Action RunQuit;

    private void Awake()
    {
        if (gateRoom == null || spawner == null || battle == null || playerHealth == null)
        {
            Debug.LogError("RunManager: isi Gate Room, Spawner, Battle, dan Player Health di Inspector.", this);
            enabled = false;
            return;
        }

        if (ClassicRounds == 0)
            Debug.LogError("RunManager: daftar Rounds masih kosong.", this);

        // Gate dipilih sekali per ronde, jadi batas gate sama dengan jumlah ronde. Run utama diatur ulang saat run mulai.
        gateRoom.UseExternalDriver(ClassicRounds);

        if (dungeon == null)
            dungeon = FindAnyObjectByType<DungeonGenerator>(FindObjectsInactive.Include);

        // Tanpa ObjectiveRunner, ronde tetap ditutup langsung dari BattleManager seperti sebelumnya. Runner dipasang
        // otomatis supaya scene lama tidak perlu disetup ulang.
        if (FindAnyObjectByType<ObjectiveRunner>(FindObjectsInactive.Include) == null)
            gameObject.AddComponent<ObjectiveRunner>();

        // Skor Aura dan rekor lokal, dipasang otomatis dengan alasan yang sama.
        if (FindAnyObjectByType<AuraScore>(FindObjectsInactive.Include) == null)
            gameObject.AddComponent<AuraScore>();
    }

    // Dipanggil menu utama sebelum StartRun. Mode Dungeon tanpa DungeonGenerator jatuh kembali ke Mode Arena.
    // Hanya untuk cadangan demo Debug Classic Run: medan semua ronde Klasik.
    public void SetMode(GameMode mode)
    {
        debugClassicMode = mode;
    }

    // Hanya untuk cadangan demo: Classic3 = Debug Classic Run, Endless = run utama.
    public void SetRunLength(RunLength length)
    {
        debugClassicRun = length == RunLength.Classic3;
    }

    // Medan floor dari jenis stage-nya. Floor biasa = dungeon, boss floor = arena. Medan yang tidak tersedia di scene
    // diganti medan lain supaya run tetap bisa dimainkan.
    private void ApplyStage()
    {
        GameMode wanted = CurrentStage == StageType.BossArena
            ? GameMode.Arena
            : debugClassicRun ? debugClassicMode : GameMode.Dungeon;

        if (wanted == GameMode.Dungeon && !DungeonAvailable)
        {
            Debug.LogWarning("RunManager: DungeonGenerator dengan komponen Arena tidak ada (MathGate > PCG > 4). Floor " + CurrentRound + " memakai arena.", this);
            wanted = GameMode.Arena;
        }

        if (wanted == GameMode.Arena && arenaSelector == null && DungeonAvailable)
        {
            Debug.LogWarning("RunManager: ArenaSelector kosong, boss floor " + CurrentRound + " memakai dungeon.", this);
            wanted = GameMode.Dungeon;
        }

        Mode = wanted;
        ApplyModeScene();
    }

    private void OnEnable()
    {
        if (gateRoom != null)
        {
            gateRoom.GateChosen += HandleGateChosen;
            gateRoom.ContinueChosen += HandleContinueChosen;
        }

        if (battle != null)
        {
            battle.AllEnemiesDead += HandleAllEnemiesDead;
            battle.PlayerDied += HandlePlayerDied;
        }
    }

    private void OnDisable()
    {
        if (gateRoom != null)
        {
            gateRoom.GateChosen -= HandleGateChosen;
            gateRoom.ContinueChosen -= HandleContinueChosen;
        }

        if (battle != null)
        {
            battle.AllEnemiesDead -= HandleAllEnemiesDead;
            battle.PlayerDied -= HandlePlayerDied;
        }
    }

    private void OnDestroy()
    {
        if (currentWave != null)
            Destroy(currentWave);

        if (emptyWave != null)
            Destroy(emptyWave);
    }

    private void Start()
    {
        if (startOnPlay)
            StartRun();
    }

    // Run baru dari ronde 1. Juga dipakai tombol retry.
    [ContextMenu("Start Run")]
    public void StartRun()
    {
        if (!Application.isPlaying)
            return;

        // Ulangi run di tengah jalan: run lama dianggap ditinggalkan, skornya diamankan dulu.
        if (IsInProgress)
        {
            Log("run ditinggalkan (ulangi run)");
            RunQuit?.Invoke();
        }

        CancelPendingReturn();

        battle.EndBattle();
        spawner.ClearWave();

        CurrentRound = 1;
        RunStartTime = Time.time;
        RunEndTime = 0f;
        objectiveHistory.Clear();

        // Run utama: gate buff dibatasi RunStructure (awal run dan sebelum boss floor), bukan batas jumlah gate.
        gateRoom.SetMaxGates(IsEndless ? int.MaxValue : ClassicRounds);
        BossesDefeated = 0;

        if (arenaSelector != null)
            arenaSelector.ResetHistory();

        PcgDirector.BeginNewRun();
        RunStarted?.Invoke();

        // Wave diberikan dulu supaya kartu gate bisa menghitung ancaman.
        PrepareRound();

        // Build kembali ke base dulu, baru HP dipulihkan supaya penuh terhadap MaxHP dasar.
        gateRoom.ResetRun();
        playerHealth.RestoreFull();

        Log("run baru, " + (IsEndless ? "run utama " + TotalRounds + " floor (boss di floor " + Structure.BossFloorList() + ")" : "Klasik " + ClassicRounds + " ronde") + ", floor 1 di " + Mode);

        SetState(RunState.Preparing);
    }

    // Menghentikan run tanpa hasil (kembali ke menu utama). Musuh dibersihkan dan state kembali Idle.
    public void StopRun()
    {
        if (!Application.isPlaying)
            return;

        if (IsInProgress)
        {
            Log("run ditinggalkan (kembali ke menu)");
            RunQuit?.Invoke();
        }

        CancelPendingReturn();

        battle.EndBattle();
        spawner.ClearWave();

        // MC yang kalah lalu kembali ke menu tidak boleh tetap dalam pose mati di Safezone.
        playerHealth.RestoreFull();

        // Menu utama menampilkan dunia seperti Mode Arena.
        ShowArenas(true);

        if (dungeon != null)
            dungeon.ClearDungeon();

        Log("run dihentikan");

        SetState(RunState.Idle);
    }

    private void HandleGateChosen(MathGateData gate)
    {
        if (State != RunState.Preparing)
            return;

        BeginRound();
    }

    // Portal Lanjut di Safezone (tanpa gate buff): MC sudah diteleport GateSelectionRoom ke medan floor berikutnya.
    private void HandleContinueChosen()
    {
        if (State != RunState.Preparing)
            return;

        BeginRound();
    }

    private void BeginRound()
    {
        SetState(RunState.Battle);

        Log("ronde " + CurrentRound + " mulai, " + (CurrentWave != null ? CurrentWave.Describe() : "-"));

        RoundStarted?.Invoke(CurrentRound);

        battle.AutoFinish = CurrentObjective == ObjectiveType.Exterminate;
        battle.BeginBattle(spawner.SpawnWave(WaveToSpawnAtStart(), CurrentRound));
    }

    // Survival dan Hold Zone memunculkan musuhnya sendiri (bertahap, atau di sekitar zona), jadi ronde dimulai tanpa
    // wave (item tetap dimunculkan). Exterminate memunculkan komposisi wave seperti biasa.
    private WaveData WaveToSpawnAtStart()
    {
        // Boss floor: komposisi wave muncul sebagai musuh tambahan, boss dimunculkan BossObjective.
        if (CurrentObjective == ObjectiveType.Exterminate || CurrentObjective == ObjectiveType.Boss)
            return CurrentWave;

        if (emptyWave == null)
            emptyWave = WaveData.CreateRuntime("Objective", System.Array.Empty<WaveEntry>());

        emptyWave.StatMultiplier = CurrentWave != null ? CurrentWave.StatMultiplier : 1f;
        return emptyWave;
    }

    // Jika ada ObjectiveRunner, ronde ditutup oleh runner saat objective selesai (Exterminate: semua musuh mati).
    private void HandleAllEnemiesDead()
    {
        if (ObjectiveRunner.Current != null)
            return;

        CompleteRound();
    }

    // Satu-satunya jalur penutupan ronde: ronde bersih, lalu menang, portal Goal terbuka, atau kembali ke Safezone.
    public void CompleteRound()
    {
        if (State != RunState.Battle)
            return;

        if (IsBossWave)
            BossesDefeated++;

        RoundCleared?.Invoke(CurrentRound);

        if (IsFinalRound)
        {
            RunEndTime = Time.time;
            Log("MENANG, " + TotalRounds + (IsEndless ? " floor" : " ronde") + " bersih dalam " + RunDuration.ToString("0.0") + " s");

            SetState(RunState.Victory);
            RunWon?.Invoke();
            return;
        }

        // Boss floor di arena: portal keluar muncul di tengah arena.
        if (CurrentStage == StageType.BossArena && Mode == GameMode.Arena && OpenArenaPortal())
        {
            Log("boss floor " + CurrentRound + " bersih, portal keluar terbuka di tengah arena");

            SetState(RunState.RoundCleared);

            openPortal = arenaPortal;
            openPortal.Entered += HandlePortalEntered;
            openPortal.Open();
            return;
        }

        // Mode Dungeon: portal Goal terbuka, MC berjalan ke sana lalu menahan E untuk kembali ke Safezone.
        if (Mode == GameMode.Dungeon && dungeon != null && dungeon.GoalPortal != null)
        {
            Log("ronde " + CurrentRound + " bersih, portal Goal terbuka");

            SetState(RunState.RoundCleared);

            openPortal = dungeon.GoalPortal;
            openPortal.Entered += HandlePortalEntered;
            openPortal.Open();
            return;
        }

        Log("ronde " + CurrentRound + " bersih, kembali ke Safezone dalam " + returnDelay.ToString("0.#") + " s");

        SetState(RunState.RoundCleared);
        pendingReturn = StartCoroutine(ReturnAfterDelay());
    }

    private void HandlePortalEntered(DungeonGoalPortal portal)
    {
        portal.Entered -= HandlePortalEntered;

        if (State != RunState.RoundCleared || portal != openPortal)
            return;

        Log("MC keluar lewat portal Goal");

        ReturnToSafezone();
    }

    private IEnumerator ReturnAfterDelay()
    {
        yield return new WaitForSeconds(returnDelay);

        pendingReturn = null;

        ReturnToSafezone();
    }

    private void ReturnToSafezone()
    {
        ClosePortal();
        ApplyHealBetweenRounds();

        CurrentRound++;
        spawner.ClearWave();
        PrepareRound();

        // Floor tanpa gate buff (floor biasa dan floor setelah boss): langsung ke medan floor berikutnya tanpa Safezone.
        if (!VisitsSafezoneBefore(CurrentRound))
        {
            gateRoom.EnterFloorDirect();
            Log("langsung ke " + RoundLabel(CurrentRound) + " tanpa Safezone");
            BeginRound();
            return;
        }

        gateRoom.ReturnToSafezone();
        SetState(RunState.Preparing);
    }

    // Bagian PCG yang dibuat di Safezone: arena, lalu komposisi musuh. Posisi musuh baru dibuat saat ronde mulai.
    private void PrepareRound(bool repick = false)
    {
        ApplyStage();
        PrepareArena(repick);
        GenerateWave();
        ChooseObjective();
        gateRoom.SetUpcomingWave(CurrentWave);
        // Gate buff 1 dari 3 di awal run dan sebelum boss floor. Tanpa gate buff (cadangan), Safezone membuka portal Lanjut.
        gateRoom.SetBuffOffer(BuffGateOffered, RoundLabel(CurrentRound));

        RoundPrepared?.Invoke(CurrentRound);
    }

    // Debug PCG: membuat ulang ronde ini dari seed run yang sedang dipakai.
    //   Di Safezone: arena dan komposisi dipilih ulang, kartu gate dihitung ulang.
    //   Saat bertarung: komposisi tetap, musuh dan item dimunculkan ulang di posisi baru (HP musuh kembali penuh).
    public bool CanRegenerate => State == RunState.Preparing || State == RunState.Battle;

    public void RegenerateRound()
    {
        if (!Application.isPlaying)
            return;

        if (State == RunState.Preparing)
        {
            PrepareRound(true);
            gateRoom.RefreshOfferCards();
            Log("ronde " + CurrentRound + " dibuat ulang (Safezone)");
        }
        else if (State == RunState.Battle)
        {
            battle.BeginBattle(spawner.SpawnWave(WaveToSpawnAtStart(), CurrentRound));
            Log("ronde " + CurrentRound + " dibuat ulang (posisi musuh dan item)");
        }
    }

    // Memilih arena ronde berikutnya, lalu mengarahkan teleport MC dan spawner musuh ke arena itu.
    private void PrepareArena(bool repick = false)
    {
        if (Mode == GameMode.Dungeon)
        {
            PrepareDungeon();
            return;
        }

        if (arenaSelector == null)
            return;

        SeededRandom random = PcgDirector.Stream(CurrentRound, PcgStream.Arena);
        Arena arena = repick ? arenaSelector.Repick(random) : arenaSelector.PickNext(random);

        if (arena == null)
            return;

        spawner.UseArena(arena);
        gateRoom.SetArenaSpawn(arena.PlayerEntry);

        Log("ronde " + CurrentRound + " di arena " + arena.DisplayName);
    }

    // Mode Dungeon: dungeon ronde ini dibangun dari seed run (aliran Dungeon), jadi seed sama = dungeon sama.
    // Dungeon dipakai seperti arena biasa: titik masuk MC di Start, area spawn PCG seukuran grid, NavMesh di-bake saat dibangun.
    private void PrepareDungeon()
    {
        SeededRandom random = PcgDirector.Stream(CurrentRound, PcgStream.Dungeon);
        dungeon.Generate(random.Seed);

        dungeonArena = dungeon.GetComponent<Arena>();

        if (!dungeon.HasLayout || dungeonArena == null || dungeonArena.PlayerEntry == null)
        {
            Debug.LogError("RunManager: dungeon ronde " + CurrentRound + " gagal dibuat.", dungeon);
            return;
        }

        spawner.UseArena(dungeonArena);
        gateRoom.SetArenaSpawn(dungeonArena.PlayerEntry);

        Log("ronde " + CurrentRound + " di dungeon seed " + random.Seed + ", " + dungeon.Rooms.Count + " room");
    }

    // Arena buatan tangan disembunyikan selama Mode Dungeon, dungeon dihapus selama Mode Arena.
    private void ApplyModeScene()
    {
        bool dungeonMode = Mode == GameMode.Dungeon;

        ShowArenas(!dungeonMode || !hideArenasInDungeon);

        if (!dungeonMode && dungeon != null)
            dungeon.ClearDungeon();
    }

    private void ShowArenas(bool visible)
    {
        if (arenaSelector == null || arenaSelector.Arenas == null)
            return;

        foreach (Arena arena in arenaSelector.Arenas)
        {
            if (arena != null && arena.gameObject.activeSelf != visible)
                arena.gameObject.SetActive(visible);
        }
    }

    private void GenerateWave()
    {
        if (currentWave != null)
            Destroy(currentWave);

        EnemyRoundProfile profile = CurrentProfile;

        // Support mulai ronde Support From Round. Tanpa prefab Support di Role Prefabs EnemySpawner, role ini dilewati
        // dengan peringatan di Console.
        bool supportDue = profile != null && (IsEndless ? endlessWaves.supportFrom : supportFromRound) <= CurrentRound;
        bool supportReady = spawner.HasPrefab(EnemyRole.Support);

        if (supportDue && !supportReady)
            Debug.LogWarning("RunManager: ronde " + CurrentRound + " seharusnya berisi Support, tapi Role Prefabs EnemySpawner belum punya prefab Support. " +
                             "Jalankan MathGate > Create > Support Enemy (prefab + spawner, scene terbuka), lalu simpan scene.", spawner);

        // Classic3: Support disisipkan ke profil ronde.
        if (supportDue && supportReady && !IsEndless && supportMaxPerRound > 0)
        {
            int min = CurrentRound == supportFromRound ? 1 : 0;
            profile = profile.WithRole(new EnemySpawnEntry(EnemyRole.Support, supportWeight, min, supportMaxPerRound));
        }

        // Endless: profil sudah berisi Support. Tanpa prefab, entri Support dibuang supaya jumlah musuh tidak berkurang diam-diam.
        if (profile != null && IsEndless && !supportReady)
            profile = profile.WithoutRole(EnemyRole.Support);

        // Pengali Mode Dungeon dan faktor DDA digabung lalu dibulatkan sekali, supaya pembulatan tidak bertumpuk.
        float multiplier = Mode == GameMode.Dungeon && dungeonEnemyMultiplier > 1f ? dungeonEnemyMultiplier : 1f;
        DifficultyModel dda = DifficultyModel.Current;
        float ddaMultiplier = dda != null ? dda.EnemyMultiplier : 1f;

        multiplier *= ddaMultiplier;

        if (profile != null && !Mathf.Approximately(multiplier, 1f))
            profile = profile.Scaled(multiplier);

        // Endless: jumlah dibatasi, kelebihannya menjadi pengali HP dan damage. Profil Endless selalu salinan baru,
        // jadi aman diubah langsung.
        float statMultiplier = 1f;
        int excess = 0;

        if (IsEndless && profile != null)
            statMultiplier = endlessWaves.ApplyCap(profile, out excess);

        SeededRandom random = PcgDirector.Stream(CurrentRound, PcgStream.EnemyComposition);
        // Arena sudah dipilih lebih dulu, jadi tema arena bisa ikut menentukan komposisi.
        PcgSpawnArea area = spawner.CurrentArea;
        IReadOnlyList<ArenaRoleBias> bias = area != null ? area.RoleBias : null;
        WaveEntry[] entries = PcgEnemyComposition.Generate(profile, random, bias, roleCosts, out int spent);
        string label = profile != null && !string.IsNullOrEmpty(profile.label) ? profile.label : "Ronde " + CurrentRound;

        CurrentBudget = profile != null ? profile.difficultyBudget : 0;
        CurrentBudgetSpent = spent;

        currentWave = WaveData.CreateRuntime(label, entries);
        currentWave.StatMultiplier = statMultiplier;
        currentWave.IsBossWave = IsBossWave;
        currentWave.FloorType = CurrentFloorType;
        currentWave.Boss = IsEndless ? Structure.BossOf(CurrentRound) : null;
        currentWave.BossStatMultiplier = IsBossWave ? endlessWaves.bossStatMultiplier : 1f;

        string budgetText = CurrentBudget > 0 ? ", budget " + spent + "/" + CurrentBudget : ", biaya " + spent;
        string ddaText = dda != null ? ", DDA " + dda.Mode + " x" + ddaMultiplier.ToString("0.00") : "";
        string capText = excess > 0 ? ", batas " + endlessWaves.maxEnemiesPerWave + " (+" + excess + " jadi stat x" + statMultiplier.ToString("0.00") + ")" : "";
        string bossText = IsBossWave ? ", " + CurrentFloorType.ToString().ToUpperInvariant() + " FLOOR" : "";

        Log("komposisi " + label + " (PCG" + (bias != null && bias.Count > 0 ? ", bias " + area.name : "") + budgetText + ddaText + capText + bossText + "): " + currentWave.Describe());
    }

    // Objective ronde ini dari aliran PCG Objective, jadi seed run sama = urutan objective sama.
    // Weighted random dengan memori ronde sebelumnya, supaya urutannya bervariasi tanpa pola tetap:
    //   - objective yang sama dengan ronde lalu tetap boleh, tapi bobotnya dikali Repeat Multiplier
    //   - objective yang sudah Max Streak kali berturut-turut tidak boleh muncul lagi
    //   - objective yang lama tidak muncul mendapat bonus Freshness Bonus per ronde absen (maks 4 ronde)
    private void ChooseObjective()
    {
        int index = CurrentRound - 1;
        ObjectiveType chosen = ObjectiveType.Exterminate;

        if (CurrentRound <= 1)
        {
            ObjectiveReason = "ronde 1 selalu Exterminate";
        }
        else if (CurrentStage == StageType.BossArena)
        {
            chosen = ObjectiveType.Boss;
            ObjectiveReason = "boss floor di arena";
        }
        else
        {
            objectiveCandidates.Clear();
            objectiveCandidateWeights.Clear();

            AddObjectiveCandidate(ObjectiveType.Exterminate, exterminateWeight, index);
            AddObjectiveCandidate(ObjectiveType.Survival, survivalWeight, index);
            AddObjectiveCandidate(ObjectiveType.HoldZone, holdZoneWeight, index);

            float total = 0f;

            foreach (float weight in objectiveCandidateWeights)
                total += weight;

            if (total <= 0f)
            {
                ObjectiveReason = "tidak ada calon, kembali ke Exterminate";
            }
            else
            {
                SeededRandom random = PcgDirector.Stream(CurrentRound, PcgStream.Objective);
                float pick = random.Value * total;
                chosen = objectiveCandidates[objectiveCandidates.Count - 1];

                for (int i = 0; i < objectiveCandidates.Count; i++)
                {
                    pick -= objectiveCandidateWeights[i];

                    if (pick < 0f)
                    {
                        chosen = objectiveCandidates[i];
                        break;
                    }
                }

                ObjectiveReason = DescribeObjectiveOdds(total);
            }
        }

        while (objectiveHistory.Count <= index)
            objectiveHistory.Add(ObjectiveType.Exterminate);

        objectiveHistory[index] = chosen;
        CurrentObjective = chosen;

        if (currentWave != null)
            currentWave.Objective = chosen;

        Log("objective ronde " + CurrentRound + ": " + chosen + " (" + ObjectiveReason + ")");
    }

    // Bobot akhir satu calon objective. Riwayat dibaca dari ronde sebelum index.
    private void AddObjectiveCandidate(ObjectiveType type, float weight, int index)
    {
        if (weight <= 0f || !ObjectiveRunner.IsImplemented(type))
            return;

        // Survival dan Hold Zone butuh graf ruangan dungeon. Hold Zone juga butuh room yang memenuhi syarat zona.
        if (type != ObjectiveType.Exterminate && Mode != GameMode.Dungeon)
            return;

        if (type == ObjectiveType.HoldZone && !HoldZoneObjective.CanHost(dungeon))
            return;

        int streak = 0;

        for (int i = index - 1; i >= 0 && i < objectiveHistory.Count && objectiveHistory[i] == type; i--)
            streak++;

        if (streak >= objectiveMaxStreak)
            return;

        if (streak > 0)
            weight *= objectiveRepeatMultiplier;

        int absent = 0;

        for (int i = index - 1; i >= 0 && i < objectiveHistory.Count && objectiveHistory[i] != type; i--)
            absent++;

        weight *= 1f + objectiveFreshnessBonus * Mathf.Min(absent, 4);

        objectiveCandidates.Add(type);
        objectiveCandidateWeights.Add(weight);
    }

    // Mis. "peluang Exterminate 18%, Survival 41%, HoldZone 41%".
    private string DescribeObjectiveOdds(float total)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder("peluang ");

        for (int i = 0; i < objectiveCandidates.Count; i++)
        {
            if (i > 0)
                text.Append(", ");

            text.Append(objectiveCandidates[i]).Append(' ').Append(Mathf.RoundToInt(100f * objectiveCandidateWeights[i] / total)).Append('%');
        }

        return text.ToString();
    }

    private void HandlePlayerDied()
    {
        if (State != RunState.Battle)
            return;

        CancelPendingReturn();

        RunEndTime = Time.time;
        Log("KALAH di ronde " + CurrentRound);

        SetState(RunState.Defeat);
        RunLost?.Invoke();
    }

    private void ApplyHealBetweenRounds()
    {
        switch (healRule)
        {
            case HealRule.Full:
                playerHealth.RestoreFull();
                break;
            case HealRule.Partial:
                // DDA aktif menggantikan Partial Heal Ratio, mode Off memakai nilai Inspector.
                DifficultyModel dda = DifficultyModel.Current;
                float ratio = dda != null && dda.Active ? dda.HealRatio : partialHealRatio;

                // Setelah boss floor heal lebih besar (Boss Heal Ratio di RunStructure).
                if (IsEndless && IsBossWave)
                    ratio = Mathf.Max(ratio, Structure.BossHealRatio);

                playerHealth.Heal(playerHealth.MaxHealth * ratio);
                break;
        }
    }

    // Portal keluar boss floor: model portal Goal dungeon (atau cakram) di pusat area spawn arena, menempel NavMesh.
    private bool OpenArenaPortal()
    {
        if (arenaPortal != null)
            return true;

        Arena arena = CurrentArena;
        PcgSpawnArea area = spawner.CurrentArea;
        Vector3 center = area != null ? area.WorldCenter : arena != null ? arena.transform.position : transform.position;

        if (UnityEngine.AI.NavMesh.SamplePosition(center, out UnityEngine.AI.NavMeshHit hit, 8f, UnityEngine.AI.NavMesh.AllAreas))
            center = hit.position;

        GameObject prefab = dungeon != null ? dungeon.GoalPrefab : null;
        GameObject model;

        if (prefab != null)
        {
            model = Instantiate(prefab, center, Quaternion.identity, arena != null ? arena.transform : null);
        }
        else
        {
            model = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            model.transform.SetParent(arena != null ? arena.transform : null, false);
            model.transform.position = center + Vector3.up * 0.03f;
            model.transform.localScale = new Vector3(2.4f, 0.03f, 2.4f);
            Destroy(model.GetComponent<Collider>());
        }

        model.name = "BossExitPortal";
        arenaPortal = model.AddComponent<DungeonGoalPortal>();
        arenaPortal.Build(2f);
        return true;
    }

    private void ClosePortal()
    {
        if (openPortal != null)
            openPortal.Entered -= HandlePortalEntered;

        openPortal = null;

        if (arenaPortal != null)
        {
            Destroy(arenaPortal.gameObject);
            arenaPortal = null;
        }
    }

    private void CancelPendingReturn()
    {
        ClosePortal();

        if (pendingReturn != null)
        {
            StopCoroutine(pendingReturn);
            pendingReturn = null;
        }
    }

    // ---------- Debug: auto finish floor ----------

    public bool DebugAutoFinish
    {
        get => debugAutoFinish;
        set
        {
            debugAutoFinish = value;
            Log("DEBUG: auto finish floor " + (value ? "AKTIF" : "mati"));
        }
    }

    public bool CanDebugFinish => State == RunState.Battle || (State == RunState.RoundCleared && !IsFinalRound);

    // Saat bertarung: objective floor ini langsung selesai (musuh sisa di-despawn, tanpa skor kill).
    // Setelah floor bersih: MC langsung kembali ke Safezone tanpa berjalan ke portal.
    public void DebugFinishFloor()
    {
        if (!Application.isPlaying)
            return;

        if (State == RunState.Battle)
        {
            Log("DEBUG: " + RoundLabel(CurrentRound) + " diselesaikan paksa");

            ObjectiveRunner runner = ObjectiveRunner.Current;

            if (runner == null || !runner.ForceComplete())
            {
                battle.EndBattle();
                CompleteRound();
            }

            return;
        }

        if (State == RunState.RoundCleared && !IsFinalRound)
        {
            Log("DEBUG: lewati portal, kembali ke Safezone");

            if (pendingReturn != null)
            {
                StopCoroutine(pendingReturn);
                pendingReturn = null;
            }

            ReturnToSafezone();
        }
    }

    private void Update()
    {
        if (!debugAutoFinish || Time.time - stateEnteredTime < debugAutoFinishDelay)
            return;

        if (State == RunState.Battle || (State == RunState.RoundCleared && !IsFinalRound))
            DebugFinishFloor();
    }

    private void SetState(RunState state)
    {
        State = state;
        stateEnteredTime = Time.time;
        StateChanged?.Invoke(state);
    }

    private void Log(string message)
    {
        if (logEvents)
            Debug.Log("RunManager: " + message, this);
    }
}
