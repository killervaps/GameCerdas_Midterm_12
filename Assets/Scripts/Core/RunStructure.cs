using System;
using UnityEngine;

public enum FloorType
{
    Normal,
    Boss,
    FinalBoss
}

// Satu floor di struktur run. Boss floor memakai BossData-nya, kosong = boss bawaan sesuai urutan boss floor.
[Serializable]
public class FloorDefinition
{
    public FloorType floorType = FloorType.Normal;
    public StageType stage = StageType.Dungeon;
    public BossData boss;

    public FloorDefinition()
    {
    }

    public FloorDefinition(FloorType type, StageType stageType)
    {
        floorType = type;
        stage = stageType;
    }

    public bool IsBoss => floorType != FloorType.Normal;
}

// Struktur run utama: daftar floor tetap, floor boss, dan kapan gate buff ditawarkan.
// Isi bawaan 11 floor: 1-3 Normal, 4 Boss, 5-7 Normal, 8 Boss, 9-10 Normal, 11 Final Boss.
// Gate buff (pilih 1 dari 3) di awal run dan di Safezone tepat sebelum boss floor (floor 1, 4, 8, 11).
// Transisi tanpa gate buff tidak mampir ke Safezone: portal Goal (atau portal keluar arena boss) langsung ke floor berikutnya.
// Skor diamankan otomatis saat run berakhir: final boss kalah, MC mati, atau pemain keluar dari run.
// Tanpa asset, RunManager memakai CreateDefault(). Asset dibuat lewat MathGate > Run > Create Run Structure.
[CreateAssetMenu(fileName = "RunStructure_Main", menuName = "MathGate/Run Structure")]
public class RunStructure : ScriptableObject
{
    [SerializeField] private FloorDefinition[] floors = DefaultFloors();
    // Aktif = gate buff hanya ditawarkan sebelum boss floor (dan di awal run). Mati = gate buff sebelum setiap floor.
    [SerializeField] private bool buffGatesBeforeBossOnly = true;
    // Gate buff juga ditawarkan di Safezone awal run (sebelum floor 1).
    [SerializeField] private bool buffGateAtStart = true;

    [Header("Boss Floor")]
    // Heal setelah boss floor bersih (bagian Max HP). Floor biasa memakai heal DDA atau Partial Heal Ratio.
    [SerializeField, Range(0f, 1f)] private float bossHealRatio = 0.6f;

    public int FloorCount => floors != null ? floors.Length : 0;

    public bool BuffGatesBeforeBossOnly => buffGatesBeforeBossOnly;

    public float BossHealRatio => bossHealRatio;

    // Floor dimulai dari 1. Di luar jangkauan dianggap floor biasa.
    public FloorDefinition FloorAt(int floor)
    {
        return floors != null && floor >= 1 && floor <= floors.Length ? floors[floor - 1] : null;
    }

    public FloorType TypeOf(int floor)
    {
        FloorDefinition definition = FloorAt(floor);
        return definition != null ? definition.floorType : FloorType.Normal;
    }

    public StageType StageOf(int floor)
    {
        FloorDefinition definition = FloorAt(floor);
        return definition != null ? definition.stage : StageType.Dungeon;
    }

    public bool IsBoss(int floor)
    {
        return TypeOf(floor) != FloorType.Normal;
    }

    // Data boss floor ini. Null untuk floor biasa. Tanpa asset dipakai boss bawaan: boss floor pertama Divisor,
    // berikutnya Multiplex, final boss SIGMA.
    public BossData BossOf(int floor)
    {
        FloorDefinition definition = FloorAt(floor);

        if (definition == null || !definition.IsBoss)
            return null;

        if (definition.boss != null)
            return definition.boss;

        int ordinal = 0;

        for (int i = 1; i <= floor; i++)
        {
            if (TypeOf(i) == FloorType.Boss)
                ordinal++;
        }

        return BossData.Fallback(ordinal, definition.floorType == FloorType.FinalBoss);
    }

    // Gate buff di Safezone sebelum floor ini.
    public bool OffersBuffGateBefore(int floor)
    {
        return !buffGatesBeforeBossOnly || IsBoss(floor) || (floor == 1 && buffGateAtStart);
    }

    // Jumlah gate buff sepanjang run, untuk teks menu.
    public int BuffGateCount
    {
        get
        {
            int count = 0;

            for (int floor = 1; floor <= FloorCount; floor++)
            {
                if (OffersBuffGateBefore(floor))
                    count++;
            }

            return count;
        }
    }

    // Mis. "4, 8, 11".
    public string BossFloorList()
    {
        System.Text.StringBuilder builder = new System.Text.StringBuilder();

        for (int floor = 1; floor <= FloorCount; floor++)
        {
            if (!IsBoss(floor))
                continue;

            if (builder.Length > 0)
                builder.Append(", ");

            builder.Append(floor);
        }

        return builder.ToString();
    }

    public static RunStructure CreateDefault()
    {
        RunStructure structure = CreateInstance<RunStructure>();
        structure.name = "RunStructure_Default";
        structure.hideFlags = HideFlags.DontSave;
        return structure;
    }

    public static FloorDefinition[] DefaultFloors()
    {
        FloorDefinition[] result = new FloorDefinition[11];

        for (int i = 0; i < result.Length; i++)
            result[i] = new FloorDefinition(FloorType.Normal, StageType.Dungeon);

        result[3] = new FloorDefinition(FloorType.Boss, StageType.BossArena);
        result[7] = new FloorDefinition(FloorType.Boss, StageType.BossArena);
        result[10] = new FloorDefinition(FloorType.FinalBoss, StageType.BossArena);
        return result;
    }

    private void Reset()
    {
        floors = DefaultFloors();
        buffGatesBeforeBossOnly = true;
        buffGateAtStart = true;
        bossHealRatio = 0.6f;
    }
}
