using UnityEngine;

/// <summary>
/// What the battle now being fought pays, set as the King takes its
/// encounter. Orbs are paid by WinOrbReward, then pieces and spells by
/// RewardPresenter, both in the battle scene.
/// </summary>
public static class PendingReward
{
    // Money, until an encounter says otherwise (a battle played on its own).
    public static RewardType Types { get; private set; } = RewardType.Money;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Types = RewardType.Money;
    }

    public static void Begin(RewardType types)
    {
        Types = types;
    }
}
