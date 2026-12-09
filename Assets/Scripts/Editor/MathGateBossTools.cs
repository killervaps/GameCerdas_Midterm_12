using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Menu boss:
//   Create Boss Data    membuat Boss_Floor4 (Divisor), Boss_Floor8 (Multiplex), Boss_Final (SIGMA) di Assets/Data/Boss
//                       jika belum ada, lalu memasangnya ke setiap Run Structure: boss floor pertama Floor4, boss floor
//                       berikutnya Floor8, final boss Final. Asset yang sudah ada tidak ditimpa (angka yang sudah diubah aman).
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
