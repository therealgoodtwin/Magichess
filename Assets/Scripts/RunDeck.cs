using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The deck the player began the run with, picked in the Main Menu (see
/// OrbDeckSelect). Kept in memory only, so later scenes can read it until the
/// game is closed.
/// </summary>
public static class RunDeck
{
    private static readonly List<GameObject> pieces = new();

    // Copies of pieces that came from a scene, kept across scene changes.
    private static readonly List<GameObject> keptCopies = new();

    // Lives left per piece, in step with pieces. -1: the piece has none (it
    // can't be used up). Survives scene changes along with the deck.
    private static readonly List<int> lives = new();

    // What each piece started with, in step with lives.
    private static readonly List<int> maxLives = new();

    // Spells given to each piece during the run (shops, the Spell Inventory),
    // in step with pieces. They're on top of any the piece's prefab already has.
    private static readonly List<List<Spell>> givenSpells = new();

    public static string DeckName { get; private set; }

    // False once a piece has used up its lives: it's gone from the deck.
    public static bool IsAlive(int index) =>
        index < 0 || index >= lives.Count || lives[index] != 0;

    // Pieces whose last life went in the battle just fought. The Overworld
    // still shows them once, to destroy them, before they're really gone.
    private static readonly HashSet<int> pendingRemoval = new();

    public static bool IsPendingRemoval(int index) => pendingRemoval.Contains(index);

    public static void ClearPendingRemoval() => pendingRemoval.Clear();

    // Lives left, or -1 for a piece that doesn't use them.
    public static int GetLives(int index) =>
        index >= 0 && index < lives.Count ? lives[index] : -1;

    // Lives a piece started the run with - the most it can be healed to.
    public static int GetMaxLives(int index) =>
        index >= 0 && index < maxLives.Count ? maxLives[index] : -1;

    // Gives a piece one life back (a Healing Shrine). False if it has none
    // to get back: it's gone for good, already full, or doesn't use lives.
    public static bool GainLife(int index)
    {
        if (index < 0 || index >= lives.Count || lives[index] <= 0 || lives[index] >= maxLives[index])
        {
            return false;
        }

        lives[index]++;
        return true;
    }

    // How many more spells a piece could be given: the slots its prefab's
    // Piece Spellcaster has, less the spells it already starts with and any
    // given since. 0 for a piece that can't cast, or isn't in the deck.
    public static int FreeSpellSlots(int index)
    {
        if (index < 0 || index >= pieces.Count || index >= givenSpells.Count || pieces[index] == null ||
            !pieces[index].TryGetComponent(out PieceSpellcaster caster))
        {
            return 0;
        }

        return Mathf.Max(0, caster.SlotCount - caster.SpellCount - givenSpells[index].Count);
    }

    // Gives a piece a spell for the rest of the run. False if it has no
    // free slot.
    public static bool AddSpell(int index, Spell spell)
    {
        if (spell == null || FreeSpellSlots(index) <= 0)
        {
            return false;
        }

        givenSpells[index].Add(spell);
        return true;
    }

    // Puts the spells a deck piece has been given into the Piece Spellcaster
    // of a piece just made from it. Call it on every piece made from the
    // deck, since each scene makes them afresh.
    public static void ApplySpells(int index, GameObject piece)
    {
        if (piece == null || index < 0 || index >= givenSpells.Count || !piece.TryGetComponent(out PieceSpellcaster caster))
        {
            return;
        }

        foreach (Spell spell in givenSpells[index])
        {
            caster.TryAddSpell(spell);
        }
    }

    // Adds a piece to the deck for the rest of the run (bought from a shop),
    // with all its lives. Give it a prefab - it isn't in any scene.
    public static int Add(GameObject prefab)
    {
        if (prefab == null)
        {
            return -1;
        }

        pieces.Add(prefab);
        givenSpells.Add(new List<Spell>());
        int startingLives = Health.StartingLives(prefab);
        lives.Add(startingLives);
        maxLives.Add(startingLives);
        return pieces.Count - 1;
    }

    // Swaps one piece of the deck for another (a reward, with the pawn case
    // full). The new one starts with all its lives; the old one's spells go
    // with it.
    public static void Replace(int index, GameObject prefab)
    {
        if (index < 0 || index >= pieces.Count || prefab == null)
        {
            return;
        }

        pieces[index] = prefab;
        givenSpells[index] = new List<Spell>();
        lives[index] = maxLives[index] = Health.StartingLives(prefab);
        pendingRemoval.Remove(index);
    }

    public static void LoseLife(int index)
    {
        if (index >= 0 && index < lives.Count && lives[index] > 0)
        {
            lives[index]--;

            if (lives[index] == 0)
            {
                pendingRemoval.Add(index);
            }
        }
    }

    // One entry per piece: a deck with 4 pawns lists the pawn prefab 4 times.
    //
    // A piece swapped in from a Main Menu backup case is a piece in that
    // scene, not a prefab, and would be gone once the scene changes. So it's
    // listed as a switched-off copy kept across scenes: Instantiate it like a
    // prefab, then switch the new piece on.
    public static IReadOnlyList<GameObject> Pieces => pieces;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        DeckName = null;
        pieces.Clear();
        keptCopies.Clear();
        lives.Clear();
        maxLives.Clear();
        givenSpells.Clear();
        pendingRemoval.Clear();
    }

    public static void Choose(string deckName, IEnumerable<GameObject> deckPieces)
    {
        DeckName = deckName;
        pieces.Clear();
        lives.Clear();
        maxLives.Clear();
        givenSpells.Clear();
        pendingRemoval.Clear();

        foreach (GameObject copy in keptCopies)
        {
            if (copy != null)
            {
                Object.Destroy(copy);
            }
        }

        keptCopies.Clear();

        foreach (GameObject piece in deckPieces)
        {
            // A prefab isn't in any scene.
            pieces.Add(piece != null && piece.scene.IsValid() ? KeepCopy(piece) : piece);
            int startingLives = Health.StartingLives(piece);
            lives.Add(startingLives);
            maxLives.Add(startingLives);
            givenSpells.Add(new List<Spell>());
        }
    }

    // Copied while switched off, so the copy never starts up as a second
    // piece in the scene; the piece itself is switched back on straight
    // away.
    private static GameObject KeepCopy(GameObject piece)
    {
        bool wasActive = piece.activeSelf;
        piece.SetActive(false);

        GameObject copy = Object.Instantiate(piece);
        copy.name = piece.name;

        piece.SetActive(wasActive);

        // Only for moving it about the Main Menu.
        if (copy.TryGetComponent(out PieceMotion motion))
        {
            Object.Destroy(motion);
        }

        Object.DontDestroyOnLoad(copy);
        keptCopies.Add(copy);
        return copy;
    }
}
