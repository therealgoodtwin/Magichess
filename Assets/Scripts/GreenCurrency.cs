using UnityEngine;

/// <summary>
/// The player's total Green currency. Kept in memory only, so it lasts until
/// the game is closed - it carries from the Overworld into battles and back.
/// GreenCurrencyText keeps the on-screen number in sync with it.
/// </summary>
public static class GreenCurrency
{
    public static int Total { get; private set; }

    // Whether the starting amount has been set yet (see Initialize).
    public static bool IsInitialized { get; private set; }

    // Fired with the new total after every change.
    public static event System.Action<int> Changed;

    // Fired with the amount gained, after Changed, whenever currency is earned.
    public static event System.Action<int> Earned;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Total = 0;
        IsInitialized = false;
        Changed = null;
        Earned = null;
    }

    // Sets the starting amount the first time it's called; later calls do
    // nothing, so re-entering a scene doesn't reset what the player owns.
    public static void Initialize(int startingAmount)
    {
        if (IsInitialized)
        {
            return;
        }

        IsInitialized = true;
        Total = Mathf.Max(0, startingAmount);
        Changed?.Invoke(Total);
    }

    public static void Add(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        IsInitialized = true;
        Total += amount;
        Changed?.Invoke(Total);
        Earned?.Invoke(amount);
    }

    public static bool TrySpend(int amount)
    {
        if (amount < 0 || amount > Total)
        {
            return false;
        }

        Total -= amount;
        Changed?.Invoke(Total);
        return true;
    }
}
