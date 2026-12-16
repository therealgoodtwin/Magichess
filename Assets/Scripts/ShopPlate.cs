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
        if (display != null)
        {
            Destroy(display.gameObject);
        }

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

    private void Update()
    {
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

        TextMeshPro text = new GameObject("Cost").AddComponent<TextMeshPro>();
        text.transform.SetParent(root, false);

        if (font != null)
        {
            text.font = font;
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

        GameObject currency = CreateModel(currencyPrefab, root, 1f);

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

    // A copy of the prefab with only its looks left.
    private GameObject CreateModel(GameObject prefab, Transform parent, float scale)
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
            part.gameObject.layer = gameObject.layer;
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
                if (component == null || IsRequiredByAnother(component))
                {
                    continue;
                }

                DestroyImmediate(component);
                removedAny = true;
            }
        }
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
    private static bool TryGetBounds(GameObject root, out Bounds bounds)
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
