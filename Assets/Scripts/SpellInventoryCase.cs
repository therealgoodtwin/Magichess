using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The Spell Inventory: put this on "Inventory (Spells)", whose children
/// named like a holder ("Pawn Holder", "Pawn Holder (1)"...) are its tiles.
/// Each tile holds one spell, shown as its display prefab, turning and
/// bobbing like the item on a Shop Plate. Spells arrive from the tile's top
/// to bottom (see SpellInventory), whether bought at a shop or won.
///
/// Clicking a spell sends an arrow to the top-most piece with a free spell
/// slot; pointing at another such piece moves it, and clicking one sends the
/// spell flying to it and gives it to that piece for the rest of the run.
/// Escape calls it off. It works the same in the Merchant and in the Overworld.
///
/// The tiles don't have to be Pawn Holders - and if they are, the Pawn Case
/// logic leaves them alone.
/// </summary>
// Before the Piece Selection Manager, so a click used here isn't also read as
// a move.
[DefaultExecutionOrder(-100)]
public class SpellInventoryCase : MonoBehaviour
{
    [Tooltip("The tiles, if they're not simply the children named like a holder. Left empty, those children are used.")]
    [SerializeField] private Transform[] slots = new Transform[0];

    [Header("Spells On The Tiles")]
    [Tooltip("Gap between the top of a tile and the bottom of its spell, at the lowest point of its float.")]
    [SerializeField] private float itemGap = 0.5f;

    [Tooltip("Degrees turned per second around the Y axis.")]
    [SerializeField] private float spinSpeed = 40f;

    [Tooltip("How far above and below its resting height a spell floats, in world units.")]
    [SerializeField, Min(0f)] private float floatHeight = 0.15f;

    [Tooltip("Seconds for one full float, up and back down again.")]
    [SerializeField, Min(0.01f)] private float floatDuration = 4f;

    [Header("Giving A Spell")]
    [SerializeField] private ArrowStyle arrow = new();

    [Tooltip("Seconds a spell takes to fly to its piece.")]
    [SerializeField, Min(0.05f)] private float flightTime = 0.9f;

    private readonly List<Transform> tiles = new();
    private readonly Dictionary<SpellInventory.Entry, SpellDisplay> displays = new();
    private Camera viewCamera;
    private Vector3? arrivingFrom;
    private float arrivingArc;
    private float arrivingTime;

    public int SlotCount => tiles.Count;

    // For RewardPresenter.
    // Where the base of a tile's spell rests.
    public Vector3 RestingPoint(int slot) =>
        TopOf(tiles[slot]) + Vector3.up * ((itemGap + floatHeight) * SizeMultiplier);

    // For a case with bigger tiles than usual (one made in a battle): scales
    // its spells and their float to match.
    public float SizeMultiplier { get; set; } = 1f;
    public Camera ViewCamera => viewCamera;
    public ArrowStyle Arrow => arrow;
    public int Layer => tiles.Count > 0 ? tiles[0].gameObject.layer : gameObject.layer;
    public Vector3 FirstTilePosition => tiles.Count > 0 ? TopOf(tiles[0]) : transform.position;

    // Every tile with a spell on it, to choose one to replace.
    public List<SpellPlacement.Option> GetFilledSlotOptions()
    {
        List<SpellPlacement.Option> options = new();

        foreach (KeyValuePair<SpellInventory.Entry, SpellDisplay> pair in displays)
        {
            Transform tile = tiles[pair.Key.slot];
            SpellDisplay display = pair.Value;

            options.Add(new SpellPlacement.Option
            {
                isSlot = true,
                slotIndex = pair.Key.slot,
                point = display.Center,
                layer = tile.gameObject.layer,
                hit = ray => display.IsHitBy(ray, out float distance) ? distance : BoundsHit(tile, ray)
            });
        }

        return options;
    }

    // Throws away whatever spell is on a tile.
    public void Discard(int slot)
    {
        foreach (SpellInventory.Entry entry in SpellInventory.Entries)
        {
            if (entry.slot == slot)
            {
                SpellInventory.Remove(entry);
                return;
            }
        }
    }

    private void Awake()
    {
        if (slots != null && slots.Length > 0)
        {
            foreach (Transform slot in slots)
            {
                if (slot != null)
                {
                    tiles.Add(slot);
                }
            }
        }
        else
        {
            foreach (Transform child in transform)
            {
                string lower = child.name.ToLowerInvariant();

                if ((lower.Contains("holder") || lower.Contains("slot")) && ShopPlate.TryGetBounds(child.gameObject, out _))
                {
                    tiles.Add(child);
                }
            }
        }

        if (tiles.Count == 0)
        {
            Debug.LogWarning($"SpellInventoryCase: '{name}' has no tiles - name its children like a holder, or list them in Slots.", this);
        }
    }

    private void Start()
    {
        if (tiles.Count == 0)
        {
            return;
        }

        viewCamera = SpellPlacement.FindCameraFor(tiles[0].gameObject.layer);
        SortTiles();
        SpellInventory.Changed += Refresh;
        Refresh();
    }

    private void OnDestroy()
    {
        SpellInventory.Changed -= Refresh;
    }

    // Top to bottom as seen on screen, or left to right for a row.
    private void SortTiles()
    {
        if (viewCamera == null)
        {
            return;
        }

        Dictionary<Transform, Vector2> screen = new();
        Vector2 min = Vector2.positiveInfinity;
        Vector2 max = Vector2.negativeInfinity;

        foreach (Transform tile in tiles)
        {
            Vector2 position = viewCamera.WorldToScreenPoint(TopOf(tile));
            screen[tile] = position;
            min = Vector2.Min(min, position);
            max = Vector2.Max(max, position);
        }

        bool column = max.y - min.y >= max.x - min.x;

        tiles.Sort((a, b) =>
        {
            Vector2 positionA = screen[a];
            Vector2 positionB = screen[b];
            return column
                ? (Mathf.Abs(positionA.y - positionB.y) > 1f ? positionB.y.CompareTo(positionA.y) : positionA.x.CompareTo(positionB.x))
                : (Mathf.Abs(positionA.x - positionB.x) > 1f ? positionA.x.CompareTo(positionB.x) : positionB.y.CompareTo(positionA.y));
        });
    }

    // ---- The spells on the tiles ----

    // Gives every spell a tile, and every tile its spell.
    private void Refresh()
    {
        AssignTiles();

        // Spells that have gone.
        foreach (SpellInventory.Entry entry in new List<SpellInventory.Entry>(displays.Keys))
        {
            if (entry.slot < 0 || !SpellInventory.Entries.Contains(entry))
            {
                Destroy(displays[entry].gameObject);
                displays.Remove(entry);
            }
        }

        foreach (SpellInventory.Entry entry in SpellInventory.Entries)
        {
            if (entry.slot >= 0 && !displays.ContainsKey(entry))
            {
                Spawn(entry);
            }
        }
    }

    // The ones with no tile (or whose tile this case hasn't got) take the
    // first free ones, top to bottom.
    private void AssignTiles()
    {
        HashSet<int> used = new();

        foreach (SpellInventory.Entry entry in SpellInventory.Entries)
        {
            if (entry.slot >= tiles.Count || (entry.slot >= 0 && !used.Add(entry.slot)))
            {
                entry.slot = -1;
            }
        }

        int next = 0;

        foreach (SpellInventory.Entry entry in SpellInventory.Entries)
        {
            if (entry.slot >= 0)
            {
                continue;
            }

            while (next < tiles.Count && used.Contains(next))
            {
                next++;
            }

            if (next >= tiles.Count)
            {
                break;
            }

            entry.slot = next;
            used.Add(next);
        }
    }

    private void Spawn(SpellInventory.Entry entry)
    {
        Transform tile = tiles[entry.slot];
        Vector3 anchor = TopOf(tile) + Vector3.up * ((itemGap + floatHeight) * SizeMultiplier);
        float scale = entry.scale * SizeMultiplier;

        SpellDisplay display = SpellDisplay.Create(entry.display, anchor, scale, tile.gameObject.layer, spinSpeed, floatHeight * SizeMultiplier, floatDuration);
        displays[entry] = display;

        // One that's just been bought flies in from the plate.
        if (arrivingFrom.HasValue)
        {
            display.Fly(arrivingFrom.Value, display.Center, arrivingArc, arrivingTime, scale, scale, null);
            arrivingFrom = null;
        }
    }

    // ---- For a shop ----

    // Whether a tile has no spell on it.
    public bool IsSlotFree(int slot)
    {
        if (slot < 0 || slot >= tiles.Count)
        {
            return false;
        }

        foreach (SpellInventory.Entry entry in SpellInventory.Entries)
        {
            if (entry.slot == slot)
            {
                return false;
            }
        }

        return true;
    }

    // Every free tile, as something SpellPlacement can point at - with the
    // ghost standing where the spell will float.
    public List<SpellPlacement.Option> GetFreeSlotOptions()
    {
        List<SpellPlacement.Option> options = new();

        for (int slot = 0; slot < tiles.Count; slot++)
        {
            if (!IsSlotFree(slot))
            {
                continue;
            }

            Transform tile = tiles[slot];
            Vector3 top = TopOf(tile);

            options.Add(new SpellPlacement.Option
            {
                isSlot = true,
                slotIndex = slot,
                point = top,
                ghostBase = top + Vector3.up * ((itemGap + floatHeight) * SizeMultiplier),
                layer = tile.gameObject.layer,
                hit = ray => BoundsHit(tile, ray)
            });
        }

        return options;
    }

    // A bought spell, put on a tile, flying in from where it was on the plate.
    public void Receive(GameObject display, Spell spell, float scale, int slot, Vector3 fromCenter, float arc, float time)
    {
        arrivingFrom = fromCenter;
        arrivingArc = arc;
        arrivingTime = time;
        SpellInventory.Add(display, spell, scale, slot);
        arrivingFrom = null;
    }

    // ---- Clicking a spell ----

    private void Update()
    {
        if (viewCamera == null || RewardPresenter.IsActive || SpellPlacement.IsActive || ShopTile.IsPlacing || ScreenWipe.IsBusy ||
            SettingsWindowController.IsOpen || DebugConsole.IsOpen)
        {
            return;
        }

        Mouse mouse = Mouse.current;

        if (mouse == null || !mouse.leftButton.wasPressedThisFrame)
        {
            return;
        }

        Ray ray = viewCamera.ScreenPointToRay(mouse.position.ReadValue());
        SpellInventory.Entry clicked = FindClicked(ray);

        if (clicked == null)
        {
            return;
        }

        SpellPlacement.ConsumeClick();
        BeginGiving(clicked);
    }

    private SpellInventory.Entry FindClicked(Ray ray)
    {
        SpellInventory.Entry nearest = null;
        float nearestDistance = float.MaxValue;

        foreach (KeyValuePair<SpellInventory.Entry, SpellDisplay> pair in displays)
        {
            float distance = -1f;
            bool hit = pair.Value.IsHitBy(ray, out distance);

            // The tile it's on counts as well as the spell.
            if (!hit)
            {
                distance = BoundsHit(tiles[pair.Key.slot], ray);
                hit = distance >= 0f;
            }

            if (hit && distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = pair.Key;
            }
        }

        return nearest;
    }

    private void BeginGiving(SpellInventory.Entry entry)
    {
        List<SpellPlacement.Option> options = SpellPlacement.FindPieceOptions();

        if (options.Count == 0)
        {
            Debug.Log("SpellInventoryCase: no piece has a free spell slot to take this spell.", this);
            return;
        }

        SpellDisplay display = displays[entry];
        Camera cam = SpellPlacement.FindCameraFor(options[0].layer);

        SpellPlacement.Begin(arrow, cam != null ? cam : viewCamera, () => display != null ? display.Center : transform.position,
            options, null, option => Give(entry, option), null);
    }

    private void Give(SpellInventory.Entry entry, SpellPlacement.Option option)
    {
        if (!RunDeck.AddSpell(option.deckIndex, entry.spell))
        {
            Debug.LogWarning("SpellInventoryCase: that piece has no free spell slot any more.", this);
            return;
        }

        displays.TryGetValue(entry, out SpellDisplay display);

        // Out of the dictionary first, so the display isn't cleared away
        // before it's flown off.
        displays.Remove(entry);
        SpellInventory.Remove(entry);

        if (display != null)
        {
            display.FlyTo(option.point, arrow.arc, flightTime, 0f, () => Destroy(display.gameObject));
        }
    }

    // ---- Tiles ----

    private static Vector3 TopOf(Transform tile)
    {
        return ShopPlate.TryGetBounds(tile.gameObject, out Bounds bounds)
            ? new Vector3(bounds.center.x, bounds.max.y, bounds.center.z)
            : tile.position;
    }

    private static float BoundsHit(Transform tile, Ray ray)
    {
        if (ShopPlate.TryGetBounds(tile.gameObject, out Bounds bounds))
        {
            return bounds.IntersectRay(ray, out float distance) ? distance : -1f;
        }

        // A tile with only colliders.
        bool found = false;
        float nearest = float.MaxValue;

        foreach (Collider collider in tile.GetComponentsInChildren<Collider>())
        {
            if (collider.Raycast(ray, out RaycastHit info, 1000f) && info.distance < nearest)
            {
                nearest = info.distance;
                found = true;
            }
        }

        return found ? nearest : -1f;
    }
}
