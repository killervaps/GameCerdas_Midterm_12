using System;
using System.Collections.Generic;
using UnityEngine;

// Angka boss sementara (Guardian yang diperkuat), diatur di Inspector ObjectiveRunner.
[Serializable]
public class BossSettings
{
    public EnemyRole role = EnemyRole.Guardian;
    // Skala model boss terhadap role dasarnya.
    [Min(0.5f)] public float scale = 1.5f;
    // Pengali HP dan damage di atas pengali stat floor.
    [Min(0.1f)] public float healthMultiplier = 4f;
    [Min(0.1f)] public float damageMultiplier = 1.5f;
    // Leash boss = setengah sisi terpanjang area spawn arena + nilai ini (meter), jadi boss menjaga seluruh arena.
    [Min(0f)] public float leashPadding = 2f;

    [Header("Final Boss (floor terakhir)")]
    [Min(0.5f)] public float finalScale = 1.8f;
    [Min(0.1f)] public float finalHealthMultiplier = 6f;
    [Min(0.1f)] public float finalDamageMultiplier = 1.8f;
}

// Objective boss floor di arena: selesai saat boss mati. Musuh tambahan (komposisi wave) muncul seperti biasa;
// yang masih hidup saat boss mati di-despawn ObjectiveRunner.
// Boss sementara = Guardian yang diperbesar dan diperkuat, dimunculkan lewat generate-and-test di area spawn arena
// sejauh mungkin dari MC. Anchor Guardian dipindah ke pusat arena dengan leash seluas arena, lalu langsung diberi
// tahu posisi MC.
public class BossObjective : IWaveObjective
{
    private readonly BossSettings settings;
    private readonly List<Vector3> taken = new List<Vector3>();

    private ObjectiveContext context;
    private EnemyHealth boss;
    private GameObject anchor;
    private bool spawned;

    public BossObjective(BossSettings settings)
    {
        this.settings = settings ?? new BossSettings();
    }

    public ObjectiveType Type => ObjectiveType.Boss;

    // Tanpa boss (gagal dimunculkan), floor selesai saat semua musuh mati seperti Exterminate.
    public bool IsComplete => spawned && (boss != null ? boss.IsDead : context == null || context.Battle == null || context.Battle.AliveCount == 0);

    public float Progress01 => boss != null ? 1f - boss.HealthRatio : 0f;

    public string HudText => boss != null
        ? "Kalahkan boss  HP " + Mathf.CeilToInt(boss.HealthRatio * 100f) + "%"
        : "Kalahkan boss";

    public EnemyHealth Boss => boss;

    public void Begin(ObjectiveContext objectiveContext)
    {
        context = objectiveContext;
        boss = null;
        spawned = false;
    }

    public void Tick(float deltaTime)
    {
        // Musuh baru bisa didaftarkan setelah BattleManager mulai, jadi boss dimunculkan di tick pertama.
        if (!spawned && context != null && context.Battle != null && context.Battle.IsBattleActive)
        {
            spawned = true;
            SpawnBoss();
        }
    }

    public void End()
    {
        if (anchor != null)
            UnityEngine.Object.Destroy(anchor);

        anchor = null;
        context = null;
    }

    private void SpawnBoss()
    {
        EnemySpawner spawner = context.Spawner;
        PcgSpawnArea area = spawner != null ? spawner.CurrentArea : null;
        PlayerHealth player = PlayerHealth.Current;

        if (spawner == null || !spawner.HasPrefab(settings.role))
        {
            Debug.LogWarning("BossObjective: prefab " + settings.role + " tidak ada di EnemySpawner, floor ini selesai saat semua musuh mati.");
            return;
        }

        Vector3 playerPosition = player != null ? player.transform.position : (area != null ? area.WorldCenter : Vector3.zero);
        Vector3 center = area != null ? area.WorldCenter : playerPosition;
        Vector3 position = FarthestPlacement(area, spawner, playerPosition, center);

        boss = spawner.SpawnAt(settings.role, position);

        if (boss == null)
            return;

        bool final = context.Wave != null && context.Wave.FloorType == FloorType.FinalBoss;
        float scale = final ? settings.finalScale : settings.scale;
        float healthMultiplier = final ? settings.finalHealthMultiplier : settings.healthMultiplier;
        float damageMultiplier = final ? settings.finalDamageMultiplier : settings.damageMultiplier;

        boss.name = (final ? "FinalBoss_" : "Boss_") + settings.role;
        boss.transform.localScale *= scale;
        spawner.MarkBoss(boss);
        context.Battle.Track(boss);

        EnemyController controller = boss.GetComponent<EnemyController>();

        if (controller != null)
        {
            float floorStat = spawner.LastStatMultiplier;
            controller.ApplyStatMultipliers(floorStat * healthMultiplier, floorStat * damageMultiplier);

            if (controller.Brain is GuardianBrain guardian)
            {
                anchor = new GameObject("BossArenaAnchor");
                anchor.transform.position = center;
                float leash = (area != null ? Mathf.Max(area.Size.x, area.Size.y) * 0.5f : 15f) + settings.leashPadding;
                guardian.PinAnchor(anchor.transform, leash);
            }

            if (player != null)
                controller.Blackboard.Alert(player.transform.position, player.gameObject);

            if (TacticalCoordinator.Current != null)
                TacticalCoordinator.Current.RegisterLate(controller);
        }

        Debug.Log("BossObjective: boss " + boss.name + " muncul, HP " + boss.MaxHealth.ToString("0") + ", skala " + scale.ToString("0.0"), boss);
    }

    // Generate-and-test di area spawn arena, beberapa kandidat lolos aturan PCG, lalu dipilih yang terjauh dari MC.
    private Vector3 FarthestPlacement(PcgSpawnArea area, EnemySpawner spawner, Vector3 playerPosition, Vector3 fallback)
    {
        if (area == null)
            return fallback;

        PcgSpawnRules rules = spawner.ActiveRules;
        PcgPlacementReport report = new PcgPlacementReport();
        Vector3 best = fallback;
        float bestDistance = -1f;

        taken.Clear();
        taken.AddRange(spawner.Occupied);

        for (int i = 0; i < 6; i++)
        {
            if (!PcgPlacement.TryPlace(area, rules, context.Random, playerPosition, taken, report, out Vector3 candidate))
                break;

            // TryPlace mencatat kandidat sebagai terisi. Dilepas lagi supaya kandidat berikutnya tidak menghindarinya.
            taken.Remove(candidate);

            Vector3 offset = candidate - playerPosition;
            offset.y = 0f;

            if (offset.sqrMagnitude > bestDistance)
            {
                bestDistance = offset.sqrMagnitude;
                best = candidate;
            }
        }

        return best;
    }
}
