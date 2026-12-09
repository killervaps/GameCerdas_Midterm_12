using UnityEngine;

// Satu aksi terkunci boss (serangan khusus atau Phase Shift). BossBrain memanggil Begin sekali, lalu Update setiap
// frame sampai mengembalikan true. Abort dipanggil saat aksi dihentikan dari luar (boss mati, fase berganti, tombol
// debug): penanda lantai disembunyikan dan agent NavMesh dikembalikan.
// Tiap aksi berupa urutan tahap (Stage) dengan durasinya sendiri, tampil di label dan panel debug.
public abstract class BossMove
{
    protected readonly BossBrain brain;

    private float stageStart;

    protected BossMove(BossBrain brain)
    {
        this.brain = brain;
    }

    public abstract string Name { get; }

    public abstract EnemyAction Action { get; }

    public string Stage { get; private set; } = string.Empty;

    // Lama tahap sekarang (detik), untuk debug. 0 = tidak tentu.
    public float StageDuration { get; private set; }

    public float StageTime => Time.time - stageStart;

    public float StageRemaining => StageDuration > 0f ? Mathf.Max(0f, StageDuration - StageTime) : 0f;

    // False selama bagian yang tidak boleh dipotong Phase Shift (melayang, menerjang).
    public virtual bool CanBeInterrupted => true;

    protected BossTuning Tuning => brain.Tuning;

    protected Transform Body => brain.transform;

    public abstract void Begin();

    public abstract bool Update();

    public virtual void Abort()
    {
    }

    protected void EnterStage(string stage, float duration)
    {
        Stage = stage;
        StageDuration = duration;
        stageStart = Time.time;
    }

    protected static Vector3 Flat(Vector3 vector)
    {
        vector.y = 0f;
        return vector;
    }

    // Kedip penanda, makin cepat mendekati akhir telegraph.
    protected static float Pulse(float progress)
    {
        float frequency = Mathf.Lerp(6f, 18f, progress);
        return 0.78f + 0.22f * Mathf.Sin(Time.time * frequency);
    }
}
