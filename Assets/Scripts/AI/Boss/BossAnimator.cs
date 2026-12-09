using System.Collections.Generic;
using UnityEngine;

// Memutar state serangan boss di base layer Animator Guardian. State dan parameter dibuat menu
// MathGate > Boss > Setup Boss Animator, tanpa transisi: BossBrain yang masuk dan keluar lewat CrossFade.
// Satu serangan dibagi beberapa segmen. Tiap segmen memetakan potongan klip [from, to] (detik di klip) ke durasi
// gameplay, lewat parameter kecepatan BossActionSpeed. Jadi momen di klip (kaki mendarat, tangan menghantam) jatuh
// tepat saat damage diberikan, walau telegraph diubah.
// Pukulan biasa tidak lewat sini: tetap trigger Attack dengan timing Guardian.
public class BossAnimator
{
    public const string SpeedParameter = "BossActionSpeed";
    public const string SlamState = "BossSlam";
    public const string ChargeState = "BossCharge";
    public const string AreaState = "BossShockwave";
    public const string RoarState = "BossRoar";
    public const string RecoverState = "BossRecover";

    public static readonly string[] States = { SlamState, ChargeState, AreaState, RoarState, RecoverState };

    private const string LocomotionState = "Locomotion";
    private const string ActionEmptyState = "Empty";
    private const int ActionLayer = 1;

    private static readonly int SpeedHash = Animator.StringToHash(SpeedParameter);
    private static readonly int LocomotionHash = Animator.StringToHash(LocomotionState);
    private static readonly int ActionEmptyHash = Animator.StringToHash(ActionEmptyState);

    private readonly Animator animator;
    private readonly bool hasSpeed;
    private readonly HashSet<string> warned = new HashSet<string>();
    private int playing;

    public BossAnimator(Animator animator)
    {
        this.animator = animator;

        if (animator == null)
            return;

        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.nameHash == SpeedHash)
                hasSpeed = true;
        }
    }

    public bool HasAnimator => animator != null;

    public string PlayingState { get; private set; } = string.Empty;

    public float Speed { get; private set; } = 1f;

    // Daftar state boss yang belum ada di Animator. Kosong = siap.
    public string MissingReport()
    {
        if (animator == null)
            return "Animator tidak ditemukan";

        string missing = string.Empty;

        foreach (string state in States)
        {
            if (!HasState(0, "Base Layer", state))
                missing += (missing.Length > 0 ? ", " : string.Empty) + state;
        }

        if (!hasSpeed)
            missing += (missing.Length > 0 ? ", " : string.Empty) + "parameter " + SpeedParameter;

        return missing;
    }

    // Masuk state dan putar potongan klip [from, to] dalam duration detik gameplay.
    public void Play(string state, float from, float to, float duration, float blend)
    {
        if (!Enter(state, from, blend))
            return;

        Continue(from, to, duration);
    }

    // Masuk state dan putar dengan kecepatan tetap (mis. lari Charge).
    public void PlayAtSpeed(string state, float from, float speed, float blend)
    {
        if (Enter(state, from, blend))
            SetSpeed(speed);
    }

    // Segmen berikutnya di state yang sama: klip dilanjutkan dari posisinya sekarang, hanya kecepatannya diganti.
    public void Continue(float from, float to, float duration)
    {
        float span = to - from;
        SetSpeed(duration > 0.01f && span > 0f ? span / duration : 1f);
    }

    public void SetSpeed(float speed)
    {
        Speed = Mathf.Max(0.05f, speed);

        if (animator != null && hasSpeed)
            animator.SetFloat(SpeedHash, Speed);
    }

    // Kembali ke locomotion.
    public void Stop(float blend)
    {
        if (animator == null || playing == 0)
            return;

        playing = 0;
        PlayingState = string.Empty;
        SetSpeed(1f);

        if (animator.isActiveAndEnabled && HasState(0, "Base Layer", LocomotionState))
            animator.CrossFadeInFixedTime(LocomotionHash, blend, 0);
    }

    private bool Enter(string state, float from, float blend)
    {
        if (animator == null || !animator.isActiveAndEnabled)
            return false;

        int hash = Animator.StringToHash(state);

        if (!HasState(0, "Base Layer", state))
        {
            if (warned.Add(state))
                Debug.LogWarning("BossAnimator: state " + state + " belum ada di Animator. Jalankan MathGate > Boss > Setup Boss Animator. " +
                                 "Serangan tetap jalan tanpa animasinya.", animator);

            return false;
        }

        // Pukulan di layer atas dihentikan supaya tidak menimpa pose serangan boss.
        if (animator.layerCount > ActionLayer && HasState(ActionLayer, animator.GetLayerName(ActionLayer), ActionEmptyState))
            animator.CrossFadeInFixedTime(ActionEmptyHash, 0.1f, ActionLayer);

        animator.CrossFadeInFixedTime(hash, blend, 0, Mathf.Max(0f, from));
        playing = hash;
        PlayingState = state;
        return true;
    }

    // Nama pendek atau path lengkap (Layer.State), supaya tidak bergantung cara Animator mencocokkan hash.
    private bool HasState(int layer, string layerName, string state)
    {
        return animator.HasState(layer, Animator.StringToHash(state)) ||
               animator.HasState(layer, Animator.StringToHash(layerName + "." + state));
    }
}
