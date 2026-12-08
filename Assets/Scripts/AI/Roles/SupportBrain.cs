using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.AI;

// Support. Penyembuh rekan dengan tembakan lemah, Utility AI. Tiap keputusan, aksi dengan skor tertinggi dipilih:
//   Heal         ada rekan terluka (HP < Heal Threshold) dalam Search Radius. Makin parah lukanya, makin tinggi.
//   Flee         MC terlalu dekat (di bawah Keep Away Distance), lebih tinggi saat HP Support rendah.
//   Attack       MC terlihat dalam Shoot Range dan tembakan siap. Damage kecil dari Role Data.
//   FollowGroup  ada rekan hidup: berdiri di belakang kelompok, di sisi yang menjauhi MC.
//   Search       punya posisi terakhir MC tapi tidak melihatnya, kesabaran meluruh seperti Shooter.
//   Idle         cadangan.
// Heal adalah cast tiga tahap yang terlihat dan bisa diganggu (aksi Heal terkunci sampai selesai):
//   1. Cast     Support berhenti, menghadap rekan, trigger Heal di Animator, lingkaran sihir di kaki, penanda plus di
//               atas kepala rekan.
//   2. Release  heal diterapkan saat animation event OnHealRelease (lewat SupportAnimationEvents di model).
//               Tanpa event, timer Heal Cast Time yang dipakai. Beam ke rekan, efek pulih di rekan, angka hijau.
//   3. Recover  jeda singkat, lalu kembali ke keputusan utility.
// Counterplay: cast batal jika Support menerima damage >= Cancel Damage Ratio x MaxHP selama cast, atau terkena
// Aura Burst. Cast batal = cooldown heal tetap berjalan setengah.
// Support tidak memakai token serangan dan tidak masuk slot pengepungan, karena tembakannya lemah.
public class SupportBrain : EnemyBrain
{
    private enum CastPhase
    {
        None,
        Cast,
        Recover
    }

    [Header("Heal")]
    // Rekan di bawah rasio HP ini dianggap butuh heal.
    [SerializeField, Range(0.1f, 1f)] private float healThreshold = 0.8f;
    // Heal satu kali = rasio ini x MaxHP rekan.
    [SerializeField, Range(0.01f, 1f)] private float healRatio = 0.2f;
    [SerializeField, Min(0.1f)] private float healCooldown = 3f;
    [SerializeField, Min(1f)] private float healRange = 8f;
    // Rekan terluka dicari sejauh ini.
    [SerializeField, Min(1f)] private float searchRadius = 16f;

    [Header("Cast Heal")]
    // Lama cast sampai heal dilepas. Samakan dengan waktu animation event OnHealRelease di klip Magic Heal.
    [SerializeField, Min(0.05f)] private float healCastTime = 0.8f;
    [SerializeField, Min(0f)] private float healRecoverTime = 0.3f;
    // Batas tunggu event setelah Heal Cast Time, jika animasi memakai event tapi event-nya tidak sampai.
    [SerializeField, Min(0f)] private float releaseEventGrace = 0.6f;
    // Cast batal jika damage selama cast mencapai rasio MaxHP Support ini. Aura Burst selalu membatalkan.
    [SerializeField, Range(0.01f, 1f)] private float cancelDamageRatio = 0.15f;

    [Header("VFX")]
    // Diisi menu Editor Setup Support Model. Kosong = efek itu dilewati.
    [SerializeField] private GameObject castEffect;
    [SerializeField] private GameObject healedEffect;
    [SerializeField] private GameObject cancelEffect;
    [SerializeField] private Color castColor = new Color(0.3f, 1f, 0.45f, 1f);
    [SerializeField] private Color healedColor = new Color(0.7f, 1f, 0.35f, 1f);
    [SerializeField] private Color cancelColor = new Color(0.6f, 0.6f, 0.6f, 1f);
    [SerializeField, Min(0.05f)] private float castEffectScale = 0.6f;
    [SerializeField] private Color beamColor = new Color(0.4f, 1f, 0.5f, 0.9f);
    [SerializeField, Min(0.01f)] private float beamWidth = 0.15f;
    [SerializeField, Min(0.05f)] private float beamDuration = 0.35f;
    [SerializeField] private float beamScrollSpeed = 4f;
    // Penanda plus di atas kepala rekan yang sedang di-cast.
    [SerializeField] private float markerHeight = 0.9f;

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
    private EnemyAnimationDriver animationDriver;
    private int obstacleMask;
    private float nextHealTime;
    private float nextShotTime;

    // Konteks yang dihitung ulang setiap tick.
    private EnemyController healTarget;
    private Vector3 allyCenter;
    private int allyCount;
    private Vector3 fleePoint;

    // Cast heal yang sedang berjalan.
    private CastPhase phase = CastPhase.None;
    private EnemyController castTarget;
    private float phaseStart;
    private float damageDuringCast;
    private bool releasePending;
    // Pernah menerima animation event, jadi release menunggu event (dengan batas Release Event Grace).
    private bool eventDriven;

    private LineRenderer beam;
    private Material beamMaterial;
    private Texture2D beamTexture;
    private float beamUntil;
    private EnemyController beamTarget;
    private TextMeshPro marker;

    // Dikirim setiap heal berhasil diterapkan. Dipakai PlayerPerformanceTracker untuk CSV DDA.
    public static event Action<SupportBrain, EnemyController, float> AnyHealLanded;

    public override string BrainName => "Utility/Support";

    public override bool IsScanning => search != null && search.CurrentPhase == SearchRoutine.Phase.Scan;

    // Dibaca AI Debug overlay.
    public EnemyController HealTarget => phase != CastPhase.None ? castTarget : healTarget;

    public bool IsCasting => phase == CastPhase.Cast;

    public int HealsDone { get; private set; }

    public int CastsCancelled { get; private set; }

    public override string DebugDetail
    {
        get
        {
            if (selector == null)
                return string.Empty;

            builder.Clear();

            if (phase == CastPhase.Cast)
            {
                builder.Append("<color=#66ff88>Heal: cast ").Append((Time.time - phaseStart).ToString("0.0")).Append('/')
                    .Append(healCastTime.ToString("0.0")).Append(" -> ").Append(castTarget != null ? castTarget.name : "-")
                    .Append("</color>  dmg ").Append(damageDuringCast.ToString("0")).Append('/')
                    .Append((Controller.Health.MaxHealth * cancelDamageRatio).ToString("0")).Append('\n');
            }
            else if (phase == CastPhase.Recover)
            {
                builder.Append("Heal: recover\n");
            }

            AppendScore("H", healAction).Append(' ');
            AppendScore("F", fleeAction).Append(' ');
            AppendScore("A", attackAction).Append('\n');
            AppendScore("G", followAction).Append(' ');
            AppendScore("S", searchAction);

            if (phase == CastPhase.None && healTarget != null)
                builder.Append("  target ").Append(healTarget.name).Append(' ').Append(Mathf.RoundToInt(healTarget.Health.HealthRatio * 100f)).Append('%');

            builder.Append("  heal ").Append(HealsDone).Append(", batal ").Append(CastsCancelled);
            return builder.ToString();
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        AnyHealLanded = null;
    }

    public override void Initialize(EnemyController controller)
    {
        base.Initialize(controller);

        search = new SearchRoutine(Motor, transform);
        obstacleMask = GameLayers.ObstacleMask;
        animationDriver = GetComponent<EnemyAnimationDriver>();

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

        Controller.Health.Damaged += HandleDamaged;

        CreateBeam();
        CreateMarker();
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

        if (phase == CastPhase.Cast)
            EndCast();

        phase = CastPhase.None;
        HideBeam();
        base.OnDied();
    }

    // Cast dan beam berjalan per frame, walau brain hanya tick 0,1-0,2 s.
    private void Update()
    {
        if (phase == CastPhase.Cast)
            UpdateCast();
        else if (phase == CastPhase.Recover && Time.time - phaseStart >= healRecoverTime)
        {
            phase = CastPhase.None;
            selector.RequestDecision();
        }

        UpdateBeam();
        UpdateMarker();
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

    // Selama cast atau recover, Heal terkunci (skor 1). Selain itu 0,45 sampai 0,95 tergantung parahnya luka rekan,
    // dan lebih rendah saat cooldown (tetap mendekat).
    private float ScoreHeal()
    {
        if (phase != CastPhase.None)
            return 1f;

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

    // ---------- Heal ----------

    private void ExecuteHeal()
    {
        search.Cancel();
        SetAction(EnemyAction.Heal);

        // Cast dan recover dijalankan di Update. Di sini hanya menahan posisi dan arah hadap.
        if (phase != CastPhase.None)
        {
            Motor.Stop();

            if (castTarget != null)
                Motor.FacePosition(castTarget.transform.position);

            return;
        }

        if (healTarget == null)
        {
            selector.RequestDecision();
            return;
        }

        Vector3 targetPosition = healTarget.transform.position;
        float distance = FlatDistance(transform.position, targetPosition);

        if (distance > healRange - 0.5f || !HasLineOfSight(healTarget.Health.AimPoint))
        {
            Motor.ClearFacing();
            Motor.MoveTo(targetPosition, 1f, healRange * 0.6f);
            return;
        }

        Motor.Stop();
        Motor.FacePosition(targetPosition);

        if (Time.time >= nextHealTime)
            BeginCast(healTarget);
    }

    private void BeginCast(EnemyController target)
    {
        phase = CastPhase.Cast;
        castTarget = target;
        phaseStart = Time.time;
        damageDuringCast = 0f;
        releasePending = false;

        if (animationDriver != null)
            animationDriver.PlayTrigger(AnimParams.HealHash);

        SpawnTinted(castEffect, transform.position + Vector3.up * 0.05f, Quaternion.identity, castEffectScale, castColor);

        if (Controller.LogStateChanges)
            Debug.Log(name + ": cast heal -> " + target.name, this);
    }

    private void UpdateCast()
    {
        if (castTarget == null || castTarget.Health == null || castTarget.Health.IsDead)
        {
            CancelCast("target mati");
            return;
        }

        float elapsed = Time.time - phaseStart;

        // Tanpa event animasi: timer. Dengan event: tunggu event, dengan batas waktu sebagai pengaman.
        bool release = releasePending ||
                       (!eventDriven && elapsed >= healCastTime) ||
                       (eventDriven && elapsed >= healCastTime + releaseEventGrace);

        if (release)
            ReleaseHeal();
    }

    // Dipanggil SupportAnimationEvents saat event OnHealRelease di klip Magic Heal.
    public void HandleHealReleaseEvent()
    {
        eventDriven = true;

        if (phase == CastPhase.Cast)
            releasePending = true;
    }

    private void ReleaseHeal()
    {
        EnemyController target = castTarget;
        EndCast();

        phase = CastPhase.Recover;
        phaseStart = Time.time;
        nextHealTime = Time.time + healCooldown;

        float healed = target.Health.Heal(target.Health.MaxHealth * healRatio);

        if (healed <= 0f)
            return;

        HealsDone++;
        ShowBeam(target);
        SpawnTinted(healedEffect, target.transform.position + Vector3.up * 0.1f, Quaternion.identity, 1f, healedColor);
        AnyHealLanded?.Invoke(this, target, healed);

        if (Controller.LogStateChanges)
            Debug.Log(name + ": heal " + target.name + " +" + healed.ToString("0") + " HP", this);
    }

    private void CancelCast(string reason)
    {
        if (phase != CastPhase.Cast)
            return;

        EndCast();
        CastsCancelled++;

        phase = CastPhase.Recover;
        phaseStart = Time.time;
        // Cast batal: cooldown tetap berjalan setengah.
        nextHealTime = Time.time + healCooldown * 0.5f;

        SpawnTinted(cancelEffect, transform.position + Vector3.up * 1f, Quaternion.identity, 0.5f, cancelColor);

        if (Controller.LogStateChanges)
            Debug.Log(name + ": cast heal batal (" + reason + ")", this);
    }

    private void EndCast()
    {
        castTarget = null;
        releasePending = false;
    }

    // Counterplay: damage besar atau Aura Burst membatalkan cast.
    private void HandleDamaged(float amount, DamageInfo info)
    {
        if (phase != CastPhase.Cast)
            return;

        if (info.kind == DamageKind.Burst)
        {
            CancelCast("Aura Burst");
            return;
        }

        damageDuringCast += amount;

        if (damageDuringCast >= Controller.Health.MaxHealth * cancelDamageRatio)
            CancelCast("damage " + damageDuringCast.ToString("0"));
    }

    // ---------- Aksi lain ----------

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

    // ---------- VFX ----------

    // Efek dari pool, partikelnya diwarnai. Warna dipasang ulang setiap spawn karena salinan di pool dipakai bergantian.
    private static void SpawnTinted(GameObject prefab, Vector3 position, Quaternion rotation, float scale, Color color)
    {
        PooledEffect effect = EffectPool.Spawn(prefab, position, rotation, scale);

        if (effect == null)
            return;

        foreach (ParticleSystem system in effect.GetComponentsInChildren<ParticleSystem>(true))
        {
            ParticleSystem.MainModule main = system.main;
            main.startColor = color;
        }
    }

    // Beam: LineRenderer bertekstur garis-garis yang bergulir ke arah rekan, memudar selama Beam Duration.
    private void CreateBeam()
    {
        GameObject beamObject = new GameObject("HealBeam");
        beamObject.transform.SetParent(transform, false);

        beam = beamObject.AddComponent<LineRenderer>();
        beam.positionCount = 2;
        beam.useWorldSpace = true;
        beam.widthMultiplier = beamWidth;
        beam.textureMode = LineTextureMode.Tile;
        beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        beam.receiveShadows = false;

        Shader shader = Shader.Find("Sprites/Default");

        if (shader != null)
        {
            beamTexture = CreateBeamTexture();
            beamMaterial = new Material(shader) { mainTexture = beamTexture };
            beam.material = beamMaterial;
        }

        beam.enabled = false;
    }

    private static Texture2D CreateBeamTexture()
    {
        const int width = 32;
        Texture2D texture = new Texture2D(width, 4, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave
        };

        for (int x = 0; x < width; x++)
        {
            float wave = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(x / (float)width * Mathf.PI));

            for (int y = 0; y < 4; y++)
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, wave));
        }

        texture.Apply();
        return texture;
    }

    private void ShowBeam(EnemyController target)
    {
        if (beam == null || target == null)
            return;

        beamTarget = target;
        beamUntil = Time.time + beamDuration;
        beam.enabled = true;
        UpdateBeam();
    }

    private void UpdateBeam()
    {
        if (beam == null || !beam.enabled)
            return;

        if (Time.time >= beamUntil || beamTarget == null || beamTarget.Health == null)
        {
            HideBeam();
            return;
        }

        Vector3 from = transform.TransformPoint(muzzleOffset);
        Vector3 to = beamTarget.Health.AimPoint;
        beam.SetPosition(0, from);
        beam.SetPosition(1, to);

        float fade = Mathf.Clamp01((beamUntil - Time.time) / beamDuration);
        Color color = new Color(beamColor.r, beamColor.g, beamColor.b, beamColor.a * fade);
        beam.startColor = beam.endColor = color;

        if (beamMaterial != null)
            beamMaterial.mainTextureOffset = new Vector2(-Time.time * beamScrollSpeed, 0f);
    }

    private void HideBeam()
    {
        if (beam != null)
            beam.enabled = false;

        beamTarget = null;
    }

    // Penanda "+" hijau di atas kepala rekan yang sedang di-cast, menghadap kamera.
    private void CreateMarker()
    {
        GameObject markerObject = new GameObject("HealTargetMarker");
        markerObject.transform.SetParent(transform, false);

        marker = markerObject.AddComponent<TextMeshPro>();
        marker.text = "+";
        marker.fontSize = 8f;
        marker.fontStyle = FontStyles.Bold;
        marker.alignment = TextAlignmentOptions.Center;
        marker.color = castColor;
        marker.outlineWidth = 0.25f;
        marker.outlineColor = new Color32(0, 40, 0, 255);
        markerObject.SetActive(false);
    }

    private void UpdateMarker()
    {
        if (marker == null)
            return;

        bool show = phase == CastPhase.Cast && castTarget != null;

        if (marker.gameObject.activeSelf != show)
            marker.gameObject.SetActive(show);

        if (!show)
            return;

        Camera cam = Camera.main;
        Vector3 head = castTarget.Perception != null
            ? castTarget.Perception.EyePosition
            : castTarget.transform.position + Vector3.up * 2f;

        marker.transform.position = head + Vector3.up * markerHeight + Vector3.up * Mathf.Sin(Time.time * 6f) * 0.08f;

        if (cam != null)
            marker.transform.rotation = cam.transform.rotation;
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

    private void OnDestroy()
    {
        if (Controller != null && Controller.Health != null)
            Controller.Health.Damaged -= HandleDamaged;

        if (beamMaterial != null)
            Destroy(beamMaterial);

        if (beamTexture != null)
            Destroy(beamTexture);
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

        EnemyController target = HealTarget;

        if (Application.isPlaying && target != null)
        {
            Gizmos.color = phase == CastPhase.Cast ? Color.white : beamColor;
            Gizmos.DrawLine(transform.position + Vector3.up, target.transform.position + Vector3.up);
        }
    }
}
