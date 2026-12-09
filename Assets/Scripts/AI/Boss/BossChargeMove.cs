using UnityEngine;
using UnityEngine.AI;

// Charge. Boss berteriak sambil membidik: garis telegraph dari boss ke arah MC sampai dinding terdekat. Di awal garis
// masih mengikuti MC, lalu arahnya dikunci dan garis berkedip. Boss menerjang lurus tanpa pathfinding (logika lunge
// Charger) sampai dinding atau ujung garis, mengenai MC sekali, lalu berhenti rentan.
// Klip: Taunt Battlecry (bidik, dipotong sampai puncak teriakan), Fast Run (menerjang), Orc Idle (rentan).
public class BossChargeMove : BossMove
{
    private BossGroundMarker marker;
    private Vector3 direction;
    private Vector3 dashStart;
    private float laneLength;
    private float aimTime;
    private float travelled;
    private bool dashing;
    private bool hit;

    public BossChargeMove(BossBrain brain) : base(brain)
    {
    }

    public override string Name => "Charge";

    public override EnemyAction Action => EnemyAction.BossCharge;

    public override bool CanBeInterrupted => !dashing;

    public float HitRadius => Tuning.chargeHitRadius * brain.Scale;

    public override void Begin()
    {
        if (marker == null)
            marker = brain.NewMarker("BossChargeTelegraph");

        dashing = false;
        hit = false;
        aimTime = brain.TelegraphTime(Tuning.chargeTelegraph);
        direction = AimDirection();
        laneLength = LaneLength(Body.position, direction);

        brain.BodyMotor.Stop();

        float peak = Tuning.roarPeakTime;
        brain.Anim.Play(BossAnimator.RoarState, Mathf.Max(0f, peak - aimTime), peak, aimTime, Tuning.blendIn);
        SfxManager.Play(SfxCue.GuardianEnrage);

        EnterStage("bidik", aimTime);
    }

    public override bool Update()
    {
        switch (Stage)
        {
            case "bidik":
                UpdateAim();
                return false;

            case "terjang":
                UpdateDash();
                return false;

            default:
                return StageTime >= StageDuration;
        }
    }

    private void UpdateAim()
    {
        float progress = Mathf.Clamp01(StageTime / aimTime);
        bool locked = progress >= Tuning.chargeTrackFraction;

        if (!locked)
        {
            direction = AimDirection();
            laneLength = LaneLength(Body.position, direction);
        }

        brain.BodyMotor.FaceDirection(direction);

        float alpha = locked ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 22f)) : Pulse(progress);
        marker.Lane(Body.position, direction, laneLength, HitRadius * 2f, progress, Tuning.dangerColor, alpha);

        if (StageTime >= aimTime)
            StartDash();
    }

    private void StartDash()
    {
        dashing = true;
        travelled = 0f;
        dashStart = Body.position;
        Body.rotation = Quaternion.LookRotation(direction);

        brain.BodyMotor.SetAgentEnabled(false);
        brain.Anim.PlayAtSpeed(BossAnimator.ChargeState, 0f, Tuning.chargeRunAnimSpeed, 0.08f);
        SfxManager.Play(SfxCue.ChargerLunge);

        EnterStage("terjang", laneLength / Mathf.Max(0.1f, Tuning.chargeSpeed));
    }

    private void UpdateDash()
    {
        Vector3 position = Body.position;
        float step = Tuning.chargeSpeed * Time.deltaTime;
        Vector3 next = position + direction * step;

        // NavMesh tidak menutupi dinding dan obstacle, jadi tepi NavMesh = menabrak.
        bool blocked = NavMesh.Raycast(position, next, out NavMeshHit navHit, NavMesh.AllAreas);
        Body.position = blocked ? navHit.position : next;
        travelled += step;

        float remaining = Mathf.Max(0f, laneLength - travelled);
        marker.Lane(Body.position, direction, remaining, HitRadius * 2f, 1f, Tuning.dangerColor, 0.6f);

        if (!hit)
            CheckHit();

        if (blocked || travelled >= laneLength)
            EndDash();
    }

    private void CheckHit()
    {
        PlayerHealth player = brain.Player;

        if (player == null || player.IsDead)
            return;

        Vector3 offset = Flat(player.transform.position - Body.position);

        if (offset.magnitude > HitRadius + 0.4f)
            return;

        hit = true;
        brain.HitPlayer(Tuning.chargeDamage, DamageKind.Lunge);
        SfxManager.Play(SfxCue.ChargerLungeHit);

        // Terlempar ke samping jalur dan sedikit ke depan.
        Vector3 side = Vector3.Cross(Vector3.up, direction);

        if (Vector3.Dot(side, offset) < 0f)
            side = -side;

        brain.PushPlayer((side + direction * 0.6f).normalized, 9f);
    }

    private void EndDash()
    {
        dashing = false;
        marker.Hide();

        brain.BodyMotor.SetAgentEnabled(true);
        brain.BodyMotor.Stop();
        brain.Anim.PlayAtSpeed(BossAnimator.RecoverState, 0f, 1f, 0.15f);

        EnterStage("rentan", Tuning.chargeRecover);
    }

    public override void Abort()
    {
        if (marker != null)
            marker.Hide();

        dashing = false;
        brain.BodyMotor.SetAgentEnabled(true);
    }

    // Jarak dari titik ini ke tepi NavMesh (dinding) searah, maksimal chargeMaxDistance.
    public float LaneLength(Vector3 origin, Vector3 dir)
    {
        Vector3 end = origin + dir * Tuning.chargeMaxDistance;
        return NavMesh.Raycast(origin, end, out NavMeshHit navHit, NavMesh.AllAreas)
            ? Flat(navHit.position - origin).magnitude
            : Tuning.chargeMaxDistance;
    }

    private Vector3 AimDirection()
    {
        PlayerHealth player = brain.Player;
        Vector3 offset = player != null ? Flat(player.transform.position - Body.position) : Vector3.zero;
        return offset.sqrMagnitude > 0.01f ? offset.normalized : Flat(Body.forward).normalized;
    }
}
