using System;
using UnityEngine;

// Penanda dan status boss yang sedang hidup. Dipasang BossObjective saat boss dimunculkan.
//   Data      BossData boss ini (nama, gelar, fase, aura).
//   Phase     fase sekarang (mulai 1), naik saat HP melewati ambang BossData. Tidak turun walau boss dipulihkan Support.
//   IsImmune  boss kebal (Phase Shift), diisi BossBrain. Health bar meredup dan aura berkedip putih.
//   IsEnraged final boss di fase terakhir, diisi BossBrain. Aura berdenyut lebih cepat.
// Tint role dilepas supaya model tampil dengan warna aslinya. Pembeda dari Guardian biasa adalah ukuran dan BossAura.
[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyHealth))]
public class BossController : MonoBehaviour
{
    public static BossController Current { get; private set; }

    // Boss baru dimunculkan. Dipakai health bar untuk intro.
    public static event Action<BossController> Spawned;

    public BossData Data { get; private set; }

    public EnemyHealth Health { get; private set; }

    public int Floor { get; private set; }

    public int Phase { get; private set; } = 1;

    public int PhaseCount => Data != null ? Data.PhaseCount : 1;

    public bool IsFinal => Data != null && Data.isFinal;

    // Pengali HP dari DDA saat boss dimunculkan (1 = DDA mati). Untuk debug dan CSV.
    public float DdaHealthMultiplier { get; set; } = 1f;

    public bool IsImmune { get; set; }

    public bool IsEnraged { get; set; }

    public float SpawnTime { get; private set; }

    // Waktu boss mati (Time.time). Health bar masih tampil sebentar setelahnya.
    public float DeathTime { get; private set; } = float.MaxValue;

    public string DisplayName => Data != null ? Data.displayName : name;

    public BossAura Aura { get; private set; }

    // Argumen: fase baru.
    public event Action<int> PhaseChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Current = null;
        Spawned = null;
    }

    public void Setup(BossData data, int floor)
    {
        Data = data;
        Floor = floor;
        Health = GetComponent<EnemyHealth>();
        Phase = 1;
        IsImmune = false;
        IsEnraged = false;
        SpawnTime = Time.time;
        DeathTime = float.MaxValue;

        if (Health != null)
        {
            Health.Died -= HandleDied;
            Health.Died += HandleDied;
        }

        RendererTint tint = GetComponent<RendererTint>();

        if (tint != null)
            tint.Clear();

        EnemyRoleBadge badge = GetComponent<EnemyRoleBadge>();

        if (badge != null)
            badge.Hide();

        Aura = GetComponent<BossAura>();

        if (Aura == null)
            Aura = gameObject.AddComponent<BossAura>();

        Aura.Bind(this);

        Current = this;
        Spawned?.Invoke(this);
    }

    private void Update()
    {
        if (Data == null || Health == null || Health.IsDead)
            return;

        int phase = Data.PhaseFor(Health.HealthRatio);

        if (phase > Phase)
        {
            Phase = phase;
            Debug.Log("BossController: " + DisplayName + " masuk fase " + Phase + "/" + PhaseCount +
                      " (HP " + Mathf.CeilToInt(Health.HealthRatio * 100f) + "%)", this);
            PhaseChanged?.Invoke(Phase);
        }
    }

    private void HandleDied(EnemyHealth health)
    {
        DeathTime = Time.time;
        IsImmune = false;
        Debug.Log("BossController: " + DisplayName + " dikalahkan dalam " + (Time.time - SpawnTime).ToString("0.0") + " s", this);
    }

    private void OnDestroy()
    {
        if (Health != null)
            Health.Died -= HandleDied;

        if (Current == this)
            Current = null;
    }
}
