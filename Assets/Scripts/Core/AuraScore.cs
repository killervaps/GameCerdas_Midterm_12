using System;
using UnityEngine;

// Skor Aura satu run, plus rekor lokal (PlayerPrefs) run utama: skor terbaik, floor terjauh, jumlah run menang.
//   Kill       poin per role (boss = musuh di titik Boss Room) x (1 + Wave Bonus x (wave - 1)).
//   Objective  bonus Objective Bonus x wave setiap objective ronde selesai.
//   Boss floor semua poin floor itu dikali Boss Score Multiplier (WaveGenerator).
//   Koin       saat run berakhir, skor akhir dikonversi menjadi Koin (CurrencyWallet), 1 Koin per Score Per Coin.
//   Unbanked   skor selama run. Diamankan utuh ke Banked secara otomatis saat run berakhir: menang (final boss kalah),
//              MC mati, atau pemain keluar dari run (menu utama, ulangi run, tutup game). Tidak ada skor yang hilang.
// Rekor disimpan saat run berakhir: skor terbaik dan wave terjauh yang dibersihkan.
// RunManager menambahkan komponen ini otomatis jika belum ada di scene.
[DisallowMultipleComponent]
public class AuraScore : MonoBehaviour
{
    [Header("References (dicari otomatis jika kosong)")]
    [SerializeField] private RunManager runManager;
    [SerializeField] private BattleManager battle;
    [SerializeField] private EnemySpawner spawner;

    [Header("Poin Kill")]
    [SerializeField, Min(0)] private int chargerPoints = 10;
    [SerializeField, Min(0)] private int shooterPoints = 12;
    [SerializeField, Min(0)] private int guardianPoints = 20;
    [SerializeField, Min(0)] private int supportPoints = 15;
    [SerializeField, Min(0)] private int bossPoints = 50;
    // Pengali per wave: 1 + nilai ini x (wave - 1).
    [SerializeField, Min(0f)] private float waveBonus = 0.1f;

    [Header("Objective")]
    // Bonus = nilai ini x wave.
    [SerializeField, Min(0)] private int objectiveBonus = 25;

    [Header("Currency")]
    // Skor akhir yang aman dikonversi menjadi Koin saat run berakhir: 1 Koin per sekian skor (dibulatkan ke bawah).
    [SerializeField, Min(1)] private int scorePerCoin = 10;

    [Header("Debug")]
    [SerializeField] private bool logEvents = true;

    private ObjectiveRunner subscribedRunner;

    public static AuraScore Current { get; private set; }

    public int Banked { get; private set; }

    public int Unbanked { get; private set; }

    // Skor akhir run yang sudah berakhir. Selama run berjalan sama dengan Banked + Unbanked.
    public int Final => RunEnded ? Banked : Banked + Unbanked;

    public bool RunEnded { get; private set; }

    // Wave terjauh yang dibersihkan di run ini.
    public int WavesCleared { get; private set; }

    public bool IsNewRecord { get; private set; }

    public bool IsNewWaveRecord { get; private set; }

    // Koin yang didapat dari run yang baru berakhir. 0 selama run berjalan.
    public int CoinsEarned { get; private set; }

    public int ScorePerCoin => scorePerCoin;

    public int BestScore => PlayerPrefs.GetInt(RecordKey("score"), 0);

    public int BestWave => PlayerPrefs.GetInt(RecordKey("wave"), 0);

    // Jumlah run yang dimenangkan (final boss kalah).
    public int RunsWon => PlayerPrefs.GetInt(RecordKey("wins"), 0);

    // Dikirim setiap kali skor berubah. Argumen: poin yang ditambahkan (0 saat bank atau reset).
    public event Action<int> Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Current = null;
    }

    private void Awake()
    {
        if (runManager == null)
            runManager = GetComponent<RunManager>() != null ? GetComponent<RunManager>() : FindAnyObjectByType<RunManager>();

        if (battle == null)
            battle = FindAnyObjectByType<BattleManager>();

        if (spawner == null)
            spawner = FindAnyObjectByType<EnemySpawner>();

        if (runManager == null || battle == null)
            Debug.LogError("AuraScore: RunManager atau BattleManager tidak ditemukan.", this);
    }

    private void OnEnable()
    {
        Current = this;

        if (runManager != null)
        {
            runManager.RunStarted += HandleRunStarted;
            runManager.RoundCleared += HandleRoundCleared;
            runManager.RunWon += HandleRunWon;
            runManager.RunLost += HandleRunLost;
            runManager.RunQuit += HandleRunQuit;
        }

        if (battle != null)
            battle.EnemyDied += HandleEnemyDied;
    }

    private void OnDisable()
    {
        if (runManager != null)
        {
            runManager.RunStarted -= HandleRunStarted;
            runManager.RoundCleared -= HandleRoundCleared;
            runManager.RunWon -= HandleRunWon;
            runManager.RunLost -= HandleRunLost;
            runManager.RunQuit -= HandleRunQuit;
        }

        if (battle != null)
            battle.EnemyDied -= HandleEnemyDied;

        SubscribeRunner(null);

        if (Current == this)
            Current = null;
    }

    private void Update()
    {
        // ObjectiveRunner bisa dipasang setelah komponen ini aktif, jadi dicari ulang sampai ketemu.
        if (subscribedRunner != ObjectiveRunner.Current)
            SubscribeRunner(ObjectiveRunner.Current);
    }

    private void SubscribeRunner(ObjectiveRunner runner)
    {
        if (subscribedRunner != null)
            subscribedRunner.ObjectiveCompleted -= HandleObjectiveCompleted;

        subscribedRunner = runner;

        if (subscribedRunner != null)
            subscribedRunner.ObjectiveCompleted += HandleObjectiveCompleted;
    }

    // ---------- Skor ----------

    private int Wave => runManager != null ? Mathf.Max(1, runManager.CurrentRound) : 1;

    private float WaveMultiplier => 1f + waveBonus * (Wave - 1);

    private float BossWaveMultiplier =>
        runManager != null && runManager.IsBossWave ? runManager.EndlessWaves.bossScoreMultiplier : 1f;

    private void HandleRunStarted()
    {
        Banked = 0;
        Unbanked = 0;
        WavesCleared = 0;
        RunEnded = false;
        IsNewRecord = false;
        IsNewWaveRecord = false;
        CoinsEarned = 0;
        Changed?.Invoke(0);
    }

    private void HandleEnemyDied(EnemyHealth enemy)
    {
        if (RunEnded)
            return;

        int basePoints = KillPoints(enemy);
        Add(Mathf.RoundToInt(basePoints * WaveMultiplier * BossWaveMultiplier), "kill " + enemy.name);
    }

    private int KillPoints(EnemyHealth enemy)
    {
        if (spawner != null && spawner.IsBoss(enemy))
            return bossPoints;

        EnemyRole role = EnemyRole.Charger;

        if (spawner == null || !spawner.TryGetRole(enemy, out role))
        {
            EnemyController controller = enemy != null ? enemy.GetComponent<EnemyController>() : null;
            role = controller != null ? controller.Role : EnemyRole.Charger;
        }

        switch (role)
        {
            case EnemyRole.Shooter: return shooterPoints;
            case EnemyRole.Guardian: return guardianPoints;
            case EnemyRole.Support: return supportPoints;
            default: return chargerPoints;
        }
    }

    private void HandleObjectiveCompleted(IWaveObjective objective)
    {
        if (RunEnded)
            return;

        Add(Mathf.RoundToInt(objectiveBonus * Wave * BossWaveMultiplier), "objective " + objective.Type);
    }

    private void HandleRoundCleared(int round)
    {
        WavesCleared = Mathf.Max(WavesCleared, round);
    }

    private void Add(int points, string reason)
    {
        if (points <= 0)
            return;

        Unbanked += points;
        Log("+" + points + " (" + reason + "), sementara " + Unbanked + ", aman " + Banked);
        Changed?.Invoke(points);
    }

    // ---------- Akhir run ----------

    // Pemain meninggalkan run yang masih berjalan: skor diamankan otomatis.
    private void HandleRunQuit()
    {
        Bank("keluar dari run");
    }

    // Game ditutup di tengah run: skor tetap diamankan supaya Koin dan rekor tidak hilang.
    private void OnApplicationQuit()
    {
        if (runManager != null && runManager.IsInProgress)
            Bank("game ditutup");
    }

    private void HandleRunWon()
    {
        if (!RunEnded)
            PlayerPrefs.SetInt(RecordKey("wins"), RunsWon + 1);

        Bank("menang");
    }

    private void HandleRunLost()
    {
        Bank("MC mati");
    }

    private void Bank(string reason)
    {
        if (RunEnded)
            return;

        Banked += Unbanked;
        Unbanked = 0;

        Log(reason + ", semua skor diamankan, skor akhir " + Banked);
        Finish();
    }

    private void Finish()
    {
        RunEnded = true;

        string scoreKey = RecordKey("score");
        string waveKey = RecordKey("wave");

        IsNewRecord = Banked > PlayerPrefs.GetInt(scoreKey, 0);
        IsNewWaveRecord = WavesCleared > PlayerPrefs.GetInt(waveKey, 0);

        if (IsNewRecord)
            PlayerPrefs.SetInt(scoreKey, Banked);

        if (IsNewWaveRecord)
            PlayerPrefs.SetInt(waveKey, WavesCleared);

        PlayerPrefs.Save();

        // Satu konversi per run, dari skor akhir.
        CoinsEarned = Banked / Mathf.Max(1, scorePerCoin);
        CurrencyWallet.Add(CoinsEarned);
        Log("+" + CoinsEarned + " Koin dari skor " + Banked + " (1 per " + scorePerCoin + "), saldo " + CurrencyWallet.Balance);

        Log("rekor " + RecordLabel() + ": skor " + BestScore + (IsNewRecord ? " (BARU)" : "") +
            ", floor " + BestWave + (IsNewWaveRecord ? " (BARU)" : "") + ", menang " + RunsWon + "x");

        Changed?.Invoke(0);
    }

    // ---------- Rekor ----------

    // Satu rekor untuk run utama. Medan floor (dungeon atau arena) tidak memisahkan rekor lagi.
    // Cadangan demo Debug Classic Run memakai rekor sendiri supaya tidak tercampur.
    private string RecordKey(string field)
    {
        bool classic = runManager != null && !runManager.IsEndless;
        return "aura_" + field + (classic ? "_classic" : "_run");
    }

    public string RecordLabel()
    {
        return runManager != null && !runManager.IsEndless ? "Klasik (debug)" : "run";
    }

    private void Log(string message)
    {
        if (logEvents)
            Debug.Log("AuraScore: " + message, this);
    }
}
