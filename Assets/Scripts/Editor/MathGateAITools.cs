using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

// Menu MathGate untuk data role dan komponen AI pada prefab dummy.
public static class MathGateAITools
{
    private const string RoleFolder = "Assets/Data/Roles";
    private const string EnemyPrefabFolder = "Assets/Prefabs/Enemies";

    [MenuItem("MathGate/Create/Enemy Role Data (4)")]
    public static void CreateRoleData()
    {
        EnsureFolder(RoleFolder);

        int created = 0;

        // Nilai awal dari tabel role. Attack Range 2 untuk serangan dummy, jarak kerja khusus role menyusul di brain masing-masing.
        created += CreateRole(EnemyRole.Charger, 60f, 4.5f, 14f, 120f, 15f, 2.5f, 2f);
        created += CreateRole(EnemyRole.Shooter, 40f, 3.5f, 16f, 140f, 8f, 1.5f, 2f);
        created += CreateRole(EnemyRole.Guardian, 150f, 2.5f, 10f, 360f, 20f, 2f, 2f);
        // Support: HP rendah, tembakan lemah (damage 4, jeda 2,2 s), pandangan lebar untuk mengawasi rekan.
        created += CreateRole(EnemyRole.Support, 60f, 3.8f, 14f, 160f, 4f, 2.2f, 2f);

        AssetDatabase.SaveAssets();

        Debug.Log("MathGate: " + created + " Role Data dibuat di " + RoleFolder + " (yang sudah ada tidak ditimpa).");
    }

    // Menambahkan NavMeshAgent, komponen AI bersama, brain dummy, dan label debug ke objek musuh yang dipilih.
    // Bisa objek di scene (mis. template Charger/Shooter/Guardian) maupun prefab asset di Project.
    // Role ditentukan dari Role Data yang sudah terpasang, atau dari nama objek (mengandung Charger, Shooter, atau Guardian).
    // Komponen yang sudah ada tidak diganti, jadi aman dijalankan ulang.
    [MenuItem("MathGate/Setup/4. Enemy AI Components (objek terpilih)")]
    public static void SetupSelectedEnemies()
    {
        GameObject[] selection = Selection.gameObjects;

        if (selection.Length == 0)
        {
            EditorUtility.DisplayDialog(
                "MathGate",
                "Pilih dulu objek musuh di Hierarchy atau prefab musuh di Project, lalu jalankan menu ini lagi.",
                "OK"
            );
            return;
        }

        CreateRoleData();

        int done = 0;

        foreach (GameObject go in selection)
        {
            if (EditorUtility.IsPersistent(go))
            {
                if (SetupPrefabAsset(go))
                    done++;
            }
            else if (SetupSceneObject(go))
            {
                done++;
            }
        }

        AssetDatabase.SaveAssets();

        Debug.Log("MathGate: " + done + " musuh diberi komponen AI. Jika objek di scene, simpan scene (Ctrl+S).");
    }

    // Mengganti DummyChaseBrain dengan brain sesuai role (ChargerBrain, ShooterBrain, GuardianBrain).
    // Objek harus sudah punya komponen AI dari menu 4.
    [MenuItem("MathGate/Setup/5. Role Brains (objek terpilih)")]
    public static void SetupRoleBrains()
    {
        GameObject[] selection = Selection.gameObjects;

        if (selection.Length == 0)
        {
            EditorUtility.DisplayDialog("MathGate", "Pilih dulu objek atau prefab musuh, lalu jalankan menu ini lagi.", "OK");
            return;
        }

        int done = 0;

        foreach (GameObject go in selection)
        {
            if (!TryResolveRole(go, out EnemyRole role))
                continue;

            if (EditorUtility.IsPersistent(go))
            {
                string path = AssetDatabase.GetAssetPath(go);
                GameObject root = PrefabUtility.LoadPrefabContents(path);

                try
                {
                    ReplaceBrain(root, role, false);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            else
            {
                ReplaceBrain(go, role, true);
                EditorUtility.SetDirty(go);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(go.scene);
            }

            done++;
        }

        AssetDatabase.SaveAssets();

        Debug.Log("MathGate: " + done + " musuh memakai brain role. Jika objek di scene, simpan scene (Ctrl+S).");
    }

    private static void ReplaceBrain(GameObject root, EnemyRole role, bool useUndo)
    {
        System.Type wanted = role == EnemyRole.Shooter ? typeof(ShooterBrain)
            : role == EnemyRole.Guardian ? typeof(GuardianBrain)
            : role == EnemyRole.Support ? typeof(SupportBrain)
            : typeof(ChargerBrain);

        foreach (EnemyBrain brain in root.GetComponents<EnemyBrain>())
        {
            if (brain.GetType() == wanted)
                continue;

            if (useUndo)
                Undo.DestroyObjectImmediate(brain);
            else
                Object.DestroyImmediate(brain, true);
        }

        if (root.GetComponent(wanted) == null)
        {
            if (useUndo)
                Undo.AddComponent(root, wanted);
            else
                root.AddComponent(wanted);
        }
    }

    // Versi lama untuk prefab hasil menu Dummy Role Prefabs.
    [MenuItem("MathGate/Setup/4b. Enemy AI Components (prefab Dummy_*)")]
    public static void UpgradeDummyPrefabs()
    {
        CreateRoleData();

        int upgraded = 0;

        foreach (EnemyRole role in new[] { EnemyRole.Charger, EnemyRole.Shooter, EnemyRole.Guardian })
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyPrefabFolder + "/Dummy_" + role + ".prefab");

            if (prefab != null && SetupPrefabAsset(prefab))
                upgraded++;
        }

        AssetDatabase.SaveAssets();

        Debug.Log("MathGate: " + upgraded + " prefab dummy diperbarui dengan komponen AI.");
    }

    // Musuh Support versi MVP: capsule berwarna ungu dengan komponen AI lengkap dan SupportBrain.
    //   1. Role Data Support di Assets/Data/Roles (dibuat jika belum ada)
    //   2. prefab Assets/Prefabs/Enemies/Support.prefab (dibuat jika belum ada)
    //   3. didaftarkan ke Role Prefabs EnemySpawner di scene yang terbuka (jika belum ada entri Support)
    // Aman dijalankan ulang. Simpan scene setelahnya.
    [MenuItem("MathGate/Create/Support Enemy (prefab + spawner, scene terbuka)")]
    public static void CreateSupportEnemy()
    {
        int layer = LayerMask.NameToLayer(GameLayers.Enemy);

        if (layer < 0)
        {
            Debug.LogError("MathGate: layer Enemy belum ada. Jalankan MathGate > Setup > 1 dulu.");
            return;
        }

        CreateRoleData();
        EnsureFolder(EnemyPrefabFolder);

        string path = EnemyPrefabFolder + "/Support.prefab";
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);

        if (prefab == null)
        {
            GameObject root = new GameObject("Support");
            root.layer = layer;

            // Pivot di kaki seperti musuh lain, capsule visual setinggi 2 m di atasnya.
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.layer = layer;
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = Vector3.up;
            Object.DestroyImmediate(body.GetComponent<Collider>());

            CapsuleCollider capsule = root.AddComponent<CapsuleCollider>();
            capsule.center = Vector3.up;
            capsule.height = 2f;
            capsule.radius = 0.5f;

            EnemyHealth health = root.AddComponent<EnemyHealth>();
            health.SetMaxHealth(60f);

            root.AddComponent<SupportBrain>();
            ApplyComponents(root, EnemyRole.Support, false);

            RendererTint tint = root.GetComponent<RendererTint>();

            if (tint != null)
                tint.SetColor(RoleColors.Support);

            prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);

            Debug.Log("MathGate: prefab Support dibuat di " + path, prefab);
        }

        RegisterInSpawner(prefab);
        AssetDatabase.SaveAssets();
    }

    private static void RegisterInSpawner(GameObject prefab)
    {
        EnemySpawner spawner = Object.FindAnyObjectByType<EnemySpawner>(FindObjectsInactive.Include);

        if (spawner == null)
        {
            Debug.LogWarning("MathGate: EnemySpawner tidak ada di scene yang terbuka, prefab Support belum didaftarkan.");
            return;
        }

        SerializedObject so = new SerializedObject(spawner);
        SerializedProperty list = so.FindProperty("rolePrefabs");

        EnemyHealth health = prefab.GetComponent<EnemyHealth>();

        if (health == null)
        {
            Debug.LogError("MathGate: " + prefab.name + " tidak punya EnemyHealth di root, tidak bisa didaftarkan.", prefab);
            return;
        }

        SerializedProperty target = null;

        for (int i = 0; i < list.arraySize; i++)
        {
            SerializedProperty entry = list.GetArrayElementAtIndex(i);

            if (entry.FindPropertyRelative("role").enumValueIndex != (int)EnemyRole.Support)
                continue;

            SerializedProperty existing = entry.FindPropertyRelative("prefab");

            // Entri Support yang sudah terisi dibiarkan. Entri kosong (mis. ditambah manual) diisi.
            if (existing.objectReferenceValue != null)
            {
                Debug.Log("MathGate: EnemySpawner sudah punya entri Support (" + existing.objectReferenceValue.name + ").", spawner);
                return;
            }

            target = entry;
            break;
        }

        if (target == null)
        {
            list.arraySize++;
            target = list.GetArrayElementAtIndex(list.arraySize - 1);
            target.FindPropertyRelative("role").enumValueIndex = (int)EnemyRole.Support;
        }

        target.FindPropertyRelative("prefab").objectReferenceValue = health;
        so.ApplyModifiedProperties();

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(spawner.gameObject.scene);
        Debug.Log("MathGate: Support didaftarkan ke EnemySpawner. Simpan scene (Ctrl+S).", spawner);
    }

    private static bool SetupSceneObject(GameObject go)
    {
        if (!TryResolveRole(go, out EnemyRole role))
            return false;

        Undo.RegisterFullObjectHierarchyUndo(go, "Setup Enemy AI");

        ApplyComponents(go, role, true);

        EditorUtility.SetDirty(go);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(go.scene);

        return true;
    }

    private static bool SetupPrefabAsset(GameObject prefab)
    {
        string path = AssetDatabase.GetAssetPath(prefab);

        if (!TryResolveRole(prefab, out EnemyRole role))
            return false;

        GameObject root = PrefabUtility.LoadPrefabContents(path);

        try
        {
            ApplyComponents(root, role, false);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        return true;
    }

    private static void ApplyComponents(GameObject root, EnemyRole role, bool useUndo)
    {
        EnemyRoleData data = AssetDatabase.LoadAssetAtPath<EnemyRoleData>(RolePath(role));

        bool addedAgent = root.GetComponent<NavMeshAgent>() == null;
        NavMeshAgent agent = GetOrAdd<NavMeshAgent>(root, useUndo);

        if (addedAgent)
        {
            // Ukuran agent diambil dari CapsuleCollider supaya ikut skala model yang sudah disesuaikan.
            // Radius dan tinggi agent sama-sama dikali skala objek, sama seperti collider.
            CapsuleCollider capsule = root.GetComponent<CapsuleCollider>();

            agent.radius = capsule != null ? capsule.radius : 0.5f;
            agent.height = capsule != null ? capsule.height : 2f;
            agent.baseOffset = 0f;
        }

        GetOrAdd<EnemyHealth>(root, useUndo);
        GetOrAdd<EnemyBlackboard>(root, useUndo);
        GetOrAdd<EnemyPerception>(root, useUndo);
        GetOrAdd<EnemyMotor>(root, useUndo);
        GetOrAdd<RendererTint>(root, useUndo);

        EnemyController controller = GetOrAdd<EnemyController>(root, useUndo);

        SerializedObject so = new SerializedObject(controller);
        SerializedProperty roleProperty = so.FindProperty("roleData");

        if (roleProperty.objectReferenceValue == null)
        {
            roleProperty.objectReferenceValue = data;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        if (root.GetComponent<EnemyBrain>() == null)
            Add<DummyChaseBrain>(root, useUndo);

        GetOrAdd<EnemyDebugLabel>(root, useUndo);
        GetOrAdd<EnemyRoleBadge>(root, useUndo);
    }

    private static bool TryResolveRole(GameObject go, out EnemyRole role)
    {
        EnemyController existing = go.GetComponent<EnemyController>();

        if (existing != null && existing.RoleData != null)
        {
            role = existing.RoleData.Role;
            return true;
        }

        string lower = go.name.ToLowerInvariant();

        foreach (EnemyRole candidate in new[] { EnemyRole.Charger, EnemyRole.Shooter, EnemyRole.Guardian, EnemyRole.Support })
        {
            if (lower.Contains(candidate.ToString().ToLowerInvariant()))
            {
                role = candidate;
                return true;
            }
        }

        role = EnemyRole.Charger;

        Debug.LogWarning(
            "MathGate: role untuk " + go.name + " tidak dikenali. Beri nama yang mengandung Charger, Shooter, Guardian, atau Support.",
            go
        );

        return false;
    }

    private static int CreateRole(
        EnemyRole role,
        float maxHealth,
        float moveSpeed,
        float visionRange,
        float visionAngle,
        float damage,
        float cooldown,
        float attackRange)
    {
        string path = RolePath(role);

        if (AssetDatabase.LoadAssetAtPath<EnemyRoleData>(path) != null)
            return 0;

        EnemyRoleData data = ScriptableObject.CreateInstance<EnemyRoleData>();
        data.EditorSetup(role, RoleColors.Get(role), maxHealth, moveSpeed, visionRange, visionAngle, damage, cooldown, attackRange);

        AssetDatabase.CreateAsset(data, path);

        return 1;
    }

    private static string RolePath(EnemyRole role)
    {
        return RoleFolder + "/Role_" + role + ".asset";
    }

    private static T GetOrAdd<T>(GameObject go, bool useUndo) where T : Component
    {
        T component = go.GetComponent<T>();
        return component != null ? component : Add<T>(go, useUndo);
    }

    private static T Add<T>(GameObject go, bool useUndo) where T : Component
    {
        return useUndo ? Undo.AddComponent<T>(go) : go.AddComponent<T>();
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder))
            return;

        Directory.CreateDirectory(folder);
        AssetDatabase.Refresh();
    }
}
