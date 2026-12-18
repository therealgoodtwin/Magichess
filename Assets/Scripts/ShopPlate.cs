using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

/// <summary>
/// Put on a plate of the Merchant Stand. When the scene starts it picks one
/// of its Items, weighted by rarity, and shows it over the plate, turning and
/// bobbing, with its cost and the currency above it facing the camera.
///
/// What's shown is only a model: the prefab's scripts, colliders and physics
/// are stripped from the copy, so a pawn on a plate doesn't act as a piece.
/// </summary>
public class ShopPlate : MonoBehaviour
{
    public enum Rarity { Common, Uncommon, Rare, Legendary }

    [Serializable]
    public class Item
    {
        [Tooltip("The pawn or spell prefab to showcase.")]
        public GameObject prefab;

        [Tooltip("Spells only: the Spell prefab (the one with the Spell script) that a piece is given when this is bought. Prefab above is just what is shown. Leave empty for a pawn.")]
        public Spell spell;

        [Tooltip("The least it can cost. The price is picked at random between this and Max Cost, both included.")]
        [UnityEngine.Serialization.FormerlySerializedAs("cost")]
        [Min(0)] public int minCost = 1;

        [Tooltip("The most it can cost. Set it the same as Min Cost (or lower) for a fixed price.")]
        [Min(0)] public int maxCost = 1;

        public Rarity rarity = Rarity.Common;

        [Tooltip("Multiplies the prefab's own size while it's on the plate.")]
        public float scale = 1f;
    }

    [Header("What This Plate Can Sell")]
    [SerializeField] private List<Item> items = new();

    [Header("How Often Each Rarity Comes Up")]
    [Tooltip("These are relative to each other, and apply to each item of that rarity. With one Common at 60 and one Rare at 12, the Common is 5 times as likely.")]
    [SerializeField, Min(0f)] private float commonWeight = 60f;
    [SerializeField, Min(0f)] private float uncommonWeight = 25f;
    [SerializeField, Min(0f)] private float rareWeight = 12f;
    [SerializeField, Min(0f)] private float legendaryWeight = 3f;

    [Header("Item")]
    [Tooltip("Gap between the top of the plate and the bottom of the item, at the lowest point of its float.")]
    [SerializeField] private float itemGap = 0.15f;

    [Tooltip("Degrees turned per second around the Y axis.")]
    [SerializeField] private float spinSpeed = 40f;

    [Tooltip("How far above and below its resting height it floats, in world units.")]
    [SerializeField, Min(0f)] private float floatHeight = 0.15f;

    [Tooltip("Seconds for one full float, up and back down again.")]
    [SerializeField, Min(0.01f)] private float floatDuration = 4f;

    [Header("Price")]
    [Tooltip("The currency shown next to the cost (the Blue Orb).")]
    [SerializeField] private GameObject currencyPrefab;

    [Tooltip("Gap between the top of the item, at the highest point of its float, and the middle of the price.")]
    [SerializeField] private float priceGap = 0.4f;

    [SerializeField, Min(0.1f)] private float fontSize = 6f;
    [SerializeField] private Color textColor = Color.white;

    [Tooltip("Left empty, TextMeshPro's default font is used.")]
    [SerializeField] private TMP_FontAsset font;

    [Tooltip("Some fonts' materials shade the letters with a fake light (Bevel), which turns white text gray. On, this switches that off for the price - on this plate only, the font itself isn't changed.")]
    [SerializeField] private bool flatText = true;

    [Header("Price Feedback (set by the Shop Tile in front of this plate)")]
    [Tooltip("The price's colour when the player can afford it.")]
    [SerializeField] private Color affordableColor = new Color(0.25f, 1f, 0.3f, 1f);

    [Tooltip("The price's colour when the player can't afford it.")]
    [SerializeField] private Color unaffordableColor = new Color(1f, 0.2f, 0.2f, 1f);

    [Tooltip("How high the price hops while it can be afforded, in world units.")]
    [SerializeField, Min(0f)] private float hopHeight = 0.15f;

    [Tooltip("Hops per second.")]
    [SerializeField, Min(0.1f)] private float hopsPerSecond = 2f;

    [Tooltip("How far the price shakes to each side when it can't be afforded, in world units.")]
    [SerializeField, Min(0f)] private float shakeDistance = 0.12f;

    [Tooltip("Seconds the shake lasts, once.")]
    [SerializeField, Min(0.05f)] private float shakeDuration = 0.4f;

    [Tooltip("Width of the currency model next to the number, in world units.")]
    [SerializeField, Min(0.01f)] private float currencySize = 0.4f;

    [Tooltip("Space between the number and the currency.")]
    [SerializeField] private float currencySpacing = 0.1f;

    // What this plate rolled, or null if it has nothing to sell.
    public Item Current { get; private set; }

    // The price rolled for Current.
    public int CurrentCost { get; private set; }

    private Transform display;
    private Transform itemAnchor;
    private Transform price;

    // Inside price: what hops and shakes, so the price itself can keep
    // facing the camera.
    private Transform priceContent;
    private TextMeshPro costText;
    private bool isHopping;
    private float shakeLeft;
    private Vector3 restPosition;
    private float phase;
    private Camera viewCamera;

    private void Start()
    {
        Show(Roll());
    }

    // Puts the given item on the plate, replacing what's there. Null empties it.
    public void Show(Item item)
    {
        Clear();

        Current = item;
        CurrentCost = 0;

        if (item == null || item.prefab == null)
        {
            Current = null;
            return;
        }

        // Not a child of the plate, so the plate's scale doesn't stretch it.
        display = new GameObject($"{name} Display").transform;
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(display.gameObject, gameObject.scene);

        Vector3 top = FindTop();

        itemAnchor = new GameObject("Item").transform;
        itemAnchor.SetParent(display, false);
        itemAnchor.position = top;

        GameObject model = CreateModel(item.prefab, itemAnchor, item.scale);
        float height = 0f;

        if (TryGetBounds(model, out Bounds bounds))
        {
            // Centred over the plate whatever the prefab's pivot, so it
            // turns on the spot.
            model.transform.position += new Vector3(top.x - bounds.center.x, top.y - bounds.min.y, top.z - bounds.center.z);
            height = bounds.size.y;
        }

        restPosition = top + Vector3.up * (itemGap + floatHeight);
        itemAnchor.position = restPosition;
        phase = Random.value * Mathf.PI * 2f;

        CurrentCost = Random.Range(item.minCost, Mathf.Max(item.minCost, item.maxCost) + 1);
        price = CreatePrice(CurrentCost);
        price.position = restPosition + Vector3.up * (height + floatHeight + priceGap);
    }

    public bool HasItem => Current != null && display != null;

    // Takes the item off the plate: the model, the price and all.
    public void Clear()
    {
        if (display != null)
        {
            Destroy(display.gameObject);
        }

        display = null;
        itemAnchor = null;
        price = null;
        priceContent = null;
        costText = null;
        isHopping = false;
        shakeLeft = 0f;
        Current = null;
        CurrentCost = 0;
    }

    // The price turns green and hops: it can be afforded.
    public void ShowAffordable()
    {
        SetPriceColor(affordableColor);
        isHopping = true;
        shakeLeft = 0f;
    }

    // The price turns red and shakes from side to side, once.
    public void ShowUnaffordable()
    {
        SetPriceColor(unaffordableColor);
        isHopping = false;
        shakeLeft = shakeDuration;
    }

    // Back to the price's normal colour, standing still.
    public void ResetPrice()
    {
        SetPriceColor(textColor);
        isHopping = false;
        shakeLeft = 0f;

        if (priceContent != null)
        {
            priceContent.localPosition = Vector3.zero;
        }
    }

    private void SetPriceColor(Color color)
    {
        if (costText != null)
        {
            costText.color = color;
        }
    }

    // The middle of the item's model, wherever it is in its float.
    public Vector3 ItemCenter
    {
        get
        {
            if (itemAnchor == null)
            {
                return transform.position;
            }

            return TryGetBounds(itemAnchor.gameObject, out Bounds bounds) ? bounds.center : itemAnchor.position;
        }
    }

    // Whether a ray (a click) passes through the plate, the item or the price.
    public bool IsHitBy(Ray ray)
    {
        if (display == null)
        {
            return false;
        }

        if (TryGetBounds(gameObject, out Bounds plateBounds) && plateBounds.IntersectRay(ray))
        {
            return true;
        }

        if (itemAnchor != null && TryGetBounds(itemAnchor.gameObject, out Bounds itemBounds) && itemBounds.IntersectRay(ray))
        {
            return true;
        }

        if (price == null)
        {
            return false;
        }

        bool found = false;
        Bounds priceBounds = default;

        foreach (Renderer part in price.GetComponentsInChildren<Renderer>())
        {
            // Not the orb's particle effect, which reaches well past it.
            if (part is ParticleSystemRenderer)
            {
                continue;
            }

            if (found)
            {
                priceBounds.Encapsulate(part.bounds);
            }
            else
            {
                priceBounds = part.bounds;
                found = true;
            }
        }

        return found && priceBounds.IntersectRay(ray);
    }

    // A see-through copy of the item's model, for showing where it would go.
    // Its own size, and not hovering. Destroy it when done.
    public GameObject CreateGhost(float alpha)
    {
        if (Current == null || Current.prefab == null)
        {
            return null;
        }

        GameObject ghost = CreateModel(Current.prefab, null, 1f);
        Shader fade = Shader.Find("Standard");

        foreach (Renderer part in ghost.GetComponentsInChildren<Renderer>(true))
        {
            if (part is ParticleSystemRenderer)
            {
                part.enabled = false;
                continue;
            }

            Material[] materials = part.materials;

            for (int i = 0; i < materials.Length; i++)
            {
                Material source = materials[i];
                Color tint = source != null && source.HasProperty("_Color") ? source.color : Color.white;
                tint.a = alpha;

                if (fade == null)
                {
                    materials[i] = new Material(source) { color = tint };
                    continue;
                }

                Material see = new Material(fade);
                see.SetFloat("_Mode", 3f);
                see.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                see.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                see.SetInt("_ZWrite", 0);
                see.DisableKeyword("_ALPHATEST_ON");
                see.EnableKeyword("_ALPHABLEND_ON");
                see.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                see.renderQueue = 3000;
                see.color = tint;

                if (source != null && source.HasProperty("_MainTex"))
                {
                    see.mainTexture = source.mainTexture;
                }

                materials[i] = see;
            }

            part.materials = materials;
        }

        return ghost;
    }

    private void UpdatePriceMotion()
    {
        if (priceContent == null)
        {
            return;
        }

        Vector3 offset = Vector3.zero;

        if (isHopping)
        {
            offset.y = Mathf.Abs(Mathf.Sin(Time.time * Mathf.PI * hopsPerSecond)) * hopHeight;
        }

        if (shakeLeft > 0f)
        {
            shakeLeft = Mathf.Max(0f, shakeLeft - Time.deltaTime);

            // Three swings, settling as it runs out.
            float left = shakeLeft / shakeDuration;
            offset.x = Mathf.Sin((1f - left) * Mathf.PI * 6f) * shakeDistance * left;
        }

        // The price faces the camera, so its own x and y are the screen's.
        priceContent.localPosition = offset;
    }

    private void Update()
    {
        UpdatePriceMotion();

        if (display == null || itemAnchor == null)
        {
            return;
        }

        itemAnchor.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);

        float wave = Mathf.Sin(Time.time * Mathf.PI * 2f / floatDuration + phase);
        itemAnchor.position = restPosition + Vector3.up * (wave * floatHeight);
    }

    private void LateUpdate()
    {
        if (price == null)
        {
            return;
        }

        if (viewCamera == null)
        {
            viewCamera = Camera.main;
        }

        if (viewCamera != null)
        {
            price.rotation = viewCamera.transform.rotation;
        }
    }

    private void OnDestroy()
    {
        if (display != null)
        {
            Destroy(display.gameObject);
        }
    }

    private Item Roll()
    {
        float total = 0f;

        foreach (Item item in items)
        {
            total += WeightOf(item);
        }

        float roll = Random.value * total;
        Item last = null;

        foreach (Item item in items)
        {
            float weight = WeightOf(item);

            if (weight <= 0f)
            {
                continue;
            }

            last = item;
            roll -= weight;

            if (roll < 0f)
            {
                break;
            }
        }

        return last;
    }

    private float WeightOf(Item item)
    {
        if (item == null || item.prefab == null)
        {
            return 0f;
        }

        return item.rarity switch
        {
            Rarity.Uncommon => uncommonWeight,
            Rarity.Rare => rareWeight,
            Rarity.Legendary => legendaryWeight,
            _ => commonWeight,
        };
    }

    private Vector3 FindTop()
    {
        if (TryGetBounds(gameObject, out Bounds bounds))
        {
            return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
        }

        return transform.position;
    }

    private Transform CreatePrice(int cost)
    {
        Transform root = new GameObject("Price").transform;
        root.SetParent(display, false);

        // What's shown is one step down from root, so root can keep turning
        // to the camera while this hops and shakes.
        Transform content = new GameObject("Content").transform;
        content.SetParent(root, false);
        priceContent = content;

        TextMeshPro text = new GameObject("Cost").AddComponent<TextMeshPro>();
        text.transform.SetParent(content, false);
        costText = text;

        if (font != null)
        {
            text.font = font;
        }

        if (flatText)
        {
            // fontMaterial is this text's own copy, so the font asset is left alone.
            text.fontMaterial.DisableKeyword("BEVEL_ON");
        }

        text.text = cost.ToString();
        text.fontSize = fontSize;
        text.color = textColor;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;

        if (currencyPrefab == null)
        {
            return root;
        }

        // The number and the currency side by side, centred as a pair.
        float textWidth = text.GetPreferredValues(text.text).x;
        float totalWidth = textWidth + currencySpacing + currencySize;
        text.transform.localPosition = Vector3.right * ((textWidth - totalWidth) * 0.5f);

        GameObject currency = CreateModel(currencyPrefab, content, 1f);

        // Sized by its main mesh alone, so effects around it don't count.
        Renderer body = currency.GetComponent<Renderer>();
        float width = body != null ? body.bounds.size.x : 0f;

        if (width > 0.0001f)
        {
            currency.transform.localScale *= currencySize / width;
        }

        currency.transform.localPosition = Vector3.right * ((totalWidth - currencySize) * 0.5f);
        return root;
    }

    private GameObject CreateModel(GameObject prefab, Transform parent, float scale) =>
        BuildModel(prefab, parent, scale, gameObject.layer);

    // A copy of the prefab with only its looks left, on the given layer.
    public static GameObject BuildModel(GameObject prefab, Transform parent, float scale, int layer)
    {
        // Built under a switched-off object, so none of its scripts wake up
        // before they're removed.
        GameObject holder = new GameObject("Holder");
        holder.SetActive(false);

        GameObject model = Instantiate(prefab, holder.transform);
        model.name = prefab.name;

        StripAll<MonoBehaviour>(model);
        StripAll<Joint>(model);
        StripAll<Collider>(model);
        StripAll<Rigidbody>(model);
        StripAll<AudioSource>(model);

        foreach (Transform part in model.GetComponentsInChildren<Transform>(true))
        {
            // Some prefabs are on a layer only a UI camera draws.
            part.gameObject.layer = layer;
        }

        model.transform.SetParent(parent, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localScale = prefab.transform.localScale * scale;
        model.SetActive(true);
        Destroy(holder);
        return model;
    }

    // Removes every T, leaving any that another component requires until
    // that component has gone.
    private static void StripAll<T>(GameObject root) where T : Component
    {
        bool removedAny = true;

        while (removedAny)
        {
            removedAny = false;

            foreach (T component in root.GetComponentsInChildren<T>(true))
            {
                // ProBuilder shapes own their meshes: removing the component
                // deletes the mesh with it, leaving the model invisible.
                if (component == null || IsProBuilder(component) || IsRequiredByAnother(component))
                {
                    continue;
                }

                DestroyImmediate(component);
                removedAny = true;
            }
        }
    }

    private static bool IsProBuilder(Component component)
    {
        string ns = component.GetType().Namespace;
        return ns != null && ns.StartsWith("UnityEngine.ProBuilder");
    }

    private static bool IsRequiredByAnother(Component component)
    {
        Type type = component.GetType();

        foreach (Component other in component.GetComponents<Component>())
        {
            if (other == null || other == component)
            {
                continue;
            }

            foreach (RequireComponent require in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
            {
                if (Matches(require.m_Type0, type) || Matches(require.m_Type1, type) || Matches(require.m_Type2, type))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Matches(Type required, Type type) =>
        required != null && required.IsAssignableFrom(type);

    // The space the object's meshes take up. Particles and the like are left out.
    public static bool TryGetBounds(GameObject root, out Bounds bounds)
    {
        bounds = default;
        bool found = false;

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer) || renderer.TryGetComponent(out TMP_Text _))
            {
                continue;
            }

            if (found)
            {
                bounds.Encapsulate(renderer.bounds);
            }
            else
            {
                bounds = renderer.bounds;
                found = true;
            }
        }

        return found;
    }

#if UNITY_EDITOR
    // Fills in the Blue Orb when the script is first added to a plate.
    private void Reset()
    {
        currencyPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Blue Orb.prefab");
    }
#endif
}
