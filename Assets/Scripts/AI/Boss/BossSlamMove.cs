using UnityEngine;
using UnityEngine.AI;

// Ground Slam. Lingkaran merah muncul di posisi MC (dikunci saat muncul), boss ancang-ancang, melompat dalam lintasan
// parabola, lalu mendarat tepat saat isian lingkaran penuh. MC di dalam lingkaran saat itu terkena damage.
// Klip JumpAttack dipotong: ancang-ancang sampai kaki lepas (jumpTakeoffTime), melayang sampai mendarat (jumpImpactTime).
// Enrage: slam kedua langsung menyusul dengan telegraph lebih pendek, menarget posisi MC yang baru.
public class BossSlamMove : BossMove
{
    private BossGroundMarker marker;
    private Vector3 target;
    private Vector3 leapStart;
    private float telegraphStart;
    private float telegraphTotal;
    private float windup;
    private int slamsLeft;
    private bool airborne;

    public BossSlamMove(BossBrain brain) : base(brain)
    {
    }

    public override string Name => "Ground Slam";

    public override EnemyAction Action => EnemyAction.BossSlam;

    public override bool CanBeInterrupted => !airborne;

    public Vector3 Target => target;

    public override void Begin()
    {
        if (marker == null)
            marker = brain.NewMarker("BossSlamTelegraph");

        slamsLeft = brain.IsBossEnraged ? Mathf.Max(1, Tuning.enrageSlamRepeats) : 1;
        StartTelegraph(brain.TelegraphTime(Tuning.slamTelegraph), true);
    }

    private void StartTelegraph(float total, bool fromIdle)
    {
        PlayerHealth player = brain.Player;
        Vector3 origin = Body.position;
        Vector3 aim = player != null ? player.transform.position : origin + Body.forward * 4f;
        Vector3 offset = Flat(aim - origin);

        if (offset.magnitude > Tuning.slamMaxRange)
            aim = origin + offset.normalized * Tuning.slamMaxRange;

        target = NavMesh.SamplePosition(aim, out NavMeshHit hit, 2.5f, NavMesh.AllAreas) ? hit.position : origin;

        telegraphTotal = Mathf.Max(Tuning.slamAirTime + 0.05f, total);
        windup = telegraphTotal - Tuning.slamAirTime;
        telegraphStart = Time.time;
        airborne = false;

        brain.BodyMotor.Stop();
        brain.BodyMotor.FacePosition(target);

        float takeoff = Tuning.jumpTakeoffTime;
        float from = Mathf.Max(0f, takeoff - windup);
        brain.Anim.Play(BossAnimator.SlamState, from, takeoff, windup, fromIdle ? Tuning.blendIn : 0.08f);

        EnterStage("ancang", windup);
    }

    public override bool Update()
    {
        float progress = Mathf.Clamp01((Time.time - telegraphStart) / telegraphTotal);

        if (Stage != "pulih")
            marker.Disc(target, Tuning.slamRadius, progress, Tuning.dangerColor, Pulse(progress));

        switch (Stage)
        {
            case "ancang":
                brain.BodyMotor.FacePosition(target);

                if (StageTime >= windup)
                    StartLeap();

                return false;

            case "melayang":
                UpdateLeap();
                return false;

            default:
                return StageTime >= StageDuration;
        }
    }

    private void StartLeap()
    {
        leapStart = Body.position;
        airborne = true;

        Vector3 direction = Flat(target - leapStart);

        if (direction.sqrMagnitude > 0.0001f)
            Body.rotation = Quaternion.LookRotation(direction);

        brain.BodyMotor.SetAgentEnabled(false);
        brain.Anim.Continue(Tuning.jumpTakeoffTime, Tuning.jumpImpactTime, Tuning.slamAirTime);
        SfxManager.Play(SfxCue.ChargerLunge);

        EnterStage("melayang", Tuning.slamAirTime);
    }

    private void UpdateLeap()
    {
        float t = Mathf.Clamp01(StageTime / Tuning.slamAirTime);
        Vector3 position = Vector3.Lerp(leapStart, target, t);
        position.y += Tuning.slamHeight * 4f * t * (1f - t);
        Body.position = position;

        if (t >= 1f)
            Land();
    }

    private void Land()
    {
        Body.position = target;
        airborne = false;
        brain.BodyMotor.SetAgentEnabled(true);
        brain.BodyMotor.Stop();
        marker.Hide();

        SfxManager.Play(SfxCue.GuardianHit);
        BossWave.Spawn(brain.BossHealth, target, 0.4f, 16f, Tuning.slamRadius + 0.6f, 0.5f, 0f, 0f, 0f, 0f, Tuning.dangerColor);

        PlayerHealth player = brain.Player;

        if (player != null && !player.IsDead)
        {
            Vector3 offset = Flat(player.transform.position - target);

            if (offset.magnitude <= Tuning.slamRadius)
            {
                brain.HitPlayer(Tuning.slamDamage, DamageKind.Melee);
                brain.PushPlayer(offset.sqrMagnitude > 0.01f ? offset.normalized : Body.forward, 6f);
            }
        }

        slamsLeft--;

        if (slamsLeft > 0)
        {
            StartTelegraph(brain.TelegraphTime(Tuning.slamRepeatTelegraph), false);
            return;
        }

        brain.Anim.Continue(Tuning.jumpImpactTime, Tuning.jumpImpactTime + Tuning.slamRecover, Tuning.slamRecover);
        EnterStage("pulih", Tuning.slamRecover);
    }

    public override void Abort()
    {
        if (marker != null)
            marker.Hide();

        if (airborne)
        {
            airborne = false;
            Vector3 position = Body.position;
            Body.position = NavMesh.SamplePosition(position, out NavMeshHit hit, 4f, NavMesh.AllAreas) ? hit.position : leapStart;
        }

        brain.BodyMotor.SetAgentEnabled(true);
    }
}
