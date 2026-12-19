using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Makes the Reward Table if there isn't one, and keeps its spell lists in step
/// with Prefabs/Spells/Tier 1 to 3. Each spell has a folder of its own there,
/// holding the Spell prefab and, beside it, the prefab that's shown.
/// </summary>
public class RewardTableUpdater : AssetPostprocessor
{
    private const string TablePath = "Assets/Resources/" + RewardTable.ResourceName + ".asset";
    private const string SpellsFolder = "Assets/Prefabs/Spells";
    private const string PiecesFolder = "Assets/Prefabs/Pawns/White";

    [InitializeOnLoadMethod]
    private static void OnLoad()
    {
        EditorApplication.delayCall += Refresh;
    }

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(path => path.StartsWith(SpellsFolder)))
        {
            EditorApplication.delayCall += Refresh;
        }
    }

    private static void Refresh()
    {
        RewardTable table = AssetDatabase.LoadAssetAtPath<RewardTable>(TablePath);

        if (table == null)
        {
            // There, but not loadable yet: leave it rather than replace it.
            if (File.Exists(TablePath))
            {
                return;
            }

            table = ScriptableObject.CreateInstance<RewardTable>();
            table.pawn.prefab = LoadPiece("Pawn (White)");
            table.knight.prefab = LoadPiece("Knight");
            table.bishop.prefab = LoadPiece("Bishop");
            table.rook.prefab = LoadPiece("Rook");

            Directory.CreateDirectory("Assets/Resources");
            AssetDatabase.Refresh();
            AssetDatabase.CreateAsset(table, TablePath);
        }

        string before = EditorJsonUtility.ToJson(table);

        for (int i = 0; i < table.tiers.Length; i++)
        {
            table.tiers[i].spells = FindSpells($"{SpellsFolder}/Tier {i + 1}");
        }

        if (EditorJsonUtility.ToJson(table) != before)
        {
            EditorUtility.SetDirty(table);
        }

        AssetDatabase.SaveAssetIfDirty(table);
    }

    private static GameObject LoadPiece(string name)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>($"{PiecesFolder}/{name}.prefab");
    }

    private static List<RewardTable.SpellReward> FindSpells(string folder)
    {
        List<RewardTable.SpellReward> found = new();

        if (!AssetDatabase.IsValidFolder(folder))
        {
            return found;
        }

        List<string> paths = AssetDatabase.FindAssets("t:Prefab", new[] { folder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .OrderBy(path => path)
            .ToList();

        foreach (string path in paths)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);

            if (prefab == null || !prefab.TryGetComponent(out Spell spell))
            {
                continue;
            }

            // What's shown: the prefab beside it that isn't a spell, or
            // failing that, the spell itself.
            GameObject display = paths
                .Where(other => Path.GetDirectoryName(other) == Path.GetDirectoryName(path))
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .FirstOrDefault(other => other != null && !other.TryGetComponent(out Spell _));

            found.Add(new RewardTable.SpellReward { spell = spell, display = display != null ? display : prefab });
        }

        return found;
    }
}
