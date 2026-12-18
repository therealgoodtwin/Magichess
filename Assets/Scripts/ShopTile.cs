using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Put on the tile in front of a Shop Plate. While the King stands on it:
/// - if he can afford what's on the plate, the price turns green and hops;
///   if he can't, it turns red and shakes once.
/// - clicking the item, the plate or the price (when it can be afforded)
///   shows a green arrow to the top-most free holder of the player's Pawn
///   Case, with a ghost of the piece there. Pointing at another free holder
///   moves them; clicking a holder buys it: the currency is spent, the item
///   leaves the plate, and the piece joins the Pawn Case and the run's deck.
///   Escape cancels, as does the King leaving.
///
/// Only pieces can be bought so far - a plate showing something else (a
/// spell) just can't be bought.
///
/// The scene's Pawn Case doesn't hold the run's deck by itself, so one Shop
/// Tile in the scene (the first) brings it in as the scene starts, the way
/// the Healing Shrine does.
/// </summary>
// Before the Piece Selection Manager, so a click used here isn't also read
// as a move.
[DefaultExecutionOrder(-100)]
public class ShopTile : MonoBehaviour
{
    [Tooltip("The plate this tile is in front of. Left empty, the nearest plate is used.")]
    [SerializeField] private ShopPlate plate;

    [Tooltip("Brings the run's deck into the Pawn Case as the scene starts, and removes any pieces placed in the scene. Does nothing if the run has no deck (e.g. playing this scene directly).")]
    [SerializeField] private bool bringRunDeck = true;

    [Header("Placing A Purchase")]
    [Tooltip("How see-through the ghost of the piece is.")]
    [SerializeField, Range(0.05f, 1f)] private float ghostAlpha = 0.5f;

    [SerializeField] private Color arrowColor = new Color(0.25f, 0.9f, 0.3f, 1f);

    [Tooltip("How wide the arrow's flat line is, in world units.")]
    [SerializeField, Min(0.01f)] private float arrowWidth = 0.22f;

    [Tooltip("How thick the arrow is, from its top face to its underside.")]
    [SerializeField, Min(0.005f)] private float arrowDepth = 0.04f;

    [Tooltip("How wide the arrow-head is across its base.")]
    [SerializeField, Min(0.02f)] private float arrowHeadWidth = 0.6f;

    [Tooltip("How long the arrow-head is, from its base to its point.")]
    [SerializeField, Min(0.05f)] private float arrowHeadLength = 0.55f;

    [Tooltip("How much the arrow arcs, as a fraction of how far it travels.")]
    [SerializeField, Min(0f)] private float arrowArc = 0.35f;

    [Tooltip("Seconds the bought piece takes to float along the arrow to its holder.")]
    [SerializeField, Min(0.05f)] private float flightTime = 0.9f;

    // True while any Shop Tile is showing where a purchase will go.
    public static bool IsPlacing { get; private set; }

    // A click a Shop Tile has used this frame.
    public static bool ConsumedClickThisFrame => consumedFrame == Time.frameCount;

    private static int consumedFrame = -1;

    // Holders a bought piece is still on its way to.
    private static readonly HashSet<PawnHolder> reservedHolders = new();

    private Tile tile;
    private bool kingIsHere;
    private bool isPlacing;
    private bool isBuying;
    private PawnHolder target;
    private SpellPlacement spellPlacement;
    private GameObject ghost;
    private ShopArrow arrow;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsPlacing = false;
        consumedFrame = -1;
        reservedHolders.Clear();
    }

    // The tile this is on, or stands over, found once tiles exist.
    private Tile Tile
    {
        get
        {
            if (tile == null && !TryGetComponent(out tile))
            {
                tile = TileGrid.FindNearest(transform.position);
            }

            return tile;
        }
    }

    private void Awake()
    {
        if (bringRunDeck && IsFirstShopTile())
        {
            BringRunDeck();
        }
    }

    private void OnEnable()
    {
        PlayerController.KingMoved += HandleKingMoved;
    }

    private void OnDisable()
    {
        PlayerController.KingMoved -= HandleKingMoved;

        if (isPlacing)
        {
            EndPlacing();
        }
    }

    private ShopPlate ResolvePlate()
    {
        if (plate != null)
        {
            return plate;
        }

        float nearest = float.MaxValue;

        foreach (ShopPlate candidate in FindObjectsByType<ShopPlate>(FindObjectsSortMode.None))
        {
            Vector3 offset = candidate.transform.position - transform.position;
            offset.y = 0f;

            if (offset.sqrMagnitude < nearest)
            {
                nearest = offset.sqrMagnitude;
                plate = candidate;
            }
        }

        return plate;
    }

    // ---- The King on the tile ----

    private void HandleKingMoved()
    {
        PlayerController king = FindFirstObjectByType<PlayerController>();
        bool onTile = king != null && king.CurrentTile != null && king.CurrentTile == Tile;

        if (onTile && !kingIsHere)
        {
            StepOn();
        }
        else if (!onTile && kingIsHere)
        {
            StepOff();
        }
    }

    private void StepOn()
    {
        kingIsHere = true;
        ShopPlate shopPlate = ResolvePlate();

        if (shopPlate == null || !shopPlate.HasItem)
        {
            return;
        }

        if (GreenCurrency.Total >= shopPlate.CurrentCost)
        {
            shopPlate.ShowAffordable();
        }
        else
        {
            shopPlate.ShowUnaffordable();
        }
    }

    private void StepOff()
    {
        kingIsHere = false;

        if (isPlacing)
        {
            EndPlacing();
        }

        if (spellPlacement != null)
        {
            spellPlacement.Cancel();
        }

        if (plate != null && plate.HasItem)
        {
            plate.ResetPrice();
        }
    }

    // ---- Buying ----

    private void Update()
    {
        if (!kingIsHere || isBuying || DebugConsole.IsOpen || SpellPlacement.IsActive)
        {
            return;
        }

        ShopPlate shopPlate = ResolvePlate();

        if (shopPlate == null || !shopPlate.HasItem)
        {
            if (isPlacing)
            {
                EndPlacing();
            }

            return;
        }

        PlayerController king = FindFirstObjectByType<PlayerController>();

        if (king != null && king.IsMoving)
        {
            return;
        }

        Mouse mouse = Mouse.current;
        Camera cam = Camera.main;

        if (mouse == null || cam == null || ScreenWipe.IsBusy)
        {
            return;
        }

        if (isPlacing)
        {
            UpdatePlacing(mouse, cam);
            return;
        }

        if (!mouse.leftButton.wasPressedThisFrame)
        {
            return;
        }

        Vector2 pointer = mouse.position.ReadValue();

        if (SettingsWindowController.IsPointerOverUI(pointer) || !shopPlate.IsHitBy(cam.ScreenPointToRay(pointer)))
        {
            return;
        }

        consumedFrame = Time.frameCount;
        TryBeginPlacing(shopPlate);
    }

    private void LateUpdate()
    {
        if (!isPlacing || target == null || plate == null || !plate.HasItem)
        {
            return;
        }

        // The item floats, so the arrow follows it.
        arrow.SetEndpoints(plate.ItemCenter, target.StandingPoint, arrowArc);
    }

    private void TryBeginPlacing(ShopPlate shopPlate)
    {
        if (shopPlate.Current.spell != null)
        {
            TryBeginSpellPlacing(shopPlate);
            return;
        }

        if (!shopPlate.Current.prefab.TryGetComponent(out IDeployablePiece _))
        {
            Debug.LogWarning($"ShopTile: '{shopPlate.Current.prefab.name}' isn't a piece, so it can't be bought yet - only pawns, rooks, knights and bishops can.", this);
            return;
        }

        if (GreenCurrency.Total < shopPlate.CurrentCost)
        {
            shopPlate.ShowUnaffordable();
            return;
        }

        PawnHolder holder = FindTopMostFreeHolder();

        if (holder == null)
        {
            Debug.LogWarning("ShopTile: the Pawn Case has no free holder for this piece.", this);
            shopPlate.ShowUnaffordable();
            return;
        }

        isPlacing = true;
        IsPlacing = true;
        ghost = shopPlate.CreateGhost(ghostAlpha);
        arrow = ShopArrow.Create(arrowColor, arrowWidth, arrowDepth, arrowHeadWidth, arrowHeadLength, plate.gameObject.layer);
        SetTarget(holder);
    }

    private void UpdatePlacing(Mouse mouse, Camera cam)
    {
        Keyboard keyboard = Keyboard.current;

        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            EndPlacing();
            return;
        }

        Vector2 pointer = mouse.position.ReadValue();
        PawnHolder hovered = SettingsWindowController.IsPointerOverUI(pointer)
            ? null
            : FindHolderUnder(cam.ScreenPointToRay(pointer));

        if (hovered != null && hovered != target)
        {
            SetTarget(hovered);
        }

        if (!mouse.leftButton.wasPressedThisFrame)
        {
            return;
        }

        consumedFrame = Time.frameCount;

        if (hovered != null)
        {
            StartCoroutine(Buy(plate, hovered));
        }
    }

    // The arrow and the ghost go to this holder.
    private void SetTarget(PawnHolder holder)
    {
        target = holder;

        if (ghost != null)
        {
            PiecePivotUtility.StandOn(ghost.transform, holder.StandingPoint);
        }
    }

    private IEnumerator Buy(ShopPlate shopPlate, PawnHolder holder)
    {
        if (!holder.IsFree)
        {
            yield break;
        }

        isBuying = true;
        GameObject prefab = shopPlate.Current.prefab;
        Vector3 from = shopPlate.ItemCenter;
        float shownScale = shopPlate.Current.scale;

        if (!GreenCurrency.TrySpend(shopPlate.CurrentCost))
        {
            EndPlacing();
            shopPlate.ShowUnaffordable();
            isBuying = false;
            yield break;
        }

        // The text and all leave with the item.
        shopPlate.Clear();
        EndPlacing();
        int deckIndex = RunDeck.Add(prefab);

        // Nobody else can be sent to this holder while the piece is on its way.
        reservedHolders.Add(holder);

        try
        {
            GameObject piece = Instantiate(prefab);
            piece.name = prefab.name;
            SceneManager.MoveGameObjectToScene(piece, gameObject.scene);
            piece.SetActive(true);

            // So a spell can be given to it, here or in the Overworld.
            if (piece.TryGetComponent(out Health boughtHealth))
            {
                boughtHealth.DeckIndex = deckIndex;
            }

            yield return FlyTo(piece, from, shownScale, holder);

            // A new piece works out which board tile it's on in its Start,
            // so it's seated in the holder after that, not before.
            yield return null;

            if (piece != null && piece.TryGetComponent(out IDeployablePiece deployable))
            {
                holder.Seat(deployable);
            }
        }
        finally
        {
            reservedHolders.Remove(holder);
            isBuying = false;
        }
    }

    // Floats the piece from where the item was to the holder, along the
    // arrow's arc: its middle leaves the item's middle, and it lands with its
    // base on the holder, shrinking or growing from the size it was shown at.
    private IEnumerator FlyTo(GameObject piece, Vector3 from, float shownScale, PawnHolder holder)
    {
        Vector3 to = holder.StandingPoint;
        Vector3 baseScale = piece.transform.localScale;

        bool hasBounds = PiecePivotUtility.TryGetModelBounds(piece.transform, out Bounds bounds);
        PiecePivotUtility.TryGetBaseOffset(piece.transform, out Vector3 baseOffset);
        Vector3 centerOffset = hasBounds ? piece.transform.position - bounds.center : baseOffset;

        for (float elapsed = 0f; elapsed < flightTime; elapsed += Time.deltaTime)
        {
            if (piece == null)
            {
                yield break;
            }

            float progress = Mathf.SmoothStep(0f, 1f, elapsed / flightTime);
            float scale = Mathf.Lerp(shownScale, 1f, progress);

            piece.transform.localScale = baseScale * scale;
            piece.transform.position = ShopArrow.PointOnArc(from, to, arrowArc, progress)
                + Vector3.Lerp(centerOffset, baseOffset, progress) * scale;

            yield return null;
        }

        if (piece != null)
        {
            piece.transform.localScale = baseScale;
            PiecePivotUtility.StandOn(piece.transform, to);
        }
    }

    private void EndPlacing()
    {
        if (ghost != null)
        {
            Destroy(ghost);
        }

        if (arrow != null)
        {
            Destroy(arrow.gameObject);
        }

        ghost = null;
        arrow = null;
        target = null;
        isPlacing = false;
        IsPlacing = false;
    }

    // ---- Spells ----

    // The spell's display prefab is what's shown. Clicking it points an arrow
    // at the top-most free tile of the Spell Inventory; pointing at another
    // tile, or a piece with a free spell slot, moves the arrow; clicking one
    // buys the spell and sends it there.
    private void TryBeginSpellPlacing(ShopPlate shopPlate)
    {
        if (GreenCurrency.Total < shopPlate.CurrentCost)
        {
            shopPlate.ShowUnaffordable();
            return;
        }

        SpellInventoryCase inventory = FindFirstObjectByType<SpellInventoryCase>();
        List<SpellPlacement.Option> options = new();

        if (inventory != null)
        {
            options.AddRange(inventory.GetFreeSlotOptions());
        }

        options.AddRange(SpellPlacement.FindPieceOptions());

        if (options.Count == 0)
        {
            Debug.LogWarning("ShopTile: there's no free tile in the Spell Inventory, and no piece with a free spell slot, to put this spell on.", this);
            shopPlate.ShowUnaffordable();
            return;
        }

        Camera cam = SpellPlacement.FindCameraFor(options[0].layer);
        ArrowStyle style = new()
        {
            color = arrowColor,
            width = arrowWidth,
            depth = arrowDepth,
            headWidth = arrowHeadWidth,
            headLength = arrowHeadLength,
            arc = arrowArc
        };

        spellPlacement = SpellPlacement.Begin(style, cam != null ? cam : Camera.main, () => shopPlate.ItemCenter, options,
            shopPlate.CreateGhost(ghostAlpha), option => StartCoroutine(BuySpell(shopPlate, inventory, option)), () => spellPlacement = null);
    }

    private IEnumerator BuySpell(ShopPlate shopPlate, SpellInventoryCase inventory, SpellPlacement.Option option)
    {
        spellPlacement = null;

        // Things may have changed while choosing.
        bool stillFits = option.isSlot
            ? inventory != null && inventory.IsSlotFree(option.slotIndex)
            : RunDeck.FreeSpellSlots(option.deckIndex) > 0;

        if (!shopPlate.HasItem || !stillFits || !GreenCurrency.TrySpend(shopPlate.CurrentCost))
        {
            if (shopPlate.HasItem)
            {
                shopPlate.ShowUnaffordable();
            }

            yield break;
        }

        // Taken before the plate is cleared.
        GameObject displayPrefab = shopPlate.Current.prefab;
        Spell spell = shopPlate.Current.spell;
        float scale = shopPlate.Current.scale;
        Vector3 from = shopPlate.ItemCenter;
        int layer = shopPlate.gameObject.layer;

        // The text and all leave with the item.
        shopPlate.Clear();

        if (option.isSlot)
        {
            inventory.Receive(displayPrefab, spell, scale, option.slotIndex, from, arrowArc, flightTime);
            yield break;
        }

        RunDeck.AddSpell(option.deckIndex, spell);

        // It flies to the piece and is gone: the piece has the spell now.
        SpellDisplay flying = SpellDisplay.CreateCentered(displayPrefab, from, scale, layer, 40f);
        flying.Fly(from, option.point, arrowArc, flightTime, scale, 0f, () => Destroy(flying.gameObject));
    }

    // ---- The Pawn Case ----

    private static IEnumerable<PawnHolder> FreePlayerHolders()
    {
        foreach (PawnHolder holder in PawnHolder.All)
        {
            if (holder != null && !holder.IsDuplicate && holder.Side == PawnCase.Side.Player && holder.IsFree && !reservedHolders.Contains(holder) &&
                holder.GetComponentInParent<SpellInventoryCase>() == null)
            {
                yield return holder;
            }
        }
    }

    // The free holder highest up the screen.
    private static PawnHolder FindTopMostFreeHolder()
    {
        Camera cam = Camera.main;
        PawnHolder best = null;
        float bestHeight = float.MinValue;

        foreach (PawnHolder holder in FreePlayerHolders())
        {
            float height = cam != null ? cam.WorldToScreenPoint(holder.StandingPoint).y : holder.StandingPoint.z;

            if (height > bestHeight)
            {
                bestHeight = height;
                best = holder;
            }
        }

        return best;
    }

    private static PawnHolder FindHolderUnder(Ray ray)
    {
        PawnHolder nearest = null;
        float nearestDistance = float.MaxValue;

        foreach (PawnHolder holder in FreePlayerHolders())
        {
            if (holder.IsHitBy(ray, out float distance) && distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = holder;
            }
        }

        return nearest;
    }

    // ---- The run's deck ----

    private bool IsFirstShopTile()
    {
        int lowest = GetInstanceID();

        foreach (ShopTile other in FindObjectsByType<ShopTile>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (other.gameObject.scene == gameObject.scene && other.bringRunDeck && other.GetInstanceID() < lowest)
            {
                return false;
            }
        }

        return true;
    }

    // The deck's pieces are made in the player's Pawn Case, which takes them
    // in as the scene starts. Pieces that have used up their lives aren't
    // brought, and don't take a holder. The ones placed in the scene are
    // removed first.
    private void BringRunDeck()
    {
        if (RunDeck.Pieces.Count == 0)
        {
            return;
        }

        RemovePlacedPieces<WhitePawnController>();
        RemovePlacedPieces<RookController>();
        RemovePlacedPieces<KnightController>();
        RemovePlacedPieces<BishopController>();

        List<PawnHolder> holders = new();

        foreach (PawnHolder holder in FindObjectsByType<PawnHolder>(FindObjectsSortMode.None))
        {
            if (!holder.IsDuplicate && holder.Side == PawnCase.Side.Player && holder.GetComponentInParent<SpellInventoryCase>() == null)
            {
                holders.Add(holder);
            }
        }

        holders.Sort(PawnHolder.CompareOrder);

        int nextHolder = 0;

        for (int i = 0; i < RunDeck.Pieces.Count; i++)
        {
            GameObject source = RunDeck.Pieces[i];

            if (source == null || !RunDeck.IsAlive(i))
            {
                continue;
            }

            if (nextHolder >= holders.Count)
            {
                Debug.LogWarning($"ShopTile: the deck has more pieces than the player's case has holders ({holders.Count}) - the extra ones are left out.", this);
                break;
            }

            GameObject piece = Instantiate(source);
            piece.name = source.name;
            SceneManager.MoveGameObjectToScene(piece, gameObject.scene);
            PiecePivotUtility.StandOn(piece.transform, holders[nextHolder++].StandingPoint);

            if (piece.TryGetComponent(out Health deckHealth))
            {
                deckHealth.DeckIndex = i;
            }

            RunDeck.ApplySpells(i, piece);

            // RunDeck's copies of backup pieces are switched off.
            piece.SetActive(true);
        }
    }

    private void RemovePlacedPieces<T>() where T : MonoBehaviour
    {
        foreach (T piece in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            // Not RunDeck's copies, which are kept outside the scene.
            if (piece.gameObject.scene != gameObject.scene)
            {
                continue;
            }

            piece.gameObject.SetActive(false);
            Destroy(piece.gameObject);
        }
    }
}
