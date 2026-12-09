using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Menu boss:
//   Create Boss Data    membuat Boss_Floor4 (Divisor), Boss_Floor8 (Multiplex), Boss_Final (SIGMA) di Assets/Data/Boss
//                       jika belum ada, lalu memasangnya ke setiap Run Structure: boss floor pertama Floor4, boss floor
//                       berikutnya Floor8, final boss Final. Asset yang sudah ada tidak ditimpa (angka yang sudah diubah aman).
//   Setup Boss Animator menambah state serangan boss (BossSlam, BossCharge, BossShockwave, BossRoar, BossRecover) dan
//                       parameter BossActionSpeed ke Animator Guardian, membuat BossTuning, dan membaca timing klip.
//   Validate Boss Animations  hanya membaca: pengaturan import klip boss (Humanoid, loop, root motion) dan isi Animator
//                       Guardian. Hasil di Console dan dialog. Tidak ada yang diubah.
public static class MathGateBossTools
{
    private const string BossFolder = "Assets/Data/Boss";
    private const string GuardianController = "Assets/Animations/Controllers/Enemy_Guardian.controller";

    [MenuItem("MathGate/Boss/Create Boss Data (Divisor, Multiplex, SIGMA)")]
    public static void CreateBossData()
    {
        EnsureFolder(BossFolder);

        BossData first = LoadOrCreate(BossFolder + "/Boss_Floor4.asset", BossData.ApplyFirst);
        BossData second = LoadOrCreate(BossFolder + "/Boss_Floor8.asset", BossData.ApplySecond);
        BossData final = LoadOrCreate(BossFolder + "/Boss_Final.asset", BossData.ApplyFinal);

        int assigned = 0;
        StringBuilder report = new StringBuilder();

        foreach (string guid in AssetDatabase.FindAssets("t:RunStructure"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            RunStructure structure = AssetDatabase.LoadAssetAtPath<RunStructure>(path);

            if (structure == null)
                continue;

            SerializedObject serialized = new SerializedObject(structure);
            SerializedProperty floors = serialized.FindProperty("floors");
            int ordinal = 0;

            for (int i = 0; i < floors.arraySize; i++)
            {
                SerializedProperty floor = floors.GetArrayElementAtIndex(i);
                FloorType type = (FloorType)floor.FindPropertyRelative("floorType").enumValueIndex;

                if (type == FloorType.Normal)
                    continue;

                BossData data = type == FloorType.FinalBoss ? final : ++ordinal >= 2 ? second : first;
                floor.FindPropertyRelative("boss").objectReferenceValue = data;
                report.Append(structure.name).Append(" floor ").Append(i + 1).Append(" = ").Append(data.displayName).Append('\n');
                assigned++;
            }

            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(structure);
        }

        AssetDatabase.SaveAssets();
        Selection.activeObject = first;

        string message = assigned > 0
            ? "Boss Data dipasang:\n" + report
            : "Boss Data dibuat di " + BossFolder + ", tetapi belum ada Run Structure. Jalankan MathGate > Run > Create Run Structure dulu, lalu menu ini lagi.";
        Debug.Log("MathGateBossTools: " + message);
        EditorUtility.DisplayDialog("Boss Data", message, "OK");
    }

    private static BossData LoadOrCreate(string path, System.Action<BossData> apply)
    {
        BossData data = AssetDatabase.LoadAssetAtPath<BossData>(path);

        if (data != null)
            return data;

        data = ScriptableObject.CreateInstance<BossData>();
        apply(data);
        AssetDatabase.CreateAsset(data, path);
        return data;
    }

    private static void EnsureFolder(string folder)
    {
        string[] parts = folder.Split('/');
        string current = parts[0];

        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];

            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);

            current = next;
        }
    }

    // ---------- Setup Animator boss ----------

    private const string TuningFolder = BossFolder + "/Resources";
    private const string TuningPath = TuningFolder + "/" + BossTuning.ResourcePath + ".asset";

    private struct BossStateSpec
    {
        public string state;
        public string clipPath;
        public Vector3 position;
    }

    private static readonly BossStateSpec[] BossStates =
    {
        new BossStateSpec { state = BossAnimator.SlamState, clipPath = "Assets/Animations/JumpAttack.fbx", position = new Vector3(520f, -120f, 0f) },
        new BossStateSpec { state = BossAnimator.ChargeState, clipPath = "Assets/Animations/Fast Run.fbx", position = new Vector3(520f, -50f, 0f) },
        new BossStateSpec { state = BossAnimator.AreaState, clipPath = "Assets/Animations/Standing 2H Magic Area Attack 01.fbx", position = new Vector3(520f, 20f, 0f) },
        new BossStateSpec { state = BossAnimator.RoarState, clipPath = "Assets/Animations/Standing Taunt Battlecry.fbx", position = new Vector3(520f, 90f, 0f) },
        new BossStateSpec { state = BossAnimator.RecoverState, clipPath = "Assets/Animations/Orc Idle.fbx", position = new Vector3(520f, 160f, 0f) },
    };

    // Menambah state serangan boss ke base layer Enemy_Guardian.controller (tanpa transisi, BossBrain masuk dan keluar
    // lewat CrossFade) dan parameter BossActionSpeed. State Guardian yang sudah ada (Locomotion, Attack, Hit, Death)
    // tidak disentuh, jadi pukulan dan timing yang sudah diatur tetap. Guardian biasa tidak pernah masuk state boss.
    // Lalu membuat BossTuning di Assets/Data/Boss/Resources jika belum ada, dan membaca kurva tinggi badan (RootT.y)
    // klip JumpAttack untuk menentukan saat kaki lepas dan mendarat. Aman dijalankan ulang: state boss lama diganti.
    [MenuItem("MathGate/Boss/Setup Boss Animator (state serangan + BossTuning)")]
    public static void SetupBossAnimator()
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(GuardianController);

        if (controller == null)
        {
            EditorUtility.DisplayDialog("Setup Boss Animator", GuardianController + " tidak ditemukan. Buat dulu lewat " +
                "MathGate > Create > Animator Controllers.", "OK");
            return;
        }

        StringBuilder report = new StringBuilder();
        report.Append("== Animator ").Append(controller.name).Append(" ==\n");

        bool hasSpeed = false;

        foreach (AnimatorControllerParameter parameter in controller.parameters)
            hasSpeed |= parameter.name == BossAnimator.SpeedParameter;

        if (!hasSpeed)
        {
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = BossAnimator.SpeedParameter,
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f
            });
            report.Append("Parameter ").Append(BossAnimator.SpeedParameter).Append(" ditambahkan\n");
        }

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        bool writeDefaults = true;

        foreach (ChildAnimatorState child in machine.states)
        {
            if (child.state.name == "Locomotion")
                writeDefaults = child.state.writeDefaultValues;
        }

        foreach (ChildAnimatorState child in machine.states)
        {
            if (System.Array.IndexOf(BossAnimator.States, child.state.name) >= 0)
                machine.RemoveState(child.state);
        }

        foreach (BossStateSpec spec in BossStates)
        {
            AnimationClip clip = LoadClip(spec.clipPath);
            AnimatorState state = machine.AddState(spec.state, spec.position);
            state.motion = clip;
            state.speed = 1f;
            state.speedParameter = BossAnimator.SpeedParameter;
            state.speedParameterActive = true;
            state.writeDefaultValues = writeDefaults;

            report.Append(spec.state).Append(" <- ").Append(clip != null ? clip.name + " " + clip.length.ToString("0.00") + " s" : "KLIP TIDAK DITEMUKAN")
                .Append('\n');
        }

        EditorUtility.SetDirty(controller);

        // ---- BossTuning ----
        EnsureFolder(TuningFolder);
        BossTuning tuning = AssetDatabase.LoadAssetAtPath<BossTuning>(TuningPath);
        bool created = tuning == null;

        if (created)
        {
            tuning = ScriptableObject.CreateInstance<BossTuning>();
            AssetDatabase.CreateAsset(tuning, TuningPath);
        }

        report.Append("\n== BossTuning ").Append(created ? "(baru) " : string.Empty).Append(TuningPath).Append(" ==\n");

        // ---- Analisis klip ----
        AnimationClip jump = LoadClip(BossStates[0].clipPath);
        AnimationClip area = LoadClip(BossStates[2].clipPath);
        bool jumpFound = AnalyzeJump(jump, out float takeoff, out float impact, report);
        bool areaFound = AnalyzeLowPoint(area, out float release, report, "Magic Area: titik badan terendah (perkiraan saat menghantam)");

        if (jumpFound || areaFound)
        {
            bool apply = created || EditorUtility.DisplayDialog("Setup Boss Animator",
                "Pakai hasil analisis klip untuk BossTuning?\n" +
                (jumpFound ? "JumpAttack lepas " + takeoff.ToString("0.00") + " s, mendarat " + impact.ToString("0.00") + " s (sekarang " +
                             tuning.jumpTakeoffTime.ToString("0.00") + " / " + tuning.jumpImpactTime.ToString("0.00") + ")\n" : string.Empty) +
                (areaFound ? "Magic Area menghantam " + release.ToString("0.00") + " s (sekarang " + tuning.areaReleaseTime.ToString("0.00") + ")\n" : string.Empty),
                "Pakai", "Biarkan");

            if (apply)
            {
                Undo.RecordObject(tuning, "Boss clip timing");

                if (jumpFound)
                {
                    tuning.jumpTakeoffTime = takeoff;
                    tuning.jumpImpactTime = impact;
                }

                if (areaFound)
                    tuning.areaReleaseTime = release;

                EditorUtility.SetDirty(tuning);
                report.Append("Hasil analisis dipakai di BossTuning\n");
            }
        }

        report.Append("Puncak teriakan Taunt Battlecry tidak bisa dibaca dari kurva, sekarang ").Append(tuning.roarPeakTime.ToString("0.00"))
            .Append(" s. Setel roarPeakTime sambil memicu Phase Shift (Ctrl+5) di panel debug boss.\n");

        AssetDatabase.SaveAssets();
        Selection.activeObject = tuning;

        Debug.Log("MathGateBossTools: setup Animator boss\n" + report);
        EditorUtility.DisplayDialog("Setup Boss Animator", Shorten(report.ToString(), 1600), "OK");
    }

    private static AnimationClip LoadClip(string path)
    {
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                return clip;
        }

        return null;
    }

    private static AnimationCurve RootHeightCurve(AnimationClip clip)
    {
        if (clip == null)
            return null;

        foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
        {
            if (binding.propertyName == "RootT.y")
                return AnimationUtility.GetEditorCurve(clip, binding);
        }

        return null;
    }

    // Saat kaki lepas = terakhir kali tinggi badan masih dekat posisi awal sebelum puncak lompatan. Saat mendarat =
    // pertama kali tinggi badan kembali dekat posisi awal setelah puncak.
    private static bool AnalyzeJump(AnimationClip clip, out float takeoff, out float impact, StringBuilder report)
    {
        takeoff = 0f;
        impact = 0f;
        AnimationCurve curve = RootHeightCurve(clip);

        if (curve == null)
        {
            report.Append("JumpAttack: kurva RootT.y tidak ditemukan, timing tetap\n");
            return false;
        }

        const float step = 1f / 60f;
        int count = Mathf.Max(2, Mathf.CeilToInt(clip.length / step) + 1);
        float[] heights = new float[count];
        int apex = 0;

        for (int i = 0; i < count; i++)
        {
            heights[i] = curve.Evaluate(Mathf.Min(clip.length, i * step));

            if (heights[i] > heights[apex])
                apex = i;
        }

        float ground = heights[0];
        float rise = heights[apex] - ground;
        report.Append("JumpAttack RootT.y: ").Append(Sparkline(heights, 48)).Append("  (puncak ").Append((apex * step).ToString("0.00"))
            .Append(" s, naik ").Append(rise.ToString("0.00")).Append(" m)\n");

        if (rise < 0.05f)
        {
            report.Append("JumpAttack: tidak terlihat lompatan di kurva, timing tetap\n");
            return false;
        }

        float threshold = ground + rise * 0.12f;
        int lift = 0;
        int land = count - 1;

        for (int i = apex; i >= 0; i--)
        {
            if (heights[i] <= threshold)
            {
                lift = i;
                break;
            }
        }

        for (int i = apex; i < count; i++)
        {
            if (heights[i] <= threshold)
            {
                land = i;
                break;
            }
        }

        takeoff = lift * step;
        impact = land * step;
        report.Append("JumpAttack: lepas ").Append(takeoff.ToString("0.00")).Append(" s, mendarat ").Append(impact.ToString("0.00"))
            .Append(" s dari ").Append(clip.length.ToString("0.00")).Append(" s\n");
        return impact > takeoff;
    }

    // Titik badan terendah di antara 20% dan 90% klip, perkiraan saat pukulan ke lantai.
    private static bool AnalyzeLowPoint(AnimationClip clip, out float time, StringBuilder report, string label)
    {
        time = 0f;
        AnimationCurve curve = RootHeightCurve(clip);

        if (curve == null)
        {
            report.Append(label).Append(": kurva RootT.y tidak ditemukan\n");
            return false;
        }

        const float step = 1f / 60f;
        int count = Mathf.Max(2, Mathf.CeilToInt(clip.length / step) + 1);
        float[] heights = new float[count];
        int low = -1;

        for (int i = 0; i < count; i++)
        {
            float t = Mathf.Min(clip.length, i * step);
            heights[i] = curve.Evaluate(t);

            if (t >= clip.length * 0.2f && t <= clip.length * 0.9f && (low < 0 || heights[i] < heights[low]))
                low = i;
        }

        report.Append(label).Append(": ").Append(Sparkline(heights, 48));

        if (low < 0)
        {
            report.Append(" tidak terbaca\n");
            return false;
        }

        time = low * step;
        report.Append("  ").Append(time.ToString("0.00")).Append(" s dari ").Append(clip.length.ToString("0.00")).Append(" s\n");
        return true;
    }

    private static string Sparkline(float[] values, int width)
    {
        const string blocks = "▁▂▃▄▅▆▇█";
        float min = float.MaxValue;
        float max = float.MinValue;

        foreach (float value in values)
        {
            min = Mathf.Min(min, value);
            max = Mathf.Max(max, value);
        }

        StringBuilder line = new StringBuilder();

        for (int i = 0; i < width; i++)
        {
            float value = values[Mathf.Min(values.Length - 1, i * values.Length / width)];
            int level = max - min > 0.0001f ? Mathf.RoundToInt((value - min) / (max - min) * (blocks.Length - 1)) : 0;
            line.Append(blocks[level]);
        }

        return line.ToString();
    }

    // ---------- Validasi animasi ----------

    private struct ClipRule
    {
        public string path;
        public string use;
        public bool loop;
        // Gerak maju klip dibuang (In Place / Bake XZ), posisi boss diatur kode.
        public bool bakeXZ;
    }

    private static readonly ClipRule[] BossClips =
    {
        new ClipRule { path = "Assets/Animations/JumpAttack.fbx", use = "Ground Slam", loop = false, bakeXZ = true },
        new ClipRule { path = "Assets/Animations/Fast Run.fbx", use = "Charge", loop = true, bakeXZ = true },
        new ClipRule { path = "Assets/Animations/Standing 2H Magic Area Attack 01.fbx", use = "Shockwave", loop = false, bakeXZ = true },
        new ClipRule { path = "Assets/Animations/Standing Taunt Battlecry.fbx", use = "Summon dan Phase Shift", loop = false, bakeXZ = true },
    };

    [MenuItem("MathGate/Boss/Validate Boss Animations (hanya membaca)")]
    public static void ValidateBossAnimations()
    {
        StringBuilder report = new StringBuilder();
        int problems = 0;

        report.Append("== Klip serangan boss ==\n");

        foreach (ClipRule rule in BossClips)
            problems += CheckClip(rule, report);

        report.Append("\n== Animator Guardian (dipakai boss) ==\n");
        problems += DescribeController(report);

        string summary = problems == 0
            ? "Semua klip boss sesuai. Detail ada di Console."
            : problems + " hal perlu dicek. Detail ada di Console.";

        Debug.Log("MathGateBossTools: validasi animasi boss\n" + report);
        EditorUtility.DisplayDialog("Validasi animasi boss", summary + "\n\n" + Shorten(report.ToString(), 1400), "OK");
    }

    private static int CheckClip(ClipRule rule, StringBuilder report)
    {
        ModelImporter importer = AssetImporter.GetAtPath(rule.path) as ModelImporter;
        report.Append("- ").Append(System.IO.Path.GetFileNameWithoutExtension(rule.path)).Append(" (").Append(rule.use).Append("): ");

        if (importer == null)
        {
            report.Append("TIDAK DITEMUKAN\n");
            return 1;
        }

        int problems = 0;
        List<string> notes = new List<string>();

        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            notes.Add("Rig " + importer.animationType + " (harus Humanoid)");
            problems++;
        }

        ModelImporterClipAnimation[] clips = importer.clipAnimations;

        if (clips == null || clips.Length == 0)
            clips = importer.defaultClipAnimations;

        if (clips == null || clips.Length == 0)
        {
            notes.Add("tidak ada klip");
            problems++;
        }
        else
        {
            ModelImporterClipAnimation clip = clips[0];

            if (clip.loopTime != rule.loop)
            {
                notes.Add("Loop Time " + (clip.loopTime ? "nyala" : "mati") + " (harus " + (rule.loop ? "nyala" : "mati") + ")");
                problems++;
            }

            if (!clip.lockRootRotation)
            {
                notes.Add("Root Rotation belum Bake Into Pose (boss bisa berputar sendiri)");
                problems++;
            }

            if (rule.bakeXZ && !clip.lockRootPositionXZ)
            {
                notes.Add("Root Position XZ belum Bake Into Pose (boss bisa bergeser sendiri lalu meloncat balik)");
                problems++;
            }

            float length = (clip.lastFrame - clip.firstFrame) / Mathf.Max(1f, ClipFrameRate(rule.path));
            notes.Add("durasi " + length.ToString("0.00") + " s");
            notes.Add("event " + (clip.events != null ? clip.events.Length : 0));
        }

        report.Append(problems == 0 ? "OK" : "PERLU DICEK").Append(" | ").Append(string.Join(", ", notes)).Append('\n');
        return problems;
    }

    private static float ClipFrameRate(string path)
    {
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                return clip.frameRate;
        }

        return 30f;
    }

    // Daftar state Animator Guardian beserta klip dan durasinya. Pukulan dekat boss memakai state serangan Guardian
    // yang sama (timing tetap seperti Guardian), jadi state itu harus ada.
    private static int DescribeController(StringBuilder report)
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(GuardianController);

        if (controller == null)
        {
            report.Append("Enemy_Guardian.controller TIDAK DITEMUKAN\n");
            return 1;
        }

        report.Append("Parameter: ");

        foreach (AnimatorControllerParameter parameter in controller.parameters)
            report.Append(parameter.name).Append(" (").Append(parameter.type).Append(") ");

        report.Append('\n');

        foreach (AnimatorControllerLayer layer in controller.layers)
        {
            report.Append("Layer ").Append(layer.name).Append(":\n");

            foreach (ChildAnimatorState child in layer.stateMachine.states)
            {
                Motion motion = child.state.motion;
                report.Append("  ").Append(child.state.name).Append(" <- ").Append(motion != null ? motion.name : "(kosong)");

                if (motion is AnimationClip clip)
                    report.Append(" ").Append(clip.length.ToString("0.00")).Append(" s, event ").Append(clip.events.Length);

                report.Append(", speed ").Append(child.state.speed.ToString("0.##")).Append('\n');
            }
        }

        return 0;
    }

    private static string Shorten(string text, int max)
    {
        return text.Length <= max ? text : text.Substring(0, max) + "\n...";
    }
}
