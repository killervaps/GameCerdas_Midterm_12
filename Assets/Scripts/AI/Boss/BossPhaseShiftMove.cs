using UnityEngine;

// Phase Shift saat HP boss melewati ambang fase. Boss kebal selama phaseShiftImmune detik (health bar meredup, aura
// berkedip putih), berteriak, dan melepas gelombang dorong tanpa damage saat puncak teriakan. Saat masuk fase Enrage
// (BossData.EnragePhase), boss menjadi enrage di akhir Phase Shift.
// Klip Standing Taunt Battlecry: dari awal sampai puncak teriakan dalam phaseShiftPushDelay, lalu kecepatan normal.
public class BossPhaseShiftMove : BossMove
{
    private bool pushed;

    public BossPhaseShiftMove(BossBrain brain) : base(brain)
    {
    }

    public override string Name => "Phase Shift";

    public override EnemyAction Action => EnemyAction.PhaseShift;

    public override void Begin()
    {
        pushed = false;
        brain.SetImmune(true);
        brain.BodyMotor.Stop();

        float peak = Tuning.roarPeakTime;
        float delay = Tuning.phaseShiftPushDelay;
        brain.Anim.Play(BossAnimator.RoarState, Mathf.Max(0f, peak - delay), peak, delay, Tuning.blendIn);
        SfxManager.Play(SfxCue.GuardianEnrage);

        EnterStage("kebal", Tuning.phaseShiftImmune);
    }

    public override bool Update()
    {
        if (!pushed && StageTime >= Tuning.phaseShiftPushDelay)
        {
            pushed = true;
            BossWave.Spawn(brain.BossHealth, Body.position, 0.8f * brain.Scale, 15f, Tuning.phaseShiftPushRadius, 1.2f,
                0f, 0f, 0f, Tuning.phaseShiftPushSpeed, Tuning.pushColor);

            float peak = Tuning.roarPeakTime;
            float rest = Mathf.Max(0.1f, Tuning.phaseShiftImmune - Tuning.phaseShiftPushDelay);
            brain.Anim.Continue(peak, peak + rest, rest);
        }

        if (StageTime < Tuning.phaseShiftImmune)
            return false;

        brain.SetImmune(false);
        brain.CheckEnrage();
        return true;
    }

    public override void Abort()
    {
        brain.SetImmune(false);
    }
}
