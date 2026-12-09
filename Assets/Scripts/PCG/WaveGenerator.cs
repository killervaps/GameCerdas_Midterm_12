using System;
using UnityEngine;

// Profil komposisi musuh per floor untuk run utama. Classic 3 ronde tetap memakai profil buatan tangan di RunManager.
//   Jumlah dasar  round(Base Start + Linear Growth x (wave - 1)) sampai Linear Until, lalu x Late Growth per wave.
//                 Run 11 floor memakai Linear Until 8: linear sampai floor 7, floor 9-10 naik x1,2 per floor.
//   Role          Charger sejak wave 1, Shooter sejak Shooter From, Guardian sejak Guardian From
//                 (maks Guardian Max, maks Guardian Max Late sejak Guardian Late From), Support sejak Support From.
//   Boss floor    ditentukan RunStructure. Musuh tambahan di arena boss = jumlah dasar x Boss Adds Ratio,
//                 dan skor floor itu dikali.
//   Batas         setelah dikali pengali Mode Dungeon dan faktor DDA (di RunManager), jumlah musuh dibatasi
//                 Max Enemies Per Wave. Kelebihannya diubah menjadi pengali HP dan damage semua musuh wave itu.
[Serializable]
public class WaveGenerator
{
    [Header("Jumlah Musuh")]
    [Min(1f)] public float baseStart = 3f;
    [Min(0f)] public float linearGrowth = 0.6f;
    [Min(1)] public int linearUntil = 9;
    [Min(1f)] public float lateGrowth = 1.2f;

    [Header("Role")]
    [Min(1)] public int shooterFrom = 2;
    [Min(1)] public int guardianFrom = 3;
    [Min(0)] public int guardianMax = 1;
    [Min(1)] public int guardianLateFrom = 9;
    [Min(0)] public int guardianMaxLate = 2;
    // Support sejak wave ini (maks Support Max, maks Support Max Late sejak Guardian Late From).
    // Di wave pertama kemunculannya minimal satu Support, supaya pemain langsung mengenalnya.
    [Min(1)] public int supportFrom = 2;
    [Min(0)] public int supportMax = 1;
    [Min(0)] public int supportMaxLate = 2;
    [Min(0)] public int chargerWeight = 3;
    [Min(0)] public int shooterWeight = 2;
    [Min(0)] public int guardianWeight = 1;
    [Min(0)] public int supportWeight = 1;

    [Header("Batas")]
    [Min(1)] public int maxEnemiesPerWave = 12;
    // Pengali HP dan damage per musuh kelebihan: 1 + nilai ini x kelebihan.
    [Min(0f)] public float excessStatPerEnemy = 0.08f;

    [Header("Boss Floor")]
    // Jumlah musuh tambahan di boss floor terhadap jumlah dasar floor itu.
    [Range(0f, 1f)] public float bossAddsRatio = 0.5f;
    // Pengali HP dan damage musuh di titik Boss Room pada boss floor (cadangan jika boss floor memakai dungeon).
    [Min(1f)] public float bossStatMultiplier = 1.5f;
    [Min(1f)] public float bossScoreMultiplier = 2f;

    public int BaseCount(int wave)
    {
        wave = Mathf.Max(1, wave);

        if (wave <= linearUntil)
            return Mathf.Max(1, Mathf.RoundToInt(baseStart + linearGrowth * (wave - 1)));

        float atLimit = Mathf.RoundToInt(baseStart + linearGrowth * (linearUntil - 1));
        return Mathf.Max(1, Mathf.RoundToInt(atLimit * Mathf.Pow(lateGrowth, wave - linearUntil)));
    }

    public EnemyRoundProfile ProfileFor(int wave, bool boss)
    {
        int count = BaseCount(wave);

        if (boss)
            count = Mathf.Max(1, Mathf.RoundToInt(count * bossAddsRatio));

        int guardians = wave >= guardianFrom ? (wave >= guardianLateFrom ? guardianMaxLate : guardianMax) : 0;

        EnemySpawnEntry charger = new EnemySpawnEntry(EnemyRole.Charger, chargerWeight, 1, count);
        EnemySpawnEntry shooter = new EnemySpawnEntry(EnemyRole.Shooter, shooterWeight, 0, wave >= shooterFrom ? count : 0);
        // Boss floor: boss sendiri sudah Guardian, jadi musuh tambahan tanpa Guardian.
        EnemySpawnEntry guardian = new EnemySpawnEntry(EnemyRole.Guardian, guardianWeight, 0, boss ? 0 : guardians);
        int supports = wave >= supportFrom ? (wave >= guardianLateFrom ? supportMaxLate : supportMax) : 0;
        EnemySpawnEntry support = new EnemySpawnEntry(EnemyRole.Support, supportWeight, wave == supportFrom && supports > 0 ? 1 : 0, supports);

        return new EnemyRoundProfile((boss ? "Boss Floor " : "Floor ") + wave, count, count, charger, shooter, guardian, support);
    }

    // Kelebihan jumlah musuh dijadikan pengali stat. Profil diubah langsung, jadi kirim salinan (Scaled).
    public float ApplyCap(EnemyRoundProfile profile, out int excess)
    {
        excess = Mathf.Max(0, profile.maxEnemies - maxEnemiesPerWave);

        if (excess == 0)
            return 1f;

        profile.minEnemies = Mathf.Min(profile.minEnemies, maxEnemiesPerWave);
        profile.maxEnemies = maxEnemiesPerWave;
        return 1f + excessStatPerEnemy * excess;
    }
}
