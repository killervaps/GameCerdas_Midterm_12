using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

// Panel uji boss, tampil di tengah atas (di bawah health bar boss) saat AI Debug Mode menyala (F1) dan ada boss hidup.
// Isinya fase, aksi yang berjalan beserta tahap dan sisa waktunya, jeda serangan, bobot pilihan terakhir, syarat tiap
// serangan, state Animator yang diputar beserta kecepatannya, dan tombol untuk memicu tiap serangan satu per satu.
// Dibuat otomatis oleh BossBrain, tidak perlu dipasang di scene.
// Tombol pintas: Ctrl+1 Slam, Ctrl+2 Charge, Ctrl+3 Shockwave, Ctrl+4 Summon, Ctrl+5 Phase Shift, Ctrl+6 Enrage,
// Ctrl+0 serangan otomatis nyala/mati. Pakai F2 (slow motion) untuk melihat animasi lebih teliti.
public class BossDebugPanel : MonoBehaviour
{
    private const float Width = 600f;

    private static BossDebugPanel instance;

    private readonly StringBuilder builder = new StringBuilder();
    private GUIStyle style;
    private string text = string.Empty;
    private float nextRefresh;

    public static void Ensure()
    {
        if (instance != null)
            return;

        GameObject go = new GameObject("BossDebugPanel");
        instance = go.AddComponent<BossDebugPanel>();
    }

    private static BossBrain ActiveBrain
    {
        get
        {
            BossBrain brain = BossBrain.Current;
            return brain != null && brain.Boss != null && brain.BossHealth != null && !brain.BossHealth.IsDead ? brain : null;
        }
    }

    private void Update()
    {
        BossBrain brain = ActiveBrain;

        if (!AIDebugSettings.Enabled || brain == null)
            return;

        HandleHotkeys(brain);

        if (Time.unscaledTime < nextRefresh)
            return;

        nextRefresh = Time.unscaledTime + 0.1f;
        text = BuildText(brain);
    }

    private static void HandleHotkeys(BossBrain brain)
    {
        Keyboard keyboard = Keyboard.current;

        if (keyboard == null || !keyboard.ctrlKey.isPressed)
            return;

        if (keyboard.digit1Key.wasPressedThisFrame)
            brain.DebugTrigger(BossAttackType.GroundSlam);
        else if (keyboard.digit2Key.wasPressedThisFrame)
            brain.DebugTrigger(BossAttackType.Charge);
        else if (keyboard.digit3Key.wasPressedThisFrame)
            brain.DebugTrigger(BossAttackType.Shockwave);
        else if (keyboard.digit4Key.wasPressedThisFrame)
            brain.DebugTrigger(BossAttackType.Summon);
        else if (keyboard.digit5Key.wasPressedThisFrame)
            brain.DebugPhaseShift();
        else if (keyboard.digit6Key.wasPressedThisFrame)
            brain.DebugToggleEnrage();
        else if (keyboard.digit0Key.wasPressedThisFrame)
            brain.AutoAttack = !brain.AutoAttack;
    }

    private string BuildText(BossBrain brain)
    {
        BossController boss = brain.Boss;
        builder.Clear();

        builder.Append("<b>BOSS DEBUG</b>  ").Append(boss.DisplayName)
            .Append("  fase ").Append(boss.Phase).Append('/').Append(boss.PhaseCount)
            .Append("  HP ").Append(Mathf.CeilToInt(boss.Health.HealthRatio * 100f)).Append('%');

        if (boss.IsImmune)
            builder.Append("  <color=#ffffff>KEBAL</color>");

        if (boss.IsEnraged)
            builder.Append("  <color=#ff5050>ENRAGE</color>");

        if (!brain.AutoAttack)
            builder.Append("  <color=#aaaaaa>serangan otomatis mati</color>");

        BossMove move = brain.CurrentMove;
        builder.Append("\nAksi: ");

        if (move != null)
        {
            builder.Append("<color=#ffaa33>").Append(move.Name).Append(" · ").Append(move.Stage);

            if (move.StageDuration > 0f)
                builder.Append(' ').Append(move.StageRemaining.ToString("0.00")).Append('s');

            builder.Append("</color>");
        }
        else
        {
            builder.Append(brain.CurrentAction).Append(" (pohon Guardian)  jeda ").Append(brain.CooldownRemaining.ToString("0.0")).Append('s');
        }

        builder.Append("  terakhir ").Append(brain.LastAttack.HasValue ? BossBrain.ShortName(brain.LastAttack.Value) : "-");

        if (brain.LastChoice.Length > 0)
            builder.Append("\n<size=11>Pilihan terakhir: ").Append(brain.LastChoice).Append("</size>");

        builder.Append("\n<size=11>Syarat sekarang: ");
        AppendAvailability(brain, BossAttackType.GroundSlam);
        AppendAvailability(brain, BossAttackType.Charge);
        AppendAvailability(brain, BossAttackType.Shockwave);
        AppendAvailability(brain, BossAttackType.Summon);
        builder.Append(brain.SummonUsedThisPhase ? "<color=#888888>(summon fase ini sudah)</color>" : string.Empty).Append("</size>");

        DifficultyModel dda = DifficultyModel.Current;
        builder.Append("\n<size=11>DDA: ");

        if (dda != null && dda.Active)
            builder.Append("faktor ").Append(dda.Factor.ToString("0.00")).Append(", HP x").Append(boss.DdaHealthMultiplier.ToString("0.00"))
                .Append(" (saat muncul), telegraph x").Append(brain.TelegraphScale.ToString("0.00"))
                .Append(" (slam ").Append(brain.TelegraphTime(brain.Tuning.slamTelegraph).ToString("0.00")).Append(" s), summon ")
                .Append(brain.SummonBonus >= 0 ? "+" : string.Empty).Append(brain.SummonBonus);
        else
            builder.Append("<color=#aaaaaa>mati, angka BossTuning dipakai apa adanya</color>");

        builder.Append("</size>");

        string missing = brain.Anim != null ? brain.Anim.MissingReport() : "Animator tidak ditemukan";
        builder.Append("\n<size=11>Animator: ");

        if (missing.Length > 0)
            builder.Append("<color=#ff6060>belum lengkap (").Append(missing).Append("), jalankan MathGate > Boss > Setup Boss Animator</color>");
        else if (brain.Anim.PlayingState.Length > 0)
            builder.Append(brain.Anim.PlayingState).Append(" x").Append(brain.Anim.Speed.ToString("0.00"));
        else
            builder.Append("locomotion / pukulan Guardian");

        builder.Append("</size>");
        return builder.ToString();
    }

    private void AppendAvailability(BossBrain brain, BossAttackType type)
    {
        int fromPhase = 1;

        if (brain.Boss.Data != null && brain.Boss.Data.attacks != null)
        {
            foreach (BossAttackEntry entry in brain.Boss.Data.attacks)
            {
                if (entry != null && entry.type == type)
                    fromPhase = entry.fromPhase;
            }
        }

        bool phaseOk = brain.Boss.Phase >= fromPhase;
        bool ok = phaseOk && brain.IsAvailable(type);
        builder.Append(ok ? "<color=#7dff9a>" : "<color=#888888>").Append(BossBrain.ShortName(type));

        if (!phaseOk)
            builder.Append(" (fase ").Append(fromPhase).Append(')');

        builder.Append("</color>  ");
    }

    private void OnGUI()
    {
        BossBrain brain = ActiveBrain;

        if (!AIDebugSettings.Enabled || brain == null)
            return;

        if (style == null)
        {
            style = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                richText = true,
                wordWrap = true,
                fontSize = 13,
                padding = new RectOffset(8, 8, 6, 6)
            };
            style.normal.textColor = Color.white;
        }

        float x = (Screen.width - Width) * 0.5f;
        float reserve = BossHealthBar.TopReserve > 0f ? BossHealthBar.TopReserve : 120f;
        float y = Screen.height * (reserve / 1080f) + 8f;
        float textHeight = style.CalcHeight(new GUIContent(text), Width);

        GUI.Box(new Rect(x, y, Width, textHeight), text, style);

        float row = y + textHeight + 4f;
        float button = (Width - 4f * 4f) / 5f;

        if (GUI.Button(new Rect(x, row, button, 24f), "Slam (Ctrl+1)"))
            brain.DebugTrigger(BossAttackType.GroundSlam);

        if (GUI.Button(new Rect(x + (button + 4f), row, button, 24f), "Charge (Ctrl+2)"))
            brain.DebugTrigger(BossAttackType.Charge);

        if (GUI.Button(new Rect(x + (button + 4f) * 2f, row, button, 24f), "Shockwave (Ctrl+3)"))
            brain.DebugTrigger(BossAttackType.Shockwave);

        if (GUI.Button(new Rect(x + (button + 4f) * 3f, row, button, 24f), "Summon (Ctrl+4)"))
            brain.DebugTrigger(BossAttackType.Summon);

        if (GUI.Button(new Rect(x + (button + 4f) * 4f, row, button, 24f), "Phase Shift (Ctrl+5)"))
            brain.DebugPhaseShift();

        row += 28f;
        float half = (Width - 4f) / 2f;

        if (GUI.Button(new Rect(x, row, half, 24f), (brain.IsBossEnraged ? "Enrage: NYALA" : "Enrage: mati") + " (Ctrl+6)"))
            brain.DebugToggleEnrage();

        if (GUI.Button(new Rect(x + half + 4f, row, half, 24f), (brain.AutoAttack ? "Serangan otomatis: NYALA" : "Serangan otomatis: MATI") + " (Ctrl+0)"))
            brain.AutoAttack = !brain.AutoAttack;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }
}
