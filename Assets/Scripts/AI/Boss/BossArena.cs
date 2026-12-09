using System.Collections.Generic;
using UnityEngine;

// Yang boss perlu tahu tentang arenanya: pusat, spawner dan BattleManager (untuk musuh panggilan), dan aliran acak
// PcgStream.Boss ronde ini (pilihan serangan dan titik summon deterministik per seed). Diisi BossObjective.
public class BossArena
{
    public Vector3 Center;
    public EnemySpawner Spawner;
    public BattleManager Battle;
    public SeededRandom Random;

    private readonly List<Vector3> taken = new List<Vector3>();
    private readonly PcgPlacementReport report = new PcgPlacementReport();

    public bool CanSummon => Spawner != null && Spawner.CurrentArea != null;

    // Musuh hidup selain boss.
    public static int OthersAlive(EnemyHealth boss)
    {
        int count = 0;

        foreach (EnemyController enemy in EnemyController.Active)
        {
            if (enemy != null && enemy.Health != boss && !enemy.Health.IsDead)
                count++;
        }

        return count;
    }

    // Titik summon lewat generate-and-test aturan PCG area spawn (jauh dari MC, tidak bertumpuk), dipilih yang
    // paling dekat dengan boss supaya terlihat dipanggil boss.
    public List<Vector3> FindSummonPoints(int count, Vector3 bossPosition)
    {
        List<Vector3> points = new List<Vector3>();
        PcgSpawnArea area = Spawner != null ? Spawner.CurrentArea : null;

        if (area == null || count <= 0)
            return points;

        PlayerHealth player = PlayerHealth.Current;
        Vector3? playerPoint = player != null ? player.transform.position : (Vector3?)null;
        PcgSpawnRules rules = Spawner.ActiveRules;

        taken.Clear();
        taken.AddRange(Spawner.Occupied);

        foreach (EnemyController enemy in EnemyController.Active)
        {
            if (enemy != null && !enemy.Health.IsDead)
                taken.Add(enemy.transform.position);
        }

        for (int i = 0; i < count; i++)
        {
            bool found = false;
            Vector3 best = Vector3.zero;
            float bestDistance = float.MaxValue;

            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (!PcgPlacement.TryPlace(area, rules, Random, playerPoint, taken, report, out Vector3 candidate))
                    break;

                taken.Remove(candidate);
                float distance = (candidate - bossPosition).sqrMagnitude;

                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                    found = true;
                }
            }

            if (!found)
                break;

            taken.Add(best);
            points.Add(best);
        }

        return points;
    }

    // Memunculkan satu musuh panggilan: ikut dilacak BattleManager, langsung tahu posisi MC, dan ikut sistem token dan
    // slot TacticalCoordinator seperti musuh biasa.
    public EnemyHealth SpawnAdd(EnemyRole role, Vector3 position)
    {
        if (Spawner == null || !Spawner.HasPrefab(role))
            return null;

        EnemyHealth enemy = Spawner.SpawnAt(role, position);

        if (enemy == null)
            return null;

        enemy.name = "Summon_" + enemy.name;

        if (Battle != null)
            Battle.Track(enemy);

        EnemyController controller = enemy.GetComponent<EnemyController>();
        PlayerHealth player = PlayerHealth.Current;

        if (controller != null)
        {
            if (player != null)
                controller.Blackboard.Alert(player.transform.position, player.gameObject);

            if (TacticalCoordinator.Current != null)
                TacticalCoordinator.Current.RegisterLate(controller);
        }

        return enemy;
    }
}
