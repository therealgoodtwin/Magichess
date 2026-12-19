using System;
using UnityEngine;

/// <summary>
/// Tracks hit points for whatever it's attached to. Reaching 0 fires
/// OnDeath once; how the owner reacts (disable, explode, etc.) is up to
/// whoever listens, not this component.
/// </summary>
public class Health : MonoBehaviour
{
    [Tooltip("HP this has when the game starts. On a piece, the HP field on its controller sets this instead.")]
    [SerializeField] private int startingHP = 1;

    [Tooltip("The most HP this can have. On a piece, the HP field on its controller sets this instead.")]
    [SerializeField] private int maxHP = 1;

    [Tooltip("White pieces only (not the King): how many times this piece can be destroyed in battles over the whole run before it's gone for good. 0 means infinite lives. Unlike HP, this isn't refreshed between scenes - see RunDeck.")]
    [SerializeField, Min(0)] private int lives = 3;

    [Tooltip("White pieces only (not the King): how much surviving a battle adds to the orb reward's multiplier. 0.1 is +10%. See WinOrbReward.")]
    [SerializeField, Min(0f)] private float survivorBonus = 0.1f;

    public float SurvivorBonus => survivorBonus;

    // Where this piece sits in RunDeck, set when a battle brings it in. -1
    // for anything that isn't one of the run's White pieces.
    public int DeckIndex { get; set; } = -1;

    // Lives a piece starts the run with, or -1 if it doesn't use them
    // (anything but a White Pawn, Rook, Knight or Bishop, or one whose lives
    // are set to 0, meaning infinite).
    public static int StartingLives(GameObject piece)
    {
        if (piece == null || !piece.TryGetComponent(out Health own) || !IsWhitePiece(piece))
        {
            return -1;
        }

        return own.lives > 0 ? own.lives : -1;
    }

    private static bool IsWhitePiece(GameObject piece) =>
        piece.TryGetComponent(out WhitePawnController _) ||
        piece.TryGetComponent(out RookController _) ||
        piece.TryGetComponent(out KnightController _) ||
        piece.TryGetComponent(out BishopController _);

    // A White piece destroyed in a battle costs one life, once per battle.
    private void LoseRunLife()
    {
        if (DeckIndex >= 0)
        {
            RunDeck.LoseLife(DeckIndex);
            DeckIndex = -1;
        }
    }

    private void Die()
    {
        // A piece from a Pawn Case is rebuilt there if it has lives left.
        // It's looked at whole before OnDeath breaks it, and at its
        // fragments straight after.
        int deckIndex = DeckIndex;
        LoseRunLife();

        PieceReform reform = GetComponent<PieceReform>();

        if (reform != null)
        {
            reform.BeforeBreak(deckIndex);
        }

        OnDeath?.Invoke();

        if (reform != null)
        {
            reform.AfterBreak();
        }
    }

    // (currentHP, maxHP)
    public event Action<int, int> OnHealthChanged;
    public event Action OnDeath;

    public int CurrentHP { get; private set; }
    public int MaxHP => maxHP;
    public int StartingHP => startingHP;

    // Gives this a fresh, full hp - used by a piece's own HP setting. Sets
    // the starting value too, so it holds whether or not this component's
    // own Awake has run yet.
    public void SetHP(int hp)
    {
        startingHP = hp;
        maxHP = hp;
        CurrentHP = hp;
    }

    // Where the last TakeDamage call came from - lets an OnDeath listener
    // react toward/away from whatever dealt the fatal hit.
    public Vector3 LastDamageSourcePosition { get; private set; }

    private void Awake()
    {
        CurrentHP = Mathf.Clamp(startingHP, 0, maxHP);
    }

    private void Start()
    {
        OnHealthChanged?.Invoke(CurrentHP, maxHP);
    }

    public void TakeDamage(int amount, Vector3 sourcePosition)
    {
        if (amount <= 0 || CurrentHP <= 0)
        {
            return;
        }

        LastDamageSourcePosition = sourcePosition;
        CurrentHP = Mathf.Max(0, CurrentHP - amount);
        OnHealthChanged?.Invoke(CurrentHP, maxHP);

        if (CurrentHP == 0)
        {
            Die();
        }
    }

    // Gives HP back, up to the maximum. Something already dead stays dead.
    public void Heal(int amount)
    {
        if (amount <= 0 || CurrentHP <= 0 || CurrentHP >= maxHP)
        {
            return;
        }

        CurrentHP = Mathf.Min(maxHP, CurrentHP + amount);
        OnHealthChanged?.Invoke(CurrentHP, maxHP);
    }

    // An unconditional, amount-independent death - e.g. contact damage that
    // always kills outright rather than chipping off a fixed HP amount.
    public void Kill()
    {
        if (CurrentHP <= 0)
        {
            return;
        }

        CurrentHP = 0;
        OnHealthChanged?.Invoke(CurrentHP, maxHP);
        Die();
    }
}
