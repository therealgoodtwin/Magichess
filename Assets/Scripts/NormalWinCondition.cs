using System.Collections;
using UnityEngine;

/// <summary>
/// Put on the manager object. Once every enemy piece (pawns, rooks, knights
/// and bishops) has been destroyed, waits Win Delay seconds and then wipes
/// back to the Overworld. The Overworld saved its state when the encounter
/// started (see OverworldState), so the King lands on the tile he left from.
/// Nothing counts as a win until at least one enemy has been on the board,
/// so an empty board at the start of the scene doesn't end the battle.
/// </summary>
public class NormalWinCondition : MonoBehaviour
{
    [Tooltip("Seconds to wait after the last enemy is destroyed before heading back to the Overworld.")]
    [SerializeField, Min(0f)] private float winDelay = 0.5f;

    [Tooltip("Leave empty to go back to whichever Overworld the player came from. Only needed when playing this scene straight from the Editor without going through the Overworld first.")]
    [SerializeField] private SceneField overworldScene;

    [Tooltip("Optional. Plays the orb reward after the win delay and waits for it to finish before leaving. Found on this object if left empty.")]
    [SerializeField] private WinOrbReward orbReward;

    [Tooltip("Seconds to linger after a piece or spell reward lands in its case.")]
    [SerializeField, Min(0f)] private float rewardPause = 1f;

    private bool hasSeenEnemy;
    private bool isLeaving;

    private void Update()
    {
        if (isLeaving || BattleSetup.IsActive)
        {
            return;
        }

        if (EnemyPawnController.All.Count > 0)
        {
            hasSeenEnemy = true;
            return;
        }

        if (hasSeenEnemy)
        {
            isLeaving = true;
            SetControlLocked(true);
            StartCoroutine(Win());
        }
    }

    // True from the moment the last enemy falls: the player can no longer
    // select, move or cast anything, so nothing happens during the reward.
    public static bool IsWon { get; private set; }

    private void OnDisable()
    {
        IsWon = false;
    }

    private void SetControlLocked(bool locked)
    {
        IsWon = locked;

        PlayerController king = FindFirstObjectByType<PlayerController>();

        if (locked && king != null)
        {
            king.Deselect();
        }

        if (locked)
        {
            // Stop every flashing tile, whichever piece (or leftover) caused it.
            foreach (Tile tile in Tile.All)
            {
                if (tile != null)
                {
                    tile.SetHighlighted(false);
                    tile.SetDeployHighlighted(false);
                    tile.SetEnemyDestinationHighlighted(false);
                }
            }
        }

        PieceSelectionManager selectionManager = FindFirstObjectByType<PieceSelectionManager>();

        if (selectionManager != null)
        {
            selectionManager.enabled = !locked;
        }
    }

    private IEnumerator Win()
    {
        yield return new WaitForSeconds(winDelay);

        // An enemy that appeared during the delay (a new wave) cancels the win.
        if (EnemyPawnController.All.Count > 0)
        {
            SetControlLocked(false);
            isLeaving = false;
            yield break;
        }

        if (orbReward == null)
        {
            orbReward = GetComponent<WinOrbReward>();
        }

        if (orbReward != null)
        {
            orbReward.Play();

            while (orbReward.IsPlaying)
            {
                yield return null;
            }
        }

        // Then any piece or spell the encounter pays, still in this scene.
        RewardType rewards = PendingReward.Types & (RewardType.Pawn | RewardType.Spell);

        if (rewards != RewardType.None)
        {
            yield return gameObject.AddComponent<RewardPresenter>().Run(rewards);

            // A moment to see it in its case.
            yield return new WaitForSeconds(rewardPause);
        }

        string sceneName = overworldScene != null && overworldScene.IsSet
            ? overworldScene.SceneName
            : OverworldState.SceneName;

        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogWarning("NormalWinCondition: all enemies are down, but there's no Overworld to go back to - the player didn't come from one, and no Overworld Scene is set.", this);
            yield break;
        }

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"NormalWinCondition: can't load scene '{sceneName}' - add it to the scene list in File > Build Profiles.", this);
            yield break;
        }

        PlayerController king = FindFirstObjectByType<PlayerController>();

        if (king != null)
        {
            king.Deselect();
        }

        PieceSelectionManager selectionManager = FindFirstObjectByType<PieceSelectionManager>();

        if (selectionManager != null)
        {
            selectionManager.enabled = false;
        }

        // A wipe that's still revealing this scene would ignore the request.
        while (ScreenWipe.IsBusy)
        {
            yield return null;
        }

        ScreenWipe.LoadScene(sceneName);
    }
}
