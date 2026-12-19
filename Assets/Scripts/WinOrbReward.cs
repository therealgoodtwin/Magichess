using System.Collections;
using UnityEngine;

/// <summary>
/// Put on the manager object. Play() spawns the battle's Green Orbs at the
/// King's feet and sends them one by one in an arc to the Green currency on
/// screen. How many: the Orb Values of the enemies destroyed, times the
/// survivor multiplier (1 plus each surviving White piece's Survivor Bonus),
/// times the speed multiplier (by how many moves the player made). Each orb adds 1 to GreenCurrency when it lands (which makes
/// GreenCurrencyText update and bounce). NormalWinCondition plays this on a
/// win and waits for it to finish.
/// </summary>
public class WinOrbReward : MonoBehaviour
{
    [Header("Orbs")]
    [Tooltip("The Green Orb to spawn (a prefab, or the one in the Currency UI). It's copied, and the copy is put on the King's layer so the battle camera can see it.")]
    [SerializeField] private GameObject orbPrefab;

    [Tooltip("Multiplies the orb's own scale.")]
    [SerializeField, Min(0.01f)] private float orbScale = 1f;

    [Tooltip("Where the orbs appear, relative to the King's position (his base).")]
    [SerializeField] private Vector3 spawnOffset = new Vector3(0f, 0.2f, 0f);

    [Header("Speed Multiplier")]
    [Tooltip("Winning in this many moves or fewer gives the full Fast Multiplier. Every move by the King or a White piece counts.")]
    [SerializeField, Min(0)] private int parMoves = 10;

    [Tooltip("The multiplier for winning within Par Moves.")]
    [SerializeField, Min(0f)] private float fastMultiplier = 1.5f;

    [Tooltip("Taken off the multiplier for every move over Par Moves.")]
    [SerializeField, Min(0f)] private float penaltyPerExtraMove = 0.05f;

    [Tooltip("The multiplier never drops below this, however long the battle took.")]
    [SerializeField, Min(0f)] private float slowestMultiplier = 0.5f;

    [Header("Flight")]
    [Tooltip("The Green currency's orb in the Currency UI - what the orbs fly towards.")]
    [SerializeField] private Transform target;

    [Tooltip("Seconds each orb takes to fly to the currency.")]
    [SerializeField, Min(0.05f)] private float flightDuration = 0.8f;

    [Tooltip("Seconds between one orb launching and the next.")]
    [SerializeField, Min(0f)] private float launchInterval = 0.25f;

    [Tooltip("With a big reward the orbs launch closer together, so that they've all left within this many seconds.")]
    [SerializeField, Min(0f)] private float maxLaunchTime = 3f;

    [Tooltip("How high the arc rises above the straight line, in world units.")]
    [SerializeField, Min(0f)] private float arcHeight = 2f;

    [Tooltip("Shape of each orb's speed over its flight. Left to right is the start to the end of the flight.")]
    [SerializeField] private AnimationCurve flightEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Tooltip("Seconds to linger after the last orb lands.")]
    [SerializeField, Min(0f)] private float endPause = 0.4f;

    private Camera uiCamera;

    // Tallied over the battle.
    private int enemyValue;
    private int movesMade;

    public bool IsPlaying { get; private set; }

    private void OnEnable()
    {
        EnemyPawnController.Died += HandleEnemyDied;
        PlayerController.KingMoved += CountMove;
        WhitePawnController.PawnMoved += HandlePawnMoved;
        RookController.RookMoved += HandleRookMoved;
        KnightController.KnightMoved += HandleKnightMoved;
        BishopController.BishopMoved += HandleBishopMoved;
    }

    private void OnDisable()
    {
        EnemyPawnController.Died -= HandleEnemyDied;
        PlayerController.KingMoved -= CountMove;
        WhitePawnController.PawnMoved -= HandlePawnMoved;
        RookController.RookMoved -= HandleRookMoved;
        KnightController.KnightMoved -= HandleKnightMoved;
        BishopController.BishopMoved -= HandleBishopMoved;
    }

    private void HandleEnemyDied(int value) => enemyValue += value;
    private void HandlePawnMoved(WhitePawnController pawn) => CountMove();
    private void HandleRookMoved(RookController rook) => CountMove();
    private void HandleKnightMoved(KnightController knight) => CountMove();
    private void HandleBishopMoved(BishopController bishop) => CountMove();
    private void CountMove() => movesMade++;

    private int CalculateReward()
    {
        // Only encounters that pay money do.
        if ((PendingReward.Types & RewardType.Money) == 0)
        {
            return 0;
        }

        float survivors = 1f + SurvivorBonus(WhitePawnController.All) + SurvivorBonus(RookController.All) +
            SurvivorBonus(KnightController.All) + SurvivorBonus(BishopController.All);

        float speed = Mathf.Max(slowestMultiplier, fastMultiplier - penaltyPerExtraMove * Mathf.Max(0, movesMade - parMoves));

        int reward = Mathf.RoundToInt(enemyValue * survivors * speed);

        Debug.Log($"WinOrbReward: enemies {enemyValue} x survivors {survivors:0.00} x speed {speed:0.00} ({movesMade} moves) = {reward} orbs.", this);

        return reward;
    }

    // Only pieces still standing on the board count - not the fallen, nor
    // any left waiting in the Pawn Case.
    private static float SurvivorBonus<T>(System.Collections.Generic.List<T> pieces) where T : MonoBehaviour, ISelectablePiece
    {
        float bonus = 0f;

        foreach (T piece in pieces)
        {
            if (piece.CurrentTile != null && InitiativeTurnManager.IsInPlay(piece) && piece.TryGetComponent(out Health health))
            {
                bonus += health.SurvivorBonus;
            }
        }

        return bonus;
    }

    public void Play()
    {
        if (!IsPlaying)
        {
            StartCoroutine(Run());
        }
    }

    private IEnumerator Run()
    {
        IsPlaying = true;

        Camera mainCamera = Camera.main;
        PlayerController king = FindFirstObjectByType<PlayerController>();

        if (orbPrefab == null || target == null || mainCamera == null || king == null)
        {
            Debug.LogWarning("WinOrbReward: needs an Orb Prefab, a Target, a main camera and a King in the scene - no orbs spawned.", this);
            GreenCurrency.Add(CalculateReward());
            IsPlaying = false;
            yield break;
        }

        uiCamera = FindUiCamera(mainCamera);

        int count = CalculateReward();
        float interval = count > 0 ? Mathf.Min(launchInterval, maxLaunchTime / count) : 0f;
        int landed = 0;
        Vector3 start = king.transform.position + spawnOffset;

        for (int i = 0; i < count; i++)
        {
            StartCoroutine(Fly(mainCamera, start, king.gameObject.layer, () => landed++));
            yield return new WaitForSeconds(interval);
        }

        while (landed < count)
        {
            yield return null;
        }

        yield return new WaitForSeconds(endPause);
        IsPlaying = false;
    }

    private IEnumerator Fly(Camera mainCamera, Vector3 start, int layer, System.Action onLanded)
    {
        GameObject orb = Instantiate(orbPrefab, start, Quaternion.identity);
        orb.SetActive(true);
        orb.transform.localScale = orbPrefab.transform.lossyScale * orbScale;
        SetLayerRecursively(orb, layer);

        float depth = Mathf.Max(0.1f, Vector3.Dot(start - mainCamera.transform.position, mainCamera.transform.forward));

        for (float t = 0f; t < flightDuration; t += Time.deltaTime)
        {
            float k = flightEase.Evaluate(t / flightDuration);
            Vector3 end = TargetWorldPosition(mainCamera, depth);
            Vector3 arc = mainCamera.transform.up * (arcHeight * Mathf.Sin(k * Mathf.PI));

            orb.transform.position = Vector3.LerpUnclamped(start, end, k) + arc;
            yield return null;
        }

        Destroy(orb);
        GreenCurrency.Add(1);
        onLanded();
    }

    // The currency lives on its own layer, drawn by its own camera, so its
    // spot on screen is turned into a point in the battle camera's world.
    private Vector3 TargetWorldPosition(Camera mainCamera, float depth)
    {
        Camera cam = uiCamera != null ? uiCamera : mainCamera;
        Vector3 screen = cam.WorldToScreenPoint(target.position);
        screen.z = depth;
        return mainCamera.ScreenToWorldPoint(screen);
    }

    private Camera FindUiCamera(Camera mainCamera)
    {
        int mask = 1 << target.gameObject.layer;

        foreach (Camera cam in Camera.allCameras)
        {
            if (cam != mainCamera && (cam.cullingMask & mask) != 0)
            {
                return cam;
            }
        }

        return mainCamera;
    }

    private static void SetLayerRecursively(GameObject root, int layer)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            child.gameObject.layer = layer;
        }
    }
}
