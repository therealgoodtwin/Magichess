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

    public static string DeckName { get; private set; }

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
    }

    public static void Choose(string deckName, IEnumerable<GameObject> deckPieces)
    {
        DeckName = deckName;
        pieces.Clear();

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
