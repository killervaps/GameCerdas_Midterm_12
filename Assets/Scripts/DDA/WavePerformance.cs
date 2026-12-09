using System;

// Rekap performa MC dalam satu ronde. Diisi PlayerPerformanceTracker, skornya dihitung DifficultyModel.
[Serializable]
public struct WavePerformance
{
    public int round;
    public ObjectiveType objective;
    public GameMode mode;
    // Hold Zone: waktu capture zona (detik) sebagai patokan skor waktu. 0 = objective lain.
    public float captureSeconds;
    // Detik dari ronde mulai sampai ronde bersih atau MC mati.
    public float duration;
    public int enemyCount;
    public int kills;
    // Damage setelah Defense.
    public float damageTaken;
    public float maxHealth;
    public float hpStartRatio;
    public float hpEndRatio;
    // Berapa kali MC mendapat heal saat bertarung (health orb).
    public int healEvents;
    // Berapa kali HP turun melewati batas hampir mati.
    public int nearDeathCount;
    public bool died;
    // Heal Support yang berhasil diterapkan ke musuh selama ronde ini (untuk laporan, tidak masuk skor).
    public int supportHeals;
    // Jenis floor di RunStructure (Normal, Boss, FinalBoss). Evaluasi DDA tetap per floor, termasuk boss floor.
    public FloorType floorType;

    // Pertarungan boss (kosong di floor biasa). Diisi dari BossController yang muncul selama ronde ini.
    public string bossName;
    // Detik dari boss muncul sampai boss mati, atau sampai ronde ditutup jika boss masih hidup (MC mati).
    public float bossSeconds;
    // Damage yang diterima MC selama boss hidup, dari semua sumber, dan bagian yang berasal dari boss sendiri.
    public float bossDamageTaken;
    public float bossDamageFromBoss;
    public int bossPhase;
    public bool bossKilled;
    // Knob DDA boss yang dipakai: pengali HP saat muncul, durasi telegraph Ground Slam, tambahan summon.
    public float bossDdaHealth;
    public float bossTelegraph;
    public int bossSummonBonus;
    public int bossSummoned;

    public bool HasBoss => !string.IsNullOrEmpty(bossName);

    // Hasil hitung, 0 sampai 1.
    public float hpScore;
    public float damageScore;
    public float timeScore;
    public float score;
}
