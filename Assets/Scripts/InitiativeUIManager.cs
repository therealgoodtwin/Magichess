using System.Collections;
using System.Collections.Generic;
using RayFire;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The Initiative bar of a battle scene: one card per piece in play, in a row
/// ordered by Initiative (the piece that acts first on the left) - the same
/// order an InitiativeTurnManager plays the round in. Cards of the same kind
/// of piece that act one after another are bunched up: they overlap, each one
/// a little further along and behind the one before it. Bosses never bunch.
///
/// While both sides are still deploying their pieces (see BattleSetup) the
/// bar is hidden. Once the last piece is down, the cards appear. They rest at
/// a reduced scale; while the mouse is in the top part of the screen they
/// grow to full size and a dark gradient fades in behind them, and both go
/// back when the mouse leaves.
///
/// Put this on the Manager object, next to the Initiative Turn Manager, and
/// assign the card prefabs. A boss is any piece with a Boss Piece component.
/// A Rook, Knight, Bishop or boss with no card of its own gets its side's
/// pawn card.
/// </summary>
public class InitiativeUIManager : MonoBehaviour
{
    [Header("Card prefabs")]
    [Tooltip("Card for the King.")]
    [SerializeField] private GameObject kingCardPrefab;

    [Tooltip("Card for White Pawns. Also used for a White Rook, Knight, Bishop or boss with no card of its own.")]
    [SerializeField] private GameObject playerCardPrefab;

    [Tooltip("Card for Black Pawns. Also used for a Black Rook, Knight, Bishop or boss with no card of its own.")]
    [SerializeField] private GameObject enemyCardPrefab;

    [Tooltip("Card for White Rooks.")]
    [SerializeField] private GameObject whiteRookCardPrefab;

    [Tooltip("Card for White Knights.")]
    [SerializeField] private GameObject whiteKnightCardPrefab;

    [Tooltip("Card for White Bishops.")]
    [SerializeField] private GameObject whiteBishopCardPrefab;

    [Tooltip("Card for Black Rooks.")]
    [SerializeField] private GameObject blackRookCardPrefab;

    [Tooltip("Card for Black Knights.")]
    [SerializeField] private GameObject blackKnightCardPrefab;

    [Tooltip("Card for Black Bishops.")]
    [SerializeField] private GameObject blackBishopCardPrefab;

    [Tooltip("Card for bosses: any piece with a Boss Piece component, whatever kind of piece it is.")]
    [SerializeField] private GameObject bossCardPrefab;

    [Tooltip("Cards already in the scene whose name starts with this are hidden when the scene starts - the bar is built from the prefabs once the pieces are placed.")]
    [SerializeField] private string placeholderNamePrefix = "Initiative UI thingy";

    [Header("Row")]
    [Tooltip("World Z of the first card. The UI Camera's right is world +Z, so the row grows towards +Z. The King's card keeps the X and Y of its own prefab and every other card takes the White Pawn card's; each keeps its own rotation and scale. The default is where the King's card sits in the scene.")]
    [SerializeField] private float firstCardZ = -37.619762f;

    [Tooltip("World distance between the centres of neighbouring cards, at full size.")]
    [SerializeField] private float cardSpacing = 1.3f;

    [Header("Bunching")]
    [Tooltip("World distance between the centres of neighbouring cards in a bunch, at full size. It shrinks along with the cards.")]
    [SerializeField, Min(0f)] private float stackSpacing = 0.4f;

    [Tooltip("How far behind the one before it (away from the UI camera) each card in a bunch sits. Raise it if bunched cards poke through each other.")]
    [SerializeField, Min(0f)] private float stackDepth = 1f;

    [Header("Hover")]
    [Tooltip("The cards are shown at this fraction of their full size until the mouse goes up to the top of the screen.")]
    [SerializeField, Range(0.1f, 1f)] private float restingScale = 0.7f;

    [Tooltip("How much of the screen, measured from the top edge, counts as hovering over the bar.")]
    [SerializeField, Range(0.05f, 0.5f)] private float hoverZoneHeight = 0.2f;

    [Tooltip("Seconds the cards take to grow or shrink, and the gradient to fade.")]
    [SerializeField, Min(0.01f)] private float transitionTime = 0.15f;

    [Header("Gradient")]
    [Tooltip("How dark the gradient is at the very top of the screen. It fades to nothing over the hover zone's height.")]
    [SerializeField, Range(0f, 1f)] private float gradientAlpha = 0.75f;

    [Tooltip("The gradient's colour.")]
    [SerializeField] private Color gradientColor = Color.black;

    [Header("Reordering")]
    [Tooltip("Seconds the cards take to slide into their new places when one goes to the back or is destroyed.")]
    [SerializeField, Min(0.01f)] private float slideTime = 0.25f;

    [Tooltip("How far behind the other cards (away from the UI camera) a card passes while it slides to the back.")]
    [SerializeField] private float arcDepth = 1.5f;

    [Tooltip("How far up a card rises at the middle of its slide to the back.")]
    [SerializeField] private float arcLift = 0.4f;

    [Header("Destroyed pieces")]
    [Tooltip("Push given to the fragments of a card whose piece has been destroyed.")]
    [SerializeField] private float explosionForce = 5f;

    [Tooltip("Extra upward push added on top of the explosion push.")]
    [SerializeField] private float explosionUpwardForce = 5f;

    // One card per piece in play. Each is scaled about its own centre, so the
    // bar stays where it is while the cards grow and shrink.
    private class Card
    {
        public MonoBehaviour Piece;
        public Transform Transform;
        public Vector3 BaseScale;
        public Vector3 Origin;
        public float Z;
        public float Velocity;

        // How far behind the front of its bunch the card is.
        public float Depth;
        public float DepthVelocity;

        // Where the card belongs in the row as it is now (see Layout).
        public float TargetZ;
        public float TargetDepth;

        // Neighbours of the same kind bunch up. Null for a card that never
        // does.
        public System.Type Kind;

        // Set while the card is travelling to the back of the row.
        public bool Arcing;
        public float ArcStartZ;
    }

    // In bar order: the first is the piece acting now.
    private readonly List<Card> cards = new();

    private Transform row;
    private Canvas gradientCanvas;
    private CanvasGroup gradientGroup;
    private Texture2D gradientTexture;

    // 0 = resting, 1 = hovered.
    private float hover;

    // The size the cards are shown at, as a fraction of their full size.
    private float cardScale;

    private void OnEnable()
    {
        InitiativeTurnManager.RoundStarted += OnRoundStarted;
        InitiativeTurnManager.TurnEnded += OnTurnEnded;
    }

    private void OnDisable()
    {
        InitiativeTurnManager.RoundStarted -= OnRoundStarted;
        InitiativeTurnManager.TurnEnded -= OnTurnEnded;
    }

    private void Awake()
    {
        GameObject[] prefabs =
        {
            kingCardPrefab, playerCardPrefab, enemyCardPrefab,
            whiteRookCardPrefab, whiteKnightCardPrefab, whiteBishopCardPrefab,
            blackRookCardPrefab, blackKnightCardPrefab, blackBishopCardPrefab,
            bossCardPrefab
        };

        foreach (GameObject prefab in prefabs)
        {
            if (prefab != null && prefab.scene.IsValid())
            {
                Debug.LogWarning($"InitiativeUIManager: '{prefab.name}' is an object in the scene, not a prefab asset. It works, but assign the prefabs from Assets/Prefabs/UI instead.", this);
            }
        }

        HideScenePlaceholders();
    }

    private void Start()
    {
        StartCoroutine(Run());
    }

    // Cards left in the scene by hand (to design the bar with) would show
    // from the very start and double up with the ones built here, so they're
    // switched off as the scene loads. This runs before any card is built, so
    // it never touches those.
    private void HideScenePlaceholders()
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (candidate.name.StartsWith(placeholderNamePrefix))
            {
                candidate.gameObject.SetActive(false);
            }
        }
    }

    private void OnDestroy()
    {
        if (gradientTexture != null)
        {
            Destroy(gradientTexture);
        }
    }

    private IEnumerator Run()
    {
        // One frame, so the Battle Setup has switched itself on.
        yield return null;

        // Hidden while pieces are being deployed.
        while (BattleSetup.IsActive)
        {
            yield return null;
        }

        // One more, so the last deployed piece has settled on its tile.
        yield return null;

        // The first round may already have built the bar.
        if (row == null)
        {
            Rebuild();
        }
    }

    // A new round starts from the top of the order again: pieces that joined
    // get a card, and the cards go back in the round's order.
    private void OnRoundStarted(List<MonoBehaviour> order)
    {
        if (row == null)
        {
            Build(order);
            return;
        }

        cards.RemoveAll(card =>
        {
            if (order.Contains(card.Piece))
            {
                return false;
            }

            Destroy(card.Transform.gameObject);
            return true;
        });

        List<Card> sorted = new();
        List<Card> added = new();

        foreach (MonoBehaviour piece in order)
        {
            Card card = cards.Find(c => c.Piece == piece);

            if (card == null)
            {
                card = CreateCard(piece);

                if (card != null)
                {
                    added.Add(card);
                }
            }

            if (card != null)
            {
                sorted.Add(card);
            }
        }

        cards.Clear();
        cards.AddRange(sorted);

        // New cards appear straight in their places, at the same size as the
        // rest; the others slide to theirs.
        Apply();
        Layout();
        added.ForEach(Snap);
    }

    // The piece that just acted: its card goes to the back and the rest move
    // up (they slide to their new places in Update).
    private void OnTurnEnded(MonoBehaviour piece)
    {
        int index = cards.FindIndex(c => c.Piece == piece);

        if (index < 0 || index == cards.Count - 1)
        {
            return;
        }

        Card card = cards[index];
        cards.RemoveAt(index);
        cards.Add(card);

        card.Arcing = true;
        card.ArcStartZ = card.Z;
        card.Velocity = 0f;
    }

    /// <summary>
    /// (Re)creates the row from the pieces now in play, in turn order.
    /// </summary>
    public void Rebuild()
    {
        Clear();
        Build(InitiativeTurnManager.GetTurnOrder());
    }

    private void Build(List<MonoBehaviour> order)
    {
        if (order.Count == 0)
        {
            return;
        }

        // Unscaled and unmoved: only a parent to keep the cards tidy.
        row = new GameObject("Initiative UI Row").transform;

        foreach (MonoBehaviour piece in order)
        {
            Card card = CreateCard(piece);

            if (card != null)
            {
                cards.Add(card);
            }
        }

        BuildGradient();
        hover = 0f;
        Apply();
        Layout();
        cards.ForEach(Snap);
    }

    private Card CreateCard(MonoBehaviour piece)
    {
        GameObject prefab = PrefabFor(piece);

        if (prefab == null)
        {
            Debug.LogWarning($"InitiativeUIManager: no card prefab assigned for {piece.name}.", this);
            return null;
        }

        Vector3 position = prefab.transform.position;

        // Every card but the King's lines up with the White Pawn's, wherever
        // its own prefab happens to have been saved.
        if (prefab != kingCardPrefab && playerCardPrefab != null)
        {
            position.x = playerCardPrefab.transform.position.x;
            position.y = playerCardPrefab.transform.position.y;
        }

        GameObject instance = Instantiate(prefab, position, prefab.transform.rotation, row);
        instance.name = $"Initiative Card ({piece.name})";

        // A card made from a scene object that's been switched off (see
        // HideScenePlaceholders) comes out switched off too.
        instance.SetActive(true);

        return new Card
        {
            Piece = piece,
            Transform = instance.transform,
            BaseScale = prefab.transform.localScale,
            Origin = position,
            Kind = piece.TryGetComponent(out BossPiece _) ? null : piece.GetType()
        };
    }

    // Works out where every card belongs: a full space after the one before
    // it, or bunched up against it if they're of the same kind.
    private void Layout()
    {
        float z = firstCardZ;
        int placeInBunch = 0;

        for (int i = 0; i < cards.Count; i++)
        {
            Card card = cards[i];

            if (i > 0)
            {
                bool bunched = card.Kind != null && card.Kind == cards[i - 1].Kind;
                placeInBunch = bunched ? placeInBunch + 1 : 0;
                z += bunched ? stackSpacing * cardScale : cardSpacing;
            }

            card.TargetZ = z;
            card.TargetDepth = placeInBunch * stackDepth;
        }
    }

    // Puts a card straight into its place, without sliding there.
    private void Snap(Card card)
    {
        card.Z = card.TargetZ;
        card.Depth = card.TargetDepth;
        card.Velocity = 0f;
        card.DepthVelocity = 0f;
        Place(card);
    }

    private void Clear()
    {
        cards.Clear();

        if (row != null)
        {
            Destroy(row.gameObject);
            row = null;
        }

        if (gradientCanvas != null)
        {
            Destroy(gradientCanvas.gameObject);
            gradientCanvas = null;
            gradientGroup = null;
        }
    }

    private GameObject PrefabFor(MonoBehaviour piece)
    {
        GameObject pawnCard = piece is EnemyPawnController ? enemyCardPrefab : playerCardPrefab;

        if (piece.TryGetComponent(out BossPiece _))
        {
            return OrElse(bossCardPrefab, pawnCard);
        }

        // The enemy's Rook, Knight and Bishop are kinds of enemy pawn, so
        // they're all picked out before falling back to the pawn card.
        return piece switch
        {
            PlayerController => kingCardPrefab,
            RookController => OrElse(whiteRookCardPrefab, pawnCard),
            KnightController => OrElse(whiteKnightCardPrefab, pawnCard),
            BishopController => OrElse(whiteBishopCardPrefab, pawnCard),
            EnemyRookController => OrElse(blackRookCardPrefab, pawnCard),
            EnemyKnightController => OrElse(blackKnightCardPrefab, pawnCard),
            EnemyBishopController => OrElse(blackBishopCardPrefab, pawnCard),
            _ => pawnCard
        };
    }

    private static GameObject OrElse(GameObject card, GameObject fallback)
    {
        return card != null ? card : fallback;
    }

    private void Update()
    {
        if (row == null)
        {
            return;
        }

        RemoveDestroyedPieces();

        float target = IsMouseInHoverZone() ? 1f : 0f;
        hover = Mathf.MoveTowards(hover, target, Time.unscaledDeltaTime / transitionTime);
        Apply();
        SlideCards();
    }

    // A piece that's gone from the board loses its card: it breaks apart, and
    // the cards behind it close the gap.
    private void RemoveDestroyedPieces()
    {
        for (int i = cards.Count - 1; i >= 0; i--)
        {
            if (!InitiativeTurnManager.IsInPlay(cards[i].Piece))
            {
                DestroyCard(cards[i].Transform.gameObject);
                cards.RemoveAt(i);
            }
        }
    }

    private void DestroyCard(GameObject card)
    {
        // Rayfire is on the card's parts, not necessarily its root.
        RayfireRigid[] rigids = card.GetComponentsInChildren<RayfireRigid>();

        if (rigids.Length == 0)
        {
            Destroy(card);
            return;
        }

        Vector3 force = card.transform.forward * explosionForce + Vector3.up * explosionUpwardForce;

        foreach (RayfireRigid rigid in rigids)
        {
            rigid.Demolish();

            if (!rigid.HasFragments)
            {
                continue;
            }

            foreach (RayfireRigid fragment in rigid.fragments)
            {
                if (fragment != null && fragment.physics.rb != null)
                {
                    fragment.physics.rb.AddForce(force, ForceMode.Impulse);
                }
            }
        }

        Destroy(card, 5f);
    }

    private Camera uiCamera;

    // The camera that draws the cards' layer (the UI Camera).
    private Camera UICameraTransform(int layer)
    {
        if (uiCamera == null)
        {
            // The UI Camera sits on the cards' own layer; the Main Camera may
            // draw that layer too, but looks down at the board.
            foreach (Camera cam in Camera.allCameras)
            {
                if (cam.name == "UI Camera" || (cam.gameObject.layer == layer && cam != Camera.main))
                {
                    uiCamera = cam;
                    break;
                }
            }

            foreach (Camera cam in Camera.allCameras)
            {
                if (uiCamera != null)
                {
                    break;
                }

                if (cam != Camera.main && (cam.cullingMask & (1 << layer)) != 0)
                {
                    uiCamera = cam;
                    break;
                }
            }
        }

        return uiCamera;
    }

    // Each card eases to its place in the row.
    private void SlideCards()
    {
        Layout();

        foreach (Card card in cards)
        {
            card.Z = Mathf.SmoothDamp(card.Z, card.TargetZ, ref card.Velocity, slideTime, Mathf.Infinity, Time.unscaledDeltaTime);
            card.Depth = Mathf.SmoothDamp(card.Depth, card.TargetDepth, ref card.DepthVelocity, slideTime, Mathf.Infinity, Time.unscaledDeltaTime);
            Place(card);
        }
    }

    // Moves a card's object to where the card has got to.
    private void Place(Card card)
    {
        Vector3 position = card.Origin;
        position.z = card.Z;

        float lift = 0f;
        float push = card.Depth;

        if (card.Arcing)
        {
            float total = Mathf.Abs(card.TargetZ - card.ArcStartZ);
            float progress = total < 0.0001f ? 1f : 1f - Mathf.Abs(card.TargetZ - card.Z) / total;

            if (progress >= 0.999f || progress < 0f)
            {
                card.Arcing = false;
            }
            else
            {
                // Up, and back away from the UI camera so it passes behind the rest.
                float arc = Mathf.Sin(Mathf.PI * progress);
                lift = arcLift * arc;
                push += arcDepth * arc;
            }
        }

        Camera cam = UICameraTransform(card.Transform.gameObject.layer);

        if (cam == null)
        {
            position += Vector3.up * lift;
        }
        else
        {
            Transform camT = cam.transform;
            position += camT.up * lift;

            Vector3 offset = position - camT.position;
            float depth = Vector3.Dot(offset, camT.forward);
            Vector3 lateral = offset - camT.forward * depth;
            float newDepth = depth + push;

            // A perspective camera pulls things further away towards the
            // middle of the screen, so push the card out sideways by the
            // same ratio to keep it on the same line while it goes back.
            if (!cam.orthographic && depth > 0.0001f)
            {
                lateral *= newDepth / depth;
            }

            position = camT.position + camT.forward * newDepth + lateral;
        }

        card.Transform.position = position;
    }

    private bool IsMouseInHoverZone()
    {
        Mouse mouse = Mouse.current;

        if (mouse == null)
        {
            return false;
        }

        Vector2 pointer = mouse.position.ReadValue();

        return pointer.x >= 0f && pointer.x <= Screen.width &&
            pointer.y <= Screen.height && pointer.y >= Screen.height * (1f - hoverZoneHeight);
    }

    private void Apply()
    {
        float eased = Mathf.SmoothStep(0f, 1f, hover);

        // Every card scales about its own centre.
        cardScale = Mathf.Lerp(restingScale, 1f, eased);

        foreach (Card card in cards)
        {
            card.Transform.localScale = card.BaseScale * cardScale;
        }

        if (gradientGroup != null)
        {
            gradientGroup.alpha = eased;
        }
    }

    // A dark band across the top of the screen, drawn by the Main Camera.
    // The cards are drawn afterwards by the UI Camera, so they sit on top of
    // it rather than being darkened by it (which an overlay canvas would do).
    private void BuildGradient()
    {
        if (gradientTexture == null)
        {
            const int height = 64;
            gradientTexture = new Texture2D(1, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            for (int y = 0; y < height; y++)
            {
                // y = 0 is the bottom of the band, which is clear.
                float fromBottom = y / (height - 1f);
                Color color = gradientColor;
                color.a = gradientAlpha * Mathf.SmoothStep(0f, 1f, fromBottom);
                gradientTexture.SetPixel(0, y, color);
            }

            gradientTexture.Apply();
        }

        GameObject canvasObject = new GameObject("Initiative Gradient", typeof(Canvas), typeof(CanvasGroup));
        gradientCanvas = canvasObject.GetComponent<Canvas>();
        gradientGroup = canvasObject.GetComponent<CanvasGroup>();
        gradientGroup.interactable = false;
        gradientGroup.blocksRaycasts = false;

        Camera cam = Camera.main;

        if (cam != null)
        {
            gradientCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            gradientCanvas.worldCamera = cam;
            gradientCanvas.planeDistance = cam.nearClipPlane + 1f;
        }
        else
        {
            gradientCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }

        GameObject band = new GameObject("Gradient", typeof(RectTransform), typeof(RawImage));
        band.transform.SetParent(canvasObject.transform, false);

        RectTransform rect = band.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f - hoverZoneHeight);
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        RawImage image = band.GetComponent<RawImage>();
        image.texture = gradientTexture;
        image.raycastTarget = false;
    }
}
