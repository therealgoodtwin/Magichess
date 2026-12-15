using UnityEngine;

/// <summary>
/// Shows which piece the player can move right now: a particle effect on the
/// tile under the piece whose turn it is (see InitiativeTurnManager). Once
/// that piece has moved, or passed, the effect is cleared, and it appears
/// under the next player piece whose turn comes up.
///
/// Put this on the particle effect's object (e.g. ParticleLoops) in a battle
/// scene. It works with the particles in the scene as they are: only the
/// object's position and whether it emits are controlled here.
/// </summary>
public class ActivePieceIndicator : MonoBehaviour
{
    [Tooltip("The particle effect. Found on this object (or its children) if left empty.")]
    [SerializeField] private ParticleSystem particles;

    [Tooltip("Offset from the middle of the piece's tile. Raise Y if the particles sink into the floor.")]
    [SerializeField] private Vector3 offset = Vector3.zero;

    private ISelectablePiece shownFor;

    private void Awake()
    {
        if (particles == null)
        {
            particles = GetComponentInChildren<ParticleSystem>();
        }

        // Nothing until a turn starts.
        Hide();
    }

    private void Update()
    {
        if (particles == null)
        {
            return;
        }

        ISelectablePiece piece = InitiativeTurnManager.ActivePlayerPiece;

        // Battle won: controls are locked, so no "current piece" marker.
        bool canMove = !NormalWinCondition.IsWon &&
            piece != null &&
            piece.CurrentTile != null &&
            !piece.IsMoving &&
            !piece.HasBeenActivated &&
            // Its move tiles are out while it aims a spell.
            (piece.HasReachableTiles || PieceSpellcaster.IsBusy);

        if (!canMove)
        {
            Hide();
            return;
        }

        if (piece != shownFor)
        {
            // A different piece: start the effect afresh under it.
            particles.Clear(true);
            transform.position = piece.CurrentTile.transform.position + offset;
            particles.Play(true);
            shownFor = piece;
        }
    }

    private void Hide()
    {
        shownFor = null;

        if (particles != null && (particles.isPlaying || particles.particleCount > 0))
        {
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
