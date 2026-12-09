using System.Collections.Generic;
using UnityEngine;

// Summon. Boss berteriak, lingkaran berwarna aura muncul di titik summon (generate-and-test PCG, dekat boss), lalu
// 2-3 musuh dari addsRoles BossData muncul di sana saat puncak teriakan. Maksimal sekali per fase (diatur BossBrain),
// dan dilewati jika musuh lain sudah banyak. Musuh panggilan memakai token dan slot seperti musuh biasa.
// Klip Standing Taunt Battlecry dipotong sampai puncak teriakan (roarPeakTime).
public class BossSummonMove : BossMove
{
    private readonly List<BossGroundMarker> markers = new List<BossGroundMarker>();
    private readonly List<Vector3> points = new List<Vector3>();

    private float telegraph;

    public BossSummonMove(BossBrain brain) : base(brain)
    {
    }

    public override string Name => "Summon";

    public override EnemyAction Action => EnemyAction.BossSummon;

    public int LastCount { get; private set; }

    // Sisa tempat sebelum batas summonMaxAlive. Tanpa angka acak, aman dipakai untuk cek syarat.
    public int Room()
    {
        return Mathf.Max(0, Tuning.summonMaxAlive - BossArena.OthersAlive(brain.BossHealth));
    }

    // Jumlah musuh yang akan dipanggil sekarang (acak summonMin-summonMax), sudah dibatasi Room.
    public int PlannedCount()
    {
        int min = Mathf.Min(Tuning.summonMin, Tuning.summonMax);
        int max = Mathf.Max(Tuning.summonMin, Tuning.summonMax);
        int count = brain.Random.Range(min, max + 1) + brain.SummonBonus;
        return Mathf.Clamp(count, 0, Room());
    }

    public override void Begin()
    {
        points.Clear();
        points.AddRange(brain.Arena.FindSummonPoints(PlannedCount(), Body.position));
        LastCount = 0;

        while (markers.Count < points.Count)
            markers.Add(brain.NewMarker("BossSummonPoint"));

        telegraph = Tuning.summonTelegraph;
        brain.BodyMotor.Stop();

        float peak = Tuning.roarPeakTime;
        brain.Anim.Play(BossAnimator.RoarState, Mathf.Max(0f, peak - telegraph), peak, telegraph, Tuning.blendIn);
        SfxManager.Play(SfxCue.GuardianEnrage);

        EnterStage("memanggil", telegraph);
    }

    public override bool Update()
    {
        if (Stage == "memanggil")
        {
            float progress = Mathf.Clamp01(StageTime / telegraph);
            Color color = brain.AuraColor;

            for (int i = 0; i < points.Count; i++)
                markers[i].Disc(BossGroundMarker.OnGround(points[i]), 1.1f, progress, color, Pulse(progress));

            PlayerHealth player = brain.Player;

            if (player != null)
                brain.BodyMotor.FacePosition(player.transform.position);

            if (StageTime >= telegraph)
                Summon();

            return false;
        }

        return StageTime >= StageDuration;
    }

    private void Summon()
    {
        HideMarkers();

        EnemyRole[] roles = brain.Boss.Data != null ? brain.Boss.Data.addsRoles : null;

        if (roles != null && roles.Length > 0)
        {
            foreach (Vector3 point in points)
            {
                EnemyRole role = roles[brain.Random.Range(0, roles.Length)];

                if (brain.Arena.SpawnAdd(role, point) != null)
                    LastCount++;
            }
        }

        brain.RecordSummon(LastCount);
        Debug.Log("BossBrain: summon " + LastCount + " musuh (DDA " + (brain.SummonBonus >= 0 ? "+" : string.Empty) + brain.SummonBonus + ")", brain);

        float peak = Tuning.roarPeakTime;
        brain.Anim.Continue(peak, peak + Tuning.summonRecover, Tuning.summonRecover);
        EnterStage("pulih", Tuning.summonRecover);
    }

    public override void Abort()
    {
        HideMarkers();
    }

    private void HideMarkers()
    {
        foreach (BossGroundMarker marker in markers)
            marker.Hide();
    }
}
