using UnityEngine;

/// <summary>
/// Takes HP off the target.
/// </summary>
public class DamageSpellEffect : SpellEffect
{
    [Tooltip("HP the target loses.")]
    [SerializeField, Min(1)] private int damage = 1;

    public override void Apply(SpellContext cast)
    {
        cast.Target.Damage(damage, cast.CasterPosition);
    }
}
