using UnityEngine;

// Shockwave. Boss mengangkat kedua tangan, cincin kecil di kakinya menunjukkan letak celah, dan jalur aman (warna
// berbeda) mengarah keluar lewat celah itu. Saat tangan menghantam, cincin berdamage melebar dari boss.
// MC lolos dengan berdiri di jalur celah atau berada di luar jangkauan maksimal.
// Letak celah diacak dari aliran PCG Boss, minimal 70 derajat dari arah MC supaya MC harus bergerak.
// Klip Standing 2H Magic Area Attack 01 dipotong sampai saat menghantam (areaReleaseTime).
public class BossShockwaveMove : BossMove
{
    private const float MinGapOffset = 70f;

    private BossGroundMarker preview;
    private BossGroundMarker lane;
    private float windup;
    private float gapAngle;

    public BossShockwaveMove(BossBrain brain) : base(brain)
    {
    }

    public override string Name => "Shockwave";

    public override EnemyAction Action => EnemyAction.BossShockwave;

    public float GapAngle => gapAngle;

    public override void Begin()
    {
        if (preview == null)
        {
            preview = brain.NewMarker("BossShockwavePreview");
            lane = brain.NewMarker("BossShockwaveSafeLane");
        }

        windup = brain.TelegraphTime(Tuning.shockwaveWindup);

        PlayerHealth player = brain.Player;
        Vector3 toPlayer = player != null ? Flat(player.transform.position - Body.position) : Body.forward;
        float playerAngle = BossGroundMarker.Angle(toPlayer);
        float offset = brain.Random.Range(MinGapOffset, 180f) * (brain.Random.Value < 0.5f ? -1f : 1f);
        gapAngle = playerAngle + offset;

        brain.BodyMotor.Stop();

        if (player != null)
            brain.BodyMotor.FacePosition(player.transform.position);

        float release = Tuning.areaReleaseTime;
        brain.Anim.Play(BossAnimator.AreaState, Mathf.Max(0f, release - windup), release, windup, Tuning.blendIn);
        SfxManager.Play(SfxCue.BurstCharge);

        EnterStage("ancang", windup);
    }

    public override bool Update()
    {
        if (Stage == "ancang")
        {
            float progress = Mathf.Clamp01(StageTime / windup);
            Vector3 center = BossGroundMarker.OnGround(Body.position);
            float startRadius = StartRadius;

            preview.Ring(center, startRadius - 0.35f, startRadius + 0.15f, gapAngle, Tuning.shockwaveGap, Tuning.dangerColor, Pulse(progress));

            // Lebar jalur aman = lebar celah di tengah jangkauan.
            float width = Mathf.Clamp(2f * Mathf.Tan(Tuning.shockwaveGap * 0.5f * Mathf.Deg2Rad) * Tuning.shockwaveMaxRadius * 0.4f, 1.2f, 4f);
            lane.Lane(center, BossGroundMarker.Direction(gapAngle), Tuning.shockwaveMaxRadius, width, progress, Tuning.safeColor, 0.8f);

            if (StageTime >= windup)
                Release(center);

            return false;
        }

        return StageTime >= StageDuration;
    }

    private float StartRadius => 0.9f * brain.Scale;

    private void Release(Vector3 center)
    {
        preview.Hide();
        lane.Hide();

        BossWave.Spawn(brain.BossHealth, center, StartRadius, Tuning.shockwaveSpeed, Tuning.shockwaveMaxRadius,
            Tuning.shockwaveThickness, gapAngle, Tuning.shockwaveGap, brain.AttackPower * Tuning.shockwaveDamage, 7f,
            Tuning.dangerColor);
        SfxManager.Play(SfxCue.BurstRelease);

        float release = Tuning.areaReleaseTime;
        brain.Anim.Continue(release, release + Tuning.shockwaveRecover, Tuning.shockwaveRecover);
        EnterStage("pulih", Tuning.shockwaveRecover);
    }

    public override void Abort()
    {
        if (preview != null)
        {
            preview.Hide();
            lane.Hide();
        }
    }
}
