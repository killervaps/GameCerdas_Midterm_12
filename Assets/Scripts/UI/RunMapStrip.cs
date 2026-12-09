using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Peta run: satu baris token, satu per floor di RunStructure. Dipakai kartu Safezone (preview musuh) dan menu jeda.
//   Floor biasa   token bernomor. Boss floor = token merah tua berikon tengkorak, final boss lebih besar.
//   Sudah lewat   slate dengan ikon centang hijau.
//   Sekarang      krem (merah untuk boss floor), lebih besar dan miring.
// Ikon tengkorak dan centang digambar dari pola piksel, jadi tidak bergantung pada glyph font.
public static class RunMapStrip
{
    private static readonly Color BossFill = new Color(0.55f, 0.2f, 0.22f);

    private static readonly string[] SkullPattern =
    {
        ".#######.",
        "#########",
        "##..#..##",
        "##..#..##",
        "#########",
        ".###.###.",
        "..#####..",
        "..#.#.#..",
        "........."
    };

    private static readonly string[] CheckPattern =
    {
        "........#",
        ".......##",
        "......##.",
        "#....##..",
        "##..##...",
        ".####....",
        "..##.....",
        ".........",
        "........."
    };

    private static Sprite skull;
    private static Sprite check;

    private const float Spacing = 4f;

    public static RectTransform Create(Transform parent, string name)
    {
        RectTransform row = UIKit.CreateRect(name, parent);
        HorizontalLayoutGroup layout = UIKit.AddHorizontal(row.gameObject, Spacing, null, TextAnchor.MiddleLeft);
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        return row;
    }

    // Membangun ulang token sesuai floor sekarang. Disembunyikan di luar run utama (Debug Classic Run).
    // Ukuran token dikecilkan supaya seluruh baris muat di Max Width. Lebar minimum token ikut menentukan lebar
    // wadah, jadi baris yang lebih lebar dari kartu akan mendorong isi kartu keluar dari tepinya.
    public static void Refresh(RectTransform row, RunManager run, float nodeSize, float maxWidth)
    {
        if (row == null)
            return;

        UIKit.ClearChildren(row);

        bool show = run != null && run.IsEndless && run.TotalRounds > 0 && run.CurrentRound > 0;

        if (row.gameObject.activeSelf != show)
            row.gameObject.SetActive(show);

        if (!show)
            return;

        int total = run.TotalRounds;
        int current = Mathf.Clamp(run.CurrentRound, 1, total);

        float units = 0f;

        for (int floor = 1; floor <= total; floor++)
            units += SizeFactor(run.FloorTypeOf(floor), floor == current);

        if (units > 0f)
            nodeSize = Mathf.Min(nodeSize, (maxWidth - Spacing * (total - 1)) / units);

        UIKit.Layout(row, nodeSize * 1.6f);

        for (int floor = 1; floor <= total; floor++)
        {
            FloorType type = run.FloorTypeOf(floor);
            bool boss = type != FloorType.Normal;
            bool final = type == FloorType.FinalBoss;
            bool past = floor < current;
            bool now = floor == current;

            float size = nodeSize * SizeFactor(type, now);
            Color fill = now ? (boss ? UIKit.TradeOff : UIKit.Cream)
                : past ? UIKit.PanelLight
                : boss ? BossFill
                : UIKit.Well;

            string text = boss || past ? string.Empty : floor.ToString();
            Image token = UIKit.CreateToken("Floor" + floor, row, size, fill, text, out TextMeshProUGUI label);

            if (!now)
                label.color = UIKit.TextMuted;
            else
                token.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -6f);

            if (past)
                AddIcon(token, Check, UIKit.Buff, size);
            else if (boss)
                AddIcon(token, Skull, now ? UIKit.DarkOf(fill) : UIKit.Cream, size);
        }
    }

    private static float SizeFactor(FloorType type, bool now)
    {
        return (type == FloorType.FinalBoss ? 1.35f : type == FloorType.Boss ? 1.15f : 1f) * (now ? 1.15f : 1f);
    }

    private static void AddIcon(Image token, Sprite sprite, Color color, float size)
    {
        Image icon = UIKit.CreateImage("Icon", token.transform, color, false);
        icon.sprite = sprite;
        icon.preserveAspect = true;
        float padding = size * 0.22f;
        UIKit.Stretch(icon.rectTransform, padding, padding, padding, padding);
    }

    private static Sprite Skull => skull != null ? skull : skull = FromPattern("RunMapSkull", SkullPattern);

    private static Sprite Check => check != null ? check : check = FromPattern("RunMapCheck", CheckPattern);

    // Pola baris teratas = baris atas sprite. '#' = piksel putih, selain itu transparan. Warna dari Image.color.
    private static Sprite FromPattern(string name, string[] pattern)
    {
        int height = pattern.Length;
        int width = pattern[0].Length;
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = name,
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave
        };

        Color32[] pixels = new Color32[width * height];

        for (int y = 0; y < height; y++)
        {
            string line = pattern[height - 1 - y];

            for (int x = 0; x < width; x++)
                pixels[y * width + x] = x < line.Length && line[x] == '#' ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
        }

        texture.SetPixels32(pixels);
        texture.Apply();

        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f);
        sprite.name = name;
        sprite.hideFlags = HideFlags.DontSave;
        return sprite;
    }
}
