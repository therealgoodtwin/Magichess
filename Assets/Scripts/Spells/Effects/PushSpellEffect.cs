using UnityEngine;

/// <summary>
/// Pushes the target one tile directly away from the caster. Nothing happens
/// if that tile isn't free.
/// </summary>
public class PushSpellEffect : SpellEffect
{
    // The King can't be moved by a spell (see SpellPiece.TryMoveTo).
    public override bool CanApply(SpellContext cast)
    {
        return cast.Target.Controller is IDeployablePiece;
    }

    public override void Apply(SpellContext cast)
    {
        Tile casterTile = TileGrid.FindNearest(cast.CasterPosition);

        if (!TileGrid.TryGetCoord(casterTile, out Vector2Int from) ||
            !TileGrid.TryGetCoord(cast.Target.CurrentTile, out Vector2Int to))
        {
            return;
        }

        Vector2Int step = new(System.Math.Sign(to.x - from.x), System.Math.Sign(to.y - from.y));

        if (step == Vector2Int.zero)
        {
            return;
        }

        cast.Target.TryMoveTo(TileGrid.GetTileAt(to + step));
    }
}
