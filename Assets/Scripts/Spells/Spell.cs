using System;
using System.Collections.Generic;
using UnityEngine;

// Which side's pieces a spell can be cast on. A side is every piece on it,
// not only its pawns: White includes the King.
public enum SpellTargets
{
    White,
    Black,
    Both
}

/// <summary>
/// One spell: what it looks like, which side it can be cast on, and what it
/// does. What it does comes from a SpellEffect script of its own, put in the
/// Effect slot - so a new spell is a new SpellEffect plus one of these set up
/// to use it. Call Cast to fire it; the effect is applied as the spell lands.
/// A spell set up as a prefab can be cast straight from the prefab.
/// </summary>
public class Spell : MonoBehaviour
{
    [Tooltip("The spell's name, as it's referred to in warnings and by anything that lists spells.")]
    [SerializeField] private string spellName = "New Spell";

    [Tooltip("Which side's pieces this can be cast on.")]
    [SerializeField] private SpellTargets targets = SpellTargets.Black;

    [Tooltip("How many tiles from the caster a target can be, a diagonal step counting as one tile. 0 reaches only the caster itself.")]
    [SerializeField, Min(0)] private int range = 3;

    [Tooltip("The total the dice have to reach, once a target is picked, for the spell to be cast. A lower total and it isn't. 0 needs no roll.")]
    [SerializeField, Min(0)] private int rollRequired = 0;

    [Tooltip("What the spell does to its target: a component with the spell's own script (one that extends SpellEffect).")]
    [SerializeField] private SpellEffect effect;

    [SerializeField] private SpellVisuals visuals = new();

    [Header("Testing")]
    [Tooltip("Only used by Test Cast: the piece that casts. In Play mode, right-click this component's title and pick Test Cast.")]
    [SerializeField] private GameObject testCaster;

    [Tooltip("Only used by Test Cast: the piece it's cast on.")]
    [SerializeField] private GameObject testTarget;

    public string SpellName => spellName;
    public SpellTargets Targets => targets;
    public int Range => range;
    public int RollRequired => rollRequired;

    // Whether caster could cast this on target right now. caster can be null
    // for a spell no piece is casting, which Range then doesn't limit.
    public bool CanTarget(SpellPiece caster, SpellPiece target)
    {
        if (effect == null || target == null || !target.IsInPlay)
        {
            return false;
        }

        bool rightSide = targets == SpellTargets.Both ||
            (targets == SpellTargets.White) == (target.Team == PieceTeam.White);

        return rightSide && IsInRange(caster, target) &&
            effect.CanApply(new SpellContext(this, caster, target, PositionOf(caster, target)));
    }

    // A caster that isn't standing on a tile has nothing in range.
    private bool IsInRange(SpellPiece caster, SpellPiece target)
    {
        return caster == null || TileGrid.GetDistance(caster.CurrentTile, target.CurrentTile) <= range;
    }

    // Every piece on the board this could be cast on right now.
    public List<SpellPiece> GetValidTargets(Component caster)
    {
        SpellPiece.TryGet(caster, out SpellPiece casterPiece);

        List<SpellPiece> valid = SpellPiece.GetAllInPlay();
        valid.RemoveAll(target => !CanTarget(casterPiece, target));
        return valid;
    }

    /// <summary>
    /// Casts this from caster onto target - either can be any component on
    /// the piece. Returns false, and does nothing, if it can't be cast on that
    /// target. onFinished runs once, after the spell has landed and its effect
    /// has been applied (or the target was gone by then), so wait for it
    /// before ending the turn. Roll Required isn't checked here: whatever
    /// casts the spell sees to the roll first (see PieceSpellcaster).
    /// </summary>
    public bool Cast(Component caster, Component target, Action onFinished = null)
    {
        if (caster == null)
        {
            Debug.LogWarning($"Spell: '{spellName}' was cast by nothing.", this);
            return false;
        }

        if (effect == null)
        {
            Debug.LogWarning($"Spell: '{spellName}' has no effect set.", this);
            return false;
        }

        SpellPiece.TryGet(caster, out SpellPiece casterPiece);

        if (!SpellPiece.TryGet(target, out SpellPiece targetPiece) || !CanTarget(casterPiece, targetPiece))
        {
            return false;
        }

        // Taken now, in case the caster is gone by the time the spell lands.
        Vector3 casterPosition = caster.transform.position;
        SpellContext context = new(this, casterPiece, targetPiece, casterPosition);
        SpellEffect castEffect = effect;

        // The whole piece, even if what was passed in is only a part of it.
        Transform casterTransform = casterPiece != null ? casterPiece.Transform : caster.transform;

        visuals.Play(casterTransform, targetPiece.Transform, () =>
        {
            // Finally, so a mistake in one spell's script can't leave whatever
            // is waiting on this stuck for good.
            try
            {
                if (castEffect != null && targetPiece.IsInPlay)
                {
                    castEffect.Apply(context);
                }
            }
            finally
            {
                onFinished?.Invoke();
            }
        });

        return true;
    }

    private static Vector3 PositionOf(SpellPiece caster, SpellPiece target)
    {
        SpellPiece piece = caster != null && caster.Exists ? caster : target;
        return piece.Transform.position;
    }

    [ContextMenu("Test Cast")]
    private void TestCast()
    {
        if (!Application.isPlaying || testCaster == null || testTarget == null)
        {
            Debug.LogWarning("Spell: Test Cast needs Play mode, a Test Caster and a Test Target.", this);
            return;
        }

        if (!Cast(testCaster.transform, testTarget.transform, () => Debug.Log($"Spell: '{spellName}' finished.", this)))
        {
            Debug.LogWarning($"Spell: '{spellName}' can't be cast on '{testTarget.name}' - check Targets, Range, the Effect slot, and that the target is a piece standing on the board.", this);
        }
    }
}
