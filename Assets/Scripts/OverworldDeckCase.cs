using System.Collections;
using System.Collections.Generic;
using RayFire;
using UnityEngine;

/// <summary>
/// Shows the run's deck (see RunDeck) in the Overworld's inventory case. Put
/// it on "Overworld Inventory (pawns)", whose children are Pawn Holders: one
/// piece is shown on each, centred on it, upright and turned to face the
/// camera that draws the case.
///
/// The pieces on show are copies of the models only - they aren't real
/// pieces, so nothing can select or move them.
/// </summary>
public class OverworldDeckCase : MonoBehaviour
{
    [Tooltip("The camera that draws the case (UI Camera). Left empty, it's found by the case's layer.")]
    [SerializeField] private Camera uiCamera;

    [Tooltip("How much of a tile the largest piece fills. Every piece is scaled by the same amount, so they keep their sizes compared with each other.")]
    [SerializeField, Range(0.1f, 2f)] private float tileFill = 0.85f;

    [Tooltip("Extra turn on top of facing the camera, in degrees. Y turns a piece on the spot.")]
    [SerializeField] private Vector3 turn;

    [Tooltip("Fill the case from the bottom up instead of from the top down.")]
    [SerializeField] private bool fillFromBottom;

    [Header("Destroyed Pieces")]
    [Tooltip("Seconds after the Overworld appears before a piece that has lost its last life is destroyed.")]
    [SerializeField, Min(0f)] private float destroyDelay = 1f;

    [Tooltip("Seconds after a piece is destroyed before the pieces below it shift up to fill the gap.")]
    [SerializeField, Min(0f)] private float shiftDelay = 0.6f;

    [Tooltip("Seconds the pieces below take to shift up into the gap.")]
    [SerializeField, Min(0.01f)] private float shiftDuration = 0.4f;

    [Tooltip("Upward push given to the fragments of a destroyed piece.")]
    [SerializeField] private float destroyUpwardForce = 3f;

    // The pieces on show, for anything that needs to point at them (see
    // SpellPlacement). Their deck positions go with them.
    private static List<Slot> liveSlots;

    public static IEnumerable<(int deckIndex, Transform display)> ShownPieces
    {
        get
        {
            if (liveSlots == null)
            {
                yield break;
            }

            foreach (Slot slot in liveSlots)
            {
                if (slot.display != null && !slot.doomed)
                {
                    yield return (slot.deckIndex, slot.display.transform);
                }
            }
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        liveSlots = null;
    }

    private void OnDestroy()
    {
        liveSlots = null;
    }

    private void Start()
    {
        List<PawnHolder> holders = new();

        foreach (PawnHolder holder in GetComponentsInChildren<PawnHolder>())
        {
            if (!holder.IsDuplicate && holder.TryGetComponent(out Renderer _))
            {
                holders.Add(holder);
            }
        }

        if (holders.Count == 0)
        {
            Debug.LogWarning($"OverworldDeckCase: '{name}' has no Pawn Holders to show the deck on.", this);
            return;
        }

        Camera cam = uiCamera != null ? uiCamera : FindCameraDrawing(holders[0].gameObject.layer);

        if (cam == null)
        {
            Debug.LogWarning($"OverworldDeckCase: no camera draws '{name}' - set Ui Camera.", this);
            return;
        }

        Show(holders, cam.transform);
    }

    private void Show(List<PawnHolder> holders, Transform view)
    {
        // Top to bottom as seen on screen, then left to right.
        holders.Sort((a, b) =>
        {
            Vector3 positionA = a.transform.position;
            Vector3 positionB = b.transform.position;
            float height = Vector3.Dot(positionB - positionA, view.up);

            return Mathf.Abs(height) > 0.01f
                ? (height > 0f ? 1 : -1)
                : Vector3.Dot(positionA, view.right).CompareTo(Vector3.Dot(positionB, view.right));
        });

        if (fillFromBottom)
        {
            holders.Reverse();
        }

        IReadOnlyList<GameObject> deck = RunDeck.Pieces;

        if (deck.Count > holders.Count)
        {
            Debug.LogWarning($"OverworldDeckCase: the deck has {deck.Count} pieces but '{name}' only has {holders.Count} holders - the extra ones aren't shown.", this);
        }

        // Upright on screen, front towards the camera.
        Quaternion facing = Quaternion.LookRotation(-view.forward, view.up) * Quaternion.Euler(turn);

        List<(Transform piece, Renderer holder)> shown = new();
        List<Slot> slots = new();
        float largest = 0f;

        int nextHolder = 0;

        for (int i = 0; i < deck.Count && nextHolder < holders.Count; i++)
        {
            // Gone for good once its lives are used up - but one that lost
            // its last life in the battle just fought is shown once more, to
            // be destroyed.
            bool doomed = RunDeck.IsPendingRemoval(i);

            if (deck[i] == null || (!RunDeck.IsAlive(i) && !doomed))
            {
                continue;
            }

            GameObject display = DeckCase.BuildDisplayPiece(deck[i]);
            display.transform.rotation = facing;

            if (!PiecePivotUtility.TryGetModelBounds(display.transform, out Bounds bounds))
            {
                Destroy(display);
                continue;
            }

            largest = Mathf.Max(largest, SizeAlong(bounds, view.right), SizeAlong(bounds, view.up));
            Renderer holderRenderer = holders[nextHolder++].GetComponent<Renderer>();
            shown.Add((display.transform, holderRenderer));
            slots.Add(new Slot { display = display, holder = holderRenderer, source = deck[i], doomed = doomed, deckIndex = i });
        }

        // Shown once only.
        RunDeck.ClearPendingRemoval();
        liveSlots = slots;

        if (largest <= 0f)
        {
            return;
        }

        foreach ((Transform piece, Renderer holder) in shown)
        {
            Bounds tile = holder.bounds;
            float tileSize = Mathf.Min(SizeAlong(tile, view.right), SizeAlong(tile, view.up));

            piece.localScale *= tileSize * tileFill / largest;
            SetLayer(piece, holder.gameObject.layer);
            piece.position = PositionOn(piece, holder, view);
        }

        if (slots.Exists(slot => slot.doomed))
        {
            StartCoroutine(PlayDestruction(slots, view));
        }
    }

    private class Slot
    {
        public GameObject display;
        public Renderer holder;
        public GameObject source;
        public bool doomed;
        public int deckIndex;
    }

    // Where a piece stands to be centred on a holder: in front of the tile
    // along the camera's line of sight to it, so it stays centred on screen
    // without sinking into the case.
    private static Vector3 PositionOn(Transform piece, Renderer holder, Transform view)
    {
        Bounds tile = holder.bounds;
        PiecePivotUtility.TryGetModelBounds(piece, out Bounds bounds);

        Vector3 towardsCamera = (view.position - tile.center).normalized;
        float clearance = (SizeAlong(tile, towardsCamera) + SizeAlong(bounds, towardsCamera)) * 0.5f;

        return piece.position + tile.center + towardsCamera * clearance - bounds.center;
    }

    // A second after the Overworld appears, the doomed pieces break apart for
    // good, then the ones below them shift up to close the gaps.
    private IEnumerator PlayDestruction(List<Slot> slots, Transform view)
    {
        // Not while the scene is still being revealed.
        while (ScreenWipe.IsBusy)
        {
            yield return null;
        }

        yield return new WaitForSeconds(destroyDelay);

        foreach (Slot slot in slots)
        {
            if (slot.doomed)
            {
                yield return DestroyPiece(slot.display, slot.source);
            }
        }

        yield return new WaitForSeconds(shiftDelay);

        // Each survivor moves to the holder that's now its place in line.
        List<Renderer> freed = new();

        foreach (Slot slot in slots)
        {
            freed.Add(slot.holder);
        }

        int place = 0;

        foreach (Slot slot in slots)
        {
            if (slot.doomed || slot.display == null)
            {
                continue;
            }

            Renderer target = freed[place++];

            if (target != slot.holder)
            {
                Transform piece = slot.display.transform;
                PieceMotion.Of(piece).MoveTo(PositionOn(piece, target, view), shiftDuration, PieceMotion.Ease.Smooth);
                slot.holder = target;
            }
        }
    }

    private IEnumerator DestroyPiece(GameObject display, GameObject source)
    {
        if (display == null)
        {
            yield break;
        }

        // The real piece, with only its Rayfire part running, takes the
        // display's place. Made under a switched-off parent so none of its
        // scripts wake up before they're turned off.
        GameObject dormant = new GameObject("Dormant");
        dormant.SetActive(false);

        GameObject piece = Instantiate(source, dormant.transform);
        piece.name = source.name + " (Destroyed)";

        foreach (MonoBehaviour behaviour in piece.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour != null && !(behaviour is RayfireRigid))
            {
                behaviour.enabled = false;
            }
        }

        piece.transform.SetParent(null, true);
        piece.transform.SetPositionAndRotation(display.transform.position, display.transform.rotation);
        piece.transform.localScale = source.transform.localScale * display.transform.localScale.x;
        SetLayer(piece.transform, display.layer);
        piece.SetActive(true);
        Destroy(dormant);

        RayfireRigid rigid = piece.GetComponentInChildren<RayfireRigid>();
        Destroy(display);

        // Rayfire sets itself up on its first frame.
        yield return null;

        if (rigid == null)
        {
            Destroy(piece);
            yield break;
        }

        rigid.Demolish();

        if (rigid.HasFragments)
        {
            Vector3 force = Vector3.up * destroyUpwardForce;

            foreach (RayfireRigid fragment in rigid.fragments)
            {
                if (fragment != null && fragment.physics.rb != null)
                {
                    fragment.physics.rb.AddForce(force, ForceMode.Impulse);
                }
            }
        }
    }

    // How long a box is measured in a direction.
    private static float SizeAlong(Bounds bounds, Vector3 direction)
    {
        Vector3 size = bounds.size;
        return Mathf.Abs(direction.x) * size.x + Mathf.Abs(direction.y) * size.y + Mathf.Abs(direction.z) * size.z;
    }

    // A camera that draws only some layers, this one among them, ahead of one
    // that draws everything.
    private static Camera FindCameraDrawing(int layer)
    {
        Camera found = null;

        foreach (Camera cam in Camera.allCameras)
        {
            if ((cam.cullingMask & (1 << layer)) == 0)
            {
                continue;
            }

            if (cam != Camera.main)
            {
                return cam;
            }

            found = cam;
        }

        return found;
    }

    private static void SetLayer(Transform root, int layer)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            child.gameObject.layer = layer;
        }
    }
}
