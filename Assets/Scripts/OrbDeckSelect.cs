using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// The Main Menu's Orb (put this on the Sphere). While the King stands on a
/// tile next to the Orb's base, the Orb pulses and can be clicked. Clicking
/// it glides the camera to the deck view, locks the King and shows the decks
/// in the Pawn Case. Clicking the Orb again or pressing Escape goes back.
///
/// In the deck view the left and right buttons change deck, the top button
/// switches between the deck view and the backup view, turning to point down
/// while there; Enter or the Begin button starts the run with the deck on
/// show.
///
/// The player's pieces standing over a Backup Case are seated on its holders
/// as the scene starts, from the left. In the backup view, clicking one picks
/// it: it bounces, and so do the deck's pieces of the same kind. Clicking one
/// of those swaps the picked piece in for it. Escape steps back - unpicking,
/// then undoing the swaps one at a time, latest first - before it leaves.
/// Changing deck, or leaving, sends every swapped-in piece home.
///
/// The Deck Light glides over to the Deck Light Spot alongside the camera on
/// the way in, and back to where it was on the way out.
/// </summary>
public class OrbDeckSelect : MonoBehaviour
{
    [Header("When The Orb Is Clickable")]
    [Tooltip("The width of the Orb's base, in board tiles. The King has to be on a tile touching it, diagonals included.")]
    [SerializeField, Min(1)] private int baseSizeInTiles = 2;

    [Tooltip("The Main Menu Controller, so the Orb can't be used before the intro is over.")]
    [SerializeField] private MainMenuController mainMenu;

    [Header("Pulse")]
    [Tooltip("The Orb's largest size while clickable, as a multiple of its normal size.")]
    [SerializeField] private float pulseScale = 1.5f;

    [Tooltip("Seconds for one full pulse, up and back down.")]
    [SerializeField, Min(0.01f)] private float pulseDuration = 2f;

    [Header("Cameras")]
    [Tooltip("The camera the player sees (Starting Camera).")]
    [SerializeField] private Camera mainCamera;

    [Tooltip("The camera the buttons are drawn by (UI Camera).")]
    [SerializeField] private Camera uiCamera;

    [Tooltip("Camera 3. It can stay disabled.")]
    [SerializeField] private Transform deckView;

    [Tooltip("Camera 4. It can stay disabled.")]
    [SerializeField] private Transform backupView;

    [SerializeField, Min(0f)] private float glideDuration = 1.2f;

    [Header("Light")]
    [Tooltip("The light that moves over the Pawn Case while the decks are on show (Spot Light).")]
    [SerializeField] private Transform deckLight;

    [Tooltip("Where the Deck Light moves to (Spot Light 2). It can stay disabled.")]
    [SerializeField] private Transform deckLightSpot;

    [Header("Decks")]
    [Tooltip("The Pawn Case with the Deck Case script.")]
    [SerializeField] private DeckCase deckCase;

    [Tooltip("The two Backup Cases in the back. As the scene starts, the player's pieces standing over each are seated on its holders, from the left.")]
    [SerializeField] private Transform[] backupCases;

    [Header("Buttons")]
    [Tooltip("The object holding all the buttons below. Hidden outside the deck view.")]
    [SerializeField] private GameObject buttonGroup;

    [SerializeField] private Transform previousButton;
    [SerializeField] private Transform nextButton;
    [SerializeField] private Transform topButton;
    [SerializeField] private Transform beginButton;

    [Tooltip("Seconds the top button takes to turn over. It points down in the backup view, as the way back.")]
    [SerializeField, Min(0f)] private float flipDuration = 0.35f;

    [Header("Begin")]
    [Tooltip("The scene Begin loads (the Overworld).")]
    [SerializeField] private SceneField beginScene;

    [Header("Events")]
    [Tooltip("Run when a piece in a backup case is clicked in the backup view, picked or unpicked.")]
    [SerializeField] private UnityEvent<GameObject> backupPieceClicked;

    // A swap made in the deck view, as what to put back to undo it.
    private readonly struct Swap
    {
        public readonly int slot;
        public readonly Transform previous;
        public readonly PawnHolder previousHome;

        public Swap(int slot, Transform previous, PawnHolder previousHome)
        {
            this.slot = slot;
            this.previous = previous;
            this.previousHome = previousHome;
        }
    }

    private enum View
    {
        Board,
        Deck,
        Backup
    }

    private View view = View.Board;
    private bool isGliding;
    private bool hasBegun;

    // Whether the King was beside the base when he last stood still.
    private bool isKingBeside;

    private Vector3 normalScale;
    private float pulseTime;
    private Collider orbCollider;

    // Where the camera was before it left the board.
    private Vector3 boardCameraPosition;
    private Quaternion boardCameraRotation;

    // Where the Deck Light was before it moved over the case.
    private Vector3 boardLightPosition;

    private PlayerController king;

    // The scripts switched off to lock the King and the camera.
    private readonly List<Behaviour> locked = new();

    private readonly HashSet<Transform> pressing = new();

    // The holder of the backup piece that's been picked, or null.
    private PawnHolder picked;

    // The swaps made, latest on top, for Escape to undo.
    private readonly Stack<Swap> swaps = new();

    // The top button as placed in the scene, pointing up, and how far its
    // model's middle is from its pivot.
    private Vector3 topButtonPosition;
    private Quaternion topButtonRotation;
    private Vector3 topButtonCenterOffset;
    private float topButtonAngle;
    private Coroutine flip;

    private void Awake()
    {
        normalScale = transform.localScale;
        orbCollider = GetComponent<Collider>();

        // Measured before the buttons are hidden.
        if (topButton != null)
        {
            topButtonPosition = topButton.position;
            topButtonRotation = topButton.rotation;

            if (PiecePivotUtility.TryGetModelBounds(topButton, out Bounds bounds))
            {
                topButtonCenterOffset = bounds.center - topButton.position;
            }
        }

        if (buttonGroup != null)
        {
            buttonGroup.SetActive(false);
        }

        if (orbCollider == null)
        {
            Debug.LogWarning("OrbDeckSelect: the Orb has no collider, so it can't be clicked.", this);
        }

        if (mainCamera == null)
        {
            mainCamera = Camera.main;
        }

        // The backup cases are seated by this script, from the left (see
        // SeatBackupPieces). Left on, a case's PawnCase would seat them its
        // own way first. Awake runs before PawnCase's Start, so it never gets
        // to.
        if (backupCases != null)
        {
            foreach (Transform backupCase in backupCases)
            {
                if (backupCase != null && backupCase.TryGetComponent(out PawnCase pawnCase))
                {
                    pawnCase.enabled = false;
                }
            }
        }
    }

    private IEnumerator Start()
    {
        // A frame later, so every piece has run its own Start and worked out
        // where it is before being moved.
        yield return null;
        SeatBackupPieces();
    }

    // Stands the player's pieces that are over each backup case on its
    // holders, one each, filling them from the left as seen in the backup
    // view and keeping the pieces in their left-to-right order.
    private void SeatBackupPieces()
    {
        if (backupCases == null)
        {
            return;
        }

        Transform seenFrom = backupView != null ? backupView : deckView != null ? deckView : mainCamera.transform;
        Vector3 right = seenFrom.right;

        foreach (Transform backupCase in backupCases)
        {
            if (backupCase == null || !PiecePivotUtility.TryGetModelBounds(backupCase, out Bounds footprint))
            {
                continue;
            }

            List<PawnHolder> holders = new();

            foreach (PawnHolder holder in backupCase.GetComponentsInChildren<PawnHolder>())
            {
                if (!holder.IsDuplicate && holder.IsFree)
                {
                    holders.Add(holder);
                }
            }

            List<IDeployablePiece> pieces = new();

            foreach (IDeployablePiece piece in PawnHolder.FindPieces(PawnCase.Side.Player))
            {
                if (PawnHolder.FindHolding(piece) == null && IsOver(footprint, piece.transform.position))
                {
                    pieces.Add(piece);
                }
            }

            holders.Sort((a, b) => Vector3.Dot(a.transform.position, right).CompareTo(Vector3.Dot(b.transform.position, right)));
            pieces.Sort((a, b) => Vector3.Dot(a.transform.position, right).CompareTo(Vector3.Dot(b.transform.position, right)));

            if (pieces.Count > holders.Count)
            {
                Debug.LogWarning($"OrbDeckSelect: '{backupCase.name}' has {pieces.Count} pieces over it but only {holders.Count} free holders - the extra ones stay where they are.", backupCase);
            }

            for (int i = 0; i < pieces.Count && i < holders.Count; i++)
            {
                holders[i].Seat(pieces[i]);
            }
        }
    }

    // Whether a point is above or below the area a case covers on the ground.
    private static bool IsOver(Bounds footprint, Vector3 point)
    {
        return point.x >= footprint.min.x && point.x <= footprint.max.x &&
               point.z >= footprint.min.z && point.z <= footprint.max.z;
    }

    private void Update()
    {
        if (hasBegun)
        {
            return;
        }

        // Only looked at while the King stands still, so stepping from one tile
        // beside the base to another doesn't restart the pulse.
        bool isKingMoving = PlayerController.All.Count > 0 && PlayerController.All[0].IsMoving;

        if (!isKingMoving)
        {
            isKingBeside = IsKingBesideBase();
        }

        Pulse(view != View.Board || isKingBeside);

        // Not mid-step, though: the King would finish it with controls locked.
        bool isClickable = view != View.Board || (isKingBeside && !isKingMoving);

        if (isGliding || ScreenWipe.IsBusy)
        {
            return;
        }

        Keyboard keyboard = Keyboard.current;

        if (view != View.Board && keyboard != null)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                if (!StepBack())
                {
                    StartCoroutine(Leave());
                }

                return;
            }

            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                Begin();
                return;
            }
        }

        Mouse mouse = Mouse.current;

        if (mouse == null || !mouse.leftButton.wasPressedThisFrame || mainCamera == null)
        {
            return;
        }

        Vector2 pointer = mouse.position.ReadValue();
        Ray ray = mainCamera.ScreenPointToRay(pointer);

        // A click on a button is never a click on the world behind it.
        if (TryHitButton(pointer, ray, out Transform button))
        {
            if (view != View.Board)
            {
                ClickButton(button);
            }

            return;
        }

        if (isClickable && orbCollider != null && orbCollider.Raycast(ray, out _, Mathf.Infinity))
        {
            StartCoroutine(view == View.Board ? Enter() : Leave());
            return;
        }

        if (view == View.Backup)
        {
            ClickInBackupView(ray);
        }
    }

    // The buttons are on the UI Camera's layer, but they can stand anywhere:
    // in front of the UI Camera, or out in the world by the Pawn Case, where
    // the camera the player sees is what draws them. So they're looked for
    // along both cameras' rays - only on the buttons' layer, so the world
    // can't get in the way.
    private bool TryHitButton(Vector2 pointer, Ray worldRay, out Transform hit)
    {
        hit = null;

        if (uiCamera == null)
        {
            return false;
        }

        int buttonLayers = uiCamera.cullingMask;

        if (Physics.Raycast(uiCamera.ScreenPointToRay(pointer), out RaycastHit buttonHit, Mathf.Infinity, buttonLayers) ||
            Physics.Raycast(worldRay, out buttonHit, Mathf.Infinity, buttonLayers))
        {
            hit = buttonHit.collider.transform;
            return true;
        }

        return false;
    }

    // Swells to Pulse Scale and back for as long as it's clickable.
    private void Pulse(bool isClickable)
    {
        if (!isClickable)
        {
            pulseTime = 0f;
            transform.localScale = Vector3.MoveTowards(transform.localScale, normalScale, normalScale.magnitude * Time.deltaTime);
            return;
        }

        pulseTime += Time.deltaTime;
        float wave = (1f - Mathf.Cos(pulseTime * Mathf.PI * 2f / pulseDuration)) * 0.5f;
        transform.localScale = normalScale * Mathf.Lerp(1f, pulseScale, wave);
    }

    private bool IsKingBesideBase()
    {
        if (mainMenu != null && !mainMenu.IsIntroDone)
        {
            return false;
        }

        if (PlayerController.All.Count == 0)
        {
            return false;
        }

        PlayerController current = PlayerController.All[0];

        if (current.CurrentTile == null ||
            !current.CurrentTile.TryGetComponent(out Renderer tileRenderer))
        {
            return false;
        }

        // The base is centred under the Orb. A tile touching it has its
        // centre half a tile outside the base's edge.
        float tileSize = Mathf.Max(tileRenderer.bounds.size.x, tileRenderer.bounds.size.z);
        float reach = (baseSizeInTiles * 0.5f + 1f) * tileSize;
        Vector3 offset = tileRenderer.bounds.center - transform.position;

        return Mathf.Abs(offset.x) < reach && Mathf.Abs(offset.z) < reach;
    }

    private IEnumerator Enter()
    {
        if (deckView == null)
        {
            Debug.LogWarning("OrbDeckSelect: no Deck View (Camera 3) set.", this);
            yield break;
        }

        view = View.Deck;
        boardCameraPosition = mainCamera.transform.position;
        boardCameraRotation = mainCamera.transform.rotation;
        LockControls();

        Vector3? lightTarget = null;

        if (MovesLight)
        {
            boardLightPosition = deckLight.position;
            lightTarget = deckLightSpot.position;
        }

        yield return Glide(deckView.position, deckView.rotation, lightTarget);

        if (deckCase != null)
        {
            deckCase.Show(deckView.rotation);
        }

        if (buttonGroup != null)
        {
            buttonGroup.SetActive(true);
        }
    }

    private IEnumerator Leave()
    {
        view = View.Board;

        // Hiding the case sends any swapped-in pieces home.
        Pick(null);
        swaps.Clear();

        if (deckCase != null)
        {
            deckCase.Hide();
        }

        if (buttonGroup != null)
        {
            buttonGroup.SetActive(false);
        }

        // Pointing up again for next time.
        if (flip != null)
        {
            StopCoroutine(flip);
        }

        SetTopButtonAngle(0f);

        Vector3? lightTarget = null;

        if (MovesLight)
        {
            lightTarget = boardLightPosition;
        }

        yield return Glide(boardCameraPosition, boardCameraRotation, lightTarget);
        UnlockControls();
    }

    private bool MovesLight => deckLight != null && deckLightSpot != null;

    private IEnumerator ToggleBackupView()
    {
        if (backupView == null)
        {
            Debug.LogWarning("OrbDeckSelect: no Backup View (Camera 4) set.", this);
            yield break;
        }

        view = view == View.Deck ? View.Backup : View.Deck;
        Transform target = view == View.Deck ? deckView : backupView;

        // Pieces are only picked in the backup view.
        if (view == View.Deck)
        {
            Pick(null);
        }

        if (flip != null)
        {
            StopCoroutine(flip);
        }

        flip = StartCoroutine(FlipTopButton(view == View.Backup ? 180f : 0f));

        yield return Glide(target.position, target.rotation);

        if (deckCase != null)
        {
            deckCase.FaceText(target.rotation);
        }
    }

    private IEnumerator FlipTopButton(float targetAngle)
    {
        float startAngle = topButtonAngle;

        for (float elapsed = 0f; elapsed < flipDuration; elapsed += Time.deltaTime)
        {
            SetTopButtonAngle(Mathf.Lerp(startAngle, targetAngle, Mathf.SmoothStep(0f, 1f, elapsed / flipDuration)));
            yield return null;
        }

        SetTopButtonAngle(targetAngle);
    }

    // Turns the top button in the plane of the screen, about the middle of its
    // model so it stays where it is. 0 is as placed, 180 upside down.
    private void SetTopButtonAngle(float angle)
    {
        topButtonAngle = angle;

        if (topButton == null)
        {
            return;
        }

        Vector3 axis = uiCamera != null ? uiCamera.transform.forward : Vector3.forward;
        Quaternion turn = Quaternion.AngleAxis(angle, axis);

        topButton.SetPositionAndRotation(
            topButtonPosition + topButtonCenterOffset - turn * topButtonCenterOffset,
            turn * topButtonRotation);
    }

    // Glides the camera, and the Deck Light too when it's given somewhere to go.
    private IEnumerator Glide(Vector3 position, Quaternion rotation, Vector3? lightPosition = null)
    {
        isGliding = true;

        Transform cameraTransform = mainCamera.transform;
        Vector3 startPosition = cameraTransform.position;
        Quaternion startRotation = cameraTransform.rotation;

        bool moveLight = lightPosition.HasValue && deckLight != null;
        Vector3 lightStart = moveLight ? deckLight.position : Vector3.zero;

        for (float elapsed = 0f; elapsed < glideDuration; elapsed += Time.deltaTime)
        {
            float eased = Mathf.SmoothStep(0f, 1f, elapsed / glideDuration);
            cameraTransform.SetPositionAndRotation(
                Vector3.Lerp(startPosition, position, eased),
                Quaternion.Slerp(startRotation, rotation, eased));

            if (moveLight)
            {
                deckLight.position = Vector3.Lerp(lightStart, lightPosition.Value, eased);
            }

            yield return null;
        }

        cameraTransform.SetPositionAndRotation(position, rotation);

        if (moveLight)
        {
            deckLight.position = lightPosition.Value;
        }

        isGliding = false;
    }

    private void LockControls()
    {
        locked.Clear();

        // The selection manager is added as the scene starts (see
        // PlayerSpawner), so it's looked up now rather than set up front.
        foreach (PieceSelectionManager selection in FindObjectsByType<PieceSelectionManager>(FindObjectsSortMode.None))
        {
            Lock(selection);
        }

        foreach (CameraController controller in FindObjectsByType<CameraController>(FindObjectsSortMode.None))
        {
            Lock(controller);
        }

        king = PlayerController.All.Count > 0 ? PlayerController.All[0] : null;

        if (king != null)
        {
            king.Deselect();
        }
    }

    private void Lock(Behaviour behaviour)
    {
        if (behaviour.enabled)
        {
            behaviour.enabled = false;
            locked.Add(behaviour);
        }
    }

    private void UnlockControls()
    {
        foreach (Behaviour behaviour in locked)
        {
            if (behaviour != null)
            {
                behaviour.enabled = true;
            }
        }

        locked.Clear();

        if (king != null)
        {
            king.Select();
        }
    }

    private void ClickButton(Transform hit)
    {
        // Changing deck sends any swapped-in pieces home, so there's nothing
        // left to pick for or undo.
        if (IsPartOf(hit, previousButton))
        {
            Press(previousButton);
            Pick(null);
            swaps.Clear();

            if (deckCase != null)
            {
                deckCase.ShowPrevious();
            }
        }
        else if (IsPartOf(hit, nextButton))
        {
            Press(nextButton);
            Pick(null);
            swaps.Clear();

            if (deckCase != null)
            {
                deckCase.ShowNext();
            }
        }
        else if (IsPartOf(hit, topButton))
        {
            Press(topButton);
            StartCoroutine(ToggleBackupView());
        }
        else if (IsPartOf(hit, beginButton))
        {
            Press(beginButton);
            Begin();
        }
    }

    private static bool IsPartOf(Transform hit, Transform button)
    {
        return button != null && hit.IsChildOf(button);
    }

    private void Press(Transform button)
    {
        if (!pressing.Contains(button))
        {
            StartCoroutine(AnimatePress(button));
        }
    }

    // A quick dip in size, so a click on a button can be seen.
    private IEnumerator AnimatePress(Transform button)
    {
        const float duration = 0.15f;

        pressing.Add(button);
        Vector3 scale = button.localScale;

        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            button.localScale = scale * (1f - 0.2f * Mathf.Sin(elapsed / duration * Mathf.PI));
            yield return null;
        }

        button.localScale = scale;
        pressing.Remove(button);
    }

    // With a piece picked, a click on one of the bouncing deck pieces swaps
    // it in there. Otherwise a click on a backup piece picks it - or, if it's
    // the one already picked, puts it back down.
    private void ClickInBackupView(Ray ray)
    {
        if (picked != null && deckCase != null && deckCase.TryGetSlotAt(ray, PickedKind, out int slot))
        {
            SwapIn(slot);
            return;
        }

        if (TryGetBackupPieceAt(ray, out PawnHolder holder))
        {
            Pick(holder == picked ? null : holder);
            backupPieceClicked?.Invoke(holder.Occupant.transform.gameObject);
        }
    }

    private System.Type PickedKind => picked != null && !picked.IsFree ? picked.Occupant.GetType() : null;

    // Picks the piece on a backup holder (null for none): it bounces, and
    // so do the deck's pieces it could swap with. The one picked before
    // stops.
    private void Pick(PawnHolder holder)
    {
        if (picked != null && !picked.IsFree && deckCase != null)
        {
            deckCase.SetBouncing(picked.Occupant.transform, false);
        }

        picked = holder != null && !holder.IsFree ? holder : null;

        if (deckCase == null)
        {
            return;
        }

        if (picked != null)
        {
            deckCase.SetBouncing(picked.Occupant.transform, true);
        }

        deckCase.BounceKind(PickedKind);
    }

    // The picked piece takes the place of the deck piece in a slot; Escape
    // can put back what was there.
    private void SwapIn(int slot)
    {
        PawnHolder home = picked;
        Transform piece = home.Occupant.transform;

        Pick(null);

        (Transform previous, PawnHolder previousHome) = deckCase.PutInSlot(slot, piece, home);
        swaps.Push(new Swap(slot, previous, previousHome));
    }

    // Escape: unpicks the picked piece, or failing that undoes the latest
    // swap - the swapped-in piece goes back to its case and what it replaced
    // comes back. False if there was nothing to step back from.
    private bool StepBack()
    {
        if (picked != null)
        {
            Pick(null);
            return true;
        }

        if (swaps.Count > 0 && deckCase != null)
        {
            Swap last = swaps.Pop();
            deckCase.PutInSlot(last.slot, last.previous, last.previousHome);
            return true;
        }

        return false;
    }

    // The backup holder whose piece a click passes through - through the
    // piece or the holder under it - nearest the camera. Pieces standing in
    // the deck case for now don't count.
    private bool TryGetBackupPieceAt(Ray ray, out PawnHolder nearest)
    {
        nearest = null;
        float nearestDistance = float.MaxValue;

        foreach (PawnHolder holder in PawnHolder.All)
        {
            if (holder.IsFree || !IsInBackupCase(holder.transform) ||
                (deckCase != null && deckCase.Holds(holder.Occupant.transform)))
            {
                continue;
            }

            if (PiecePivotUtility.TryGetModelBounds(holder.Occupant.transform, out Bounds bounds) &&
                bounds.IntersectRay(ray, out float distance) && distance < nearestDistance)
            {
                nearest = holder;
                nearestDistance = distance;
            }

            if (holder.IsHitBy(ray, out float holderDistance) && holderDistance < nearestDistance)
            {
                nearest = holder;
                nearestDistance = holderDistance;
            }
        }

        return nearest != null;
    }

    private bool IsInBackupCase(Transform holder)
    {
        if (backupCases == null)
        {
            return false;
        }

        foreach (Transform backupCase in backupCases)
        {
            if (backupCase != null && holder.IsChildOf(backupCase))
            {
                return true;
            }
        }

        return false;
    }

    private void Begin()
    {
        if (beginScene == null || !beginScene.IsSet || !Application.CanStreamedLevelBeLoaded(beginScene.SceneName))
        {
            Debug.LogError("OrbDeckSelect: Begin has no scene to load - set Begin Scene, and make sure it's in the scene list in File > Build Profiles.", this);
            return;
        }

        if (deckCase == null || !deckCase.HasDecks)
        {
            Debug.LogWarning("OrbDeckSelect: there's no deck to begin with.", this);
            return;
        }

        hasBegun = true;
        RunDeck.Choose(deckCase.SelectedDeck.name, deckCase.ListChosenPieces());
        ScreenWipe.LoadScene(beginScene.SceneName);
    }

    // Shows the clickable area's outline in the Scene view while the Orb is
    // selected, going by the size of the first tile found.
    private void OnDrawGizmosSelected()
    {
        Tile tile = FindFirstObjectByType<Tile>();

        if (tile == null || !tile.TryGetComponent(out Renderer tileRenderer))
        {
            return;
        }

        float tileSize = Mathf.Max(tileRenderer.bounds.size.x, tileRenderer.bounds.size.z);
        float width = (baseSizeInTiles + 2) * tileSize;
        Vector3 center = new Vector3(transform.position.x, tileRenderer.bounds.max.y, transform.position.z);

        Gizmos.color = Color.red;
        Gizmos.DrawWireCube(center, new Vector3(width, 0.1f, width));
    }
}
