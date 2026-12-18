using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// One round of choosing where a spell goes: an arrow from the spell to one
/// of the options (a free tile of the Spell Inventory, or a piece with a free
/// spell slot), starting on the top-most. Pointing at another option moves the
/// arrow, and the ghost if there is one; clicking one chooses it; Escape
/// calls it off. Made by ShopTile and SpellInventoryCase - there's nothing to
/// set up.
/// </summary>
// Before the Piece Selection Manager, so a click used here isn't also read as
// a move.
[DefaultExecutionOrder(-100)]
public class SpellPlacement : MonoBehaviour
{
    public class Option
    {
        // A tile of the Spell Inventory (slotIndex), or else a piece of the
        // deck (deckIndex).
        public bool isSlot;
        public int slotIndex;
        public int deckIndex = -1;

        // Where the arrow points.
        public Vector3 point;

        // Where the base of the ghost stands, for an option that shows one.
        public Vector3? ghostBase;

        // How far along a ray the option is hit, or -1 if it isn't.
        public Func<Ray, float> hit;

        public int layer;
    }

    // True while a spell is being placed.
    public static bool IsActive { get; private set; }

    // A click this has used this frame.
    public static bool ConsumedClickThisFrame => consumedFrame == Time.frameCount;

    private static int consumedFrame = -1;

    public static void ConsumeClick()
    {
        consumedFrame = Time.frameCount;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsActive = false;
        consumedFrame = -1;
    }

    private ArrowStyle style;
    private Camera viewCamera;
    private Func<Vector3> origin;
    private List<Option> options;
    private GameObject ghost;
    private Action<Option> onChosen;
    private Action onCancelled;
    private ShopArrow arrow;
    private Option current;

    // Starts choosing. origin is where the arrow comes from, asked every
    // frame since a spell can be floating. Returns null if there's nothing
    // to choose between, or another is already going.
    public static SpellPlacement Begin(ArrowStyle style, Camera camera, Func<Vector3> origin, List<Option> options,
        GameObject ghost, Action<Option> onChosen, Action onCancelled)
    {
        if (IsActive || options == null || options.Count == 0 || camera == null)
        {
            return null;
        }

        SpellPlacement placement = new GameObject("Spell Placement").AddComponent<SpellPlacement>();
        placement.style = style;
        placement.viewCamera = camera;
        placement.origin = origin;
        placement.options = options;
        placement.ghost = ghost;
        placement.onChosen = onChosen;
        placement.onCancelled = onCancelled;
        placement.arrow = style.Create(options[0].layer);
        placement.current = placement.FindDefault();
        placement.ShowCurrent();

        IsActive = true;
        return placement;
    }

    // Calls it off, as Escape does.
    public void Cancel()
    {
        Action cancelled = onCancelled;
        End();
        cancelled?.Invoke();
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;

        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            Cancel();
            return;
        }

        Mouse mouse = Mouse.current;

        if (mouse == null || SettingsWindowController.IsOpen || DebugConsole.IsOpen)
        {
            return;
        }

        Ray ray = viewCamera.ScreenPointToRay(mouse.position.ReadValue());
        Option hovered = FindUnder(ray);

        if (hovered != null && hovered != current)
        {
            current = hovered;
            ShowCurrent();
        }

        if (!mouse.leftButton.wasPressedThisFrame)
        {
            return;
        }

        ConsumeClick();

        if (hovered != null)
        {
            Action<Option> chosen = onChosen;
            End();
            chosen?.Invoke(hovered);
        }
    }

    private void LateUpdate()
    {
        if (arrow != null && current != null)
        {
            // The spell may be floating, so the arrow follows it.
            arrow.SetEndpoints(origin(), current.point, style.arc);
        }
    }

    private void OnDestroy()
    {
        // Gone with the scene: tidy up without telling anyone.
        if (arrow != null)
        {
            Destroy(arrow.gameObject);
        }

        if (ghost != null)
        {
            Destroy(ghost);
        }
    }

    private void End()
    {
        IsActive = false;
        Destroy(gameObject);
    }

    // The option under the cursor, the nearest if several.
    private Option FindUnder(Ray ray)
    {
        Option nearest = null;
        float nearestDistance = float.MaxValue;

        foreach (Option option in options)
        {
            float distance = option.hit(ray);

            if (distance >= 0f && distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = option;
            }
        }

        return nearest;
    }

    // The top-most free tile, or with none of those, the top-most piece.
    private Option FindDefault()
    {
        Option best = null;
        float bestHeight = float.MinValue;
        bool anySlot = options.Exists(option => option.isSlot);

        foreach (Option option in options)
        {
            if (option.isSlot != anySlot)
            {
                continue;
            }

            float height = viewCamera.WorldToScreenPoint(option.point).y;

            if (height > bestHeight)
            {
                bestHeight = height;
                best = option;
            }
        }

        return best;
    }

    private void ShowCurrent()
    {
        if (ghost == null)
        {
            return;
        }

        ghost.SetActive(current.ghostBase.HasValue);

        if (current.ghostBase.HasValue)
        {
            PiecePivotUtility.StandOn(ghost.transform, current.ghostBase.Value);
        }
    }

    // ---- What a spell can go to ----

    // Every piece of the run's deck that could take a spell, as options: the
    // real ones standing in the player's Pawn Cases (a shop), and the models
    // shown in the Overworld's deck case.
    public static List<Option> FindPieceOptions()
    {
        List<Option> options = new();

        foreach (PawnHolder holder in PawnHolder.All)
        {
            if (holder == null || holder.IsDuplicate || holder.Side != PawnCase.Side.Player || holder.IsFree ||
                holder.GetComponentInParent<SpellInventoryCase>() != null)
            {
                continue;
            }

            MonoBehaviour piece = holder.Occupant as MonoBehaviour;

            if (piece == null || !piece.TryGetComponent(out Health health) || RunDeck.FreeSpellSlots(health.DeckIndex) <= 0)
            {
                continue;
            }

            bool hasBounds = PiecePivotUtility.TryGetModelBounds(piece.transform, out Bounds pieceBounds);
            PawnHolder holding = holder;

            options.Add(new Option
            {
                deckIndex = health.DeckIndex,
                point = hasBounds ? pieceBounds.center : holder.StandingPoint + Vector3.up * 0.5f,
                layer = holder.gameObject.layer,
                hit = ray =>
                {
                    if (hasBounds && pieceBounds.IntersectRay(ray, out float distance))
                    {
                        return distance;
                    }

                    return holding.IsHitBy(ray, out distance) ? distance : -1f;
                }
            });
        }

        foreach ((int deckIndex, Transform display) in OverworldDeckCase.ShownPieces)
        {
            if (RunDeck.FreeSpellSlots(deckIndex) <= 0 || !PiecePivotUtility.TryGetModelBounds(display, out Bounds bounds))
            {
                continue;
            }

            Transform shown = display;

            options.Add(new Option
            {
                deckIndex = deckIndex,
                point = bounds.center,
                layer = display.gameObject.layer,
                hit = ray =>
                {
                    // The model moves when the pieces shift up, so it's measured each time.
                    return PiecePivotUtility.TryGetModelBounds(shown, out Bounds live) && live.IntersectRay(ray, out float distance)
                        ? distance
                        : -1f;
                }
            });
        }

        return options;
    }

    // A camera that draws only some layers, this one among them, ahead of one
    // that draws everything.
    public static Camera FindCameraFor(int layer)
    {
        // The main camera whenever it draws the layer - the board scenes.
        Camera main = Camera.main;

        if (main != null && (main.cullingMask & (1 << layer)) != 0)
        {
            return main;
        }

        // Otherwise one that draws it, like the Overworld's UI camera.
        foreach (Camera cam in Camera.allCameras)
        {
            if (cam != main && (cam.cullingMask & (1 << layer)) != 0)
            {
                return cam;
            }
        }

        return main;
    }
}
