using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Modal "Mulai Run", dibuka tombol MULAI di menu utama. Hanya ada satu cara bermain: run utama.
// Floor biasa di dungeon prosedural, boss floor di salah satu arena, ekstraksi di Safezone setiap beberapa floor.
// Ringkasan diambil dari pengaturan RunManager, jadi tetap benar jika angka di Inspector diubah. Esc menutup (diurus GameUI).
public class ModeSelectScreen : UIScreen
{
    private const float PanelWidth = 760f;

    private TextMeshProUGUI summary;
    private RectTransform chips;

    protected override void Build()
    {
        Image dim = UIKit.CreateImage("Dim", rect, UIKit.Backdrop, false);
        dim.raycastTarget = true;
        UIKit.Stretch(dim.rectTransform);

        Image panel = UIKit.CreatePanel("Panel", rect, UIKit.Panel);
        UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(PanelWidth, 0f));
        UIKit.AddVertical(panel.gameObject, 20f, new RectOffset(48, 48, 60, 36));
        UIKit.FitHeight(panel.gameObject);

        // Tab stiker krem di tepi atas panel, sama seperti Pengaturan.
        Image header = UIKit.CreateFreeStamp("Header", panel.transform, "Mulai Run", 30f, UIKit.Cream, -3f, out _);
        UIKit.SetShadowDistance(header, new Vector2(5f, -6f));
        UIKit.Layout(header).ignoreLayout = true;
        RectTransform headerRect = header.rectTransform;
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(0f, 1f);
        headerRect.pivot = new Vector2(0f, 0.5f);
        headerRect.anchoredPosition = new Vector2(44f, 2f);

        summary = UIKit.CreateText("Summary", panel.transform, string.Empty, 21f, UIKit.Text);

        chips = UIKit.CreateRect("Chips", panel.transform);
        HorizontalLayoutGroup chipLayout = UIKit.AddHorizontal(chips.gameObject, 10f, null, TextAnchor.MiddleLeft);
        chipLayout.childForceExpandWidth = false;

        RectTransform buttons = UIKit.CreateRect("Buttons", panel.transform);
        UIKit.AddHorizontal(buttons.gameObject, 14f, new RectOffset(0, 0, 10, 0), TextAnchor.MiddleRight);
        UIKit.Layout(buttons, 70f);

        Button cancel = UIKit.CreateButton("CancelButton", buttons, "BATAL", UIKit.Safe(ui.CloseModeSelect), 56f);
        UIKit.Layout(cancel, 56f, 180f);

        Button start = UIKit.CreateButton("StartButton", buttons, "MULAI RUN", UIKit.Safe(ui.StartGame), 60f, true);
        UIKit.Layout(start, 60f, 260f);

        firstSelected = start;
    }

    protected override void OnShow()
    {
        RunManager run = ui.Run;
        int bossEvery = run != null ? run.EndlessWaves.bossEvery : 6;

        summary.text =
            "Turun floor demi floor. Floor biasa ada di <b>dungeon</b> yang dibangun ulang setiap floor. " +
            (bossEvery > 0
                ? "Setiap <b>" + bossEvery + " floor</b> ada <b>boss floor</b> di salah satu arena."
                : "Belum ada boss floor.") +
            "\n\nDi Safezone kamu memilih gate sebelum turun. Portal <b>Ekstraksi</b> muncul sesekali untuk mengamankan skor. " +
            "Mati berarti setengah skor sementara hilang.";

        UIKit.ClearChildren(chips);
        AddChip("Dungeon BSP");
        AddChip(bossEvery > 0 ? "Boss tiap " + bossEvery + " floor" : "Tanpa boss");
        AddChip("Ekstraksi");
        AddChip("Skor Aura + Koin");

        UIKit.ForceRebuild((RectTransform)summary.transform.parent);
    }

    private void AddChip(string text)
    {
        Image chip = UIKit.CreateStamp("Chip", chips, 16f, 0f, out TextMeshProUGUI label);
        UIKit.SetStamp(chip, label, text, UIKit.PanelLight);
        label.color = UIKit.Text;
    }
}
