using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hands out a won battle's pieces and spells, after the orbs and before
/// leaving the battle scene: each one grows out of nothing at the top of the
/// screen, waits, then moves into its case. A piece goes to the player's Pawn
/// Case, which the survivors walk back to first. Spells go to an enemy case -
/// empty by now - which becomes the Spell Inventory. With the case full, the
/// player picks what the new one replaces, or skips it. Added by
/// NormalWinCondition - there's nothing to set up.
/// </summary>
public class RewardPresenter : MonoBehaviour
{
    // True while rewards are being handed out: nothing else takes clicks.
    public static bool IsActive { get; private set; }

    private string message;
    private SpellPlacement placement;

    // Something standing in the pawn case: a piece, or a fallen one rebuilt.
    private struct Cased
    {
        public int deckIndex;
        public PawnHolder holder;
        public GameObject shown;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsActive = false;
    }

    private void OnDestroy()
    {
        IsActive = false;
    }

    public IEnumerator Run(RewardType rewards)
    {
        IsActive = true;
        RewardTable table = Resources.Load<RewardTable>(RewardTable.ResourceName);

        if (table == null)
        {
            Debug.LogWarning("RewardPresenter: there's no Reward Table in Assets/Resources.", this);
        }
        else
        {
            if ((rewards & RewardType.Pawn) != 0)
            {
                yield return GivePiece(table);
            }

            if ((rewards & RewardType.Spell) != 0)
            {
                yield return GiveSpell(table);
            }
        }

        IsActive = false;
    }

    private IEnumerator GivePiece(RewardTable table)
    {
        GameObject prefab = table.PickPiece();
        List<PawnHolder> holders = PlayerHolders();
        Camera cam = Camera.main;

        if (prefab == null || holders.Count == 0 || cam == null)
        {
            Debug.LogWarning("RewardPresenter: a piece reward needs prefabs in the Reward Table, a player's Pawn Case and a main camera.", this);
            yield break;
        }

        yield return ReturnSurvivors(table.flightTime);

        List<Cased> cased = FindCased(holders);
        PawnHolder holder = holders.Find(free => !cased.Exists(piece => piece.holder == free));

        // With room for it, it's the player's from here on, whatever happens
        // to the show.
        if (holder != null)
        {
            RunDeck.Add(prefab);
        }

        GameObject model = DeckCase.BuildDisplayPiece(prefab);
        Vector3 casePoint = holders[0].StandingPoint;
        RewardShowpiece display = RewardShowpiece.Create(model, 1f, casePoint, cam, table);

        yield return new WaitForSeconds(table.growTime + table.showTime);

        if (holder == null)
        {
            int chosen = -1;

            yield return Choose("Pawn case full: click a piece to replace it, or skip the new one.",
                new ArrowStyle(), cam, () => display.CenterInWorld(casePoint), PieceOptions(cased), option => chosen = option.deckIndex);

            if (chosen < 0)
            {
                Destroy(display.gameObject);
                yield break;
            }

            Cased old = cased.Find(piece => piece.deckIndex == chosen);
            holder = old.holder;
            holder.Release();
            PieceReform.Forget(old.shown);
            old.shown.SetActive(false);
            Destroy(old.shown);
            RunDeck.Replace(chosen, prefab);
        }

        yield return display.FlyTo(holder.StandingPoint, holder.gameObject.layer, table.flightTime, table.flightArc);
    }

    private static List<PawnHolder> PlayerHolders()
    {
        List<PawnHolder> holders = PawnHolder.All.FindAll(holder =>
            holder.Side == PawnCase.Side.Player && holder.GetComponentInParent<SpellInventoryCase>() == null);
        holders.Sort(PawnHolder.CompareOrder);
        return holders;
    }

    // The pieces still on the board go back to the holders they came from.
    private IEnumerator ReturnSurvivors(float time)
    {
        bool moving = false;

        foreach (IDeployablePiece piece in PawnHolder.FindPieces(PawnCase.Side.Player))
        {
            Transform body = piece.transform;

            if (PawnHolder.FindHolding(piece) != null || !body.TryGetComponent(out PieceReform reform) || reform.Home == null)
            {
                continue;
            }

            Vector3 from = body.position;

            if (!reform.Home.Seat(piece))
            {
                continue;
            }

            Vector3 to = body.position;
            body.position = from;
            PieceMotion.Of(body).MoveTo(to, time, PieceMotion.Ease.Smooth);
            moving = true;
        }

        if (moving)
        {
            yield return new WaitForSeconds(time);
        }
    }

    private static List<Cased> FindCased(List<PawnHolder> holders)
    {
        List<Cased> cased = new();

        foreach (PawnHolder holder in holders)
        {
            if (!holder.IsFree)
            {
                Transform body = holder.Occupant.transform;
                int index = body.TryGetComponent(out Health health) ? health.DeckIndex : -1;
                cased.Add(new Cased { deckIndex = index, holder = holder, shown = body.gameObject });
            }
        }

        foreach ((int deckIndex, PawnHolder home, GameObject whole) in PieceReform.Fallen)
        {
            if (whole != null && holders.Contains(home))
            {
                cased.Add(new Cased { deckIndex = deckIndex, holder = home, shown = whole });
            }
        }

        return cased;
    }

    // Every piece of the deck in the case, to choose one to replace.
    private static List<SpellPlacement.Option> PieceOptions(List<Cased> cased)
    {
        List<SpellPlacement.Option> options = new();

        foreach (Cased piece in cased)
        {
            if (piece.deckIndex < 0 || !PiecePivotUtility.TryGetModelBounds(piece.shown.transform, out Bounds bounds))
            {
                continue;
            }

            PawnHolder holder = piece.holder;

            options.Add(new SpellPlacement.Option
            {
                deckIndex = piece.deckIndex,
                point = bounds.center,
                layer = holder.gameObject.layer,
                hit = ray => bounds.IntersectRay(ray, out float distance) || holder.IsHitBy(ray, out distance) ? distance : -1f
            });
        }

        return options;
    }

    // Waits for the player to point out what the new reward replaces - or to
    // skip it, with the button or Escape, leaving onChosen uncalled.
    private IEnumerator Choose(string prompt, ArrowStyle style, Camera cam, System.Func<Vector3> from,
        List<SpellPlacement.Option> options, System.Action<SpellPlacement.Option> onChosen)
    {
        bool decided = false;

        placement = SpellPlacement.Begin(style, cam, from, options, null,
            option =>
            {
                onChosen(option);
                decided = true;
            },
            () => decided = true);

        message = prompt;

        while (placement != null && !decided)
        {
            yield return null;
        }

        placement = null;
        message = null;
    }

    private IEnumerator GiveSpell(RewardTable table)
    {
        RewardTable.SpellReward reward = table.PickSpell();

        if (reward == null)
        {
            Debug.LogWarning("RewardPresenter: the Reward Table has no spells - put some in the Tier folders of Prefabs/Spells.", this);
            yield break;
        }

        SpellInventoryCase inventory = FindFirstObjectByType<SpellInventoryCase>();
        float scale = table.spellScale;

        if (inventory == null)
        {
            inventory = MakeSpellCase(table);

            // Its tiles and camera are ready once it has started.
            yield return null;
        }

        if (inventory == null || inventory.ViewCamera == null)
        {
            // It waits for the next case there is.
            SpellInventory.Add(reward.display, reward.spell, scale);
            yield break;
        }

        Camera cam = inventory.ViewCamera;
        Vector3 casePoint = inventory.FirstTilePosition;
        GameObject model = ShopPlate.BuildModel(reward.display, null, 1f, inventory.Layer);
        RewardShowpiece display = RewardShowpiece.Create(model, scale * inventory.SizeMultiplier, casePoint, cam, table);

        yield return new WaitForSeconds(table.growTime + table.showTime);

        List<SpellPlacement.Option> free = inventory.GetFreeSlotOptions();
        int slot = free.Count > 0 ? free[0].slotIndex : -1;

        if (slot < 0)
        {
            yield return Choose("Spell inventory full: click a spell to replace it, or skip the new one.",
                inventory.Arrow, cam, () => display.CenterInWorld(casePoint), inventory.GetFilledSlotOptions(), option => slot = option.slotIndex);
        }

        if (slot < 0)
        {
            Destroy(display.gameObject);
            yield break;
        }

        // The old spell stays on its tile until the new one gets there.
        Vector3 landing = inventory.RestingPoint(slot);
        yield return display.FlyTo(landing, inventory.Layer, table.flightTime, table.flightArc);

        // The case's own display takes over, exactly where this one is.
        inventory.Discard(slot);
        inventory.Receive(reward.display, reward.spell, scale, slot, display.CenterStandingOn(landing), 0f, 0.05f);
        Destroy(display.gameObject);
    }

    // The enemy's case nearest the player's, turned into the Spell Inventory.
    private static SpellInventoryCase MakeSpellCase(RewardTable table)
    {
        List<PawnHolder> players = PlayerHolders();
        Vector3 near = players.Count > 0 ? players[0].transform.position : Vector3.zero;
        PawnCase best = null;
        float bestDistance = float.MaxValue;

        foreach (PawnCase pawnCase in FindObjectsByType<PawnCase>(FindObjectsSortMode.None))
        {
            PawnHolder holder = pawnCase.GetComponentInChildren<PawnHolder>();

            if (pawnCase.CaseSide != PawnCase.Side.Enemy || holder == null)
            {
                continue;
            }

            float distance = (holder.transform.position - near).sqrMagnitude;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = pawnCase;
            }
        }

        if (best == null)
        {
            return null;
        }

        SpellInventoryCase inventory = best.gameObject.AddComponent<SpellInventoryCase>();
        inventory.SizeMultiplier = table.battleSpellCaseScale;
        return inventory;
    }

    private void OnGUI()
    {
        if (string.IsNullOrEmpty(message))
        {
            return;
        }

        int fontSize = Mathf.Max(14, Screen.height / 40);
        GUIStyle box = new(GUI.skin.box) { fontSize = fontSize, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        GUIStyle button = new(GUI.skin.button) { fontSize = fontSize };

        GUI.Box(new Rect(Screen.width * 0.2f, Screen.height * 0.84f, Screen.width * 0.6f, Screen.height * 0.07f), message, box);

        if (GUI.Button(new Rect(Screen.width * 0.44f, Screen.height * 0.92f, Screen.width * 0.12f, Screen.height * 0.05f), "Skip (Esc)", button) &&
            placement != null)
        {
            placement.Cancel();
        }
    }
}
