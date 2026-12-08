using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

// Menu MathGate untuk memasang model Support ke Support.prefab. Semua lewat API Editor, tanpa edit YAML.
//   1. Sumber model: model yang dipilih di Project/Hierarchy, atau objek scene bernama "Support",
//      atau model ballerina bawaan jika tidak ada yang dipilih.
//   2. Rig model dijadikan Humanoid (Create From This Model) jika belum.
//   3. Klip Magic Heal diatur dan Animator Controller Enemy_Support dibuat jika belum ada.
//   4. Model dimasukkan ke Support.prefab sebagai child "Visual" (Animator Enemy_Support, root motion mati,
//      SupportAnimationEvents). Capsule lama dimatikan, tint role dilepas supaya tekstur model tidak diwarnai.
//   5. Collider, NavMeshAgent, posisi tembak, tinggi mata (posisi HP bar), dan VFX heal disesuaikan dengan model.
// Aman dijalankan ulang: child Visual lama diganti.
public static class MathGateSupportTools
{
    private const string PrefabPath = "Assets/Prefabs/Enemies/Support.prefab";
    private const string RoleDataPath = "Assets/Data/Roles/Role_Support.asset";
    private const string DefaultModelPath = "Assets/Models/baby-ballerina-cappuccina-low-poly-rigged/source/Walking (1).fbx";
    private const string SceneObjectName = "Support";
    private const string VisualName = "Visual";

    private const string CastEffectPath = "Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Magic Misc/CFXR3 Magic Aura A (Runic).prefab";
    private const string HealedEffectPath = "Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Magic Misc/CFXR4 Falling Stars.prefab";
    private const string CancelEffectPath = "Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Misc/CFXR Magic Poof.prefab";

    // Tinggi model jika sumbernya asset (bukan objek scene yang skalanya sudah diatur).
    private const float DefaultHeight = 1.8f;

    [MenuItem("MathGate/AI/Setup Support Model (model terpilih atau objek scene Support)")]
    public static void SetupSupportModel()
    {
        if (!TryResolveSource(out GameObject model, out float scale, out string from))
            return;

        string modelPath = AssetDatabase.GetAssetPath(model);

        if (!EnsureHumanoid(modelPath))
            return;

        // Asset dimuat ulang setelah reimport supaya Avatar yang baru terpakai.
        model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        Avatar avatar = LoadAvatar(modelPath);

        RuntimeAnimatorController controller = MathGateAnimationTools.BuildSupportController(false);

        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
            MathGateAITools.CreateSupportEnemy();

        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);

        try
        {
            BuildVisual(root, model, scale, avatar, controller, out float height, out float radius);
            ConfigureBrain(root, height, radius);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);

            SetEyeHeight(height);

            Debug.Log("MathGate: Support.prefab memakai model " + modelPath + " (" + from + "), tinggi " + height.ToString("0.00") +
                      " m, radius " + radius.ToString("0.00") + " m. Cek tekstur material model, lalu hapus objek scene \"Support\" jika masih ada.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        // Pastikan Support terdaftar (dan entri kosong terisi) di Role Prefabs EnemySpawner scene yang terbuka.
        MathGateAITools.CreateSupportEnemy();
        AssetDatabase.SaveAssets();
    }

    // ---------- Sumber model ----------

    private static bool TryResolveSource(out GameObject model, out float scale, out string from)
    {
        model = null;
        scale = 0f;
        from = string.Empty;

        // Model yang dipilih di Project.
        if (Selection.activeObject is GameObject selectedAsset && EditorUtility.IsPersistent(selectedAsset) &&
            PrefabUtility.GetPrefabAssetType(selectedAsset) == PrefabAssetType.Model)
        {
            model = selectedAsset;
            from = "dipilih di Project";
            return true;
        }

        // Objek scene yang dipilih, atau objek scene bernama "Support" tanpa komponen musuh.
        GameObject sceneObject = Selection.activeGameObject != null && !EditorUtility.IsPersistent(Selection.activeGameObject)
            ? Selection.activeGameObject
            : FindSceneModel();

        if (sceneObject != null)
        {
            GameObject source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(sceneObject);

            if (source != null && PrefabUtility.GetPrefabAssetType(source) == PrefabAssetType.Model)
            {
                model = source;
                scale = sceneObject.transform.localScale.y;
                from = "objek scene " + sceneObject.name;
                return true;
            }

            Debug.LogWarning("MathGate: objek scene \"" + sceneObject.name + "\" tidak terhubung ke asset model (asset-nya mungkin " +
                             "sudah dihapus atau dipindah). Memakai model bawaan " + DefaultModelPath + ".", sceneObject);
        }

        model = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultModelPath);

        if (model == null)
        {
            EditorUtility.DisplayDialog("MathGate", "Model Support tidak ditemukan. Pilih file model (FBX) di Project, lalu jalankan menu ini lagi.", "OK");
            return false;
        }

        from = "model bawaan";
        return true;
    }

    private static GameObject FindSceneModel()
    {
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t.parent == null && t.name == SceneObjectName && t.GetComponent<EnemyController>() == null)
                return t.gameObject;
        }

        return null;
    }

    // ---------- Import ----------

    private static bool EnsureHumanoid(string modelPath)
    {
        if (!(AssetImporter.GetAtPath(modelPath) is ModelImporter importer))
        {
            Debug.LogError("MathGate: " + modelPath + " bukan file model.");
            return false;
        }

        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.SaveAndReimport();
            Debug.Log("MathGate: rig " + modelPath + " diubah ke Humanoid.");
        }

        Avatar avatar = LoadAvatar(modelPath);

        if (avatar == null || !avatar.isValid || !avatar.isHuman)
        {
            EditorUtility.DisplayDialog("MathGate",
                "Avatar Humanoid untuk model ini tidak valid (pemetaan bone otomatis gagal).\n\n" +
                "Pilih file model, tab Rig, klik Configure, lalu perbaiki bone yang merah. " +
                "Jika tetap gagal, rig ulang model lewat Mixamo auto-rigger dan impor hasilnya.", "OK");
            return false;
        }

        return true;
    }

    private static Avatar LoadAvatar(string modelPath)
    {
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(modelPath))
        {
            if (asset is Avatar avatar)
                return avatar;
        }

        return null;
    }

    // ---------- Prefab ----------

    private static void BuildVisual(GameObject root, GameObject model, float scale, Avatar avatar,
        RuntimeAnimatorController controller, out float height, out float radius)
    {
        int layer = LayerMask.NameToLayer(GameLayers.Enemy);

        Transform old = root.transform.Find(VisualName);

        if (old != null)
            Object.DestroyImmediate(old.gameObject);

        GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
        visual.name = VisualName;
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        visual.transform.localScale = Vector3.one;

        // Diukur sekali di skala 1. Bounds SkinnedMeshRenderer di mode prefab belum tentu ikut diperbarui setelah
        // skala diubah, jadi ukuran akhir dihitung dari ukuran mentah x skala.
        float rawHeight = MeasureHeight(root.transform, visual);
        float rawWidth = MeasureWidth(root.transform, visual);

        // Tanpa skala dari scene, model disesuaikan ke tinggi bawaan (dalam satuan lokal prefab, jadi skala root
        // prefab, mis. 0.3, tetap mengecilkan semuanya secara seragam).
        if (scale <= 0f)
        {
            scale = rawHeight > 0.01f ? DefaultHeight / rawHeight : 1f;
        }
        else
        {
            // Skala objek scene sudah termasuk skala dunia, sedangkan Visual berada di bawah root prefab.
            scale /= Mathf.Max(0.0001f, root.transform.localScale.y);
        }

        visual.transform.localScale = Vector3.one * scale;

        if (layer >= 0)
        {
            foreach (Transform t in visual.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;
        }

        // Capsule MVP dimatikan, disimpan sebagai cadangan.
        Transform body = root.transform.Find("Body");

        if (body != null)
            body.gameObject.SetActive(false);

        // Tint role mewarnai semua renderer, termasuk tekstur model.
        RendererTint tint = root.GetComponent<RendererTint>();

        if (tint != null)
            Object.DestroyImmediate(tint);

        Animator animator = visual.GetComponent<Animator>();

        if (animator == null)
            animator = visual.AddComponent<Animator>();

        animator.runtimeAnimatorController = controller;
        animator.avatar = avatar;
        animator.applyRootMotion = false;

        if (visual.GetComponent<SupportAnimationEvents>() == null)
            visual.AddComponent<SupportAnimationEvents>();

        if (root.GetComponent<EnemyAnimationDriver>() == null)
            root.AddComponent<EnemyAnimationDriver>();

        height = Mathf.Max(0.5f, rawHeight * scale);
        radius = Mathf.Clamp(rawWidth * scale * 0.35f, 0.3f, 0.6f);

        CapsuleCollider capsule = root.GetComponent<CapsuleCollider>();

        if (capsule != null)
        {
            capsule.center = new Vector3(0f, height * 0.5f, 0f);
            capsule.height = height;
            capsule.radius = radius;
        }

        NavMeshAgent agent = root.GetComponent<NavMeshAgent>();

        if (agent != null)
        {
            agent.radius = radius;
            agent.height = height;
            agent.baseOffset = 0f;
        }
    }

    private static void ConfigureBrain(GameObject root, float height, float radius)
    {
        SupportBrain brain = root.GetComponent<SupportBrain>();

        if (brain == null)
            brain = root.AddComponent<SupportBrain>();

        SerializedObject so = new SerializedObject(brain);
        so.FindProperty("muzzleOffset").vector3Value = new Vector3(0f, height * 0.6f, radius + 0.2f);
        AssignIfEmpty(so, "castEffect", CastEffectPath);
        AssignIfEmpty(so, "healedEffect", HealedEffectPath);
        AssignIfEmpty(so, "cancelEffect", CancelEffectPath);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void AssignIfEmpty(SerializedObject so, string property, string path)
    {
        SerializedProperty field = so.FindProperty(property);

        if (field.objectReferenceValue != null)
            return;

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);

        if (prefab == null)
            Debug.LogWarning("MathGate: efek " + path + " tidak ditemukan, " + property + " dibiarkan kosong.");

        field.objectReferenceValue = prefab;
    }

    // HP bar musuh menempel di tinggi mata, jadi tinggi mata Role Data disesuaikan dengan model.
    private static void SetEyeHeight(float height)
    {
        EnemyRoleData data = AssetDatabase.LoadAssetAtPath<EnemyRoleData>(RoleDataPath);

        if (data == null)
            return;

        SerializedObject so = new SerializedObject(data);
        so.FindProperty("eyeHeight").floatValue = height * 0.9f;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data);
    }

    // ---------- Ukuran ----------

    // Ukuran dalam satuan LOKAL root prefab. Collider, NavMeshAgent, posisi tembak, dan tinggi mata semuanya lokal
    // (ikut dikali skala root), jadi bounds dunia dibagi skala root.
    private static float MeasureHeight(Transform root, GameObject visual)
    {
        return TryBounds(root, visual, out Bounds bounds) ? (bounds.max.y - root.position.y) / RootScale(root) : 0f;
    }

    private static float MeasureWidth(Transform root, GameObject visual)
    {
        return TryBounds(root, visual, out Bounds bounds) ? Mathf.Max(bounds.size.x, bounds.size.z) / RootScale(root) : 1f;
    }

    private static float RootScale(Transform root)
    {
        return Mathf.Max(0.0001f, root.lossyScale.y);
    }

    private static bool TryBounds(Transform root, GameObject visual, out Bounds bounds)
    {
        bounds = default;
        bool any = false;

        foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
        {
            if (!any)
            {
                bounds = renderer.bounds;
                any = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return any;
    }
}
