using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The mouse's hold on the dice (see Die):
///
/// 1. Hold the left button and drag a window: the dice it touches are
///    selected. Clicking a single die selects just that one.
/// 2. Hold the left button on a selected die: every selected die lifts into
///    the air, bunched around the mouse, and follows it.
/// 3. Let go: they're thrown the way the mouse was moving, and roll to a stop.
///
/// It also runs the rolls the game asks for, such as for a spell (see
/// PrepareRoll): every die flies to the middle of the tray and hops there
/// showing 1, then, once AwaitRoll is called, holding any one of them picks
/// them all up, and their total is reported when they've stopped. They can be
/// window-selected while they hop, but only all together.
///
/// There's no need to put this in a scene - the first die makes one. Add it to
/// an object (the Manager, say) only to change its settings.
/// </summary>
public class DiceHand : MonoBehaviour
{
    [Header("Holding")]
    [Tooltip("How high above the tray floor the middles of held dice float.")]
    [SerializeField, Min(0f)] private float liftHeight = 4f;

    [Tooltip("The gap between neighbouring held dice, as a multiple of a die's width.")]
    [SerializeField, Min(1f)] private float heldSpacing = 1.25f;

    [Tooltip("How tightly held dice keep up with the mouse: higher is snappier.")]
    [SerializeField, Min(1f)] private float followSharpness = 15f;

    [Tooltip("The fastest a held die moves to catch up with the mouse, in units per second.")]
    [SerializeField, Min(1f)] private float maxFollowSpeed = 60f;

    [Tooltip("How fast held dice tumble, in radians per second.")]
    [SerializeField, Min(0f)] private float tumbleSpeed = 8f;

    [Header("Throwing")]
    [Tooltip("Speed of a throw, as a multiple of how fast the mouse was moving the dice.")]
    [SerializeField, Min(0f)] private float throwStrength = 1f;

    [Tooltip("The fastest a die can be thrown, in units per second.")]
    [SerializeField, Min(0f)] private float maxThrowSpeed = 35f;

    [Tooltip("How much random spin a die leaves the hand with, in radians per second.")]
    [SerializeField, Min(0f)] private float throwSpin = 12f;

    [Header("Rolls")]
    [Tooltip("The gap between the middles of the dice waiting to be rolled, as a multiple of a die's width.")]
    [SerializeField, Min(1f)] private float waitingSpacing = 1.6f;

    [Tooltip("Seconds the dice have to be held for letting go to count as a roll. Any shorter and they go back to waiting.")]
    [SerializeField, Min(0f)] private float minimumHoldTime = 0.25f;

    [Tooltip("Seconds between the dice stopping and the result counting, so it can be read.")]
    [SerializeField, Min(0f)] private float resultPause = 0.6f;

    [Tooltip("Seconds after a throw at which the result counts even if a die still hasn't stopped.")]
    [SerializeField, Min(1f)] private float rollTimeLimit = 10f;

    [Header("Selection")]
    [SerializeField] private Color windowFill = new(0.3f, 0.8f, 1f, 0.2f);
    [SerializeField] private Color outline = new(0.3f, 0.9f, 1f, 1f);

    // How far, in pixels, the mouse has to move for a press to be a window
    // being dragged rather than a click.
    private const float DragThreshold = 6f;

    // The mouse movement this recent, in seconds, is what a throw goes by.
    private const float ThrowMemory = 0.1f;

    private enum State
    {
        Idle,
        Selecting,
        Holding
    }

    private enum RollStage
    {
        None,

        // The dice are hopping in the middle of the tray, not yet to be
        // touched.
        Shown,

        // They can be picked up and thrown.
        Waiting,

        // In the air, or rolling.
        Thrown
    }

    private struct Sample
    {
        public Vector3 Point;
        public float Time;
    }

    private static DiceHand instance;

    private State state;
    private readonly List<Die> selected = new();

    private Vector2 windowStart;
    private Vector2 windowEnd;
    private Die pressedDie;

    // While holding: each selected die's place around the mouse, the die that
    // was grabbed, and where the mouse has been lately.
    private readonly List<Vector3> offsets = new();
    private readonly List<Sample> samples = new();
    private Die grabbed;
    private Vector3 anchor;

    // The roll the game has asked for, if any: the dice in it, what to tell
    // the total to, and the timing of the throw.
    private RollStage rollStage;
    private readonly List<Die> rollDice = new();
    private System.Action<int> onRolled;
    private float pickedUpAt;
    private float thrownAt;
    private float settledFor;

    // True from the moment the dice of a roll are thrown until its result is
    // in: too late to call it off.
    public static bool IsRollThrown => instance != null && instance.rollStage == RollStage.Thrown;

    // Moves every die to the middle of the tray, 1 facing up, to hop there.
    // They can't be picked up until AwaitRoll is called. False if there are
    // no dice to roll.
    public static bool PrepareRoll()
    {
        if (instance == null || Die.All.Count == 0)
        {
            return false;
        }

        instance.ShowDice();
        return true;
    }

    // Lets the player pick up and throw the dice shown by PrepareRoll. onDone
    // is given their total once they've stopped.
    public static void AwaitRoll(System.Action<int> onDone)
    {
        if (instance == null || instance.rollStage != RollStage.Shown)
        {
            return;
        }

        instance.onRolled = onDone;
        instance.rollStage = RollStage.Waiting;
    }

    // Calls off the roll, leaving the dice to drop where they are. Nothing is
    // told a result.
    public static void CancelRoll()
    {
        if (instance == null || instance.rollStage == RollStage.None)
        {
            return;
        }

        if (instance.state == State.Holding)
        {
            instance.Release();
        }

        foreach (Die die in instance.rollDice)
        {
            if (die != null)
            {
                die.StopPresenting();
            }
        }

        instance.EndRoll();
    }

    private void ShowDice()
    {
        if (state == State.Holding)
        {
            Release();
        }

        state = State.Idle;
        selected.Clear();
        onRolled = null;
        rollDice.Clear();
        rollDice.AddRange(Die.All);
        PresentDice();
    }

    // A row across the screen, centred in the tray.
    private void PresentDice()
    {
        rollStage = RollStage.Shown;

        // Any die with a tray says where it is; without one, they gather
        // where they are.
        Die inTray = rollDice.Find(die => die.HasTray);
        Vector3 middle = Vector3.zero;

        if (inTray != null)
        {
            Vector2 center = (inTray.TrayMin + inTray.TrayMax) * 0.5f;
            middle = new Vector3(center.x, inTray.FloorHeight, center.y);
        }
        else
        {
            foreach (Die die in rollDice)
            {
                middle += die.Center / rollDice.Count;
            }

            middle.y = rollDice[0].FloorHeight;
        }

        // Whichever world axis runs closest to across the screen.
        Camera cam = Camera.main;
        Vector3 across = Vector3.right;

        if (cam != null)
        {
            Vector3 right = cam.transform.right;
            across = Mathf.Abs(right.x) >= Mathf.Abs(right.z)
                ? new Vector3(Mathf.Sign(right.x), 0f, 0f)
                : new Vector3(0f, 0f, Mathf.Sign(right.z));
        }

        for (int i = 0; i < rollDice.Count; i++)
        {
            Die die = rollDice[i];
            float place = i - (rollDice.Count - 1) * 0.5f;
            Vector3 center = middle + across * (place * die.HalfSize * 2f * waitingSpacing);
            center.y = middle.y + die.HalfSize;
            die.Present(center, 1);
        }
    }

    // Watches a thrown roll until the dice have stopped.
    private void WatchRoll()
    {
        rollDice.RemoveAll(die => die == null || !die.isActiveAndEnabled);

        bool settled = rollDice.TrueForAll(die => die.IsSettled);
        settledFor = settled ? settledFor + Time.deltaTime : 0f;

        if (settledFor < resultPause && Time.time - thrownAt < rollTimeLimit)
        {
            return;
        }

        int total = 0;

        foreach (Die die in rollDice)
        {
            total += die.Value;
        }

        System.Action<int> done = onRolled;
        EndRoll();
        done?.Invoke(total);
    }

    private void EndRoll()
    {
        rollStage = RollStage.None;
        selected.RemoveAll(rollDice.Contains);
        rollDice.Clear();
        onRolled = null;
    }

    public static void EnsureExists()
    {
        if (instance == null)
        {
            instance = FindFirstObjectByType<DiceHand>();
        }

        if (instance == null)
        {
            instance = new GameObject("Dice Hand").AddComponent<DiceHand>();
        }
    }

    private void Awake()
    {
        instance = this;
    }

    private void OnDisable()
    {
        if (state == State.Holding)
        {
            Release();
        }

        state = State.Idle;
        selected.Clear();
        EndRoll();
    }

    private void Update()
    {
        if (rollStage == RollStage.Thrown)
        {
            WatchRoll();
        }

        Mouse mouse = Mouse.current;
        Camera cam = Camera.main;

        if (mouse == null || cam == null)
        {
            return;
        }

        selected.RemoveAll(die => die == null || !die.isActiveAndEnabled);
        Vector2 pointer = mouse.position.ReadValue();

        switch (state)
        {
            case State.Idle:
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    Press(cam, pointer);
                }

                break;

            case State.Selecting:
                windowEnd = pointer;
                UpdateSelection(cam);

                if (!mouse.leftButton.isPressed)
                {
                    state = State.Idle;
                }

                break;

            case State.Holding:
                if (selected.Count == 0)
                {
                    state = State.Idle;
                }
                else if (mouse.leftButton.isPressed)
                {
                    Carry(cam, pointer);
                }
                else
                {
                    Release();
                }

                break;
        }
    }

    // A press picks up the selection if it lands on one of its dice, and
    // otherwise starts a selection window, wherever on screen it is. Only
    // menu buttons and windows, and scene transitions, are left alone.
    private void Press(Camera cam, Vector2 pointer)
    {
        if (ScreenWipe.IsBusy || NormalWinCondition.IsWon || SettingsWindowController.IsPointerOverUI(pointer))
        {
            return;
        }

        Die die = null;

        if (Physics.Raycast(cam.ScreenPointToRay(pointer), out RaycastHit hit, Mathf.Infinity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            die = hit.collider.GetComponentInParent<Die>();
        }

        bool inRoll = die != null && rollDice.Contains(die);

        // Holding any one die of a roll picks up the lot - once it's time to.
        // Until then, a press on one starts a window like any other.
        if (inRoll && rollStage == RollStage.Waiting)
        {
            selected.Clear();
            selected.AddRange(rollDice);
            PickUp(cam, pointer, die);
            return;
        }

        if (die != null && !inRoll && selected.Contains(die))
        {
            PickUp(cam, pointer, die);
            return;
        }

        pressedDie = die;
        windowStart = pointer;
        windowEnd = pointer;
        state = State.Selecting;
        UpdateSelection(cam);
    }

    private void UpdateSelection(Camera cam)
    {
        selected.Clear();

        if ((windowEnd - windowStart).magnitude < DragThreshold)
        {
            if (pressedDie != null)
            {
                selected.Add(pressedDie);
            }
        }
        else
        {
            Rect window = RectBetween(windowStart, windowEnd);

            foreach (Die die in Die.All)
            {
                if (TryGetScreenRect(cam, die, out Rect area) && window.Overlaps(area))
                {
                    selected.Add(die);
                }
            }
        }

        KeepRollWhole();
    }

    // The dice of a roll are only ever selected together: touching one selects
    // them all. Once thrown, they can't be selected until the result is in.
    private void KeepRollWhole()
    {
        if (!selected.Exists(rollDice.Contains))
        {
            return;
        }

        selected.RemoveAll(rollDice.Contains);

        if (rollStage != RollStage.Thrown)
        {
            selected.AddRange(rollDice);
        }
    }

    private void PickUp(Camera cam, Vector2 pointer, Die die)
    {
        grabbed = die;

        // The grabbed die goes right under the mouse.
        selected.Remove(die);
        selected.Insert(0, die);

        float width = 0f;

        foreach (Die held in selected)
        {
            width = Mathf.Max(width, held.HalfSize * 2f);
        }

        BuildOffsets(selected.Count, width * heldSpacing);

        foreach (Die held in selected)
        {
            held.PickUp(followSharpness, maxFollowSpeed, tumbleSpeed);
        }

        anchor = die.Center;
        anchor.y = die.FloorHeight + liftHeight;
        samples.Clear();
        state = State.Holding;
        pickedUpAt = Time.time;
        Carry(cam, pointer);
    }

    // Places on a flat square grid, filled from the middle outwards.
    private void BuildOffsets(int count, float spacing)
    {
        int reach = Mathf.CeilToInt(Mathf.Sqrt(count));
        List<Vector2Int> cells = new();

        for (int x = -reach; x <= reach; x++)
        {
            for (int z = -reach; z <= reach; z++)
            {
                cells.Add(new Vector2Int(x, z));
            }
        }

        cells.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
        offsets.Clear();

        for (int i = 0; i < count; i++)
        {
            offsets.Add(new Vector3(cells[i].x, 0f, cells[i].y) * spacing);
        }
    }

    // Moves the held dice to where the mouse points, at the height they float.
    private void Carry(Camera cam, Vector2 pointer)
    {
        if (grabbed == null || !grabbed.isActiveAndEnabled)
        {
            grabbed = selected[0];
        }

        Ray ray = cam.ScreenPointToRay(pointer);
        Plane plane = new(Vector3.up, new Vector3(0f, grabbed.FloorHeight + liftHeight, 0f));

        // A mouse pointing above the horizon leaves them where they were.
        if (plane.Raycast(ray, out float distance))
        {
            anchor = ray.GetPoint(distance);
        }

        samples.Add(new Sample { Point = anchor, Time = Time.unscaledTime });

        while (samples.Count > 1 && Time.unscaledTime - samples[0].Time > ThrowMemory)
        {
            samples.RemoveAt(0);
        }

        Vector3 middle = KeptInTray(anchor);

        for (int i = 0; i < selected.Count && i < offsets.Count; i++)
        {
            selected[i].HoldAt(middle + offsets[i]);
        }
    }

    // Holds the bunch of dice back from the walls of the grabbed die's tray,
    // all of it, so the dice aren't squashed together against them.
    private Vector3 KeptInTray(Vector3 point)
    {
        if (!grabbed.HasTray)
        {
            return point;
        }

        Vector3 lowest = Vector3.zero;
        Vector3 highest = Vector3.zero;

        foreach (Vector3 offset in offsets)
        {
            lowest = Vector3.Min(lowest, offset);
            highest = Vector3.Max(highest, offset);
        }

        float margin = grabbed.HalfSize;
        point.x = ClampOrCentre(point.x, grabbed.TrayMin.x + margin - lowest.x, grabbed.TrayMax.x - margin - highest.x);
        point.z = ClampOrCentre(point.z, grabbed.TrayMin.y + margin - lowest.z, grabbed.TrayMax.y - margin - highest.z);
        return point;
    }

    private static float ClampOrCentre(float value, float min, float max)
    {
        return min <= max ? Mathf.Clamp(value, min, max) : (min + max) * 0.5f;
    }

    // Throws the held dice the way the mouse has just been moving. Held still,
    // they simply drop.
    private void Release()
    {
        if (rollStage == RollStage.Waiting)
        {
            // Barely picked up: no roll yet, so back to waiting.
            if (Time.time - pickedUpAt < minimumHoldTime)
            {
                selected.Clear();
                samples.Clear();
                state = State.Idle;
                PresentDice();
                rollStage = RollStage.Waiting;
                return;
            }

            rollStage = RollStage.Thrown;
            thrownAt = Time.time;
            settledFor = 0f;
        }

        Vector3 velocity = Vector3.zero;

        if (samples.Count > 1)
        {
            Sample first = samples[0];
            Sample last = samples[samples.Count - 1];
            float elapsed = last.Time - first.Time;

            if (elapsed > 0.001f)
            {
                velocity = (last.Point - first.Point) / elapsed;
            }
        }

        velocity = Vector3.ClampMagnitude(velocity * throwStrength, maxThrowSpeed);

        foreach (Die die in selected)
        {
            if (die == null)
            {
                continue;
            }

            // Each a little differently, so they don't travel as one block,
            // and rolling over the way they're headed.
            Vector3 scatter = Random.insideUnitSphere * (1f + velocity.magnitude * 0.1f);
            Vector3 roll = Vector3.Cross(Vector3.up, velocity) / (die.HalfSize * 4f);
            die.Throw(velocity + scatter, roll + Random.onUnitSphere * throwSpin);
        }

        selected.Clear();
        samples.Clear();
        state = State.Idle;
    }

    private static Rect RectBetween(Vector2 a, Vector2 b)
    {
        Vector2 min = Vector2.Min(a, b);
        Vector2 max = Vector2.Max(a, b);
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    // The area of the screen a die covers, measured from the bottom left.
    private static bool TryGetScreenRect(Camera cam, Die die, out Rect area)
    {
        area = default;

        if (die.Renderer == null)
        {
            return false;
        }

        Bounds bounds = die.Renderer.bounds;
        Vector2 min = new(float.MaxValue, float.MaxValue);
        Vector2 max = new(float.MinValue, float.MinValue);

        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 side = new(
                (corner & 1) == 0 ? -1f : 1f,
                (corner & 2) == 0 ? -1f : 1f,
                (corner & 4) == 0 ? -1f : 1f);
            Vector3 point = cam.WorldToScreenPoint(bounds.center + Vector3.Scale(bounds.extents, side));

            // Behind the camera.
            if (point.z <= 0f)
            {
                return false;
            }

            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }

        area = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        return true;
    }

    // The window being dragged, and a frame around each selected die.
    private void OnGUI()
    {
        Camera cam = Camera.main;

        if (cam == null || Event.current.type != EventType.Repaint)
        {
            return;
        }

        if (state != State.Holding)
        {
            foreach (Die die in selected)
            {
                if (die != null && TryGetScreenRect(cam, die, out Rect area))
                {
                    DrawFrame(ToGui(area));
                }
            }
        }

        if (state == State.Selecting && (windowEnd - windowStart).magnitude >= DragThreshold)
        {
            Rect window = ToGui(RectBetween(windowStart, windowEnd));
            Fill(window, windowFill);
            DrawFrame(window);
        }
    }

    // The GUI measures from the top of the screen, not the bottom.
    private static Rect ToGui(Rect area)
    {
        return new Rect(area.x, Screen.height - area.yMax, area.width, area.height);
    }

    private void DrawFrame(Rect area)
    {
        const float thickness = 2f;

        Fill(new Rect(area.x, area.y, area.width, thickness), outline);
        Fill(new Rect(area.x, area.yMax - thickness, area.width, thickness), outline);
        Fill(new Rect(area.x, area.y, thickness, area.height), outline);
        Fill(new Rect(area.xMax - thickness, area.y, thickness, area.height), outline);
    }

    private static void Fill(Rect area, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
