using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A physical die: it falls, bounces and rolls, and can be picked up and
/// thrown with the mouse (see DiceHand). Put this on the die's mesh object -
/// the Rigidbody and Box Collider are added as the scene starts if it has
/// none of its own.
///
/// A die that starts inside a tray (a surface under it with walls on all four
/// sides, lined up with the world axes) is kept in it, however hard it's
/// thrown - even over the top of the walls. A die that comes to rest leaning
/// on a wall or another die hops, so it always ends up showing one side.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter))]
public class Die : MonoBehaviour
{
    [Header("Physics")]
    [SerializeField, Min(0.01f)] private float mass = 1f;

    [Tooltip("How strongly gravity pulls on the die, as a multiple of normal gravity. The dice are big, so normal gravity looks floaty.")]
    [SerializeField, Min(0.1f)] private float gravityScale = 3f;

    [Tooltip("How much the die bounces, off the tray and off other dice.")]
    [SerializeField, Range(0f, 1f)] private float bounciness = 0.35f;

    [SerializeField, Range(0f, 1f)] private float friction = 0.5f;

    [Header("Face Values")]
    [Tooltip("The number on the side facing the die's own +X direction. The defaults match the Dice mesh.")]
    [SerializeField] private int plusX = 2;
    [SerializeField] private int minusX = 5;
    [SerializeField] private int plusY = 6;
    [SerializeField] private int minusY = 1;
    [SerializeField] private int plusZ = 4;
    [SerializeField] private int minusZ = 3;

    [Header("Waiting To Be Rolled")]
    [Tooltip("Seconds the die takes to fly to its place before a roll.")]
    [SerializeField, Min(0.01f)] private float presentTime = 0.4f;

    [Tooltip("How high the die hops while it waits to be picked up.")]
    [SerializeField, Min(0f)] private float hopHeight = 0.6f;

    [Tooltip("Seconds each of those hops takes.")]
    [SerializeField, Min(0.05f)] private float hopTime = 0.7f;

    // How long a die has to lie still and flat to count as done rolling.
    private const float SettleTime = 0.25f;

    // How close to straight up one of the die's sides has to face for it to
    // count as lying flat (the cosine of the tilt).
    private const float FlatEnough = 0.97f;

    // How long a die has to lie crooked before it hops.
    private const float CrookedTime = 0.4f;

    public static readonly List<Die> All = new();

    private Rigidbody body;
    private BoxCollider box;
    private PhysicsMaterial material;
    private Renderer dieRenderer;

    private Vector3 startPosition;
    private Quaternion startRotation;

    private bool isHeld;
    private Vector3 holdTarget;
    private Vector3 tumble;
    private float followSharpness;
    private float maxFollowSpeed;

    // Set from a throw until the die has settled flat.
    private bool isRolling;
    private float crookedFor;
    private float flatFor;

    // Set while the die is shown waiting to be picked up for a roll: where it
    // flew from and where it hops.
    private bool isPresented;
    private Vector3 presentFrom;
    private Quaternion presentFromRotation;
    private Vector3 presentCenter;
    private Quaternion presentRotation;
    private float presentedFor;

    // Whether a thrown die has come to rest showing a side.
    public bool IsSettled => !isHeld && !isPresented && !isRolling;

    // The number on the side facing up.
    public int Value
    {
        get
        {
            float x = transform.right.y;
            float y = transform.up.y;
            float z = transform.forward.y;

            if (Mathf.Abs(x) >= Mathf.Abs(y) && Mathf.Abs(x) >= Mathf.Abs(z))
            {
                return x > 0f ? plusX : minusX;
            }

            if (Mathf.Abs(y) >= Mathf.Abs(z))
            {
                return y > 0f ? plusY : minusY;
            }

            return z > 0f ? plusZ : minusZ;
        }
    }

    // Half the length of the die's edge, in world units.
    public float HalfSize { get; private set; }

    // The middle of the die. Its own position can be well off to one side.
    public Vector3 Center => body.worldCenterOfMass;

    public Renderer Renderer => dieRenderer;

    // The inside of the walls of the tray the die is kept in. Only meaningful
    // while HasTray is true.
    public bool HasTray { get; private set; }
    public Vector2 TrayMin { get; private set; }
    public Vector2 TrayMax { get; private set; }

    // The height of whatever the die started on.
    public float FloorHeight { get; private set; }

    private void Awake()
    {
        dieRenderer = GetComponent<Renderer>();

        if (!TryGetComponent(out box))
        {
            // Sized to the mesh by Unity as it's added.
            box = gameObject.AddComponent<BoxCollider>();
        }

        material = new PhysicsMaterial("Die")
        {
            bounciness = bounciness,
            dynamicFriction = friction,
            staticFriction = friction,
            bounceCombine = PhysicsMaterialCombine.Maximum
        };
        box.sharedMaterial = material;

        if (!TryGetComponent(out body))
        {
            body = gameObject.AddComponent<Rigidbody>();
        }

        body.mass = mass;
        body.isKinematic = false;
        body.useGravity = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.maxAngularVelocity = 30f;

        Vector3 size = Vector3.Scale(box.size, transform.lossyScale);
        HalfSize = Mathf.Min(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.5f;

        // Stays exactly as it was placed until something touches it.
        body.Sleep();
    }

    private void OnEnable()
    {
        All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
        isHeld = false;
    }

    private void OnDestroy()
    {
        if (material != null)
        {
            Destroy(material);
        }
    }

    private void Start()
    {
        startPosition = transform.position;
        startRotation = transform.rotation;
        FindTray();
        DiceHand.EnsureExists();
    }

    // Looks for the surface under the die, then for walls around it.
    private void FindTray()
    {
        Vector3 center = box.bounds.center;
        FloorHeight = center.y - HalfSize;

        RaycastHit[] below = Physics.RaycastAll(center, Vector3.down, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        System.Array.Sort(below, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in below)
        {
            if (hit.collider.GetComponentInParent<Die>() != null)
            {
                continue;
            }

            Collider surface = hit.collider;
            FloorHeight = hit.point.y;

            // Low down, just over the floor, so even a shallow wall is found.
            Vector3 probe = new(center.x, FloorHeight + HalfSize * 0.5f, center.z);

            if (TryFindWall(surface, probe, Vector3.left, out Vector3 left) &&
                TryFindWall(surface, probe, Vector3.right, out Vector3 right) &&
                TryFindWall(surface, probe, Vector3.back, out Vector3 back) &&
                TryFindWall(surface, probe, Vector3.forward, out Vector3 front))
            {
                HasTray = true;
                TrayMin = new Vector2(left.x, back.z);
                TrayMax = new Vector2(right.x, front.z);
            }

            return;
        }
    }

    private static bool TryFindWall(Collider tray, Vector3 from, Vector3 direction, out Vector3 point)
    {
        bool found = tray.Raycast(new Ray(from, direction), out RaycastHit hit, 200f);
        point = hit.point;
        return found;
    }

    // Takes the die into the air: it stops falling and goes wherever HoldAt
    // says, tumbling as it does.
    public void PickUp(float sharpness, float maxSpeed, float tumbleSpeed)
    {
        StopPresenting();
        isHeld = true;
        isRolling = false;
        holdTarget = Center;
        followSharpness = sharpness;
        maxFollowSpeed = maxSpeed;
        tumble = Random.onUnitSphere * tumbleSpeed;

        body.useGravity = false;
        body.WakeUp();
    }

    public void HoldAt(Vector3 target)
    {
        holdTarget = target;
    }

    // Lets go of the die, sending it off at the given speed and spin.
    public void Throw(Vector3 velocity, Vector3 spin)
    {
        isHeld = false;
        isRolling = true;
        crookedFor = 0f;
        flatFor = 0f;

        body.useGravity = true;
        body.linearVelocity = velocity;
        body.angularVelocity = spin;
        body.WakeUp();
    }

    // Flies the die to a spot, its middle ending up at center with the given
    // number on top, and keeps it hopping there until it's picked up or
    // StopPresenting is called. Nothing pushes it around meanwhile.
    public void Present(Vector3 center, int number)
    {
        isHeld = false;
        isRolling = false;

        // Off the transform: while the die is being shown, the body's own
        // idea of where its middle is can lag behind.
        presentFrom = transform.TransformPoint(box.center);
        presentFromRotation = transform.rotation;
        presentCenter = center;
        presentRotation = Quaternion.FromToRotation(DirectionOf(number), Vector3.up);
        presentedFor = 0f;

        if (!isPresented)
        {
            isPresented = true;

            // A kinematic body doesn't support the continuous mode.
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
        }
    }

    // Hands the die back to physics, from wherever it has got to.
    public void StopPresenting()
    {
        if (!isPresented)
        {
            return;
        }

        isPresented = false;

        body.isKinematic = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.position = transform.position;
        body.rotation = transform.rotation;
        body.useGravity = true;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.WakeUp();
    }

    // The die's own direction that the number's side faces.
    private Vector3 DirectionOf(int number)
    {
        if (number == plusX) return Vector3.right;
        if (number == minusX) return Vector3.left;
        if (number == plusY) return Vector3.up;
        if (number == minusY) return Vector3.down;
        return number == plusZ ? Vector3.forward : Vector3.back;
    }

    private void Update()
    {
        if (!isPresented)
        {
            return;
        }

        presentedFor += Time.deltaTime;

        float travel = Mathf.Clamp01(presentedFor / presentTime);
        float eased = Mathf.SmoothStep(0f, 1f, travel);
        Quaternion rotation = Quaternion.Slerp(presentFromRotation, presentRotation, eased);
        Vector3 center = Vector3.Lerp(presentFrom, presentCenter, eased);

        if (travel < 1f)
        {
            // Over anything in the way, rather than through it.
            center.y += Mathf.Sin(Mathf.PI * travel) * HalfSize * 2f;
        }
        else
        {
            center.y += Mathf.Abs(Mathf.Sin(Mathf.PI * (presentedFor - presentTime) / hopTime)) * hopHeight;
        }

        // The die's position can be well off to one side of its middle.
        transform.SetPositionAndRotation(center - rotation * Vector3.Scale(box.center, transform.lossyScale), rotation);
    }

    private void FixedUpdate()
    {
        if (isPresented)
        {
            return;
        }

        if (isHeld)
        {
            body.linearVelocity = Vector3.ClampMagnitude((holdTarget - Center) * followSharpness, maxFollowSpeed);
            body.angularVelocity = tumble;
        }
        else
        {
            bool still = body.IsSleeping() ||
                (body.linearVelocity.sqrMagnitude < 0.04f && body.angularVelocity.sqrMagnitude < 0.04f);

            // Not while it's lying still: pushing it then would keep it from
            // ever going to sleep.
            if (!still)
            {
                body.AddForce(Physics.gravity * (gravityScale - 1f), ForceMode.Acceleration);
            }

            SettleFlat(still);
        }

        StayInTray();

        // Fallen through, or off the edge of, whatever it was on.
        if (Center.y < FloorHeight - 20f)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = startPosition + Vector3.up * HalfSize;
            body.rotation = startRotation;
        }
    }

    // A thrown die that stops without a side facing up gets another go.
    private void SettleFlat(bool still)
    {
        if (!isRolling || !still)
        {
            crookedFor = 0f;
            flatFor = 0f;
            return;
        }

        if (IsFlat())
        {
            flatFor += Time.fixedDeltaTime;
            isRolling = flatFor < SettleTime;
            return;
        }

        flatFor = 0f;
        crookedFor += Time.fixedDeltaTime;

        if (crookedFor < CrookedTime)
        {
            return;
        }

        crookedFor = 0f;

        // Up, and towards the middle of the tray, away from the wall that's
        // most likely propping it up.
        Vector3 push = Vector3.up * 8f;

        if (HasTray)
        {
            Vector2 middle = (TrayMin + TrayMax) * 0.5f;
            Vector3 inwards = new(middle.x - Center.x, 0f, middle.y - Center.z);
            push += Vector3.ClampMagnitude(inwards, 3f);
        }

        body.linearVelocity = push;
        body.angularVelocity = Random.onUnitSphere * 6f;
        body.WakeUp();
    }

    private bool IsFlat()
    {
        float x = Mathf.Abs(transform.right.y);
        float y = Mathf.Abs(transform.up.y);
        float z = Mathf.Abs(transform.forward.y);
        return Mathf.Max(x, y, z) >= FlatEnough;
    }

    // Invisible walls above the real ones: a die heading out of its tray
    // bounces back in.
    private void StayInTray()
    {
        if (!HasTray || body.IsSleeping())
        {
            return;
        }

        // A touch less than half the die, so this never argues with the real
        // walls while the die is resting against one.
        float margin = HalfSize * 0.95f;
        Vector3 center = Center;
        Vector3 velocity = body.linearVelocity;
        Vector3 shift = Vector3.zero;

        if (center.x < TrayMin.x + margin)
        {
            shift.x = TrayMin.x + margin - center.x;
            velocity.x = Mathf.Abs(velocity.x) * bounciness;
        }
        else if (center.x > TrayMax.x - margin)
        {
            shift.x = TrayMax.x - margin - center.x;
            velocity.x = -Mathf.Abs(velocity.x) * bounciness;
        }

        if (center.z < TrayMin.y + margin)
        {
            shift.z = TrayMin.y + margin - center.z;
            velocity.z = Mathf.Abs(velocity.z) * bounciness;
        }
        else if (center.z > TrayMax.y - margin)
        {
            shift.z = TrayMax.y - margin - center.z;
            velocity.z = -Mathf.Abs(velocity.z) * bounciness;
        }

        if (shift != Vector3.zero)
        {
            body.position += shift;
            body.linearVelocity = velocity;
        }
    }
}
