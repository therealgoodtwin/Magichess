using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The chances behind piece and spell rewards. There's one of these, at
/// Assets/Resources/Reward Table, made and kept up to date by
/// RewardTableUpdater: its spell lists are whatever is in the Tier folders of
/// Prefabs/Spells. The chances are yours to change.
///
/// Chances are relative to each other, so ones adding up to 100 read as
/// percentages.
/// </summary>
public class RewardTable : ScriptableObject
{
    public const string ResourceName = "Reward Table";

    [System.Serializable]
    public class PieceChance
    {
        public GameObject prefab;
        [Min(0f)] public float chance;
    }

    [System.Serializable]
    public class SpellReward
    {
        // What's shown, and what a piece is given (see SpellInventory).
        public GameObject display;
        public Spell spell;
    }

    [System.Serializable]
    public class SpellTier
    {
        public string name;
        [Min(0f)] public float chance;
        public List<SpellReward> spells = new();
    }

    [Header("Pieces")]
    public PieceChance pawn = new() { chance = 60f };
    public PieceChance knight = new() { chance = 25f };
    public PieceChance bishop = new() { chance = 7.5f };
    public PieceChance rook = new() { chance = 7.5f };

    [Header("Spells")]
    [Tooltip("Tier 1, 2 and 3, in order. A tier with no spells in it is left out, and the others' chances cover for it.")]
    public SpellTier[] tiers =
    {
        new() { name = "Tier 1 (Common)", chance = 70f },
        new() { name = "Tier 2 (Rare)", chance = 25f },
        new() { name = "Tier 3 (Legendary)", chance = 5f }
    };

    [Header("Appearance")]
    [Tooltip("Degrees a reward turns per second while it's on show.")]
    public float spinSpeed = 60f;

    [Tooltip("How far above and below its resting height a reward floats while on show.")]
    [Min(0f)] public float floatHeight = 0.4f;

    [Tooltip("Seconds for one full float, up and back down again.")]
    [Min(0.01f)] public float floatDuration = 4f;

    [Tooltip("How high a reward arcs on its way to its case, in the UI camera's units.")]
    [Min(0f)] public float flightArc = 1f;

    [Tooltip("Size of a spell, on top of its prefab's own.")]
    [Min(0.01f)] public float spellScale = 1.5f;

    [Tooltip("In a battle, the Spell Inventory is an enemy's emptied case, whose tiles are bigger than the Overworld's: spells on it are this much bigger.")]
    [Min(0.01f)] public float battleSpellCaseScale = 2.2f;

    [Tooltip("Where a reward appears, as a fraction of the screen: 0.5, 0.8 is top centre.")]
    public Vector2 screenPosition = new(0.5f, 0.8f);

    [Tooltip("Seconds a reward takes to grow from nothing.")]
    [Min(0.01f)] public float growTime = 0.5f;

    [Tooltip("Seconds it stays before moving into its case.")]
    [Min(0f)] public float showTime = 3f;

    [Tooltip("Seconds it takes to move into its case.")]
    [Min(0.01f)] public float flightTime = 0.9f;

    public GameObject PickPiece()
    {
        List<PieceChance> choices = new() { pawn, knight, bishop, rook };
        choices.RemoveAll(choice => choice.prefab == null);
        return Pick(choices, choice => choice.chance)?.prefab;
    }

    public SpellReward PickSpell()
    {
        List<SpellTier> choices = new(tiers);
        choices.RemoveAll(tier => tier.spells.Count == 0);
        SpellTier picked = Pick(choices, tier => tier.chance);
        return picked?.spells[Random.Range(0, picked.spells.Count)];
    }

    private static T Pick<T>(List<T> choices, System.Func<T, float> chance) where T : class
    {
        float total = 0f;

        foreach (T choice in choices)
        {
            total += chance(choice);
        }

        float roll = Random.value * total;

        foreach (T choice in choices)
        {
            roll -= chance(choice);

            if (roll < 0f)
            {
                return choice;
            }
        }

        // Every chance left is 0 (or the roll landed right on the end).
        return choices.FindLast(choice => chance(choice) > 0f);
    }
}
