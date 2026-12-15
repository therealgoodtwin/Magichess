using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Previews the player's decks in the Main Menu's Pawn Case. Put it on the
/// Pawn Case and list the decks in the Inspector. While shown (see
/// OrbDeckSelect, which drives it), a heading and the deck's name float above
/// the case and the deck's pieces stand on its Pawn Holders, one each.
///
/// The pieces on show are copies of the prefabs' models only - they aren't
/// real pieces, so nothing can select, move or deploy them.
///
/// Changing deck sends the old deck's pieces flying up off the screen, then
/// drops the new deck's pieces in from above onto their holders.
///
/// A real piece from a backup case can stand in for one of the deck's own of
/// the same kind (see PutInSlot): it hops over, and the deck's own piece
/// flies off until it's put back. Changing deck or hiding the case sends
/// such pieces back to their cases.
/// </summary>
public class DeckCase : MonoBehaviour
{
    [Serializable]
    public class DeckEntry
    {
        [Tooltip("The piece prefab (e.g. Prefabs/Pawns/White/Rook).")]
        public GameObject piece;

        [Tooltip("How many of this piece the deck has.")]
        [Min(1)] public int count = 1;
    }

    [Serializable]
    public class Deck
    {
        public string name = "New Deck";
        public List<DeckEntry> pieces = new();

        // The deck as a flat list: "4 pawns and 1 rook" is five items.
        public List<GameObject> ListPieces()
        {
            List<GameObject> list = new();

            foreach (DeckEntry entry in pieces)
            {
                if (entry.piece == null)
                {
                    continue;
                }

                // A newly added list item starts at 0 in the Inspector.
                for (int i = 0; i < Mathf.Max(1, entry.count); i++)
                {
                    list.Add(entry.piece);
                }
            }

            return list;
        }
    }

    [Header("Decks")]
    [SerializeField] private List<Deck> decks = new();

    [Tooltip("Fill the holders from the other end of the case.")]
    [SerializeField] private bool reverseOrder;

    [Header("Text")]
    [SerializeField] private string heading = "Choose a Deck!";

    [Tooltip("Optional. Left empty, TextMesh Pro's default font is used.")]
    [SerializeField] private TMP_FontAsset font;

    [SerializeField] private Color textColor = Color.white;

    [SerializeField] private float headingSize = 28f;
    [SerializeField] private float deckNameSize = 20f;

    [Tooltip("How high above the case the heading floats, in world units.")]
    [SerializeField] private float headingHeight = 5f;

    [Tooltip("How high above the case the deck's name floats, in world units.")]
    [SerializeField] private float deckNameHeight = 2.5f;

    [Tooltip("How far both lines are then raised straight up the screen (as seen from the deck view), in world units - " +
             "enough to clear the pieces and sit over the board's border behind the case. Can be changed while playing.")]
    [SerializeField] private float textLift = 1.5f;

    [Header("Changing Deck")]
    [Tooltip("How far above its holder a piece flies off to, and drops in from, in world units. " +
             "Has to be far enough to be off the top of the screen.")]
    [SerializeField, Min(0f)] private float flyHeight = 15f;

    [Tooltip("Seconds the old deck's pieces take to fly up and away, speeding up as they go.")]
    [SerializeField, Min(0f)] private float flyAwayDuration = 0.3f;

    [Tooltip("Seconds a new piece takes to drop onto its holder, slowing down to land. The drops start once the old pieces are gone.")]
    [SerializeField, Min(0f)] private float dropDuration = 0.45f;

    [Tooltip("Seconds between one new piece starting to drop and the next one along the case.")]
    [SerializeField, Min(0f)] private float dropStagger = 0.04f;

    [Header("Swapping In Backups")]
    [Tooltip("How high a piece hops on its way between a backup case and this case, in world units.")]
    [SerializeField, Min(0f)] private float hopHeight = 4f;

    [Tooltip("Seconds a hop between a backup case and this case takes.")]
    [SerializeField, Min(0f)] private float hopDuration = 0.5f;

    [Tooltip("How high a picked backup piece, and the deck's pieces it can swap with, bounce, in world units.")]
    [SerializeField, Min(0f)] private float bounceHeight = 1f;

    [Tooltip("Seconds one bounce takes.")]
    [SerializeField, Min(0.01f)] private float bounceDuration = 0.45f;

    // One holder's worth of the deck on show: the deck's own piece, or a
    // backup piece swapped in for it.
    private class Slot
    {
        public PawnHolder holder;
        public GameObject prefab;

        // The kind of piece the deck has here (its controller's type), so
        // only a backup piece of the same kind can take its place.
        public Type kind;

        // The display copy of the deck's own piece, and where it stands. It's
        // flown off and switched off while a backup piece stands in for it.
        public GameObject blank;
        public Vector3 blankLanding;

        // The backup piece standing here instead, and the holder in its own
        // case it goes back to. Null while the deck's own piece is here.
        public Transform swappedIn;
        public PawnHolder swappedInHome;

        public Transform Current => swappedIn != null ? swappedIn : blank.transform;
    }

    private readonly List<PawnHolder> holders = new();

    // The selected deck, holder by holder.
    private readonly List<Slot> slots = new();

    // Old decks' pieces on their way off the top of the screen.
    private readonly List<GameObject> leavingPieces = new();

    private TextMeshPro headingText;
    private TextMeshPro deckNameText;

    // The case's middle, and which way is up the screen in the deck view.
    private Vector3 textCenter;
    private Vector3 textUp = Vector3.up;

    private int index;
    private bool isShown;

    public bool HasDecks => decks.Count > 0;
    public Deck SelectedDeck => HasDecks ? decks[index] : null;

    private void Awake()
    {
        // This case shows decks rather than waiting for a battle: left on,
        // PawnCase would pull the scene's real pieces onto these holders.
        // Awake runs before PawnCase's Start, so it never gets to.
        if (TryGetComponent(out PawnCase pawnCase))
        {
            pawnCase.enabled = false;
        }
    }

    private void Start()
    {
        foreach (PawnHolder holder in GetComponentsInChildren<PawnHolder>())
        {
            if (!holder.IsDuplicate)
            {
                holders.Add(holder);
            }
        }

        holders.Sort(PawnHolder.CompareOrder);

        if (reverseOrder)
        {
            holders.Reverse();
        }
    }

    // Puts the text and the selected deck's pieces on show, with the text
    // turned to face a camera looking the way viewRotation does.
    public void Show(Quaternion viewRotation)
    {
        if (headingText == null)
        {
            textCenter = PiecePivotUtility.TryGetModelBounds(transform, out Bounds bounds)
                ? bounds.center
                : transform.position;

            headingText = CreateText("Deck Heading", headingSize);
            deckNameText = CreateText("Deck Name", deckNameSize);
        }

        textUp = viewRotation * Vector3.up;
        PlaceText();

        headingText.transform.rotation = viewRotation;
        deckNameText.transform.rotation = viewRotation;
        headingText.text = heading;
        headingText.gameObject.SetActive(true);
        deckNameText.gameObject.SetActive(true);

        isShown = true;
        Refresh(false);
    }

    // Each line floats its height above the case, then is lifted up the
    // screen. The lift is along the deck view's up, so it moves the text up
    // without bringing it nearer the camera or making it bigger.
    private void PlaceText()
    {
        Vector3 lift = textUp * textLift;
        headingText.transform.position = textCenter + Vector3.up * headingHeight + lift;
        deckNameText.transform.position = textCenter + Vector3.up * deckNameHeight + lift;
    }

    // Lets the heights and the lift be tried out from the Inspector while
    // the text is on show.
    private void OnValidate()
    {
        if (isShown && headingText != null)
        {
            PlaceText();
        }
    }

    public void Hide()
    {
        isShown = false;
        ClearPieces();

        if (headingText != null)
        {
            headingText.gameObject.SetActive(false);
            deckNameText.gameObject.SetActive(false);
        }
    }

    // Turns the text to face another view.
    public void FaceText(Quaternion viewRotation)
    {
        if (headingText != null)
        {
            headingText.transform.rotation = viewRotation;
            deckNameText.transform.rotation = viewRotation;
        }
    }

    public void ShowNext()
    {
        Step(1);
    }

    public void ShowPrevious()
    {
        Step(-1);
    }

    private void Step(int direction)
    {
        if (!HasDecks)
        {
            return;
        }

        index = (index + direction + decks.Count) % decks.Count;

        if (isShown)
        {
            Refresh(true);
        }
    }

    // Puts the selected deck's pieces on their holders: at once, or, when
    // animated, flying the old ones away and dropping the new ones in.
    private void Refresh(bool animate)
    {
        // The new pieces wait for the old ones to be off the screen, so a
        // piece never passes another on its way down.
        float dropDelay = 0f;

        if (!animate)
        {
            ClearPieces();
        }
        else if (slots.Count > 0)
        {
            SendPiecesAway();
            dropDelay = flyAwayDuration;
        }

        if (!HasDecks)
        {
            deckNameText.text = "";
            Debug.LogWarning($"DeckCase: '{name}' has no decks - add some in the Inspector.", this);
            return;
        }

        deckNameText.text = SelectedDeck.name;

        List<GameObject> pieces = SelectedDeck.ListPieces();

        if (pieces.Count > holders.Count)
        {
            Debug.LogWarning($"DeckCase: '{SelectedDeck.name}' has {pieces.Count} pieces but the case only has {holders.Count} holders - the extra ones aren't shown.", this);
        }

        for (int i = 0; i < pieces.Count && i < holders.Count; i++)
        {
            GameObject blank = BuildDisplayPiece(pieces[i]);
            PiecePivotUtility.StandOn(blank.transform, holders[i].StandingPoint);

            Slot slot = new()
            {
                holder = holders[i],
                prefab = pieces[i],
                kind = KindOf(pieces[i]),
                blank = blank,
                blankLanding = blank.transform.position
            };

            slots.Add(slot);

            if (animate)
            {
                // Starts out of sight above its holder, and stays there until
                // its turn to drop.
                blank.transform.position = slot.blankLanding + Vector3.up * flyHeight;
                PieceMotion.Of(blank.transform).MoveTo(slot.blankLanding, dropDuration, PieceMotion.Ease.SlowDown,
                    delay: dropDelay + i * dropStagger);
            }
        }
    }

    // Sends the deck on show flying straight up from wherever each piece is,
    // even one that's still dropping in. Backup pieces standing in for the
    // deck's own hop back to their cases instead.
    private void SendPiecesAway()
    {
        foreach (Slot slot in slots)
        {
            SendHome(slot.swappedIn, slot.swappedInHome);

            if (slot.blank.activeSelf)
            {
                FlyAway(slot.blank, true);
            }
            else
            {
                Destroy(slot.blank);
            }
        }

        slots.Clear();
    }

    // Takes the deck's pieces away at once, mid-flight ones included. Backup
    // pieces standing in for them hop back to their cases.
    private void ClearPieces()
    {
        foreach (Slot slot in slots)
        {
            SendHome(slot.swappedIn, slot.swappedInHome);
            Destroy(slot.blank);
        }

        slots.Clear();

        foreach (GameObject piece in leavingPieces)
        {
            Destroy(piece);
        }

        leavingPieces.Clear();
    }

    // Flies a deck piece up off the screen: deleted there if it's an old
    // deck's, or just switched off if it's waiting to come back.
    private void FlyAway(GameObject blank, bool delete)
    {
        if (delete)
        {
            leavingPieces.Add(blank);
        }

        PieceMotion.Of(blank.transform).MoveTo(blank.transform.position + Vector3.up * flyHeight, flyAwayDuration,
            PieceMotion.Ease.SpeedUp, onArrived: () =>
            {
                if (delete)
                {
                    leavingPieces.Remove(blank);
                    Destroy(blank);
                }
                else
                {
                    blank.SetActive(false);
                }
            });
    }

    // ---- Swapping in backup pieces (see OrbDeckSelect) ----

    // The kind of piece a prefab is: its controller's type (Rook Controller
    // for a rook, and so on), or null if it isn't a piece.
    public static Type KindOf(GameObject prefab)
    {
        IDeployablePiece piece = prefab != null ? prefab.GetComponent<IDeployablePiece>() : null;
        return piece?.GetType();
    }

    // Whether a backup piece is standing in for one of the deck's own.
    public bool Holds(Transform piece)
    {
        foreach (Slot slot in slots)
        {
            if (slot.swappedIn == piece)
            {
                return true;
            }
        }

        return false;
    }

    // Bounces every piece on show of this kind, and stops the rest. Null
    // stops them all.
    public void BounceKind(Type kind)
    {
        foreach (Slot slot in slots)
        {
            SetBouncing(slot.Current, kind != null && slot.kind == kind);
        }
    }

    public void SetBouncing(Transform piece, bool bouncing)
    {
        if (piece == null)
        {
            return;
        }

        if (bouncing)
        {
            PieceMotion.Of(piece).StartBouncing(bounceHeight, bounceDuration);
        }
        else if (piece.TryGetComponent(out PieceMotion motion))
        {
            motion.StopBouncing();
        }
    }

    // The holder of this kind a click passes through - through the piece on
    // it or the holder itself - nearest the camera.
    public bool TryGetSlotAt(Ray ray, Type kind, out int slotIndex)
    {
        slotIndex = -1;
        float nearest = float.MaxValue;

        for (int i = 0; i < slots.Count; i++)
        {
            Slot slot = slots[i];

            if (kind == null || slot.kind != kind)
            {
                continue;
            }

            if (PiecePivotUtility.TryGetModelBounds(slot.Current, out Bounds bounds) &&
                bounds.IntersectRay(ray, out float distance) && distance < nearest)
            {
                slotIndex = i;
                nearest = distance;
            }

            if (slot.holder.IsHitBy(ray, out float holderDistance) && holderDistance < nearest)
            {
                slotIndex = i;
                nearest = holderDistance;
            }
        }

        return slotIndex >= 0;
    }

    // Puts a backup piece on a holder in place of whatever is there, hopping
    // it over from where it is; home is the holder in its own case it goes
    // back to later. A null piece brings the deck's own piece back instead.
    // Whatever was there gets out of the way: a backup piece hops back home,
    // the deck's own piece flies up out of sight. Returns the backup piece
    // that was there (and its home), or nulls if it was the deck's own - so
    // putting those back in undoes this.
    public (Transform piece, PawnHolder home) PutInSlot(int slotIndex, Transform piece, PawnHolder home)
    {
        if (slotIndex < 0 || slotIndex >= slots.Count)
        {
            return (null, null);
        }

        Slot slot = slots[slotIndex];
        (Transform piece, PawnHolder home) previous = (slot.swappedIn, slot.swappedInHome);

        if (slot.swappedIn != null)
        {
            SendHome(slot.swappedIn, slot.swappedInHome);
        }
        else if (piece != null)
        {
            SetBouncing(slot.blank.transform, false);
            FlyAway(slot.blank, false);
        }

        slot.swappedIn = piece;
        slot.swappedInHome = piece != null ? home : null;

        if (piece != null)
        {
            Hop(piece, slot.holder);
        }
        else
        {
            // Back down from out of sight - or from wherever it's got to, if
            // it hadn't finished leaving.
            if (!slot.blank.activeSelf)
            {
                slot.blank.SetActive(true);
                slot.blank.transform.position = slot.blankLanding + Vector3.up * flyHeight;
            }

            PieceMotion.Of(slot.blank.transform).MoveTo(slot.blankLanding, dropDuration, PieceMotion.Ease.SlowDown);
        }

        return previous;
    }

    // The deck as it stands, swaps included: the deck's list, with each
    // backup piece standing in for one of its pieces in that one's place.
    public List<GameObject> ListChosenPieces()
    {
        if (!HasDecks)
        {
            return new List<GameObject>();
        }

        List<GameObject> pieces = SelectedDeck.ListPieces();

        for (int i = 0; i < slots.Count && i < pieces.Count; i++)
        {
            if (slots[i].swappedIn != null)
            {
                pieces[i] = slots[i].swappedIn.gameObject;
            }
        }

        return pieces;
    }

    private void SendHome(Transform piece, PawnHolder home)
    {
        if (piece == null)
        {
            return;
        }

        SetBouncing(piece, false);

        if (home != null)
        {
            Hop(piece, home);
        }
    }

    // Up and over onto a holder, landing centred on it.
    private void Hop(Transform piece, PawnHolder holder)
    {
        Vector3 landing = PiecePivotUtility.TryGetBaseOffset(piece, out Vector3 baseOffset)
            ? holder.StandingPoint + baseOffset
            : holder.StandingPoint;

        PieceMotion.Of(piece).MoveTo(landing, hopDuration, PieceMotion.Ease.Smooth, hopHeight);
    }

    // A copy of a prefab's meshes and materials, with none of what makes it a
    // piece: instantiating the prefab itself would add it to the game's piece
    // lists.
    public static GameObject BuildDisplayPiece(GameObject prefab)
    {
        GameObject display = new GameObject($"{prefab.name} (Display)");
        display.transform.SetPositionAndRotation(prefab.transform.position, prefab.transform.rotation);

        // Inactive ones included, since RunDeck's copies of backup pieces are
        // switched off as a whole.
        foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null || !filter.TryGetComponent(out MeshRenderer source) || !source.enabled ||
                !IsShownWithin(filter.transform, prefab.transform))
            {
                continue;
            }

            GameObject part = new GameObject(filter.name);
            part.transform.SetPositionAndRotation(filter.transform.position, filter.transform.rotation);
            part.transform.localScale = filter.transform.lossyScale;
            part.transform.SetParent(display.transform, true);

            part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;

            MeshRenderer partRenderer = part.AddComponent<MeshRenderer>();
            partRenderer.sharedMaterials = source.sharedMaterials;
            partRenderer.shadowCastingMode = ShadowCastingMode.On;
        }

        return display;
    }

    // Whether nothing between a part and its piece is switched off. The piece
    // itself may be.
    private static bool IsShownWithin(Transform part, Transform root)
    {
        for (Transform current = part; current != null && current != root; current = current.parent)
        {
            if (!current.gameObject.activeSelf)
            {
                return false;
            }
        }

        return true;
    }

    // Not parented to the case, whose scale would stretch the letters.
    private TextMeshPro CreateText(string objectName, float size)
    {
        TextMeshPro text = new GameObject(objectName).AddComponent<TextMeshPro>();

        if (font != null)
        {
            text.font = font;
        }

        text.fontSize = size;
        text.fontStyle = FontStyles.Bold;
        text.color = textColor;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.rectTransform.sizeDelta = new Vector2(30f, 4f);
        return text;
    }
}
