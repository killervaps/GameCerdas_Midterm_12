using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Modal "Mulai Run", dibuka tombol MULAI di menu utama. Hanya ada satu cara bermain: run utama.
// Floor biasa di dungeon prosedural, boss floor di salah satu arena. Skor diamankan otomatis saat run berakhir.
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
        RunStructure structure = run != null ? run.Structure : null;
        int floors = structure != null ? structure.FloorCount : 11;
        string bosses = structure != null ? structure.BossFloorList() : "4, 8, 11";

        summary.text =
            "Turun <b>" + floors + " floor</b>. Floor biasa ada di <b>dungeon</b> yang dibangun ulang setiap floor. " +
            "Boss floor (<b>" + bosses + "</b>) ada di salah satu arena, dan final boss di floor terakhir.\n\n" +
            "Pilih 1 dari 3 gate buff di awal run dan di Safezone tepat sebelum boss floor. Floor biasa langsung " +
            "bersambung lewat portal Goal, termasuk setelah boss. Skor diamankan otomatis saat menang, mati, atau keluar.";

        UIKit.ClearChildren(chips);
        // Satu baris tanpa bungkus: label dibuat pendek supaya muat di panel.
        AddChip(floors + " floor");
        AddChip("Boss " + bosses);
        AddChip("Buff 1 dari 3");
        AddChip("Skor + Koin");

        UIKit.ForceRebuild((RectTransform)summary.transform.parent);
    }

    private void AddChip(string text)
    {
        Image chip = UIKit.CreateStamp("Chip", chips, 16f, 0f, out TextMeshProUGUI label);
        UIKit.SetStamp(chip, label, text, UIKit.PanelLight);
        label.color = UIKit.Text;
    }
}
