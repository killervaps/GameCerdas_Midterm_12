using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Menu struktur run 11 floor.
//   Membuat (atau memakai) asset Data/Run/RunStructure_Main.asset dengan isi bawaan (boss 4, 8, final 11,
//   gate buff di awal run dan sebelum boss floor), memasangnya ke RunManager di scene terbuka,
//   dan mengatur kurva floor WaveGenerator: linear sampai floor 7, floor 9-10 naik x1,2 per floor.
public static class MathGateRunStructureTools
{
    private const string Folder = "Assets/Data/Run";
    private const string AssetPath = Folder + "/RunStructure_Main.asset";

    [MenuItem("MathGate/Run/Create Run Structure (11 floor, scene terbuka)")]
    public static void CreateRunStructure()
    {
        RunStructure structure = AssetDatabase.LoadAssetAtPath<RunStructure>(AssetPath);
        bool created = false;

        if (structure == null)
        {
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                Directory.CreateDirectory(Folder);
                AssetDatabase.Refresh();
            }

            structure = ScriptableObject.CreateInstance<RunStructure>();
            AssetDatabase.CreateAsset(structure, AssetPath);
            AssetDatabase.SaveAssets();
            created = true;
        }

        RunManager run = Object.FindAnyObjectByType<RunManager>(FindObjectsInactive.Include);

        if (run == null)
        {
            Debug.LogWarning("MathGate: " + AssetPath + (created ? " dibuat" : " sudah ada") +
                             ", tetapi RunManager tidak ada di scene terbuka. Pasang manual di field Run Structure.", structure);
            Selection.activeObject = structure;
            return;
        }

        SerializedObject serialized = new SerializedObject(run);
        serialized.FindProperty("runStructure").objectReferenceValue = structure;

        SerializedProperty linearUntil = serialized.FindProperty("endlessWaves.linearUntil");

        if (linearUntil != null)
            linearUntil.intValue = 8;

        serialized.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(run.gameObject.scene);

        Selection.activeObject = structure;
        Debug.Log("MathGate: " + AssetPath + (created ? " dibuat" : " dipakai") + " dan dipasang ke RunManager (" +
                  run.name + "), Linear Until = 8. Simpan scene.", run);
    }
}
