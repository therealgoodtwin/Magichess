using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Lets one of the player's pieces cast spells on its turn. Put it on the
/// piece, choose how many spell slots it has, and drag a Spell prefab into
/// each. On the piece's turn, 1, 2 or 3 aims the spell in that slot: its move
/// tiles go out and an arrow appears over everything it can be cast on. Left
/// click one of those to cast, or press the same number again to go back to
/// moving. Needs an Initiative Turn Manager in the scene, since that's what
/// gives each piece its turn.
///
/// A spell with a Roll Required needs dice in the scene (see DiceHand). Aiming
/// it brings them to the middle of their tray; picking a target lets the
/// player roll them. A high enough total casts the spell. A lower one doesn't,
/// and counts as the piece's cast for the turn. Pressing the spell's number
/// again, or passing, calls it off any time before the dice are thrown.
/// </summary>
public class PieceSpellcaster : MonoBehaviour
{
    private const int MaxSlots = 3;

    [Tooltip("How many spells this piece can carry. Slot 1 is cast with the 1 key, slot 2 with 2 and slot 3 with 3.")]
    [SerializeField, Range(1, MaxSlots)] private int spellSlots = 1;

    [Tooltip("The spell in each slot - drag a Spell prefab in. One field per spell slot; a field can be left empty.")]
    [SerializeField] private Spell[] spells = new Spell[1];

    [Tooltip("On: casting uses up the piece's turn. Off: it can cast one spell and still move afterwards.")]
    [SerializeField] private bool castingEndsTurn = true;

    [Header("Target Arrows")]
    [Tooltip("What to show over each target, pointing down. Leave empty for a plain built-in arrow.")]
    [SerializeField] private GameObject arrowPrefab;

    [Tooltip("Colour of the built-in arrow.")]
    [SerializeField] private Color arrowColor = new Color(1f, 0.8f, 0.15f);

    [Tooltip("Gap between the top of a target and the bottom of its arrow.")]
    [SerializeField] private float arrowGap = 0.35f;

    [Tooltip("Size of the arrow: the built-in one's height, or a multiplier on your own prefab's scale.")]
    [SerializeField, Min(0.01f)] private float arrowSize = 0.6f;

    [Tooltip("How fast the arrows turn, in degrees per second.")]
    [SerializeField] private float arrowSpinSpeed = 90f;

    private enum State
    {
        Idle,
        Aiming,
        // A target is picked; waiting on the dice.
        Rolling,
        Casting
    }

    // Whichever caster is aiming or casting - only the piece whose turn it is
    // can be.
    private static PieceSpellcaster active;

    // True while a spell is being aimed, rolled for or is on its way, so board
    // clicks don't also select or move pieces.
    public static bool IsBusy => active != null && active.state != State.Idle;

    // True from the moment a spell can no longer be called off - its dice are
    // thrown, or it's been cast - until it's over.
    public static bool IsCasting => active != null &&
        (active.state == State.Casting || (active.state == State.Rolling && DiceHand.IsRollThrown));

    private ISelectablePiece piece;
    private State state;
    private int aimedSlot;
    private bool hasCastThisTurn;
    private readonly List<SpellPiece> targets = new();
    private readonly List<SpellTargetArrow> arrows = new();

    // How many spells this piece can carry, and how many of those slots have
    // one in them.
    public int SlotCount => spells != null ? spells.Length : 0;

    public int SpellCount
    {
        get
        {
            int count = 0;

            if (spells != null)
            {
                foreach (Spell spell in spells)
                {
                    if (spell != null)
                    {
                        count++;
                    }
                }
            }

            return count;
        }
    }

    // Puts a spell in the first empty slot. False if every slot is taken.
    public bool TryAddSpell(Spell spell)
    {
        if (spell == null || spells == null)
        {
            return false;
        }

        for (int slot = 0; slot < spells.Length; slot++)
        {
            if (spells[slot] == null)
            {
                spells[slot] = spell;
                return true;
            }
        }

        return false;
    }

    // Whether this piece has any spell it could cast right now.
    public bool HasCastableSpell
    {
        get
        {
            if (!enabled || hasCastThisTurn)
            {
                return false;
            }

            for (int slot = 0; slot < spells.Length; slot++)
            {
                if (spells[slot] != null && FindTargets(spells[slot]).Count > 0)
                {
                    return true;
                }
            }

            return false;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        active = null;
    }

    // Keeps one field per spell slot.
    private void OnValidate()
    {
        if (spells == null || spells.Length != spellSlots)
        {
            System.Array.Resize(ref spells, spellSlots);
        }
    }

    private void Awake()
    {
        piece = GetComponent<ISelectablePiece>();

        if (piece == null)
        {
            Debug.LogWarning($"PieceSpellcaster: '{name}' isn't one of the player's pieces, so it can't cast.", this);
            enabled = false;
        }
    }

    private void OnDisable()
    {
        if (state == State.Aiming || state == State.Rolling)
        {
            StopAiming();
        }
    }

    private void Update()
    {
        bool isMyTurn = InitiativeTurnManager.ActivePlayerPiece == piece &&
            InitiativeTurnManager.IsInPlay((MonoBehaviour)piece);

        if (!isMyTurn)
        {
            // Passed, or gone, partway through aiming or before the roll.
            if (state == State.Aiming || state == State.Rolling)
            {
                StopAiming();
            }

            hasCastThisTurn = false;
            return;
        }

        if (IsCasting || state == State.Casting || !CanTakeInput())
        {
            return;
        }

        int slot = GetPressedSlot();

        if (slot >= 0)
        {
            ToggleAim(slot);
            return;
        }

        if (state == State.Aiming)
        {
            HandleClick();
        }
    }

    private bool CanTakeInput()
    {
        return !piece.IsMoving && !piece.HasBeenActivated &&
            !BattleSetup.IsActive && !TurnManager.IsEnemyTurn && !ScreenWipe.IsBusy && !NormalWinCondition.IsWon &&
            !PawnSummonController.IsPlacing && !ArsenalTeleporter.IsTeleporting &&
            !SettingsWindowController.IsOpen;
    }

    // The slot whose number key was just pressed, counting from 0, or -1.
    private int GetPressedSlot()
    {
        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
        {
            return -1;
        }

        for (int slot = 0; slot < spells.Length; slot++)
        {
            if (keyboard[Key.Digit1 + slot].wasPressedThisFrame ||
                keyboard[Key.Numpad1 + slot].wasPressedThisFrame)
            {
                return slot;
            }
        }

        return -1;
    }

    // The aimed spell's own key puts it away; another slot's key switches
    // straight to that spell.
    private void ToggleAim(int slot)
    {
        if (state != State.Idle && slot == aimedSlot)
        {
            ReturnToMoving();
            return;
        }

        Spell spell = spells[slot];

        if (spell == null || hasCastThisTurn)
        {
            return;
        }

        List<SpellPiece> found = FindTargets(spell);

        if (found.Count == 0)
        {
            Debug.Log($"PieceSpellcaster: there's nothing '{spell.SpellName}' can be cast on right now.", this);
            return;
        }

        if (spell.RollRequired > 0)
        {
            if (!DiceHand.PrepareRoll())
            {
                Debug.LogWarning($"PieceSpellcaster: '{spell.SpellName}' needs a roll, but there are no dice in the scene.", this);
                return;
            }
        }
        else
        {
            // Switched from a spell that did need one.
            DiceHand.CancelRoll();
        }

        ClearArrows();

        // Puts out the move tiles, so they can't be clicked while aiming.
        piece.Deselect();

        state = State.Aiming;
        active = this;
        aimedSlot = slot;

        targets.AddRange(found);

        foreach (SpellPiece target in targets)
        {
            AddArrow(target);
        }
    }

    private void AddArrow(SpellPiece target)
    {
        arrows.Add(SpellTargetArrow.Create(target.Transform, arrowPrefab, arrowColor, arrowSize, arrowGap, arrowSpinSpeed));
    }

    private List<SpellPiece> FindTargets(Spell spell)
    {
        List<SpellPiece> found = spell.GetValidTargets(this);

        // An arrow over an enemy hidden in Grass would give it away.
        found.RemoveAll(target => target.Team == PieceTeam.Black && Grass.Hides(target.CurrentTile));

        return found;
    }

    // A left click on a target - its model or the tile it stands on - picks
    // it. Clicks anywhere else do nothing.
    private void HandleClick()
    {
        Mouse mouse = Mouse.current;
        Camera cam = Camera.main;

        if (mouse == null || cam == null || !mouse.leftButton.wasPressedThisFrame)
        {
            return;
        }

        Vector2 pointer = mouse.position.ReadValue();

        if (SettingsWindowController.IsPointerOverUI(pointer) ||
            !Physics.Raycast(cam.ScreenPointToRay(pointer), out RaycastHit hit))
        {
            return;
        }

        SpellPiece clicked;

        if (hit.collider.TryGetComponent(out Tile tile))
        {
            clicked = SpellPiece.FindOn(tile);
        }
        else
        {
            SpellPiece.TryGet(hit.collider, out clicked);
        }

        if (clicked == null)
        {
            return;
        }

        SpellPiece target = targets.Find(candidate => candidate.Controller == clicked.Controller);

        if (target != null)
        {
            PickTarget(spells[aimedSlot], target);
        }
    }

    // Casts straight away, or for a spell that needs a roll, hands the player
    // the dice first.
    private void PickTarget(Spell spell, SpellPiece target)
    {
        if (spell == null || spell.RollRequired <= 0)
        {
            Cast(spell, target);
            return;
        }

        // Only the chosen target keeps its arrow.
        ClearArrows();
        AddArrow(target);

        state = State.Rolling;
        DiceHand.AwaitRoll(total => HandleRolled(spell, target, total));
    }

    private void HandleRolled(Spell spell, SpellPiece target, int total)
    {
        // The scene, or the turn, can have moved on during the roll.
        if (this == null || state != State.Rolling)
        {
            return;
        }

        bool success = total >= spell.RollRequired;
        Debug.Log($"PieceSpellcaster: rolled {total}, '{spell.SpellName}' needs {spell.RollRequired} - {(success ? "cast" : "failed")}.", this);

        if (success)
        {
            Cast(spell, target);
            return;
        }

        // A failed roll uses the cast up all the same.
        ClearArrows();
        HandleSpellFinished();
    }

    private void Cast(Spell spell, SpellPiece target)
    {
        ClearArrows();

        // Set first: the spell reports back once it has landed.
        state = State.Casting;

        if (spell == null || !spell.Cast(this, target.Transform, HandleSpellFinished))
        {
            ReturnToMoving();
        }
    }

    private void HandleSpellFinished()
    {
        // The scene can have moved on while the spell was in the air.
        if (this == null)
        {
            return;
        }

        state = State.Idle;
        hasCastThisTurn = true;

        if (InitiativeTurnManager.ActivePlayerPiece != piece ||
            !InitiativeTurnManager.IsInPlay((MonoBehaviour)piece))
        {
            return;
        }

        if (!castingEndsTurn)
        {
            piece.Select();

            if (piece.HasReachableTiles)
            {
                return;
            }
        }

        InitiativeTurnManager.FinishPlayerTurn(piece);
    }

    // Puts the spell away and lights the move tiles back up.
    private void ReturnToMoving()
    {
        StopAiming();
        piece.Select();
    }

    private void StopAiming()
    {
        DiceHand.CancelRoll();
        ClearArrows();
        state = State.Idle;
    }

    private void ClearArrows()
    {
        foreach (SpellTargetArrow arrow in arrows)
        {
            if (arrow != null)
            {
                Destroy(arrow.gameObject);
            }
        }

        arrows.Clear();
        targets.Clear();
    }
}
