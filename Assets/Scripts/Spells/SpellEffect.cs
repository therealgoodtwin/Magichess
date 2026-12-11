using UnityEngine;

/// <summary>
/// What one particular spell does. Each spell's script extends this and fills
/// in Apply; add it next to a Spell component and drag it into that Spell's
/// Effect slot. Don't keep anything about a single cast in the script's own
/// fields: the same one serves every cast of its spell.
/// </summary>
public abstract class SpellEffect : MonoBehaviour
{
    // Any rule of this spell's own about who it can be cast on, on top of the
    // Spell's Targets - e.g. only pieces that have been hurt.
    public virtual bool CanApply(SpellContext cast)
    {
        return true;
    }

    // Runs as the spell lands, and only if the target is still on the board.
    public abstract void Apply(SpellContext cast);
}

// Everything about one cast of a spell.
public readonly struct SpellContext
{
    public SpellContext(Spell spell, SpellPiece caster, SpellPiece target, Vector3 casterPosition)
    {
        Spell = spell;
        Caster = caster;
        Target = target;
        CasterPosition = casterPosition;
    }

    public Spell Spell { get; }

    // Null if no piece is casting. It may have left the board by the time the
    // spell lands - check IsInPlay before doing anything to it.
    public SpellPiece Caster { get; }

    public SpellPiece Target { get; }

    // Where the caster stood when it cast.
    public Vector3 CasterPosition { get; }
}
