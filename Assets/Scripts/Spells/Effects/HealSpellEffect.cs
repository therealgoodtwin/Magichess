using UnityEngine;

/// <summary>
/// Gives the target HP back. Can only be cast on a piece that's missing some,
/// and never on the King.
/// </summary>
public class HealSpellEffect : SpellEffect
{
    [Tooltip("HP the target gets back, up to its maximum.")]
    [SerializeField, Min(1)] private int amount = 1;

    public override bool CanApply(SpellContext cast)
    {
        return cast.Target.CanBeHealed;
    }

    public override void Apply(SpellContext cast)
    {
        cast.Target.Heal(amount);
    }
}
