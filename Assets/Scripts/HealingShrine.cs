using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// A Healing Encounter's shrine. Put this on one object in the scene (e.g.
/// the Manager).
///
/// The player's pieces (see RunDeck) wait in the scene's Pawn Case, and are
/// never placed on the board. With the King within Interact Range tiles of
/// the shrine, clicking it locks the camera and flies it to Heal Camera's
/// position and facing. There:
/// - pieces on their full lives turn see-through,
/// - pieces missing lives take on Healable Material,
/// and each click on a missing-lives piece gives it one life back (never
/// above its maximum), up to Heals Per Visit in all. Once they're used up, or
/// on Space, the camera returns to the King and control comes back. Pressing
/// Space early keeps the unused heals for the next click on the shrine.
/// </summary>
public class HealingShrine : MonoBehaviour
{
    [Tooltip("The shrine the player clicks on. Any collider under it counts.")]
    [SerializeField] private Transform shrine;

    [Tooltip("The camera whose position and facing the view moves to while healing. The scene's main camera does the moving, so this can stay switched off.")]
    [SerializeField] private Camera healCamera;

    [Tooltip("How close the King must be to click the shrine, in tiles, measured to the nearest tile the shrine stands on. A diagonal step counts as one.")]
    [SerializeField, Min(1)] private int interactRange = 1;

    [Tooltip("Lives that can be given back in all, spread over the pieces however the player likes.")]
    [SerializeField, Min(1)] private int healsPerVisit = 3;

    [Tooltip("Particle effects that stop once every heal is used, besides the ones already under the shrine.")]
    [SerializeField] private ParticleSystem[] extraEffects = new ParticleSystem[0];

    [Header("Look")]
    [Tooltip("Pieces that are missing lives look like this while healing. Left empty, they keep their own materials.")]
    [SerializeField] private Material healableMaterial;

    [Tooltip("Pieces on their full lives, or that can't be healed, are drawn in this see-through colour while healing.")]
    [SerializeField] private Color fullLivesColor = new Color(1f, 1f, 1f, 0.35f);

    [Header("Camera")]
    [Tooltip("Seconds the camera takes to fly to Heal Camera, and back.")]
    [SerializeField, Min(0.05f)] private float cameraTravelTime = 0.8f;

    public static bool IsHealing { get; private set; }

    private enum Stage
    {
        Idle,
        Travelling,
        Healing
    }

    private class Entry
    {
        public GameObject piece;
        public int deckIndex;
        public Renderer[] renderers;
        public Material[][] original;
    }

    private readonly List<Entry> entries = new();
    private readonly Dictionary<GameObject, Entry> entryByPiece = new();

    private Stage stage = Stage.Idle;
    private int healsLeft;
    private Material ghostMaterial;
    private Camera mainCamera;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsHealing = false;
    }

    private void Awake()
    {
        healsLeft = healsPerVisit;
        BringRunDeck();
    }

    private void OnDestroy()
    {
        IsHealing = false;

        if (ghostMaterial != null)
        {
            Destroy(ghostMaterial);
        }
    }

    // The deck's pieces are made in the player's Pawn Case, which takes them
    // in as the scene starts. Pieces that have used up their lives aren't
    // brought, and don't take a holder. The ones placed in the scene are
    // removed first.
    private void BringRunDeck()
    {
        if (RunDeck.Pieces.Count == 0)
        {
            return;
        }

        RemovePlacedPieces<WhitePawnController>();
        RemovePlacedPieces<RookController>();
        RemovePlacedPieces<KnightController>();
        RemovePlacedPieces<BishopController>();

        List<PawnHolder> holders = new();

        foreach (PawnHolder holder in FindObjectsByType<PawnHolder>(FindObjectsSortMode.None))
        {
            if (!holder.IsDuplicate && holder.Side == PawnCase.Side.Player)
            {
                holders.Add(holder);
            }
        }

        holders.Sort(PawnHolder.CompareOrder);

        int nextHolder = 0;

        for (int i = 0; i < RunDeck.Pieces.Count; i++)
        {
            GameObject source = RunDeck.Pieces[i];

            if (source == null || !RunDeck.IsAlive(i))
            {
                continue;
            }

            // The case can't hold more than it has room for.
            if (nextHolder >= holders.Count)
            {
                Debug.LogWarning($"HealingShrine: the deck has more pieces than the player's case has holders ({holders.Count}) - the extra ones are left out.", this);
                break;
            }

            GameObject piece = Instantiate(source);
            piece.name = source.name;
            SceneManager.MoveGameObjectToScene(piece, gameObject.scene);
            PiecePivotUtility.StandOn(piece.transform, holders[nextHolder++].StandingPoint);

            RunDeck.ApplySpells(i, piece);

            // RunDeck's copies of backup pieces are switched off.
            piece.SetActive(true);

            Entry entry = new() { piece = piece, deckIndex = i };
            entries.Add(entry);
            entryByPiece[piece] = entry;
        }
    }

    private void RemovePlacedPieces<T>() where T : MonoBehaviour
    {
        foreach (T piece in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            // Not RunDeck's copies, which are kept outside the scene.
            if (piece.gameObject.scene != gameObject.scene)
            {
                continue;
            }

            piece.gameObject.SetActive(false);
            Destroy(piece.gameObject);
        }
    }

    private void Update()
    {
        if (stage == Stage.Travelling || ScreenWipe.IsBusy)
        {
            return;
        }

        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;

        if (stage == Stage.Healing)
        {
            if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
            {
                StartCoroutine(Leave());
                return;
            }

            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                TryHealClickedPiece(mouse.position.ReadValue());
            }

            return;
        }

        // Idle: a click on the shrine, with the King close enough.
        if (healsLeft <= 0 || mouse == null || !mouse.leftButton.wasPressedThisFrame)
        {
            return;
        }

        Vector2 pointer = mouse.position.ReadValue();

        if (SettingsWindowController.IsPointerOverUI(pointer) || !IsShrineClicked(pointer) || !KingIsInRange())
        {
            return;
        }

        StartCoroutine(Enter());
    }

    private bool IsShrineClicked(Vector2 pointer)
    {
        Camera cam = Camera.main;

        if (shrine == null || cam == null)
        {
            return false;
        }

        // The first thing the click reaches must be part of the shrine.
        return Physics.Raycast(cam.ScreenPointToRay(pointer), out RaycastHit hit) && hit.collider.transform.IsChildOf(shrine);
    }

    private bool KingIsInRange()
    {
        PlayerController king = FindFirstObjectByType<PlayerController>();

        if (king == null || king.CurrentTile == null || king.IsMoving)
        {
            return false;
        }

        foreach (Tile tile in FindShrineTiles())
        {
            if (TileGrid.GetDistance(king.CurrentTile, tile) <= interactRange)
            {
                return true;
            }
        }

        return false;
    }

    // The tiles the shrine stands over - or, if it isn't over one, the
    // nearest.
    private List<Tile> FindShrineTiles()
    {
        List<Tile> tiles = new();
        Bounds bounds = default;
        bool hasBounds = false;

        foreach (Renderer part in shrine.GetComponentsInChildren<Renderer>())
        {
            if (!hasBounds)
            {
                bounds = part.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(part.bounds);
            }
        }

        if (hasBounds)
        {
            foreach (Tile tile in Tile.All)
            {
                Vector3 position = tile.BaseWorldPosition;

                if (position.x >= bounds.min.x && position.x <= bounds.max.x &&
                    position.z >= bounds.min.z && position.z <= bounds.max.z)
                {
                    tiles.Add(tile);
                }
            }
        }

        if (tiles.Count == 0)
        {
            Tile nearest = TileGrid.FindNearest(shrine.position);

            if (nearest != null)
            {
                tiles.Add(nearest);
            }
        }

        return tiles;
    }

    private IEnumerator Enter()
    {
        mainCamera = Camera.main;

        if (mainCamera == null || healCamera == null)
        {
            Debug.LogWarning("HealingShrine: needs a main camera and a Heal Camera to heal from.", this);
            yield break;
        }

        stage = Stage.Travelling;
        IsHealing = true;

        // The King and the camera are out of the player's hands until done.
        PlayerController king = FindFirstObjectByType<PlayerController>();

        if (king != null)
        {
            king.Deselect();
        }

        SetControls(false);

        yield return FlyCamera(healCamera.transform.position, healCamera.transform.rotation);

        ApplyHealingLook();
        stage = Stage.Healing;

        // Nothing to heal: no point staying.
        if (!AnyHealable())
        {
            StartCoroutine(Leave());
        }
    }

    private IEnumerator Leave()
    {
        stage = Stage.Travelling;
        RestoreLook();

        // Back to the King: the camera's own facing as it was, standing so it
        // looks at him.
        PlayerController king = FindFirstObjectByType<PlayerController>();
        Quaternion rotation = returnRotation;
        Vector3 position = returnPosition;

        if (king != null)
        {
            Plane level = new Plane(Vector3.up, king.transform.position);
            Ray looking = new Ray(returnPosition, returnRotation * Vector3.forward);

            if (level.Raycast(looking, out float distance))
            {
                position += king.transform.position - looking.GetPoint(distance);
                position.y = returnPosition.y;
            }
        }

        yield return FlyCamera(position, rotation);

        SetControls(true);
        IsHealing = false;
        stage = Stage.Idle;

        if (king != null)
        {
            king.Select();
        }
    }

    private Vector3 returnPosition;
    private Quaternion returnRotation;

    private IEnumerator FlyCamera(Vector3 position, Quaternion rotation)
    {
        Transform view = mainCamera.transform;

        Vector3 startPosition = view.position;
        Quaternion startRotation = view.rotation;
        float elapsed = 0f;

        while (elapsed < cameraTravelTime)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / cameraTravelTime));
            view.SetPositionAndRotation(Vector3.Lerp(startPosition, position, t), Quaternion.Slerp(startRotation, rotation, t));
            yield return null;
        }

        view.SetPositionAndRotation(position, rotation);
    }

    // Camera and piece selection on or off. Off is the healing state; the
    // camera's pose is kept as it goes off, to come back to.
    private void SetControls(bool on)
    {
        if (!on)
        {
            returnPosition = mainCamera.transform.position;
            returnRotation = mainCamera.transform.rotation;
        }

        if (mainCamera.TryGetComponent(out CameraController controller))
        {
            controller.enabled = on;
        }

        PieceSelectionManager selection = FindFirstObjectByType<PieceSelectionManager>();

        if (selection != null)
        {
            selection.enabled = on;
        }
    }

    private bool IsHealable(Entry entry)
    {
        int lives = RunDeck.GetLives(entry.deckIndex);
        return lives > 0 && lives < RunDeck.GetMaxLives(entry.deckIndex);
    }

    private bool AnyHealable()
    {
        foreach (Entry entry in entries)
        {
            if (entry.piece != null && IsHealable(entry))
            {
                return true;
            }
        }

        return false;
    }

    private void TryHealClickedPiece(Vector2 pointer)
    {
        if (mainCamera == null || SettingsWindowController.IsPointerOverUI(pointer))
        {
            return;
        }

        if (!Physics.Raycast(mainCamera.ScreenPointToRay(pointer), out RaycastHit hit))
        {
            return;
        }

        Health health = hit.collider.GetComponentInParent<Health>();

        if (health == null || !entryByPiece.TryGetValue(health.gameObject, out Entry entry) || !RunDeck.GainLife(entry.deckIndex))
        {
            return;
        }

        healsLeft--;
        ApplyLook(entry);

        if (healsLeft <= 0)
        {
            StopEffects();
        }

        // All given, or nobody left to give to.
        if (healsLeft <= 0 || !AnyHealable())
        {
            StartCoroutine(Leave());
        }
    }

    // The shrine is spent: its particles stop emitting, and the ones still in
    // the air fade out by themselves.
    private void StopEffects()
    {
        List<ParticleSystem> effects = new(extraEffects);

        if (shrine != null)
        {
            effects.AddRange(shrine.GetComponentsInChildren<ParticleSystem>(true));
        }

        foreach (ParticleSystem effect in effects)
        {
            if (effect != null)
            {
                effect.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }

    // --- Look -------------------------------------------------------------

    private void ApplyHealingLook()
    {
        foreach (Entry entry in entries)
        {
            if (entry.piece == null)
            {
                continue;
            }

            // What they look like before this, kept to put back.
            if (entry.renderers == null)
            {
                List<Renderer> found = new();

                foreach (Renderer part in entry.piece.GetComponentsInChildren<Renderer>(true))
                {
                    if (part is MeshRenderer || part is SkinnedMeshRenderer)
                    {
                        found.Add(part);
                    }
                }

                entry.renderers = found.ToArray();
                entry.original = new Material[entry.renderers.Length][];

                for (int i = 0; i < entry.renderers.Length; i++)
                {
                    entry.original[i] = entry.renderers[i].sharedMaterials;
                }
            }

            ApplyLook(entry);
        }
    }

    private void ApplyLook(Entry entry)
    {
        if (entry.piece == null || entry.renderers == null)
        {
            return;
        }

        bool healable = IsHealable(entry);

        for (int i = 0; i < entry.renderers.Length; i++)
        {
            Renderer part = entry.renderers[i];

            if (part == null)
            {
                continue;
            }

            if (healable && healableMaterial == null)
            {
                part.sharedMaterials = entry.original[i];
                continue;
            }

            Material material = healable ? healableMaterial : GetGhostMaterial();
            Material[] materials = new Material[Mathf.Max(1, entry.original[i].Length)];

            for (int slot = 0; slot < materials.Length; slot++)
            {
                materials[slot] = material;
            }

            part.sharedMaterials = materials;
        }
    }

    private void RestoreLook()
    {
        foreach (Entry entry in entries)
        {
            if (entry.renderers == null)
            {
                continue;
            }

            for (int i = 0; i < entry.renderers.Length; i++)
            {
                if (entry.renderers[i] != null)
                {
                    entry.renderers[i].sharedMaterials = entry.original[i];
                }
            }
        }
    }

    // Same see-through setup as the placement ghost.
    private Material GetGhostMaterial()
    {
        if (ghostMaterial != null)
        {
            return ghostMaterial;
        }

        Shader shader = Shader.Find("Standard");

        if (shader != null)
        {
            ghostMaterial = new Material(shader);
            ghostMaterial.SetFloat("_Mode", 3f);
            ghostMaterial.SetFloat("_Glossiness", 0f);
            ghostMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            ghostMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            ghostMaterial.SetInt("_ZWrite", 0);
            ghostMaterial.DisableKeyword("_ALPHATEST_ON");
            ghostMaterial.EnableKeyword("_ALPHABLEND_ON");
            ghostMaterial.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            ghostMaterial.renderQueue = 3000;
        }
        else
        {
            ghostMaterial = new Material(Shader.Find("Sprites/Default"));
        }

        ghostMaterial.color = fullLivesColor;
        return ghostMaterial;
    }
}
