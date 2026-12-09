using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

// Debug PCG untuk Game view, ikut AI Debug Mode (F1).
//   Panel     seed run, arena dan biasnya, komposisi musuh, laporan generate-and-test musuh dan item
//             (berhasil, gagal, percobaan, ditolak per aturan).
//   Overlay   digambar di dunia dengan GL: kotak area spawn (cyan), lingkaran aman MC (merah),
//             musuh di lantai (hijau), musuh di titik khusus (ungu), item (biru muda),
//             kandidat ditolak (silang, warna = aturan yang menolak).
//   Dungeon   Mode Dungeon: seed dungeon, hasil BFS Validation, Metrics Dungeon, dan overlay jalur BFS Start-Goal (cyan),
//             room (hijau), safe room (biru), titik Boss Room (warna role), vault (emas), pintu vault (biru), kunci (emas).
//   Kontrol   F5 ulangi ronde dengan seed yang sama (hasil harus identik), F6 seed baru lalu ulangi ronde,
//             kolom seed + tombol untuk memulai run baru dengan seed tertentu.
//             F9 selesaikan floor ini (atau lewati portal setelah floor bersih), Shift+F9 auto finish setiap floor.
public class PcgDebugPanel : MonoBehaviour
{
    [Header("References (dicari otomatis jika kosong)")]
    [SerializeField] private RunManager runManager;
    [SerializeField] private EnemySpawner enemySpawner;
    [SerializeField] private ItemSpawner itemSpawner;

    [Header("Layout")]
    [SerializeField] private bool showPanel = true;
    // Aktif = panel dan overlay hanya tampil saat AI Debug Mode menyala (F1).
    [SerializeField] private bool followDebugToggle = true;
    // Jarak dari pojok kiri bawah layar.
    [SerializeField] private Vector2 margin = new Vector2(10f, 10f);
    [SerializeField] private float width = 340f;
    [SerializeField] private float uiScale = 1f;
    [SerializeField] private float refreshInterval = 0.2f;

    [Header("Overlay")]
    [SerializeField] private bool drawOverlay = true;
    [SerializeField] private bool drawRejected = true;
    [SerializeField] private bool drawThroughWalls = true;

    [Header("Hotkeys")]
    [SerializeField] private bool hotkeys = true;

    private static readonly Color AreaColor = new Color(0.2f, 0.9f, 1f, 0.8f);
    private static readonly Color SafeColor = new Color(1f, 0.25f, 0.25f, 0.9f);
    private static readonly Color EnemyColor = new Color(0.3f, 1f, 0.4f, 1f);
    private static readonly Color AnchorColor = new Color(0.75f, 0.45f, 1f, 1f);
    private static readonly Color ItemColor = new Color(0.4f, 0.85f, 1f, 1f);
    private static readonly Color PathColor = new Color(0.3f, 0.95f, 1f, 1f);
    private static readonly Color RoomColor = new Color(0.3f, 1f, 0.4f, 0.6f);
    private static readonly Color SafeRoomColor = new Color(0.3f, 0.6f, 1f, 0.9f);
    private static readonly Color VaultColor = new Color(1f, 0.78f, 0.25f, 1f);
    private static readonly Color DoorColor = new Color(0.31f, 0.64f, 1f, 1f);
    private static readonly Color GraphColor = new Color(1f, 0.55f, 0.15f, 0.9f);

    private readonly StringBuilder builder = new StringBuilder();

    private string text = string.Empty;
    private int lineCount = 1;
    private float nextRefresh;
    private GUIStyle style;
    private string seedInput = string.Empty;
    private Material material;
    private GateGenerator gateGenerator;

    private bool Visible => showPanel && (!followDebugToggle || AIDebugSettings.Enabled);

    private void Awake()
    {
        if (runManager == null)
            runManager = FindAnyObjectByType<RunManager>();

        if (enemySpawner == null)
            enemySpawner = FindAnyObjectByType<EnemySpawner>();

        if (itemSpawner == null)
            itemSpawner = FindAnyObjectByType<ItemSpawner>();

        Shader shader = Shader.Find("Hidden/Internal-Colored");

        if (shader != null)
        {
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_Cull", (int)CullMode.Off);
            material.SetInt("_ZWrite", 0);
            material.SetInt("_ZTest", (int)(drawThroughWalls ? CompareFunction.Always : CompareFunction.LessEqual));
        }
    }

    private void OnEnable()
    {
        RenderPipelineManager.endCameraRendering += HandleEndCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.endCameraRendering -= HandleEndCameraRendering;
    }

    private void OnDestroy()
    {
        if (material != null)
            Destroy(material);
    }

    private void Update()
    {
        if (!Visible)
            return;

        if (hotkeys && Keyboard.current != null)
        {
            if (Keyboard.current.f5Key.wasPressedThisFrame)
                Regenerate(false);
            else if (Keyboard.current.f6Key.wasPressedThisFrame)
                Regenerate(true);
            else if (Keyboard.current.f9Key.wasPressedThisFrame && runManager != null)
            {
                if (Keyboard.current.shiftKey.isPressed)
                    runManager.DebugAutoFinish = !runManager.DebugAutoFinish;
                else if (runManager.CanDebugFinish)
                    runManager.DebugFinishFloor();
            }
        }

        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + refreshInterval;
            BuildText();
        }
    }

    // ---------- Kontrol ----------

    private void Regenerate(bool newSeed)
    {
        if (runManager == null || !runManager.CanRegenerate)
        {
            Debug.Log("PCG debug: regenerate hanya bisa di Safezone atau saat bertarung.", this);
            return;
        }

        if (newSeed && PcgDirector.Current != null)
            PcgDirector.Current.RerollSeed();

        runManager.RegenerateRound();
        nextRefresh = 0f;
    }

    private void RestartWithSeed()
    {
        if (runManager == null || PcgDirector.Current == null || !int.TryParse(seedInput.Trim(), out int seed))
        {
            Debug.LogWarning("PCG debug: isi kolom seed dengan angka, dan pastikan PcgDirector ada di scene.", this);
            return;
        }

        PcgDirector.Current.QueueSeedForNextRun(seed);
        runManager.StartRun();
        nextRefresh = 0f;
    }

    // ---------- Panel ----------

    private void BuildText()
    {
        builder.Clear();
        lineCount = 1;

        PcgDirector director = PcgDirector.Current;

        builder.Append("<b>PCG</b>  ");

        if (director != null && director.HasRunSeed)
            builder.Append("seed <color=#ffee55><b>").Append(director.RunSeed).Append("</b></color>");
        else
            builder.Append("<color=#ff8866>PcgDirector belum ada</color>");

        if (runManager != null && runManager.CurrentRound > 0)
            builder.Append("  <color=#aaaaaa>").Append(runManager.RoundLabel(runManager.CurrentRound).ToLowerInvariant()).Append("</color>");

        // Jenis stage floor dan medan hasilnya (boss floor = arena, floor biasa = dungeon).
        if (runManager != null && runManager.CurrentRound > 0)
            Line("Stage: <color=#ffc040>").Append(runManager.CurrentFloorType).Append(" / ").Append(runManager.CurrentStage)
                .Append("</color> <color=#aaaaaa>(medan ").Append(runManager.Mode)
                .Append(runManager.IsEndless
                    ? ", boss floor " + runManager.Structure.BossFloorList() + ", Safezone " + (runManager.BuffGateOffered ? "gate buff" : "portal Lanjut") +
                      ", Goal ke " + (runManager.GoalLeadsToSafezone ? "Safezone" : "floor berikutnya")
                    : ", Debug Classic Run")
                .Append(")</color>");

        AppendBoss();

        AppendArena();
        AppendDungeon();

        WaveData wave = runManager != null ? runManager.CurrentWave : null;
        Line("Komposisi: ").Append(wave != null ? wave.Describe() : "-");

        if (runManager != null)
        {
            Line("Objective: <color=#ffc040>").Append(runManager.CurrentObjective).Append("</color> <color=#aaaaaa>(")
                .Append(runManager.ObjectiveReason).Append(")</color>");

            ObjectiveRunner runner = ObjectiveRunner.Current;

            if (runner != null && runner.Active != null)
                builder.Append("  ").Append(runner.Active.HudText);

            if (runner != null && runner.Active is SurvivalObjective survival)
                Line("  <color=#ffc040>survival</color> ").Append(survival.DebugStatus);

            if (runner != null && runner.Active is HoldZoneObjective holdZone)
            {
                Line("  <color=#ffc040>zona</color> ").Append(holdZone.DebugStatus);

                TacticalCoordinator coordinator = TacticalCoordinator.Current;

                if (coordinator != null)
                {
                    builder.Append(", MC ").Append(coordinator.Group.PlayerInObjective ? "di zona" : "di luar");

                    foreach (EnemyController enemy in coordinator.Registry)
                    {
                        if (enemy.IsZoneGuard)
                            builder.Append(", penjaga ").Append(enemy.name);
                    }
                }
            }
        }

        AppendEnemies();
        AppendItems();

        Line("<color=#aaaaaa>Ditolak:</color> ")
            .Append(Swatch(PcgReject.TooCloseToPlayer, "pemain")).Append(' ')
            .Append(Swatch(PcgReject.Obstacle, "obstacle")).Append(' ')
            .Append(Swatch(PcgReject.TooCloseToOther, "jarak")).Append(' ')
            .Append(Swatch(PcgReject.Elevated, "menara")).Append(' ')
            .Append(Swatch(PcgReject.Unreachable, "jalur"));

        Line("<color=#aaaaaa>[F5] ulangi seed  [F6] seed baru  [F9] selesaikan floor  [Shift+F9] auto finish</color>");

        if (runManager != null && runManager.DebugAutoFinish)
            builder.Append("  <color=#ff8866>AUTO FINISH AKTIF</color>");

        text = builder.ToString();
    }

    private DungeonGenerator ActiveDungeon =>
        runManager != null && runManager.Mode == GameMode.Dungeon && runManager.Dungeon != null && runManager.Dungeon.HasLayout
            ? runManager.Dungeon
            : null;

    private void AppendDungeon()
    {
        DungeonGenerator dungeon = ActiveDungeon;

        if (dungeon == null)
            return;

        DungeonMetrics m = dungeon.Metrics;

        Line("<b>Dungeon</b> seed ").Append(m.seed);

        if (m.builtSeed != m.seed)
            builder.Append(" -> ").Append(m.builtSeed);

        builder.Append("  ").Append(m.valid ? "<color=#66ff88>VALID</color>" : "<color=#ff6655>TIDAK VALID</color>")
            .Append(" <color=#aaaaaa>(").Append(m.attempts).Append(" percobaan)</color>");

        Line("  ").Append(m.roomCount).Append(" room / ").Append(m.leafCount).Append(" leaf, floor ")
            .Append(m.floorCells).Append(" (").Append(m.FloorPercent.ToString("0")).Append("%), corridor ").Append(m.corridorCells)
            .Append(", wall ").Append(m.wallCells);

        builder.Append(", obor ").Append(dungeon.TorchPositions.Count);

        Line("  dekorasi ").Append(dungeon.PropCount).Append(" props (penghalang ").Append(dungeon.BlockingPropCount)
            .Append(", ditolak BFS ").Append(dungeon.RejectedPropCount).Append(")  <color=#aaaaaa>tema");

        for (RoomTheme theme = RoomTheme.Storage; theme <= RoomTheme.Hall; theme++)
        {
            int count = 0;

            foreach (RoomTheme roomTheme in dungeon.RoomThemes)
            {
                if (roomTheme == theme)
                    count++;
            }

            builder.Append(' ').Append(DungeonGenerator.ThemeLabel(theme)).Append(' ').Append(count);
        }

        builder.Append("</color>");

        DungeonAtmosphere atmosphere = dungeon.GetComponent<DungeonAtmosphere>();

        if (atmosphere != null)
            builder.Append(", suasana ").Append(Mathf.RoundToInt(atmosphere.Weight * 100f)).Append('%');

        if (dungeon.FloorVariantCells > 0)
        {
            builder.Append(", lantai varian ").Append(dungeon.FloorVariantCells).Append(" (")
                .Append((100f * dungeon.FloorVariantCells / Mathf.Max(1, dungeon.FloorCellCount)).ToString("0")).Append("%)");
        }

        Line("  jalur Start-Goal <color=#4cf2ff>").Append(m.pathBfs).Append(" cell</color> (")
            .Append((m.pathBfs * dungeon.TileSize).ToString("0")).Append(" m)  <color=#aaaaaa>A/B/C ")
            .Append(m.pathLastRoom).Append('/').Append(m.pathGeometric).Append('/').Append(m.pathBfs).Append("</color>");

        int enemies = enemySpawner != null ? enemySpawner.Spawned.Count : 0;
        string density = enemies > 0 ? "1 per " + Mathf.RoundToInt((float)m.floorCells / enemies) + " cell" : "-";

        Line("  musuh ").Append(enemies).Append(" (").Append(density).Append("), boss ").Append(dungeon.BossPoints.Count)
            .Append(" titik, bangun ").Append((m.generateMs + m.buildMs).ToString("0")).Append(" ms, NavMesh ")
            .Append(m.bakeMs.ToString("0")).Append(" ms");

        AppendRoomGraph(dungeon.RoomGraph);
        AppendVault(dungeon);
    }

    // Ringkasan graf ruangan: jumlah edge, pintu, dan posisi MC di graf.
    private void AppendRoomGraph(DungeonRoomGraph graph)
    {
        if (graph == null)
            return;

        int edges = 0;
        int doors = 0;
        int maxDoors = 0;

        for (int r = 0; r < graph.RoomCount; r++)
        {
            edges += graph.Neighbors(r).Count;
            doors += graph.EntranceCount(r);
            maxDoors = Mathf.Max(maxDoors, graph.EntranceCount(r));
        }

        Line("  <color=#ff8c26>graf</color> ").Append(graph.RoomCount).Append(" room, ").Append(edges / 2).Append(" sambungan, pintu ")
            .Append(doors).Append(" (maks ").Append(maxDoors).Append(" per room)");

        Minimap minimap = Minimap.Current;

        if (minimap != null && minimap.RoomCount > 0)
            Line("  <color=#ff8c26>minimap</color> ").Append(minimap.RevealedRooms).Append("/").Append(minimap.RoomCount)
                .Append(" room terbuka, fog <color=#ffc040>mati selama F1</color>");

        PlayerHealth player = PlayerHealth.Current;

        if (player == null)
            return;

        int room = graph.RoomOf(player.transform.position);
        builder.Append(", MC di ").Append(room >= 0 ? "room " + room + " (" + graph.EntranceCount(room) + " pintu)" : "koridor");
    }

    private void AppendVault(DungeonGenerator dungeon)
    {
        Line("  <b>Vault</b> ").Append(dungeon.DeadEndRooms.Count).Append(" dead-end, ");

        if (dungeon.VaultRoom == null)
        {
            builder.Append("<color=#aaaaaa>tidak ada (").Append(dungeon.VaultMessage).Append(")</color>");
            return;
        }

        builder.Append("<color=#ffc040>").Append(dungeon.VaultMessage).Append("</color>");

        DungeonVault vault = dungeon.Vault;

        if (vault != null)
            Line("  status ").Append(vault.StatusText());

        // Peluang rarity chest: peluang gate biasa yang dinormalisasi ke rarity minimum ke atas.
        if (gateGenerator == null)
            gateGenerator = FindAnyObjectByType<GateGenerator>();

        GateGenerator generator = gateGenerator;

        if (generator == null)
            return;

        Line("  <color=#aaaaaa>chest</color>");

        for (int r = (int)dungeon.VaultMinRarity; r < GateRarityStyle.Count; r++)
        {
            GateRarity rarity = (GateRarity)r;
            float chance = DungeonVault.ChanceOf(generator, rarity, dungeon.VaultMinRarity);

            if (chance <= 0f)
                continue;

            builder.Append(' ').Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(GateRarityStyle.Color(rarity))).Append('>').Append(GateRarityStyle.Label(rarity)).Append("</color> ").Append(Mathf.RoundToInt(chance * 100f)).Append('%');
        }
    }

    // Boss yang sedang hidup (nama, HP, fase, aura, status kebal/enrage), atau boss floor berikutnya di Safezone.
    private void AppendBoss()
    {
        BossController boss = BossController.Current;

        if (boss != null && boss.Data != null)
        {
            BossData data = boss.Data;
            float ratio = boss.Health != null ? boss.Health.HealthRatio : 0f;
            Line("Boss: <color=#ff8080>").Append(data.displayName).Append("</color> <color=#aaaaaa>(").Append(data.title)
                .Append(")</color> HP ").Append(boss.Health != null ? boss.Health.CurrentHealth.ToString("0") : "-")
                .Append('/').Append(boss.Health != null ? boss.Health.MaxHealth.ToString("0") : "-")
                .Append(" (").Append(Mathf.CeilToInt(ratio * 100f)).Append("%), fase ").Append(boss.Phase).Append('/').Append(boss.PhaseCount)
                .Append(", aura ").Append(GateRarityStyle.Label(data.auraRarity))
                .Append(", skala ").Append(data.scale.ToString("0.0"))
                .Append(boss.IsImmune ? ", <color=#ffffff>KEBAL</color>" : string.Empty)
                .Append(boss.IsEnraged ? ", <color=#ff5050>ENRAGE</color>" : string.Empty);

            BossBrain brain = BossBrain.Current;

            if (brain != null)
                Line("  BossBrain: ").Append(brain.DebugDetail);

            return;
        }

        WaveData wave = runManager != null ? runManager.CurrentWave : null;

        if (wave != null && wave.Boss != null)
            Line("Boss floor ini: <color=#ff8080>").Append(wave.Boss.displayName).Append("</color> <color=#aaaaaa>(")
                .Append(wave.Boss.title).Append(", HP x").Append(wave.Boss.healthMultiplier.ToString("0.0"))
                .Append(", ").Append(wave.Boss.PhaseCount).Append(" fase, aura ").Append(GateRarityStyle.Label(wave.Boss.auraRarity))
                .Append(", ").Append(wave.Boss.name).Append(")</color>");
    }

    private void AppendArena()
    {
        PcgSpawnArea area = enemySpawner != null ? enemySpawner.CurrentArea : null;
        Arena arena = runManager != null ? runManager.CurrentArena : null;

        Line("Arena: ").Append(arena != null ? arena.DisplayName : area != null ? area.name : "-");

        if (area == null || area.RoleBias == null || area.RoleBias.Count == 0)
            return;

        builder.Append("  <color=#aaaaaa>bias</color>");

        foreach (ArenaRoleBias bias in area.RoleBias)
        {
            if (bias == null)
                continue;

            builder.Append(' ').Append(bias.role).Append(" x").Append(bias.weightMultiplier.ToString("0.##"));

            if (bias.maxBonus > 0)
                builder.Append(" +").Append(bias.maxBonus);
        }
    }

    private void AppendEnemies()
    {
        if (enemySpawner == null)
            return;

        PcgPlacementReport report = enemySpawner.LastReport;

        Line("Musuh: ").Append(enemySpawner.Spawned.Count).Append(" muncul, ")
            .Append(enemySpawner.AnchorPositions.Count).Append(" di titik khusus");

        AppendReport(report);
    }

    private void AppendItems()
    {
        if (itemSpawner == null)
        {
            Line("Item: <color=#aaaaaa>ItemSpawner belum ada</color>");
            return;
        }

        Line("Item: ").Append(itemSpawner.Spawned.Count).Append(" tersisa di arena");
        AppendReport(itemSpawner.LastReport);
    }

    private void AppendReport(PcgPlacementReport report)
    {
        Line("  lantai ").Append(report.Placed).Append('/').Append(report.Requested)
            .Append(", gagal ").Append(report.Failed)
            .Append(", ").Append(report.Attempts).Append(" percobaan");

        Line("  ditolak ").Append(report.RejectedTotal).Append(": ")
            .Append(Count(PcgReject.TooCloseToPlayer, report.RejectedPlayer)).Append(' ')
            .Append(Count(PcgReject.Obstacle, report.RejectedObstacle)).Append(' ')
            .Append(Count(PcgReject.TooCloseToOther, report.RejectedSpacing)).Append(' ')
            .Append(Count(PcgReject.Elevated, report.RejectedElevated)).Append(' ')
            .Append(Count(PcgReject.Unreachable, report.RejectedUnreachable));

        if (report.RejectedNoGround > 0)
            builder.Append(" <color=#999999>").Append(report.RejectedNoGround).Append("</color>");
    }

    private StringBuilder Line(string value)
    {
        lineCount++;
        return builder.Append('\n').Append(value);
    }

    private static string Count(PcgReject reason, int value)
    {
        return "<color=#" + ColorUtility.ToHtmlStringRGB(PcgDirector.RejectColor(reason)) + ">" + value + "</color>";
    }

    private static string Swatch(PcgReject reason, string label)
    {
        return "<color=#" + ColorUtility.ToHtmlStringRGB(PcgDirector.RejectColor(reason)) + ">x " + label + "</color>";
    }

    private void OnGUI()
    {
        if (!Visible || string.IsNullOrEmpty(text))
            return;

        if (style == null)
            style = new GUIStyle(GUI.skin.box) { richText = true, alignment = TextAnchor.UpperLeft, wordWrap = true };

        GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f));

        float textHeight = 10f + lineCount * 18f;
        float controlsHeight = 84f;
        float screenHeight = Screen.height / uiScale;
        float x = margin.x;
        float y = screenHeight - margin.y - textHeight - controlsHeight;

        GUI.Box(new Rect(x, y, width, textHeight), text, style);

        float row = y + textHeight + 4f;
        float half = (width - 4f) * 0.5f;

        GUI.enabled = runManager != null && runManager.CanRegenerate;

        if (GUI.Button(new Rect(x, row, half, 24f), "Ulangi seed (F5)"))
            Regenerate(false);

        if (GUI.Button(new Rect(x + half + 4f, row, half, 24f), "Seed baru (F6)"))
            Regenerate(true);

        GUI.enabled = runManager != null && runManager.CanDebugFinish;

        if (GUI.Button(new Rect(x, row + 28f, half, 24f), "Selesaikan floor (F9)"))
            runManager.DebugFinishFloor();

        GUI.enabled = runManager != null;

        if (GUI.Button(new Rect(x + half + 4f, row + 28f, half, 24f),
                runManager != null && runManager.DebugAutoFinish ? "Auto finish: AKTIF" : "Auto finish: mati"))
            runManager.DebugAutoFinish = !runManager.DebugAutoFinish;

        GUI.enabled = true;
        row += 56f;

        seedInput = GUI.TextField(new Rect(x, row, 110f, 24f), seedInput, 10);

        if (GUI.Button(new Rect(x + 114f, row, width - 114f, 24f), "Run baru dengan seed ini"))
            RestartWithSeed();
    }

    // ---------- Overlay dunia ----------

    private void HandleEndCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (!drawOverlay || !Visible || material == null || cam.cameraType != CameraType.Game || enemySpawner == null)
            return;

        PcgSpawnArea area = enemySpawner.CurrentArea;

        if (area == null)
            return;

        PcgSpawnRules rules = enemySpawner.ActiveRules;

        GL.PushMatrix();
        material.SetPass(0);
        GL.LoadProjectionMatrix(cam.projectionMatrix);
        GL.modelview = cam.worldToCameraMatrix;
        GL.Begin(GL.LINES);

        DrawArea(area);
        DrawDungeon(ActiveDungeon);

        Vector3? player = area.PlayerEntryPoint;

        if (player.HasValue && rules != null)
            Circle(player.Value, rules.minDistanceFromPlayer, SafeColor);

        float radius = rules != null ? rules.checkRadius : 0.35f;

        DrawPoints(enemySpawner.LastReport.placed, radius, EnemyColor);
        DrawPoints(enemySpawner.AnchorPositions, radius, AnchorColor);

        if (itemSpawner != null)
            DrawPoints(itemSpawner.LastReport.placed, 0.25f, ItemColor);

        if (drawRejected)
        {
            DrawRejected(enemySpawner.LastReport.rejected, 0.15f);

            if (itemSpawner != null)
                DrawRejected(itemSpawner.LastReport.rejected, 0.1f);
        }

        GL.End();
        GL.PopMatrix();
    }

    private static void DrawDungeon(DungeonGenerator dungeon)
    {
        if (dungeon == null)
            return;

        foreach (DungeonRoom room in dungeon.Rooms)
            DrawBounds(dungeon.RoomBounds(room), room == dungeon.StartRoom ? SafeRoomColor : RoomColor);

        GL.Color(PathColor);
        IReadOnlyList<Vector2Int> path = dungeon.GoalPath;

        for (int i = 1; i < path.Count; i++)
            Segment(dungeon.CellToWorld(path[i - 1]) + Vector3.up * 0.1f, dungeon.CellToWorld(path[i]) + Vector3.up * 0.1f);

        foreach (Vector3 point in dungeon.BossPoints)
            Circle(point, dungeon.TileSize * 0.3f, AnchorColor);

        DrawRoomGraph(dungeon.RoomGraph, dungeon.TileSize);
        DrawSurvival(dungeon.RoomGraph, dungeon.TileSize);

        // Vault (emas), pintunya (biru), dan kunci (lingkaran emas) selama kunci belum diambil.
        if (dungeon.VaultRoom == null)
            return;

        DrawBounds(dungeon.RoomBounds(dungeon.VaultRoom), VaultColor);

        foreach (Vector2Int cell in dungeon.VaultDoorCells)
            Circle(dungeon.CellToWorld(cell), dungeon.TileSize * 0.45f, DoorColor);

        DungeonVault vault = dungeon.Vault;

        if (vault == null || vault.State == VaultState.Locked)
        {
            Vector3 key = dungeon.CellToWorld(dungeon.VaultKeyCell);
            Circle(key, dungeon.TileSize * 0.35f, VaultColor);
            Circle(key, dungeon.TileSize * 0.18f, VaultColor);
        }
    }

    // Graf ruangan: garis oranye antar pusat room yang bertetangga, dan satu lingkaran kecil per pintu di pusat room.
    // Room MC sekarang diberi lingkaran putih.
    private static void DrawRoomGraph(DungeonRoomGraph graph, float tileSize)
    {
        if (graph == null)
            return;

        Vector3 lift = Vector3.up * 1.4f;
        GL.Color(GraphColor);

        for (int a = 0; a < graph.RoomCount; a++)
        {
            foreach (int b in graph.Neighbors(a))
            {
                if (b > a)
                    Segment(graph.Center(a) + lift, graph.Center(b) + lift);
            }
        }

        for (int r = 0; r < graph.RoomCount; r++)
        {
            for (int i = 0; i < graph.EntranceCount(r); i++)
                Circle(graph.Center(r) + lift, tileSize * (0.2f + 0.12f * i), GraphColor);
        }

        PlayerHealth player = PlayerHealth.Current;
        int playerRoom = player != null ? graph.RoomOf(player.transform.position) : -1;

        if (playerRoom >= 0)
            Circle(graph.Center(playerRoom) + lift, tileSize * 0.9f, Color.white);
    }

    // Survival: room kandidat spawn terakhir (lingkaran oranye besar) dan titik spawn terakhir (silang merah).
    private static void DrawSurvival(DungeonRoomGraph graph, float tileSize)
    {
        ObjectiveRunner runner = ObjectiveRunner.Current;

        if (graph == null || runner == null || !(runner.Active is SurvivalObjective survival))
            return;

        Vector3 lift = Vector3.up * 1.4f;

        foreach (int room in survival.LastCandidates)
        {
            if (room >= 0 && room < graph.RoomCount)
                Circle(graph.Center(room) + lift, tileSize * 1.4f, GraphColor);
        }

        if (!survival.HasLastSpawn)
            return;

        Vector3 p = survival.LastSpawn + Vector3.up * 0.1f;
        float s = tileSize * 0.4f;
        GL.Color(SafeColor);
        Segment(p + new Vector3(-s, 0f, -s), p + new Vector3(s, 0f, s));
        Segment(p + new Vector3(-s, 0f, s), p + new Vector3(s, 0f, -s));
    }

    private static void DrawBounds(Bounds bounds, Color color)
    {
        float y = bounds.min.y + 1.05f;
        Vector3 a = new Vector3(bounds.min.x, y, bounds.min.z);
        Vector3 b = new Vector3(bounds.max.x, y, bounds.min.z);
        Vector3 c = new Vector3(bounds.max.x, y, bounds.max.z);
        Vector3 d = new Vector3(bounds.min.x, y, bounds.max.z);

        GL.Color(color);
        Segment(a, b);
        Segment(b, c);
        Segment(c, d);
        Segment(d, a);
    }

    private static void DrawArea(PcgSpawnArea area)
    {
        Vector3 center = area.WorldCenter + Vector3.up * 0.05f;
        Quaternion yaw = Quaternion.Euler(0f, area.transform.eulerAngles.y, 0f);
        Vector2 half = area.Size * 0.5f;

        Vector3 a = center + yaw * new Vector3(-half.x, 0f, -half.y);
        Vector3 b = center + yaw * new Vector3(half.x, 0f, -half.y);
        Vector3 c = center + yaw * new Vector3(half.x, 0f, half.y);
        Vector3 d = center + yaw * new Vector3(-half.x, 0f, half.y);

        GL.Color(AreaColor);
        Segment(a, b);
        Segment(b, c);
        Segment(c, d);
        Segment(d, a);
    }

    private static void DrawPoints(IReadOnlyList<Vector3> points, float radius, Color color)
    {
        foreach (Vector3 point in points)
        {
            Circle(point, radius, color);
            Circle(point, radius * 0.5f, color);
            GL.Color(color);
            Segment(point, point + Vector3.up * 1.2f);
        }
    }

    private static void DrawRejected(IReadOnlyList<PcgRejectedCandidate> rejected, float size)
    {
        foreach (PcgRejectedCandidate candidate in rejected)
        {
            if (candidate.reason == PcgReject.NoGround)
                continue;

            GL.Color(PcgDirector.RejectColor(candidate.reason));
            Vector3 p = candidate.position + Vector3.up * 0.05f;
            Segment(p + new Vector3(-size, 0f, -size), p + new Vector3(size, 0f, size));
            Segment(p + new Vector3(-size, 0f, size), p + new Vector3(size, 0f, -size));
        }
    }

    private static void Circle(Vector3 center, float radius, Color color)
    {
        const int segments = 32;

        GL.Color(color);
        center += Vector3.up * 0.05f;
        Vector3 previous = center + new Vector3(radius, 0f, 0f);

        for (int i = 1; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            Vector3 point = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            Segment(previous, point);
            previous = point;
        }
    }

    private static void Segment(Vector3 from, Vector3 to)
    {
        GL.Vertex(from);
        GL.Vertex(to);
    }
}
