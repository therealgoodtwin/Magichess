using UnityEngine;

/// <summary>What winning an encounter pays out. An encounter can pay several.</summary>
[System.Flags]
public enum RewardType
{
    None = 0,
    Money = 1,
    Pawn = 2,
    Spell = 4,
    Upgrade = 8
}

/// <summary>
/// An encounter's rewards are read from the brackets in its prefab's name -
/// "Elite Encounter (Pawns + Spells)" pays a piece and a spell. Put this on a
/// prefab only to set them by hand instead, whatever it's called.
/// </summary>
public class EncounterReward : MonoBehaviour
{
    [SerializeField] private RewardType rewards = RewardType.Money;

    public static RewardType Read(GameObject encounter)
    {
        if (encounter.TryGetComponent(out EncounterReward byHand))
        {
            return byHand.rewards;
        }

        RewardType found = RewardType.None;

        foreach (System.Text.RegularExpressions.Match match in
            System.Text.RegularExpressions.Regex.Matches(encounter.name, @"\(([^)]*)\)"))
        {
            string words = match.Groups[1].Value.ToLowerInvariant();

            if (words.Contains("money")) found |= RewardType.Money;
            if (words.Contains("pawn") || words.Contains("piece")) found |= RewardType.Pawn;
            if (words.Contains("spell")) found |= RewardType.Spell;
            if (words.Contains("upgrade")) found |= RewardType.Upgrade;
        }

        // A name that says nothing pays money, as every battle used to.
        return found != RewardType.None ? found : RewardType.Money;
    }
}
