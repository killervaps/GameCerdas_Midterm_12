using System.Collections.Generic;
using UnityEngine;

// Data satu boss: nama, gelar, role dasar, ukuran, kekuatan, fase, dan warna aura.
// Boss tidak diberi tint role. Model tampil dengan warna aslinya, pembedanya aura berwarna rarity gate buff:
// floor 4 Epik (ungu), floor 8 Legendaris (emas), final SIGMA (RGB berputar).
// Dipasang per floor di RunStructure. Floor boss tanpa data memakai Fallback(): urutan boss floor menentukan isinya.
// Asset dibuat lewat MathGate > Boss > Create Boss Data.
[CreateAssetMenu(fileName = "Boss_New", menuName = "MathGate/Boss Data")]
public class BossData : ScriptableObject
{
    [Header("Identitas")]
    public string displayName = "Boss";
    // Gelar di bawah nama, mis. "Sang Pembagi".
    public string title = string.Empty;
    // Boss floor terakhir: label FINAL di health bar dan banner intro.
    public bool isFinal;

    [Header("Tubuh")]
    public EnemyRole baseRole = EnemyRole.Guardian;
    // Skala model terhadap role dasarnya.
    [Min(0.5f)] public float scale = 1.5f;

    [Header("Kekuatan (di atas pengali stat floor)")]
    [Min(0.1f)] public float healthMultiplier = 4f;
    [Min(0.1f)] public float damageMultiplier = 1.5f;

    [Header("Fase")]
    // Ambang HP (0-1, menurun) tempat fase berganti. Satu ambang = 2 fase, dua ambang = 3 fase.
    // Ditampilkan sebagai garis penanda di health bar boss.
    public float[] phaseThresholds = { 0.5f };

    [Header("Aura")]
    // Warna aura mengikuti warna rarity gate buff (GateRarityStyle). SIGMA berputar RGB.
    public GateRarity auraRarity = GateRarity.Epic;
    // Jari-jari cincin aura di lantai (meter).
    [Min(0.3f)] public float auraRadius = 1.7f;

    [Header("Summon (dipakai serangan Summon)")]
    public EnemyRole[] addsRoles = { EnemyRole.Charger, EnemyRole.Shooter };

    public int PhaseCount => (phaseThresholds != null ? phaseThresholds.Length : 0) + 1;

    public Color AuraColor => GateRarityStyle.Color(auraRarity);

    // Fase (mulai 1) untuk rasio HP ini.
    public int PhaseFor(float healthRatio)
    {
        int phase = 1;

        if (phaseThresholds == null)
            return phase;

        foreach (float threshold in phaseThresholds)
        {
            if (healthRatio <= threshold)
                phase++;
        }

        return phase;
    }

    // ---------- Data bawaan ----------

    private static readonly Dictionary<int, BossData> fallbacks = new Dictionary<int, BossData>();

    // Boss bawaan untuk boss floor tanpa asset. Ordinal = boss ke berapa di run (1 = floor 4, 2 = floor 8).
    public static BossData Fallback(int ordinal, bool final)
    {
        int key = final ? 0 : Mathf.Max(1, ordinal);

        if (fallbacks.TryGetValue(key, out BossData cached) && cached != null)
            return cached;

        BossData data = CreateInstance<BossData>();
        data.hideFlags = HideFlags.DontSave;

        if (final)
            ApplyFinal(data);
        else if (key >= 2)
            ApplySecond(data);
        else
            ApplyFirst(data);

        data.name = "Boss_Default_" + data.displayName;
        fallbacks[key] = data;
        return data;
    }

    public static void ApplyFirst(BossData data)
    {
        data.displayName = "Divisor";
        data.title = "Sang Pembagi";
        data.isFinal = false;
        data.baseRole = EnemyRole.Guardian;
        data.scale = 1.5f;
        data.healthMultiplier = 4f;
        data.damageMultiplier = 1.5f;
        data.phaseThresholds = new[] { 0.5f };
        data.auraRarity = GateRarity.Epic;
        data.auraRadius = 1.7f;
        data.addsRoles = new[] { EnemyRole.Charger, EnemyRole.Shooter };
    }

    // HP floor 8 = 1,6 x floor 4.
    public static void ApplySecond(BossData data)
    {
        data.displayName = "Multiplex";
        data.title = "Sang Pengali";
        data.isFinal = false;
        data.baseRole = EnemyRole.Guardian;
        data.scale = 1.5f;
        data.healthMultiplier = 6.4f;
        data.damageMultiplier = 1.6f;
        data.phaseThresholds = new[] { 0.5f };
        data.auraRarity = GateRarity.Legendary;
        data.auraRadius = 1.7f;
        data.addsRoles = new[] { EnemyRole.Charger, EnemyRole.Shooter, EnemyRole.Support };
    }

    public static void ApplyFinal(BossData data)
    {
        data.displayName = "SIGMA";
        data.title = "Penguasa Gate";
        data.isFinal = true;
        data.baseRole = EnemyRole.Guardian;
        data.scale = 1.8f;
        data.healthMultiplier = 7.5f;
        data.damageMultiplier = 1.8f;
        data.phaseThresholds = new[] { 0.7f, 0.35f };
        data.auraRarity = GateRarity.Sigma;
        data.auraRadius = 2f;
        data.addsRoles = new[] { EnemyRole.Charger, EnemyRole.Shooter, EnemyRole.Support };
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        fallbacks.Clear();
    }
}
