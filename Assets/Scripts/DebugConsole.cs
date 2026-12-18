using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// A developer console, opened and closed with the ` key (the one under
/// Escape). Type "help" for what it can do. It makes itself as the game
/// starts - in the Editor and in development builds only - so there's
/// nothing to add to a scene, and it stays through scene changes.
///
/// While it's open the game ignores mouse clicks on the board, so using the
/// console can't also move the King.
/// </summary>
public class DebugConsole : MonoBehaviour
{
    private const string InputName = "console_input";
    private const int MaxLines = 200;

    // Whether the console is open - the board takes no clicks while it is.
    public static bool IsOpen { get; private set; }

    private class Command
    {
        public string usage;
        public string description;
        public Action<string[]> run;
    }

    private readonly Dictionary<string, Command> commands = new();
    private readonly List<string> lines = new();
    private readonly List<string> history = new();

    private string input = "";
    private int historyIndex;
    private Vector2 scroll;
    private bool wantsFocus;
    private Texture2D background;
    private GUIStyle lineStyle;
    private GUIStyle inputStyle;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        GameObject host = new("Debug Console");
        DontDestroyOnLoad(host);
        host.AddComponent<DebugConsole>();
    }
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsOpen = false;
    }

    private void Awake()
    {
        Register("help", "help", "Lists the commands.", _ => Help());
        Register("clear", "clear", "Empties the console.", _ => lines.Clear());
        Register("money", "money <amount>  |  money set <amount>", "Adds currency (a negative amount takes it away), or sets the total.", Money);
        Register("xp", "xp <amount>", "Adds XP (a negative amount takes it away).", Xp);
        Register("spawn", "spawn <friendly|hostile> <pawn|rook|knight|bishop> [x y]", "Puts a piece on a tile: the one at x y, else the one under the cursor, else a free one at random.", Spawn);
        Register("kill", "kill <hostile|friendly|all>", "Kills every piece of that side (the King is left alone).", Kill);
        Register("tile", "tile", "Tells the coordinates of the tile under the cursor, for spawn.", TileUnderCursor);
        Register("timescale", "timescale <speed>", "Sets the game speed: 1 normal, 0 paused, 0.5 half.", TimeScale);
        Register("scene", "scene <name>", "Loads a scene (it has to be in the build's scene list).", LoadScene);

        Print("Debug console - type help for the commands. Close it with `.");
    }

    private void OnDestroy()
    {
        if (background != null)
        {
            Destroy(background);
        }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;

        if (keyboard != null && keyboard.backquoteKey.wasPressedThisFrame)
        {
            IsOpen = !IsOpen;
            wantsFocus = IsOpen;
        }
    }

    // ---- Drawing ----

    private void OnGUI()
    {
        if (!IsOpen)
        {
            return;
        }

        PrepareStyles();

        float height = Mathf.Min(340f, Screen.height * 0.5f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, height), background);

        GUILayout.BeginArea(new Rect(8f, 8f, Screen.width - 16f, height - 16f));
        scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(height - 52f));

        foreach (string line in lines)
        {
            GUILayout.Label(line, lineStyle);
        }

        GUILayout.EndScrollView();

        Event current = Event.current;

        // Before the field, so it doesn't swallow them.
        if (current.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == InputName)
        {
            if (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter)
            {
                Submit();
                current.Use();
            }
            else if (current.keyCode == KeyCode.UpArrow)
            {
                StepHistory(-1);
                current.Use();
            }
            else if (current.keyCode == KeyCode.DownArrow)
            {
                StepHistory(1);
                current.Use();
            }
        }

        GUI.SetNextControlName(InputName);
        input = GUILayout.TextField(input, inputStyle);

        // The key that opened it also types its character.
        input = input.Replace("`", "");

        if (wantsFocus)
        {
            GUI.FocusControl(InputName);
            wantsFocus = false;
        }

        GUILayout.EndArea();
    }

    private void PrepareStyles()
    {
        if (background != null)
        {
            return;
        }

        background = new Texture2D(1, 1);
        background.SetPixel(0, 0, new Color(0.05f, 0.05f, 0.08f, 0.88f));
        background.Apply();

        lineStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true, richText = true };
        lineStyle.normal.textColor = Color.white;
        lineStyle.margin = new RectOffset(0, 0, 0, 0);

        inputStyle = new GUIStyle(GUI.skin.textField) { fontSize = 15 };
    }

    // ---- Running commands ----

    private void Submit()
    {
        string text = input.Trim();
        input = "";
        wantsFocus = true;

        if (text.Length == 0)
        {
            return;
        }

        history.Add(text);
        historyIndex = history.Count;
        Print($"<color=#9cf>> {text}</color>");

        string[] words = text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        string name = words[0].ToLowerInvariant();

        if (!commands.TryGetValue(name, out Command command))
        {
            Error($"No command '{name}'. Type help.");
            return;
        }

        try
        {
            command.run(words[1..]);
        }
        catch (Exception exception)
        {
            Error($"'{name}' failed: {exception.Message}");
        }
    }

    private void StepHistory(int direction)
    {
        if (history.Count == 0)
        {
            return;
        }

        historyIndex = Mathf.Clamp(historyIndex + direction, 0, history.Count);
        input = historyIndex < history.Count ? history[historyIndex] : "";
    }

    private void Register(string name, string usage, string description, Action<string[]> run)
    {
        commands[name] = new Command { usage = usage, description = description, run = run };
    }

    private void Print(string line)
    {
        lines.Add(line);

        if (lines.Count > MaxLines)
        {
            lines.RemoveAt(0);
        }

        // Past the end, so it's pulled to the bottom.
        scroll.y = float.MaxValue;
    }

    private void Error(string line) => Print($"<color=#f66>{line}</color>");

    private void Help()
    {
        foreach (Command command in commands.Values)
        {
            Print($"<color=#fd6>{command.usage}</color>  -  {command.description}");
        }
    }

    // ---- Commands ----

    private void Money(string[] args)
    {
        if (args.Length >= 2 && args[0].ToLowerInvariant() == "set" && int.TryParse(args[1], out int total))
        {
            total = Mathf.Max(0, total);
            int difference = total - GreenCurrency.Total;
            ChangeMoney(difference);
            Print($"Currency set to {GreenCurrency.Total}.");
            return;
        }

        if (args.Length != 1 || !int.TryParse(args[0], out int amount))
        {
            Error("Usage: money <amount>  or  money set <amount>");
            return;
        }

        ChangeMoney(amount);
        Print($"Currency is now {GreenCurrency.Total}.");
    }

    private static void ChangeMoney(int amount)
    {
        if (amount >= 0)
        {
            GreenCurrency.Add(amount);
        }
        else
        {
            GreenCurrency.TrySpend(-amount);
        }
    }

    private void Xp(string[] args)
    {
        if (args.Length != 1 || !int.TryParse(args[0], out int amount))
        {
            Error("Usage: xp <amount>");
            return;
        }

        if (amount >= 0)
        {
            XPManager.AddXP(amount);
        }
        else
        {
            XPManager.SpendXP(-amount);
        }

        Print($"XP is now {XPManager.TotalXP}.");
    }

    private void TimeScale(string[] args)
    {
        if (args.Length != 1 || !float.TryParse(args[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float speed) || speed < 0f)
        {
            Error("Usage: timescale <speed>   e.g. 1, 0.5, 0");
            return;
        }

        Time.timeScale = speed;
        Print($"Game speed is {speed}.");
    }

    private void LoadScene(string[] args)
    {
        if (args.Length == 0)
        {
            Error("Usage: scene <name>");
            return;
        }

        string sceneName = string.Join(" ", args);

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Error($"Can't load '{sceneName}' - it has to be in the scene list in File > Build Profiles.");
            return;
        }

        ScreenWipe.LoadScene(sceneName);
    }

    private void TileUnderCursor(string[] args)
    {
        Tile tile = FindTileUnderCursor();

        if (tile == null)
        {
            Error("The cursor isn't over a tile.");
            return;
        }

        Print(TileGrid.TryGetCoord(tile, out Vector2Int coord)
            ? $"Tile {coord.x} {coord.y}  ({tile.name})"
            : $"{tile.name} - not on the board grid.");
    }

    private void Kill(string[] args)
    {
        string which = args.Length == 1 ? args[0].ToLowerInvariant() : "";

        if (which != "hostile" && which != "friendly" && which != "all")
        {
            Error("Usage: kill <hostile|friendly|all>");
            return;
        }

        int killed = 0;

        foreach (Health health in FindObjectsByType<Health>(FindObjectsSortMode.None))
        {
            bool hostile = IsHostile(health.gameObject);
            bool friendly = IsFriendly(health.gameObject);

            if ((hostile && which != "friendly") || (friendly && which != "hostile"))
            {
                health.Kill();
                killed++;
            }
        }

        Print($"Killed {killed}.");
    }

    private static bool IsHostile(GameObject piece) =>
        piece.TryGetComponent(out EnemyPawnController _) ||
        piece.TryGetComponent(out EnemyRookController _) ||
        piece.TryGetComponent(out EnemyKnightController _) ||
        piece.TryGetComponent(out EnemyBishopController _);

    private static bool IsFriendly(GameObject piece) =>
        piece.TryGetComponent(out WhitePawnController _) ||
        piece.TryGetComponent(out RookController _) ||
        piece.TryGetComponent(out KnightController _) ||
        piece.TryGetComponent(out BishopController _);

    private void Spawn(string[] args)
    {
        bool? hostile = null;
        string type = null;
        List<int> numbers = new();

        foreach (string word in args)
        {
            string lower = word.ToLowerInvariant();

            if (lower == "friendly" || lower == "white")
            {
                hostile = false;
            }
            else if (lower == "hostile" || lower == "enemy" || lower == "black")
            {
                hostile = true;
            }
            else if (lower == "pawn" || lower == "rook" || lower == "knight" || lower == "bishop")
            {
                type = lower;
            }
            else if (int.TryParse(word, out int number))
            {
                numbers.Add(number);
            }
            else
            {
                Error($"Don't know '{word}'.");
                return;
            }
        }

        if (hostile == null || type == null || (numbers.Count != 0 && numbers.Count != 2))
        {
            Error("Usage: spawn <friendly|hostile> <pawn|rook|knight|bishop> [x y]");
            return;
        }

        GameObject prefab = LoadPrefab(hostile.Value, type);

        if (prefab == null)
        {
            Error("Can't find that piece's prefab. Spawning only works in the Editor.");
            return;
        }

        Tile tile;

        if (numbers.Count == 2)
        {
            tile = TileGrid.GetTileAt(new Vector2Int(numbers[0], numbers[1]));

            if (tile == null)
            {
                Error($"There's no open tile at {numbers[0]} {numbers[1]}.");
                return;
            }

            if (!IsFree(tile))
            {
                Error($"Tile {numbers[0]} {numbers[1]} is taken.");
                return;
            }
        }
        else
        {
            tile = FindTileUnderCursor();

            if (tile == null || !IsFree(tile))
            {
                tile = FindRandomFreeTile();
            }

            if (tile == null)
            {
                Error("No free tile to put it on.");
                return;
            }
        }

        GameObject piece = Instantiate(prefab);
        piece.name = prefab.name;
        PiecePivotUtility.CenterOnTile(piece.transform, tile);

        string where = TileGrid.TryGetCoord(tile, out Vector2Int coord) ? $"{coord.x} {coord.y}" : tile.name;
        Print($"Spawned {(hostile.Value ? "hostile" : "friendly")} {type} on tile {where}.");
    }

    private static GameObject LoadPrefab(bool hostile, string type)
    {
#if UNITY_EDITOR
        string file = (hostile, type) switch
        {
            (false, "pawn") => "White/Pawn (White)",
            (false, "rook") => "White/Rook",
            (false, "knight") => "White/Knight",
            (false, "bishop") => "White/Bishop",
            (true, "pawn") => "Black/Pawn (Black)",
            (true, "rook") => "Black/Blac Rook",
            (true, "knight") => "Black/Black Knight",
            _ => "Black/Black Bishop",
        };

        return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Pawns/{file}.prefab");
#else
        return null;
#endif
    }

    // ---- Tiles ----

    private static Tile FindTileUnderCursor()
    {
        Camera cam = Camera.main;
        Mouse mouse = Mouse.current;

        if (cam == null || mouse == null)
        {
            return null;
        }

        return Physics.Raycast(cam.ScreenPointToRay(mouse.position.ReadValue()), out RaycastHit hit)
            ? hit.collider.GetComponent<Tile>()
            : null;
    }

    private static bool IsFree(Tile tile) =>
        !tile.IsSunk && !TileGrid.IsBlocked(tile) && !BoardPieces.IsPlayerPieceOn(tile) && !BoardPieces.IsEnemyOn(tile);

    private static Tile FindRandomFreeTile()
    {
        List<Tile> free = new();

        foreach (Tile tile in Tile.All)
        {
            if (IsFree(tile))
            {
                free.Add(tile);
            }
        }

        return free.Count > 0 ? free[UnityEngine.Random.Range(0, free.Count)] : null;
    }
}
