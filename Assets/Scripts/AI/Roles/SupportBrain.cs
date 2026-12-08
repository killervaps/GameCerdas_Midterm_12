using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

// Support. Penyembuh rekan dengan tembakan lemah, Utility AI. Tiap keputusan, aksi dengan skor tertinggi dipilih:
//   Heal         ada rekan terluka (HP < Heal Threshold) dalam Search Radius. Makin parah lukanya, makin tinggi.
//                Mendekat sampai Heal Range dengan garis pandang, lalu memulihkan Heal Ratio x MaxHP rekan itu.
//   Flee         MC terlalu dekat (di bawah Keep Away Distance), lebih tinggi saat HP Support rendah.
//   Attack       MC terlihat dalam Shoot Range dan tembakan siap. Damage kecil dari Role Data.
//   FollowGroup  ada rekan hidup: berdiri di belakang kelompok, di sisi yang menjauhi MC.
//   Search       punya posisi terakhir MC tapi tidak melihatnya, kesabaran meluruh seperti Shooter.
//   Idle         cadangan.
// Support tidak memakai token serangan dan tidak masuk slot pengepungan, karena tembakannya lemah.
// Heal ditandai garis hijau singkat dari Support ke rekan, supaya pemain tahu siapa yang harus dihabisi dulu.
public class SupportBrain : EnemyBrain
{
    [Header("Heal")]
    // Rekan di bawah rasio HP ini dianggap butuh heal.
    [SerializeField, Range(0.1f, 1f)] private float healThreshold = 0.8f;
    // Heal satu kali = rasio ini x MaxHP rekan.
    [SerializeField, Range(0.01f, 1f)] private float healRatio = 0.2f;
    [SerializeField, Min(0.1f)] private float healCooldown = 3f;
    [SerializeField, Min(1f)] private float healRange = 8f;
    // Rekan terluka dicari sejauh ini.
    [SerializeField, Min(1f)] private float searchRadius = 16f;
    [SerializeField] private Color beamColor = new Color(0.4f, 1f, 0.5f, 0.9f);
    [SerializeField, Min(0.05f)] private float beamDuration = 0.35f;

    [Header("Posisi")]
    // MC lebih dekat dari ini, Support menjauh.
    [SerializeField, Min(1f)] private float keepAwayDistance = 6f;
    [SerializeField, Min(1f)] private float fleeDistance = 6f;
    // Jarak berdiri di belakang pusat kelompok, menjauhi MC.
    [SerializeField, Min(0f)] private float followDistance = 4f;

    [Header("Tembakan Lemah")]
    [SerializeField] private string projectilePoolId = "EnemyBolt";
    [SerializeField] private Vector3 muzzleOffset = new Vector3(0f, 1.3f, 0.5f);
    [SerializeField, Min(1f)] private float shootRange = 10f;

    [Header("Debug")]
    [SerializeField] private bool drawGizmos = true;

    private readonly StringBuilder builder = new StringBuilder();

    private UtilitySelector selector;
    private UtilityAction healAction;
    private UtilityAction fleeAction;
    private UtilityAction attackAction;
    private UtilityAction followAction;
    private UtilityAction searchAction;
    private UtilityAction idleAction;

    private SearchRoutine search;
    private ProjectilePool pool;
    private int obstacleMask;
    private float nextHealTime;
    private float nextShotTime;

    // Konteks yang dihitung ulang setiap tick.
    private EnemyController healTarget;
    private Vector3 allyCenter;
    private int allyCount;
    private Vector3 fleePoint;

    private LineRenderer beam;
    private float beamUntil;

    public override string BrainName => "Utility/Support";

    public override bool IsScanning => search != null && search.CurrentPhase == SearchRoutine.Phase.Scan;

    // Dibaca AI Debug overlay.
    public EnemyController HealTarget => healTarget;

    public int HealsDone { get; private set; }

    public override string DebugDetail
    {
        get
        {
            if (selector == null)
                return string.Empty;

            builder.Clear();
            AppendScore("H", healAction).Append(' ');
            AppendScore("F", fleeAction).Append(' ');
            AppendScore("A", attackAction).Append('\n');
            AppendScore("G", followAction).Append(' ');
            AppendScore("S", searchAction);

            if (healTarget != null)
                builder.Append("  target ").Append(healTarget.name).Append(' ').Append(Mathf.RoundToInt(healTarget.Health.HealthRatio * 100f)).Append('%');

            builder.Append("  heal ").Append(HealsDone);
            return builder.ToString();
        }
    }

    public override void Initialize(EnemyController controller)
    {
        base.Initialize(controller);

        search = new SearchRoutine(Motor, transform);
        obstacleMask = GameLayers.ObstacleMask;

        healAction = new UtilityAction(EnemyAction.Heal, ScoreHeal, ExecuteHeal);
        fleeAction = new UtilityAction(EnemyAction.Flee, ScoreFlee, ExecuteFlee);
        attackAction = new UtilityAction(EnemyAction.Attack, ScoreAttack, ExecuteAttack);
        followAction = new UtilityAction(EnemyAction.FollowGroup, ScoreFollow, ExecuteFollow);
        searchAction = new UtilityAction(EnemyAction.Search, ScoreSearch, ExecuteSearch);
        idleAction = new UtilityAction(EnemyAction.Idle, () => 0.05f, ExecuteIdle);

        selector = new UtilitySelector(
            new List<UtilityAction> { healAction, fleeAction, attackAction, followAction, searchAction, idleAction },
            Data.UtilityDecisionInterval,
            Data.UtilityInertia
        );

        CreateBeam();
    }

    public override void Tick(float deltaTime)
    {
        if (Controller.Health.IsDead)
            return;

        UpdateContext();
        selector.Tick();
    }

    public override void OnDied()
    {
        search.Cancel();
        HideBeam();
        base.OnDied();
    }

    private void Update()
    {
        if (beam != null && beam.enabled)
        {
            if (Time.time >= beamUntil || healTarget == null)
                HideBeam();
            else
                SetBeamPositions(healTarget.Health.AimPoint);
        }
    }

    // ---------- Konteks ----------

    private void UpdateContext()
    {
        healTarget = null;
        allyCenter = Vector3.zero;
        allyCount = 0;

        float bestNeed = 0f;
        float searchSqr = searchRadius * searchRadius;

        foreach (EnemyController ally in EnemyController.Active)
        {
            if (ally == Controller || ally == null || ally.Health == null || ally.Health.IsDead)
                continue;

            float sqr = (ally.transform.position - transform.position).sqrMagnitude;

            if (sqr > searchSqr)
                continue;

            allyCenter += ally.transform.position;
            allyCount++;

            // Kebutuhan heal: makin rendah HP makin perlu, sedikit dikurangi jarak supaya yang dekat didahulukan.
            float ratio = ally.Health.HealthRatio;

            if (ratio >= healThreshold)
                continue;

            float need = (1f - ratio) - Mathf.Sqrt(sqr) / searchRadius * 0.15f;

            if (need > bestNeed)
            {
                bestNeed = need;
                healTarget = ally;
            }
        }

        if (allyCount > 0)
            allyCenter /= allyCount;
    }

    // ---------- Skor ----------

    // 0.45 sampai 0.95 tergantung parahnya luka rekan. Saat cooldown, tetap mendekat dengan skor lebih rendah.
    private float ScoreHeal()
    {
        if (healTarget == null)
            return 0f;

        float missing = 1f - healTarget.Health.HealthRatio;
        float score = 0.45f + 0.5f * missing;
        return Time.time >= nextHealTime ? score : score * 0.6f;
    }

    private float ScoreFlee()
    {
        if (!Blackboard.IsAware || Blackboard.Player == null)
            return 0f;

        float distance = Blackboard.DistanceToPlayer;

        if (distance >= keepAwayDistance)
            return 0f;

        float closeness = 1f - distance / keepAwayDistance;
        float lowHealth = 1f - Controller.Health.HealthRatio;
        return Mathf.Clamp01(0.5f * closeness + 0.4f * lowHealth + (distance < keepAwayDistance * 0.5f ? 0.3f : 0f));
    }

    private float ScoreAttack()
    {
        if (!Blackboard.CanSeePlayer || Blackboard.DistanceToPlayer > shootRange)
            return 0f;

        return Time.time >= nextShotTime ? 0.4f : 0f;
    }

    private float ScoreFollow()
    {
        return allyCount > 0 ? 0.3f : 0f;
    }

    private float ScoreSearch()
    {
        if (Blackboard.CanSeePlayer || !Blackboard.HasLastKnownPosition || Blackboard.MemoryDuration <= 0f)
            return 0f;

        return 0.25f * Blackboard.MemoryRemaining / Blackboard.MemoryDuration;
    }

    // ---------- Eksekusi ----------

    private void ExecuteHeal()
    {
        search.Cancel();

        if (healTarget == null)
        {
            selector.RequestDecision();
            return;
        }

        SetAction(EnemyAction.Heal);

        Vector3 targetPosition = healTarget.transform.position;
        float distance = FlatDistance(transform.position, targetPosition);
        bool inSight = HasLineOfSight(healTarget.Health.AimPoint);

        if (distance > healRange - 0.5f || !inSight)
        {
            Motor.ClearFacing();
            Motor.MoveTo(targetPosition, 1f, healRange * 0.6f);
            return;
        }

        Motor.Stop();
        Motor.FacePosition(targetPosition);

        if (Time.time < nextHealTime)
            return;

        float healed = healTarget.Health.Heal(healTarget.Health.MaxHealth * healRatio);
        nextHealTime = Time.time + healCooldown;

        if (healed <= 0f)
            return;

        HealsDone++;
        ShowBeam();

        if (Controller.LogStateChanges)
            Debug.Log(name + ": heal " + healTarget.name + " +" + healed.ToString("0") + " HP", this);

        selector.RequestDecision();
    }

    private void ExecuteFlee()
    {
        search.Cancel();
        SetAction(EnemyAction.Flee);

        Vector3 threat = Blackboard.Player != null ? Blackboard.Player.transform.position : Blackboard.LastKnownPosition;
        Vector3 away = transform.position - threat;
        away.y = 0f;
        away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;

        // Kabur menjauhi MC, condong ke arah kelompok supaya tetap bisa menyembuhkan.
        if (allyCount > 0)
        {
            Vector3 toGroup = allyCenter - transform.position;
            toGroup.y = 0f;

            if (toGroup.sqrMagnitude > 0.01f)
                away = (away + toGroup.normalized * 0.5f).normalized;
        }

        if (NavMesh.SamplePosition(transform.position + away * fleeDistance, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            fleePoint = hit.position;

        Motor.ClearFacing();
        Motor.MoveTo(fleePoint, 1.1f, 0.2f);
    }

    private void ExecuteAttack()
    {
        search.Cancel();

        if (!Blackboard.CanSeePlayer || Blackboard.Player == null)
        {
            selector.RequestDecision();
            return;
        }

        SetAction(EnemyAction.Attack);

        PlayerHealth player = Blackboard.Player;
        Motor.Stop();
        Motor.FacePosition(player.transform.position);

        if (Time.time < nextShotTime)
            return;

        nextShotTime = Time.time + Data.AttackCooldown;
        NotifyAttack();
        Fire(player);
        selector.RequestDecision();
    }

    // Berdiri di belakang pusat kelompok, di sisi yang menjauhi MC (atau posisi terakhirnya).
    private void ExecuteFollow()
    {
        search.Cancel();
        SetAction(EnemyAction.FollowGroup);

        Vector3 threat = Blackboard.CanSeePlayer && Blackboard.Player != null
            ? Blackboard.Player.transform.position
            : Blackboard.HasLastKnownPosition ? Blackboard.LastKnownPosition : allyCenter;

        Vector3 behind = allyCenter - threat;
        behind.y = 0f;

        Vector3 point = behind.sqrMagnitude > 0.01f ? allyCenter + behind.normalized * followDistance : allyCenter;

        if (NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            Motor.MoveTo(hit.position, 1f, 0.6f);

        if (Blackboard.CanSeePlayer && Blackboard.Player != null)
            Motor.FacePosition(Blackboard.Player.transform.position);
        else
            Motor.ClearFacing();
    }

    private void ExecuteSearch()
    {
        if (!Blackboard.HasLastKnownPosition)
            return;

        if (!search.IsActive || (search.Target - Blackboard.LastKnownPosition).sqrMagnitude > 4f)
        {
            if (!search.Begin(Blackboard.LastKnownPosition, Data))
            {
                Blackboard.ClearLastKnownPosition();
                return;
            }
        }

        SetAction(EnemyAction.Search);

        if (search.Tick() != NodeState.Running)
            Blackboard.ClearLastKnownPosition();
    }

    private void ExecuteIdle()
    {
        search.Cancel();
        SetAction(EnemyAction.Idle);
        Motor.Stop();
        Motor.ClearFacing();
    }

    // ---------- Tembakan ----------

    private void Fire(PlayerHealth player)
    {
        if (pool == null && !ProjectilePool.TryGet(projectilePoolId, out pool))
        {
            Debug.LogWarning(name + ": ProjectilePool dengan ID '" + projectilePoolId + "' tidak ditemukan di scene.", this);
            nextShotTime = Time.time + 2f;
            return;
        }

        Projectile projectile = pool.Spawn();

        if (projectile == null)
            return;

        Vector3 origin = transform.TransformPoint(muzzleOffset);
        projectile.Launch(pool, origin, player.AimPoint - origin, player, AttackDamage, gameObject, DamageKind.Projectile, null);
    }

    // ---------- Helper ----------

    private bool HasLineOfSight(Vector3 target)
    {
        Vector3 eye = transform.position + Vector3.up * Data.EyeHeight * transform.lossyScale.y;
        return !Physics.Linecast(eye, target, obstacleMask, QueryTriggerInteraction.Ignore);
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    private StringBuilder AppendScore(string label, UtilityAction action)
    {
        bool chosen = selector.Current == action;

        if (chosen)
            builder.Append("<b>");

        builder.Append(label).Append(action.Score.ToString(".00"));

        if (chosen)
            builder.Append("</b>");

        return builder;
    }

    // ---------- Garis heal ----------

    private void CreateBeam()
    {
        GameObject beamObject = new GameObject("HealBeam");
        beamObject.transform.SetParent(transform, false);

        beam = beamObject.AddComponent<LineRenderer>();
        beam.positionCount = 2;
        beam.useWorldSpace = true;
        beam.widthMultiplier = 0.12f;
        beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        beam.receiveShadows = false;
        beam.startColor = beam.endColor = beamColor;

        Shader shader = Shader.Find("Sprites/Default");

        if (shader != null)
            beam.material = new Material(shader);

        beam.enabled = false;
    }

    private void ShowBeam()
    {
        if (beam == null || healTarget == null)
            return;

        beamUntil = Time.time + beamDuration;
        SetBeamPositions(healTarget.Health.AimPoint);
        beam.enabled = true;
    }

    private void SetBeamPositions(Vector3 target)
    {
        beam.SetPosition(0, transform.TransformPoint(muzzleOffset));
        beam.SetPosition(1, target);
    }

    private void HideBeam()
    {
        if (beam != null)
            beam.enabled = false;
    }

    private void OnDestroy()
    {
        if (beam != null && beam.material != null)
            Destroy(beam.material);
    }

    private void OnDrawGizmos()
    {
        if (!drawGizmos)
            return;

        Vector3 center = transform.position + Vector3.up * 0.05f;
        Gizmos.color = new Color(beamColor.r, beamColor.g, beamColor.b, 0.6f);
        GizmoShapes.Circle(center, healRange);
        Gizmos.color = new Color(1f, 0.4f, 0.3f, 0.4f);
        GizmoShapes.Circle(center, keepAwayDistance);

        if (Application.isPlaying && healTarget != null)
        {
            Gizmos.color = beamColor;
            Gizmos.DrawLine(transform.position + Vector3.up, healTarget.transform.position + Vector3.up);
        }
    }
}
