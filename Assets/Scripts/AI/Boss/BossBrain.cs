using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Otak boss: HFSM di atas Behavior Tree Guardian. Menggantikan GuardianBrain di boss lewat Install, jadi pohon
// Guardian (kejar, hadang, pukulan dengan timing Guardian) tetap dipakai di sela serangan khusus.
// Prioritas per tick:
//   1. Mati                                     -> Die (pohon Guardian)
//   2. Aksi terkunci sedang jalan                -> lanjutkan (diperbarui per frame di Update)
//   3. Fase berganti                            -> Phase Shift (kebal, teriakan, gelombang dorong)
//   4. Jeda serangan habis dan ada serangan sah  -> pilih serangan fase ini dengan bobot dari aliran PCG Boss,
//                                                   tidak boleh sama dengan serangan sebelumnya
//   5. Lainnya                                  -> pohon Guardian: kejar MC dan pukul
// Serangan khusus tidak dimulai di tengah pukulan, supaya animasi pukulan tidak terpotong.
// Boss tidak memakai token serangan, jadi token tetap untuk musuh panggilannya.
public class BossBrain : GuardianBrain
{
    public static BossBrain Current { get; private set; }

    private readonly List<BossGroundMarker> markers = new List<BossGroundMarker>();
    private readonly List<BossAttackEntry> candidates = new List<BossAttackEntry>();

    private BossController boss;
    private BossSlamMove slam;
    private BossChargeMove charge;
    private BossShockwaveMove shockwave;
    private BossSummonMove summon;
    private BossPhaseShiftMove phaseShift;
    private BossMove current;
    private BossAttackType? currentAttack;
    private BossAttackType? lastAttack;
    private float nextAttackTime;
    private bool phaseShiftPending;
    private int summonPhase;
    private string lastChoice = string.Empty;

    public BossTuning Tuning { get; private set; }

    public BossAnimator Anim { get; private set; }

    public BossArena Arena { get; private set; }

    public SeededRandom Random { get; private set; }

    public BossController Boss => boss;

    public EnemyHealth BossHealth => Controller != null ? Controller.Health : null;

    public EnemyMotor BodyMotor => Motor;

    public PlayerHealth Player => Blackboard != null && Blackboard.Player != null ? Blackboard.Player : PlayerHealth.Current;

    public float Scale => boss != null && boss.Data != null ? boss.Data.scale : 1f;

    public Color AuraColor => boss != null && boss.Aura != null ? boss.Aura.CurrentColor : Color.white;

    // Damage pukulan boss (role dasar x pengali boss x pengali floor). Serangan khusus = nilai ini x pengali BossTuning.
    public float AttackPower => AttackDamage;

    public bool IsBossEnraged => boss != null && boss.IsEnraged;

    // Dimatikan dari panel debug supaya serangan bisa diuji satu per satu lewat tombol.
    public bool AutoAttack { get; set; } = true;

    // Pengali durasi telegraph dari DDA: durasi Ground Slam DifficultyModel dibagi nilainya di BossTuning, serangan lain
    // ikut berskala sama. Dibaca setiap serangan, jadi ganti mode DDA (F4) langsung berlaku. 1 = DDA mati.
    public float TelegraphScale
    {
        get
        {
            DifficultyModel model = DifficultyModel.Current;
            float seconds = model != null ? model.BossTelegraphSeconds : 0f;
            return seconds > 0f && Tuning != null && Tuning.slamTelegraph > 0.01f ? seconds / Tuning.slamTelegraph : 1f;
        }
    }

    // Tambahan jumlah musuh Summon dari DDA.
    public int SummonBonus => DifficultyModel.Current != null ? DifficultyModel.Current.BossSummonBonus : 0;

    // Jumlah musuh yang sudah dipanggil boss ini (untuk CSV).
    public int SummonedTotal { get; private set; }

    public void RecordSummon(int count)
    {
        SummonedTotal += Mathf.Max(0, count);
    }

    public BossMove CurrentMove => current;

    public BossAttackType? LastAttack => lastAttack;

    public float CooldownRemaining => Mathf.Max(0f, nextAttackTime - Time.time);

    public bool SummonUsedThisPhase => boss != null && summonPhase == boss.Phase;

    public string LastChoice => lastChoice;

    public override string BrainName => "BT/Boss";

    public override bool IsActionLocked => current != null;

    protected override float ChaseSpeedMultiplier => IsBossEnraged && Tuning != null ? Tuning.enrageSpeed : 1f;

    protected override float ReachMultiplier => Scale;

    protected override bool UsesAttackTokens => false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Current = null;
    }

    // Mengganti GuardianBrain di musuh ini dengan BossBrain. Pengaturan Guardian (Role Data, leash) tetap dipakai.
    public static BossBrain Install(EnemyController controller)
    {
        if (controller == null)
            return null;

        if (controller.Brain is BossBrain existing)
            return existing;

        BossBrain brain = controller.gameObject.AddComponent<BossBrain>();
        controller.ReplaceBrain(brain);
        return brain;
    }

    public void Bind(BossController bossController, BossArena arena)
    {
        boss = bossController;
        Arena = arena ?? new BossArena();
        Random = Arena.Random ?? new SeededRandom(System.Environment.TickCount);
        Arena.Random = Random;
        Tuning = BossTuning.Load();
        Anim = new BossAnimator(GetComponentInChildren<Animator>());

        slam = new BossSlamMove(this);
        charge = new BossChargeMove(this);
        shockwave = new BossShockwaveMove(this);
        summon = new BossSummonMove(this);
        phaseShift = new BossPhaseShiftMove(this);

        if (boss != null)
        {
            boss.PhaseChanged -= HandlePhaseChanged;
            boss.PhaseChanged += HandlePhaseChanged;
        }

        nextAttackTime = Time.time + Tuning.firstAttackDelay;
        Current = this;
        BossDebugPanel.Ensure();

        string missing = Anim.MissingReport();

        if (missing.Length > 0)
            Debug.LogWarning("BossBrain: Animator boss belum lengkap (" + missing + "). Jalankan MathGate > Boss > Setup Boss Animator.", this);
    }

    // ---------- Tick (0,1-0,2 s) ----------

    public override void Tick(float deltaTime)
    {
        if (boss == null || Controller.Health.IsDead)
        {
            base.Tick(deltaTime);
            return;
        }

        if (current != null)
        {
            SetAction(current.Action);
            return;
        }

        if (phaseShiftPending)
        {
            phaseShiftPending = false;
            StartMove(phaseShift, null);
            return;
        }

        if (AutoAttack && Time.time >= nextAttackTime && CanStartSpecial() && TryChooseAttack(out BossAttackType type))
        {
            StartAttack(type);
            return;
        }

        base.Tick(deltaTime);
    }

    // Aksi terkunci diperbarui per frame supaya lompatan dan terjangan halus.
    protected override void Update()
    {
        base.Update();

        if (current == null || Controller == null)
            return;

        if (Controller.Health.IsDead)
        {
            AbortMove();
            return;
        }

        // Phase Shift menunggu bagian yang tidak boleh dipotong (melayang, menerjang) selesai.
        if (phaseShiftPending && current != phaseShift && current.CanBeInterrupted)
        {
            AbortMove();
            return;
        }

        if (current.Update())
            FinishMove();
    }

    private bool CanStartSpecial()
    {
        return Player != null && !Player.IsDead && !IsSwinging && Motor.IsReady && !Motor.IsBusyJumping &&
               Time.time >= LastSwingResolveTime + Tuning.afterSwingDelay;
    }

    // ---------- Pilihan serangan ----------

    private bool TryChooseAttack(out BossAttackType type)
    {
        type = BossAttackType.GroundSlam;
        candidates.Clear();

        BossAttackEntry[] attacks = boss.Data != null ? boss.Data.attacks : null;

        if (attacks == null)
            return false;

        float total = 0f;

        foreach (BossAttackEntry entry in attacks)
        {
            if (entry == null || entry.weight <= 0f || entry.fromPhase > boss.Phase || !IsAvailable(entry.type))
                continue;

            candidates.Add(entry);
        }

        // Serangan yang sama tidak boleh dua kali berturut-turut, kecuali hanya itu yang sah.
        if (candidates.Count > 1 && lastAttack.HasValue)
            candidates.RemoveAll(entry => entry.type == lastAttack.Value);

        foreach (BossAttackEntry entry in candidates)
            total += entry.weight;

        if (candidates.Count == 0 || total <= 0f)
        {
            nextAttackTime = Time.time + 0.5f;
            return false;
        }

        float roll = Random.Value * total;
        type = candidates[candidates.Count - 1].type;

        foreach (BossAttackEntry entry in candidates)
        {
            roll -= entry.weight;

            if (roll <= 0f)
            {
                type = entry.type;
                break;
            }
        }

        lastChoice = DescribeChoice(type, total);
        return true;
    }

    // Syarat jarak dan keadaan tiap serangan.
    public bool IsAvailable(BossAttackType type)
    {
        PlayerHealth player = Player;

        if (player == null || player.IsDead || Tuning == null)
            return false;

        Vector3 offset = player.transform.position - transform.position;
        offset.y = 0f;
        float distance = offset.magnitude;

        switch (type)
        {
            case BossAttackType.GroundSlam:
                return distance >= Tuning.slamMinRange && distance <= Tuning.slamMaxRange;

            case BossAttackType.Charge:
                return distance >= Tuning.chargeMinRange && distance > 0.01f &&
                       charge.LaneLength(transform.position, offset / distance) >= distance - 1f;

            case BossAttackType.Shockwave:
                return distance <= Tuning.shockwaveMaxRadius - 1f;

            case BossAttackType.Summon:
                return !SummonUsedThisPhase && Arena.CanSummon && boss.Data != null && boss.Data.addsRoles != null &&
                       boss.Data.addsRoles.Length > 0 && summon.Room() > 0;

            default:
                return false;
        }
    }

    private string DescribeChoice(BossAttackType chosen, float total)
    {
        StringBuilder text = new StringBuilder();

        foreach (BossAttackEntry entry in candidates)
        {
            if (text.Length > 0)
                text.Append(", ");

            text.Append(entry.type == chosen ? "<b>" : string.Empty).Append(ShortName(entry.type)).Append(' ')
                .Append(Mathf.RoundToInt(entry.weight / total * 100f)).Append('%').Append(entry.type == chosen ? "</b>" : string.Empty);
        }

        return text.ToString();
    }

    public static string ShortName(BossAttackType type)
    {
        switch (type)
        {
            case BossAttackType.GroundSlam: return "Slam";
            case BossAttackType.Charge: return "Charge";
            case BossAttackType.Shockwave: return "Shockwave";
            case BossAttackType.Summon: return "Summon";
            default: return type.ToString();
        }
    }

    // ---------- Menjalankan aksi ----------

    private void StartAttack(BossAttackType type)
    {
        if (type == BossAttackType.Summon)
            summonPhase = boss.Phase;

        StartMove(MoveFor(type), type);
    }

    private BossMove MoveFor(BossAttackType type)
    {
        switch (type)
        {
            case BossAttackType.Charge: return charge;
            case BossAttackType.Shockwave: return shockwave;
            case BossAttackType.Summon: return summon;
            default: return slam;
        }
    }

    private void StartMove(BossMove move, BossAttackType? type)
    {
        CancelSwing();
        Motor.Stop();
        Motor.ClearFacing();

        current = move;
        currentAttack = type;
        move.Begin();
        SetAction(move.Action);

        if (Controller.LogStateChanges)
            Debug.Log(name + ": " + move.Name + (type.HasValue ? string.Empty : " (fase " + (boss != null ? boss.Phase : 0) + ")"), this);
    }

    private void FinishMove()
    {
        if (currentAttack.HasValue)
            lastAttack = currentAttack;

        current = null;
        currentAttack = null;
        Anim.Stop(Tuning.blendOut);
        Motor.ClearFacing();

        float cooldown = boss != null && boss.Data != null ? boss.Data.attackCooldown : 2.5f;
        nextAttackTime = Time.time + cooldown * (IsBossEnraged ? Tuning.enrageCooldown : 1f);
    }

    private void AbortMove()
    {
        if (current == null)
            return;

        current.Abort();
        current = null;
        currentAttack = null;
        Anim.Stop(Tuning.blendOut);
        Motor.ClearFacing();
        nextAttackTime = Mathf.Max(nextAttackTime, Time.time + 1f);

        // Abort menyalakan agent lagi. Boss yang mati tetap tanpa agent, seperti musuh lain.
        if (Controller.Health.IsDead)
            Motor.SetAgentEnabled(false);
    }

    private void HandlePhaseChanged(int phase)
    {
        if (Controller == null || Controller.Health.IsDead)
            return;

        phaseShiftPending = true;
    }

    // ---------- Dipakai aksi ----------

    public float TelegraphTime(float baseTime)
    {
        return Mathf.Max(0.3f, baseTime * TelegraphScale);
    }

    public BossGroundMarker NewMarker(string markerName)
    {
        BossGroundMarker marker = BossGroundMarker.Create(markerName);
        markers.Add(marker);
        return marker;
    }

    public void HitPlayer(float multiplier, DamageKind kind)
    {
        PlayerHealth player = Player;

        if (player == null || player.IsDead || multiplier <= 0f)
            return;

        player.TakeDamage(new DamageInfo(AttackDamage * multiplier, gameObject, player.AimPoint, kind));
    }

    public void PushPlayer(Vector3 direction, float speed)
    {
        PlayerHealth player = Player;
        PlayerMotor motor = player != null ? player.GetComponent<PlayerMotor>() : null;

        if (motor != null)
            motor.Push(direction * speed);
    }

    public void SetImmune(bool value)
    {
        Controller.Health.IsInvulnerable = value;

        if (boss != null)
            boss.IsImmune = value;
    }

    // Masuk Enrage jika fase sekarang sudah mencapai fase Enrage BossData.
    public void CheckEnrage()
    {
        if (boss == null || boss.Data == null || boss.IsEnraged)
            return;

        int enragePhase = boss.Data.EnragePhase;

        if (enragePhase > 0 && boss.Phase >= enragePhase)
        {
            boss.IsEnraged = true;
            Debug.Log(name + ": ENRAGE (speed x" + Tuning.enrageSpeed.ToString("0.0#") + ", jeda x" +
                      Tuning.enrageCooldown.ToString("0.0#") + ", slam " + Tuning.enrageSlamRepeats + "x)", this);
        }
    }

    // ---------- Tombol debug ----------

    // Memaksa satu serangan sekarang, tanpa syarat fase, jeda, dan jarak. Aksi yang sedang jalan dibatalkan.
    public void DebugTrigger(BossAttackType type)
    {
        if (Controller == null || Controller.Health.IsDead || Player == null)
            return;

        AbortMove();
        lastChoice = ShortName(type) + " (tombol debug)";
        StartMove(MoveFor(type), type);
    }

    public void DebugPhaseShift()
    {
        if (Controller == null || Controller.Health.IsDead)
            return;

        AbortMove();
        StartMove(phaseShift, null);
    }

    public void DebugToggleEnrage()
    {
        if (boss != null)
            boss.IsEnraged = !boss.IsEnraged;
    }

    // ---------- Siklus hidup ----------

    public override void OnDied()
    {
        AbortMove();
        SetImmune(false);
        base.OnDied();
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();

        if (boss != null)
            boss.PhaseChanged -= HandlePhaseChanged;

        foreach (BossGroundMarker marker in markers)
        {
            if (marker != null)
                Destroy(marker.gameObject);
        }

        markers.Clear();

        if (Current == this)
            Current = null;
    }

    public override string DebugDetail
    {
        get
        {
            string flags = (boss != null && boss.IsImmune ? " <color=#ffffff>KEBAL</color>" : string.Empty) +
                           (IsBossEnraged ? " <color=#ff5050>ENRAGE</color>" : string.Empty) +
                           (AutoAttack ? string.Empty : " <color=#aaaaaa>auto mati</color>");

            if (current != null)
                return "<color=#ffaa33>" + current.Name + " · " + current.Stage +
                       (current.StageDuration > 0f ? " " + current.StageRemaining.ToString("0.0") + "s" : string.Empty) + "</color>" + flags;

            return "fase " + (boss != null ? boss.Phase : 1) + "  jeda " + CooldownRemaining.ToString("0.0") + "s" + flags +
                   (IsSwinging ? "  " + base.DebugDetail : string.Empty);
        }
    }
}
