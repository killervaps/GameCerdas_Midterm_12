using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Health bar boss di tengah atas, di bawah strip waktu + skor.
//   Nama + gelar boss di atas bar, stiker FINAL untuk final boss, label fase di kanan, stiker KEBAL saat Phase Shift.
//   Bar berwarna aura boss (rarity gate buff), makin terang tiap fase. Garis penanda di setiap ambang fase BossData.
//   Bar "chip": bagian yang baru hilang tampil putih sebentar lalu menyusut pelan, supaya damage terasa.
//   Saat boss pertama terlihat: bar meluncur turun dan banner nama tampil 2 detik di tengah layar.
//   Boss di luar layar: panah di tepi layar menunjuk boss.
// Lebarnya dibatasi seperti HintToast supaya tidak masuk area kartu HUD kiri atas (dicerminkan ke kanan).
// GameUI hanya mengizinkan tampil di boss floor. Isi tampil selama ada boss hidup (BossController.Current).
public class BossHealthBar : UIScreen
{
    [SerializeField] private float topOffset = 88f;
    [SerializeField] private float maxWidthRatio = 0.55f;
    [SerializeField] private float minWidth = 520f;
    [SerializeField] private float hudGap = 24f;
    [SerializeField] private float fallbackSideClearance = 482f;

    [Header("Chip")]
    // Jeda sebelum bagian putih mulai menyusut, lalu lama menyusutnya (detik).
    [SerializeField] private float chipHold = 0.3f;
    [SerializeField] private float chipShrink = 0.6f;

    [Header("Intro")]
    [SerializeField] private float slideTime = 0.5f;
    [SerializeField] private float bannerTime = 2f;

    [Header("Penanda luar layar")]
    [SerializeField] private float edgeMargin = 90f;
    [SerializeField] private float arrowSize = 40f;

    private const float HeaderHeight = 34f;
    private const float BarHeight = 26f;
    private const float FrameHeight = HeaderHeight + 6f + BarHeight;

    // Tinggi area atas yang dipakai bar (dari tepi atas canvas), 0 jika tidak tampil. Dipakai HintToast.
    public static float TopReserve { get; private set; }

    private RectTransform frame;
    private CanvasGroup content;
    private Image finalStamp;
    private TextMeshProUGUI finalLabel;
    private TextMeshProUGUI nameLabel;
    private Image immuneStamp;
    private TextMeshProUGUI immuneLabel;
    private TextMeshProUGUI phaseLabel;
    private CanvasGroup barGroup;
    private RectTransform barArea;
    private Image chipFill;
    private Image barFill;
    private Image barGlow;
    private RectTransform markers;

    private RectTransform banner;
    private CanvasGroup bannerGroup;
    private TextMeshProUGUI bannerKicker;
    private Image bannerStamp;
    private TextMeshProUGUI bannerName;
    private TextMeshProUGUI bannerTitle;
    private Image bannerLine;

    private RectTransform marker;
    private CanvasGroup markerGroup;
    private RectTransform arrow;
    private Image arrowFill;
    private Image markerStamp;
    private TextMeshProUGUI markerLabel;

    private BossController shown;
    private float shownRatio = 1f;
    private float chipRatio = 1f;
    private float lastDamageTime;
    private float introStart = -100f;
    private Camera cam;

    protected override void Build()
    {
        // ---------- Bar ----------
        frame = UIKit.CreateRect("Frame", rect);
        UIKit.Place(frame, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -topOffset), new Vector2(900f, FrameHeight));
        content = frame.gameObject.AddComponent<CanvasGroup>();
        content.blocksRaycasts = false;
        content.alpha = 0f;

        RectTransform header = UIKit.CreateRect("Header", frame);
        header.anchorMin = new Vector2(0f, 1f);
        header.anchorMax = new Vector2(1f, 1f);
        header.pivot = new Vector2(0.5f, 1f);
        header.anchoredPosition = Vector2.zero;
        header.sizeDelta = new Vector2(0f, HeaderHeight);
        HorizontalLayoutGroup headerLayout = UIKit.AddHorizontal(header.gameObject, 10f, new RectOffset(2, 2, 0, 0), TextAnchor.MiddleLeft);
        headerLayout.childForceExpandWidth = false;

        finalStamp = UIKit.CreateStamp("Final", header, 18f, -4f, out finalLabel);
        UIKit.SetStamp(finalStamp, finalLabel, "FINAL", UIKit.TradeOff);
        UIKit.Layout(finalStamp, 30f);

        nameLabel = UIKit.UseDisplayFont(UIKit.CreateText("Name", header, string.Empty, 28f, UIKit.Text, TextAlignmentOptions.Left, true));
        nameLabel.textWrappingMode = TextWrappingModes.NoWrap;
        nameLabel.overflowMode = TextOverflowModes.Ellipsis;
        LayoutElement nameLayout = UIKit.Layout(nameLabel, HeaderHeight);
        nameLayout.flexibleWidth = 1f;
        nameLayout.minWidth = 0f;

        immuneStamp = UIKit.CreateStamp("Immune", header, 16f, 3f, out immuneLabel);
        UIKit.SetStamp(immuneStamp, immuneLabel, "KEBAL", UIKit.Cream);
        UIKit.Layout(immuneStamp, 28f);

        phaseLabel = UIKit.UseDisplayFont(UIKit.CreateText("Phase", header, string.Empty, 20f, UIKit.TextMuted, TextAlignmentOptions.Right, true));
        phaseLabel.textWrappingMode = TextWrappingModes.NoWrap;
        UIKit.Layout(phaseLabel, HeaderHeight, 120f).flexibleWidth = 0f;

        // Bingkai tinta + sumur gelap, lalu lapis chip putih, isi berwarna aura, dan garis fase di atasnya.
        Image barFrame = UIKit.SetCorners(UIKit.CreateImage("Bar", frame, UIKit.Ink), UIKit.RoundedSmall);
        RectTransform barRect = barFrame.rectTransform;
        barRect.anchorMin = new Vector2(0f, 0f);
        barRect.anchorMax = new Vector2(1f, 0f);
        barRect.pivot = new Vector2(0.5f, 0f);
        barRect.anchoredPosition = Vector2.zero;
        barRect.sizeDelta = new Vector2(0f, BarHeight);
        UIKit.AddHardShadow(barFrame, new Vector2(4f, -5f));
        barGroup = barFrame.gameObject.AddComponent<CanvasGroup>();

        barGlow = UIKit.CreateImage("Glow", barFrame.transform, Color.white, false);
        barGlow.sprite = UIKit.Glow;
        UIKit.Stretch(barGlow.rectTransform, -24f, -24f, -16f, -16f);
        barGlow.transform.SetAsFirstSibling();

        Image well = UIKit.SetCorners(UIKit.CreateImage("Well", barFrame.transform, UIKit.Well), UIKit.RoundedSmall);
        barArea = UIKit.Stretch(well.rectTransform, 3f, 3f, 3f, 3f);

        chipFill = UIKit.SetCorners(UIKit.CreateImage("Chip", barArea, UIKit.Cream), UIKit.RoundedSmall);
        barFill = UIKit.SetCorners(UIKit.CreateImage("Fill", barArea, Color.white), UIKit.RoundedSmall);
        UIKit.SetBarFill(chipFill.rectTransform, 1f);
        UIKit.SetBarFill(barFill.rectTransform, 1f);

        markers = UIKit.CreateRect("Markers", barArea);
        UIKit.Stretch(markers);

        // ---------- Banner intro ----------
        banner = UIKit.CreateRect("Banner", rect);
        UIKit.Place(banner, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 150f), new Vector2(1200f, 220f));
        bannerGroup = banner.gameObject.AddComponent<CanvasGroup>();
        bannerGroup.blocksRaycasts = false;
        bannerGroup.alpha = 0f;
        VerticalLayoutGroup bannerLayout = UIKit.AddVertical(banner.gameObject, 8f, null, TextAnchor.MiddleCenter);
        bannerLayout.childForceExpandWidth = false;

        bannerKicker = UIKit.UseDisplayFont(UIKit.CreateText("Kicker", banner, string.Empty, 24f, UIKit.Text, TextAlignmentOptions.Center, true));
        bannerKicker.textWrappingMode = TextWrappingModes.NoWrap;
        bannerKicker.characterSpacing = 8f;

        bannerStamp = UIKit.CreateStamp("Name", banner, 72f, -3f, out bannerName);
        UIKit.SetShadowDistance(bannerStamp, new Vector2(7f, -8f));

        bannerLine = UIKit.CreateImage("Line", banner, Color.white, false);
        UIKit.Layout(bannerLine, 5f, 420f);

        bannerTitle = UIKit.CreateText("Title", banner, string.Empty, 28f, UIKit.Text, TextAlignmentOptions.Center);
        bannerTitle.textWrappingMode = TextWrappingModes.NoWrap;
        bannerTitle.fontStyle = FontStyles.Italic;

        // ---------- Penanda luar layar ----------
        marker = UIKit.CreateRect("Marker", rect);
        marker.anchorMin = marker.anchorMax = new Vector2(0.5f, 0.5f);
        marker.sizeDelta = new Vector2(arrowSize, arrowSize);
        markerGroup = marker.gameObject.AddComponent<CanvasGroup>();
        markerGroup.blocksRaycasts = false;
        markerGroup.alpha = 0f;

        arrow = UIKit.CreateRect("Arrow", marker);
        arrow.sizeDelta = new Vector2(arrowSize, arrowSize);
        Image arrowInk = UIKit.CreateImage("Ink", arrow, UIKit.Ink, false);
        arrowInk.sprite = ReticleSprites.TriangleInk;
        UIKit.Stretch(arrowInk.rectTransform);
        arrowFill = UIKit.CreateImage("Fill", arrow, Color.white, false);
        arrowFill.sprite = ReticleSprites.Triangle;
        UIKit.Stretch(arrowFill.rectTransform);

        markerStamp = UIKit.CreateFreeStamp("Label", marker, "BOSS", 18f, UIKit.Cream, 0f, out markerLabel);
        RectTransform labelRect = markerStamp.rectTransform;
        labelRect.anchorMin = labelRect.anchorMax = new Vector2(0.5f, 0.5f);
        labelRect.pivot = new Vector2(0.5f, 1f);
        labelRect.anchoredPosition = new Vector2(0f, -(arrowSize * 0.5f + 6f));
    }

    protected override void OnShow()
    {
        content.alpha = 0f;
        markerGroup.alpha = 0f;
    }

    protected override void OnHide()
    {
        TopReserve = 0f;
        bannerGroup.alpha = 0f;
    }

    private void OnDisable()
    {
        TopReserve = 0f;
    }

    protected override void Update()
    {
        base.Update();

        if (!IsVisible)
            return;

        BossController boss = BossController.Current;
        bool alive = boss != null && boss.Health != null && !boss.Health.IsDead;
        // Bar tetap terlihat sebentar setelah boss mati supaya bar kosong sempat terbaca.
        bool showBar = boss != null && (alive || Time.time - boss.DeathTime < 1.2f);

        if (boss != shown && boss != null)
            BeginBoss(boss);

        FitWidth();

        float slide = Mathf.Clamp01((Time.unscaledTime - introStart) / slideTime);
        float eased = 1f - Mathf.Pow(1f - slide, 3f);
        frame.anchoredPosition = new Vector2(0f, -topOffset + (1f - eased) * (FrameHeight + topOffset + 20f));
        content.alpha = Mathf.MoveTowards(content.alpha, showBar ? 1f : 0f, 6f * Time.unscaledDeltaTime);
        TopReserve = content.alpha > 0.01f ? topOffset + FrameHeight : 0f;

        if (boss != null)
            RefreshBar(boss);

        RefreshBanner();
        RefreshMarker(boss, alive);
    }

    // ---------- Bar ----------

    private void BeginBoss(BossController boss)
    {
        shown = boss;
        shownRatio = chipRatio = boss.Health != null ? boss.Health.HealthRatio : 1f;
        introStart = Time.unscaledTime;

        bool final = boss.IsFinal;
        finalStamp.gameObject.SetActive(final);
        string title = boss.Data != null ? boss.Data.title : string.Empty;
        nameLabel.text = boss.DisplayName + (string.IsNullOrEmpty(title) ? string.Empty
            : "  <size=65%><color=" + UIKit.MutedHex + ">" + title + "</color></size>");

        BuildMarkers(boss.Data);

        bannerKicker.text = final ? "FINAL BOSS  ·  FLOOR " + boss.Floor : "BOSS  ·  FLOOR " + boss.Floor;
        UIKit.SetStamp(bannerStamp, bannerName, boss.DisplayName, UIKit.Cream);
        bannerTitle.text = title;
        UIKit.ForceRebuild(banner);
    }

    private void BuildMarkers(BossData data)
    {
        UIKit.ClearChildren(markers);

        if (data == null || data.phaseThresholds == null)
            return;

        foreach (float threshold in data.phaseThresholds)
        {
            if (threshold <= 0f || threshold >= 1f)
                continue;

            Image line = UIKit.CreateImage("Phase", markers, UIKit.Ink, false);
            RectTransform lineRect = line.rectTransform;
            lineRect.anchorMin = new Vector2(threshold, 0f);
            lineRect.anchorMax = new Vector2(threshold, 1f);
            lineRect.pivot = new Vector2(0.5f, 0.5f);
            lineRect.anchoredPosition = Vector2.zero;
            lineRect.sizeDelta = new Vector2(3f, 6f);
        }
    }

    private void RefreshBar(BossController boss)
    {
        float ratio = boss.Health != null ? Mathf.Clamp01(boss.Health.HealthRatio) : 0f;

        if (ratio < shownRatio - 0.0001f)
            lastDamageTime = Time.unscaledTime;

        shownRatio = ratio;

        // Dipulihkan (mis. oleh Support): chip ikut naik langsung. Terkena damage: chip menahan lalu menyusut.
        if (ratio >= chipRatio)
            chipRatio = ratio;
        else if (Time.unscaledTime - lastDamageTime > chipHold)
            chipRatio = Mathf.MoveTowards(chipRatio, ratio, Time.unscaledDeltaTime / Mathf.Max(0.05f, chipShrink));

        UIKit.SetBarFill(barFill.rectTransform, ratio);
        UIKit.SetBarFill(chipFill.rectTransform, chipRatio);

        // Fase 1 sedikit redup, fase berikutnya makin terang dan pendar di belakang bar berdenyut.
        Color aura = boss.Aura != null ? boss.Aura.CurrentColor : boss.Data != null ? boss.Data.AuraColor : UIKit.TradeOff;
        int phase = boss.Phase;
        float lift = boss.PhaseCount > 1 ? (phase - 1f) / (boss.PhaseCount - 1f) : 0f;
        Color fill = Color.Lerp(aura * 0.78f, Color.Lerp(aura, Color.white, 0.2f), lift);
        fill.a = 1f;
        barFill.color = fill;

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (boss.IsEnraged ? 9f : 4f));
        barGlow.color = new Color(aura.r, aura.g, aura.b, (0.12f + 0.25f * lift) * (0.6f + 0.4f * pulse));

        bool immune = boss.IsImmune;
        barGroup.alpha = immune ? 0.55f : 1f;

        if (immuneStamp.gameObject.activeSelf != immune)
            immuneStamp.gameObject.SetActive(immune);

        phaseLabel.text = boss.PhaseCount > 1 ? "FASE " + phase + "/" + boss.PhaseCount : string.Empty;
    }

    // Selebar mungkin sampai Max Width Ratio layar, tanpa masuk area kartu HUD kiri atas.
    private void FitWidth()
    {
        float side = fallbackSideClearance;

        if (ui != null && ui.Hud != null)
        {
            RectTransform card = ui.Hud.CardRect;
            side = card.anchoredPosition.x + card.rect.width + hudGap;
        }

        float width = Mathf.Clamp(rect.rect.width - 2f * side, minWidth, rect.rect.width * maxWidthRatio);

        if (!Mathf.Approximately(frame.sizeDelta.x, width))
            frame.sizeDelta = new Vector2(width, FrameHeight);
    }

    // ---------- Banner ----------

    // Muncul 0,25 detik, bertahan Banner Time, lalu memudar 0,4 detik. Ikut waktu unscaled seperti layar lain.
    private void RefreshBanner()
    {
        float t = Time.unscaledTime - introStart;
        float alpha = t < 0f ? 0f
            : t < 0.25f ? t / 0.25f
            : t < 0.25f + bannerTime ? 1f
            : 1f - Mathf.Clamp01((t - 0.25f - bannerTime) / 0.4f);

        if (ui != null && ui.IsPaused)
            alpha = 0f;

        bannerGroup.alpha = alpha;

        if (alpha <= 0f || shown == null)
            return;

        // Stiker sedikit membesar saat muncul.
        float pop = 1f + 0.12f * Mathf.Clamp01(1f - t / 0.35f);
        bannerStamp.rectTransform.localScale = Vector3.one * pop;

        Color aura = shown.Aura != null ? shown.Aura.CurrentColor : shown.Data != null ? shown.Data.AuraColor : UIKit.Accent;
        bannerLine.color = aura;
        bannerKicker.color = Color.Lerp(aura, Color.white, 0.35f);
    }

    // ---------- Penanda luar layar ----------

    private void RefreshMarker(BossController boss, bool alive)
    {
        if (cam == null || !cam.isActiveAndEnabled)
            cam = Camera.main;

        if (!alive || cam == null)
        {
            markerGroup.alpha = Mathf.MoveTowards(markerGroup.alpha, 0f, 8f * Time.unscaledDeltaTime);
            return;
        }

        float height = boss.Data != null ? 1.6f * boss.Data.scale : 2.4f;
        bool onScreen = WaypointProjection.Project(cam, rect, edgeMargin, boss.transform.position + Vector3.up * height,
            out Vector2 _, out Vector2 direction, out float scale);

        // Boss terlihat di layar tidak perlu penanda.
        markerGroup.alpha = Mathf.MoveTowards(markerGroup.alpha, onScreen ? 0f : 1f, 8f * Time.unscaledDeltaTime);

        if (onScreen)
            return;

        Color aura = boss.Aura != null ? boss.Aura.CurrentColor : UIKit.TradeOff;
        arrowFill.color = aura;

        PlayerHealth player = PlayerHealth.Current;
        float meters = player != null ? Vector3.Distance(player.transform.position, boss.transform.position) : 0f;
        UIKit.SetStamp(markerStamp, markerLabel, "BOSS  " + Mathf.CeilToInt(meters) + " m", UIKit.Cream);

        float bob = Mathf.Sin(Time.unscaledTime * 4f) * 5f;
        marker.anchoredPosition = direction * scale - direction * bob;
        arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + 90f);
    }
}
