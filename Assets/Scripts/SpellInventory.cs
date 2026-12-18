using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The spells the player is holding, kept for the rest of the run (in memory
/// only, like RunDeck). A Spell Inventory Case in a scene shows them, one to
/// a tile.
///
/// To give the player a spell - after a battle, say - call Add with the
/// spell's display prefab (what's shown, the same one a Shop Plate shows) and
/// its Spell prefab. It takes the first free tile of the next Spell Inventory
/// Case it meets, top to bottom.
/// </summary>
public static class SpellInventory
{
    public class Entry
    {
        // What's shown in the case.
        public GameObject display;

        // What a piece is given: the Spell prefab.
        public Spell spell;

        // The display's size, as a multiple of its own.
        public float scale = 1f;

        // Which tile of the case it's on, or -1 while it's waiting for one
        // (no case in this scene yet, or the case is full).
        public int slot = -1;
    }

    private static readonly List<Entry> entries = new();

    public static IReadOnlyList<Entry> Entries => entries;

    // Fired whenever a spell is added or taken out.
    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        entries.Clear();
        Changed = null;
    }

    public static Entry Add(GameObject display, Spell spell, float scale = 1f, int slot = -1)
    {
        if (display == null || spell == null)
        {
            Debug.LogWarning("SpellInventory: a spell needs both a display prefab and a Spell prefab.");
            return null;
        }

        Entry entry = new() { display = display, spell = spell, scale = scale, slot = slot };
        entries.Add(entry);
        Changed?.Invoke();
        return entry;
    }

    public static void Remove(Entry entry)
    {
        if (entries.Remove(entry))
        {
            Changed?.Invoke();
        }
    }
}
