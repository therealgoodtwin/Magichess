using System.Collections.Generic;
using UnityEngine;

public enum PieceTeam
{
    White,
    Black
}

/// <summary>
/// Any piece on the board, as a spell sees it: the player's (White) and the
/// enemy's (Black) alike, with one way to damage, heal or move them. Spell
/// scripts go through this rather than the piece controllers or Health, so
/// each piece still reacts the way it normally would.
/// </summary>
public class SpellPiece
{
    // Exactly one of these two is set.
    private readonly ISelectablePiece playerPiece;
    private readonly EnemyPawnController enemy;

    private SpellPiece(MonoBehaviour controller)
    {
        Controller = controller;
        playerPiece = controller as ISelectablePiece;
        enemy = controller as EnemyPawnController;
    }

    public MonoBehaviour Controller { get; }

    // False once the piece's object has been destroyed.
    public bool Exists => Controller != null;

    public Transform Transform => Exists ? Controller.transform : null;

    public PieceTeam Team => enemy is null ? PieceTeam.White : PieceTeam.Black;

    public Tile CurrentTile => !Exists ? null : enemy != null ? enemy.CurrentTile : playerPiece.CurrentTile;

    // Alive and standing on a tile - not dead, nor waiting in a Pawn Case.
    public bool IsInPlay => InitiativeTurnManager.IsInPlay(Controller) && CurrentTile != null;

    // Null if the piece has none.
    public Health Health => Exists && Controller.TryGetComponent(out Health health) ? health : null;

    // The piece that component belongs to - it can be on the piece itself or
    // on any child of it.
    public static bool TryGet(Component component, out SpellPiece piece)
    {
        piece = null;

        if (component == null)
        {
            return false;
        }

        MonoBehaviour controller = component.GetComponentInParent<EnemyPawnController>();

        if (controller == null)
        {
            controller = component.GetComponentInParent<ISelectablePiece>() as MonoBehaviour;
        }

        if (controller == null)
        {
            return false;
        }

        piece = new SpellPiece(controller);
        return true;
    }

    // The piece standing on the tile, or null.
    public static SpellPiece FindOn(Tile tile)
    {
        return GetAllInPlay().Find(piece => piece.CurrentTile == tile);
    }

    public static List<SpellPiece> GetAllInPlay()
    {
        List<SpellPiece> pieces = new();

        Add(pieces, PlayerController.All);
        Add(pieces, WhitePawnController.All);
        Add(pieces, RookController.All);
        Add(pieces, KnightController.All);
        Add(pieces, BishopController.All);
        Add(pieces, EnemyPawnController.All);

        return pieces;
    }

    private static void Add(List<SpellPiece> pieces, IEnumerable<MonoBehaviour> controllers)
    {
        foreach (MonoBehaviour controller in controllers)
        {
            SpellPiece piece = new(controller);

            if (piece.IsInPlay)
            {
                pieces.Add(piece);
            }
        }
    }

    // Takes HP off the piece, killing it at 0. A piece that dies is thrown
    // away from sourcePosition. Returns true if it died.
    public bool Damage(int amount, Vector3 sourcePosition)
    {
        if (amount <= 0 || !IsInPlay)
        {
            return false;
        }

        if (enemy == null)
        {
            return playerPiece.TakeHit(amount, sourcePosition);
        }

        bool died = enemy.TakeDamage(amount, sourcePosition);

        // A hit drops the move an enemy had planned, so a survivor needs a
        // new one.
        if (!died)
        {
            enemy.PlanInitiativeTurn();
        }

        return died;
    }

    // Whether healing would do anything: the piece is on the board and
    // missing HP. Never the King - spells can't heal him.
    public bool CanBeHealed =>
        IsInPlay && Controller is not PlayerController &&
        Health != null && Health.CurrentHP < Health.MaxHP;

    // Gives HP back, up to the piece's maximum. Does nothing to the King.
    public void Heal(int amount)
    {
        if (CanBeHealed)
        {
            Health.Heal(amount);
        }
    }

    // Puts the piece straight onto another tile - it doesn't slide there, and
    // it doesn't count as its move. Returns false, leaving it where it is, if
    // the tile is missing, sunk, blocked or taken, if the piece is mid-slide,
    // or if it's the King, which can't be placed this way.
    public bool TryMoveTo(Tile tile)
    {
        if (!IsInPlay || Controller is not IDeployablePiece movable)
        {
            return false;
        }

        if (tile == null || tile.IsSunk || TileGrid.IsBlocked(tile) ||
            BoardPieces.IsPlayerPieceOn(tile) || BoardPieces.IsEnemyOn(tile))
        {
            return false;
        }

        if (playerPiece != null && playerPiece.IsMoving)
        {
            return false;
        }

        movable.LeaveBoard();
        movable.PlaceOn(tile);
        return true;
    }
}
