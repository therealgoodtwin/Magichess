using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Decides who the player faces in a battle. Every time the scene starts it
/// rolls how many of each enemy piece there will be - say 4-6 Pawns, 0-1
/// Rooks, 0-2 Knights and 0-1 Bishops - and puts exactly that many into the
/// scene, ready for the enemy's Pawn Case to take in and BattleSetup to
/// deploy.
///
/// Put this on the Manager object of a battle scene and assign the enemy
/// prefabs. Enemies already placed in the scene by hand are removed (while
/// Remove Placed Enemies is on), since the randomizer provides them all.
/// </summary>
// Before every Pawn Case's Start, which is when the enemy's pieces are taken
// in; the prefabs are made in Awake, so they're there by then.
[DefaultExecutionOrder(-100)]
public class EnemyEncounterRandomizer : MonoBehaviour
{
    [System.Serializable]
    public class Roll
    {
        [Tooltip("The enemy prefab to spawn.")]
        public GameObject prefab;

        [Min(0)] public int min;
        [Min(0)] public int max = 1;
    }

    [Header("Enemies")]
    [SerializeField] private Roll pawns = new() { min = 4, max = 6 };
    [SerializeField] private Roll rooks = new() { min = 0, max = 1 };
    [SerializeField] private Roll knights = new() { min = 0, max = 2 };
    [SerializeField] private Roll bishops = new() { min = 0, max = 1 };

    [Tooltip("Enemies already standing in the scene are removed, so the battle has only what's rolled here.")]
    [SerializeField] private bool removePlacedEnemies = true;

    [Tooltip("Writes what was rolled to the Console.")]
    [SerializeField] private bool logRoll = true;

    private void Awake()
    {
        if (removePlacedEnemies)
        {
            RemovePlacedEnemies();
        }

        List<Transform> spots = FindEnemyHolders();
        int spawned = 0;

        int pawnCount = Spawn(pawns, "Pawn", spots, ref spawned);
        int rookCount = Spawn(rooks, "Rook", spots, ref spawned);
        int knightCount = Spawn(knights, "Knight", spots, ref spawned);
        int bishopCount = Spawn(bishops, "Bishop", spots, ref spawned);

        if (logRoll)
        {
            Debug.Log($"EnemyEncounterRandomizer: this battle has {pawnCount} Pawn(s), {rookCount} Rook(s), {knightCount} Knight(s) and {bishopCount} Bishop(s).", this);
        }
    }

    private static void RemovePlacedEnemies()
    {
        foreach (EnemyPawnController enemy in FindObjectsByType<EnemyPawnController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            // Off at once, so nothing counts it before it's actually destroyed.
            enemy.gameObject.SetActive(false);
            Destroy(enemy.gameObject);
        }
    }

    // The enemy's Pawn Holders, in their usual order: where the new pieces
    // first appear, until their Pawn Case takes them in.
    private static List<Transform> FindEnemyHolders()
    {
        List<PawnHolder> holders = new();

        foreach (PawnHolder holder in FindObjectsByType<PawnHolder>(FindObjectsSortMode.None))
        {
            if (holder.Side == PawnCase.Side.Enemy)
            {
                holders.Add(holder);
            }
        }

        holders.Sort(PawnHolder.CompareOrder);

        List<Transform> spots = new();

        foreach (PawnHolder holder in holders)
        {
            spots.Add(holder.transform);
        }

        return spots;
    }

    private int Spawn(Roll roll, string label, List<Transform> spots, ref int spawned)
    {
        if (roll.prefab == null)
        {
            if (roll.max > 0)
            {
                Debug.LogWarning($"EnemyEncounterRandomizer: no {label} prefab assigned, so there'll be no {label}s.", this);
            }

            return 0;
        }

        int low = Mathf.Min(roll.min, roll.max);
        int high = Mathf.Max(roll.min, roll.max);
        int count = Random.Range(low, high + 1);

        for (int i = 0; i < count; i++)
        {
            GameObject piece = Instantiate(roll.prefab);
            piece.name = roll.prefab.name;

            if (spots.Count > 0)
            {
                PiecePivotUtility.StandOn(piece.transform, spots[spawned % spots.Count].position);
            }

            spawned++;
        }

        return count;
    }
}
