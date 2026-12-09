using UnityEngine;

// Angka serangan boss yang sama untuk semua boss: telegraph, radius, damage, dan titik penting di tiap klip animasi.
// Satu asset di Assets/Data/Boss/Resources/BossTuning.asset (dibuat menu MathGate > Boss > Setup Boss Animator).
// Tanpa asset, nilai bawaan di bawah dipakai. Mengubah asset saat Play langsung berlaku, jadi timing animasi bisa
// disetel sambil memicu serangan dari panel debug boss (F1).
// Damage serangan = damage pukulan boss x pengali di sini.
[CreateAssetMenu(fileName = "BossTuning", menuName = "MathGate/Boss Tuning")]
public class BossTuning : ScriptableObject
{
    public const string ResourcePath = "BossTuning";

    [Header("Ritme")]
    // Jeda serangan khusus pertama setelah boss muncul (banner intro 2 s).
    [Min(0f)] public float firstAttackDelay = 3.5f;
    // Jeda setelah pukulan biasa mendarat sebelum serangan khusus boleh dimulai, supaya animasi pukulan tidak terpotong.
    [Min(0f)] public float afterSwingDelay = 0.45f;

    [Header("Ground Slam (klip JumpAttack)")]
    // Lingkaran di posisi MC muncul selama ini sebelum boss mendarat.
    [Min(0.3f)] public float slamTelegraph = 1.2f;
    // Bagian akhir telegraph yang dipakai melayang (detik). Sisanya ancang-ancang di tempat.
    [Min(0.2f)] public float slamAirTime = 0.6f;
    [Min(0.5f)] public float slamRadius = 3.5f;
    [Min(0f)] public float slamMinRange = 2.5f;
    [Min(1f)] public float slamMaxRange = 14f;
    [Min(0f)] public float slamHeight = 2.6f;
    [Min(0f)] public float slamDamage = 1.6f;
    [Min(0f)] public float slamRecover = 0.7f;
    // Enrage: telegraph slam kedua (langsung setelah slam pertama mendarat).
    [Min(0.3f)] public float slamRepeatTelegraph = 0.85f;

    [Header("Charge (klip Fast Run)")]
    [Min(0.2f)] public float chargeTelegraph = 0.8f;
    // Bagian telegraph (0-1) boss masih menoleh mengikuti MC. Setelahnya arah dikunci dan garis berkedip.
    [Range(0f, 1f)] public float chargeTrackFraction = 0.55f;
    [Min(1f)] public float chargeSpeed = 16f;
    [Min(2f)] public float chargeMaxDistance = 22f;
    // Jari-jari kena terhadap skala boss.
    [Min(0.2f)] public float chargeHitRadius = 0.75f;
    [Min(0f)] public float chargeDamage = 1.4f;
    // Berhenti rentan setelah menerjang.
    [Min(0f)] public float chargeRecover = 1f;
    [Min(0f)] public float chargeMinRange = 4f;
    // Kecepatan putar klip Fast Run selama menerjang.
    [Min(0.1f)] public float chargeRunAnimSpeed = 1.7f;

    [Header("Shockwave (klip Standing 2H Magic Area Attack 01)")]
    [Min(0.3f)] public float shockwaveWindup = 1.1f;
    [Min(0f)] public float shockwaveRecover = 0.8f;
    [Min(1f)] public float shockwaveSpeed = 8f;
    [Min(2f)] public float shockwaveMaxRadius = 12f;
    [Min(0.2f)] public float shockwaveThickness = 1f;
    // Lebar celah (derajat). Celah tidak pernah tepat di arah MC, MC harus bergeser ke sana atau menjauh.
    [Range(15f, 120f)] public float shockwaveGap = 45f;
    [Min(0f)] public float shockwaveDamage = 1.1f;

    [Header("Summon (klip Standing Taunt Battlecry)")]
    [Min(0)] public int summonMin = 2;
    [Min(0)] public int summonMax = 3;
    // Summon dilewati jika musuh lain yang hidup sudah sebanyak ini.
    [Min(1)] public int summonMaxAlive = 5;
    // Lama penanda titik muncul sebelum musuh panggilan muncul.
    [Min(0.2f)] public float summonTelegraph = 1f;
    [Min(0f)] public float summonRecover = 0.6f;

    [Header("Phase Shift (klip Standing Taunt Battlecry)")]
    [Min(0f)] public float phaseShiftImmune = 1.5f;
    // Gelombang dorong (tanpa damage) dilepas setelah ini.
    [Min(0f)] public float phaseShiftPushDelay = 0.6f;
    [Min(0f)] public float phaseShiftPushRadius = 6f;
    [Min(0f)] public float phaseShiftPushSpeed = 11f;

    [Header("Enrage")]
    [Min(1f)] public float enrageSpeed = 1.3f;
    [Range(0.2f, 1f)] public float enrageCooldown = 0.7f;
    [Min(1)] public int enrageSlamRepeats = 2;

    [Header("Klip animasi (detik di dalam klip, kecepatan 1)")]
    // JumpAttack: kaki lepas dari lantai dan saat mendarat. Diisi otomatis dari kurva klip oleh menu Setup Boss Animator.
    [Min(0f)] public float jumpTakeoffTime = 1.0f;
    [Min(0f)] public float jumpImpactTime = 1.7f;
    // Standing 2H Magic Area Attack 01: saat tangan menghantam (gelombang dilepas).
    [Min(0f)] public float areaReleaseTime = 1.3f;
    // Standing Taunt Battlecry: puncak teriakan (dorongan dan summon dilepas).
    [Min(0f)] public float roarPeakTime = 1.0f;
    // Transisi masuk dan keluar state serangan boss.
    [Min(0f)] public float blendIn = 0.12f;
    [Min(0f)] public float blendOut = 0.25f;

    [Header("Warna telegraph")]
    public Color dangerColor = new Color(1f, 0.18f, 0.12f, 1f);
    public Color safeColor = new Color(0.45f, 1f, 0.85f, 1f);
    public Color pushColor = new Color(1f, 1f, 1f, 1f);

    private static BossTuning fallback;

    // Asset di Resources, atau nilai bawaan jika belum dibuat.
    public static BossTuning Load()
    {
        BossTuning asset = Resources.Load<BossTuning>(ResourcePath);

        if (asset != null)
            return asset;

        if (fallback == null)
        {
            fallback = CreateInstance<BossTuning>();
            fallback.hideFlags = HideFlags.DontSave;
            fallback.name = "BossTuning_Default";
        }

        return fallback;
    }
}
