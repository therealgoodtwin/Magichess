using System;
using UnityEngine;

/// <summary>
/// How a spell looks: an effect where it's cast from (the muzzle), one that
/// flies to the target (the projectile) and one where it lands (the impact).
/// Any of the three can be left empty. Any effect prefab works - the movement
/// is all done here, so the prefabs need no scripts of their own.
/// </summary>
[Serializable]
public class SpellVisuals
{
    [Header("Effects")]
    [Tooltip("Played at the launch point as the spell is cast, its forward (blue) axis turned towards the target. Leave empty for none.")]
    [SerializeField] private GameObject muzzleEffect;

    [Tooltip("Flies to the target. A looping one works best, so it lasts the whole way. Leave empty for a spell with no projectile.")]
    [SerializeField] private GameObject projectileEffect;

    [Tooltip("Played on the target as the spell lands. Leave empty for none.")]
    [SerializeField] private GameObject impactEffect;

    [Header("Projectile Flight")]
    [Tooltip("How fast the projectile travels, in units per second.")]
    [SerializeField, Min(0.1f)] private float speed = 12f;

    [Tooltip("How high the projectile rises above a straight line halfway there. 0 flies straight.")]
    [SerializeField, Min(0f)] private float arcHeight = 0f;

    [Header("Without A Projectile")]
    [Tooltip("With no projectile effect: how long after casting the spell lands, in seconds.")]
    [SerializeField, Min(0f)] private float impactDelay = 0.3f;

    // Plays the whole spell, from the middle of the caster's model to the
    // middle of the target's, following the target if it moves. onHit runs
    // once, as it lands.
    public void Play(Transform caster, Transform target, Action onHit)
    {
        Vector3 start = CenterOf(caster);

        // The spell runs on an object of its own, so it still finishes if
        // whoever cast it is destroyed or switched off in the meantime.
        GameObject carrier = new GameObject("Spell Visuals");
        carrier.transform.position = start;
        carrier.AddComponent<Flight>().Begin(this, target, start, onHit);
    }

    // The middle of a piece's model. Its own position won't do: that's often
    // at its base, or off to one side of it.
    private static Vector3 CenterOf(Transform piece)
    {
        return PiecePivotUtility.TryGetModelBounds(piece, out Bounds bounds) ? bounds.center : piece.position;
    }

    // A copy of an effect that only shows - nothing on it may fall, or bump
    // into the pieces.
    private static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent)
    {
        GameObject copy = UnityEngine.Object.Instantiate(prefab, position, rotation, parent);

        foreach (Rigidbody body in copy.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
        }

        foreach (Collider part in copy.GetComponentsInChildren<Collider>(true))
        {
            part.enabled = false;
        }

        copy.SetActive(true);

        foreach (ParticleSystem system in copy.GetComponentsInChildren<ParticleSystem>())
        {
            system.Play(false);
        }

        return copy;
    }

    // An effect that plays where it's put, then removes itself.
    private static void PlayOnce(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        GameObject copy = Spawn(prefab, position, rotation, null);
        UnityEngine.Object.Destroy(copy, GetPlayTime(copy));
    }

    // How long an effect needs to play through once, its last particles faded
    // out too.
    private static float GetPlayTime(GameObject effect)
    {
        float longest = 0f;

        foreach (ParticleSystem system in effect.GetComponentsInChildren<ParticleSystem>(true))
        {
            ParticleSystem.MainModule main = system.main;
            longest = Mathf.Max(longest, main.startDelay.constantMax + main.duration + main.startLifetime.constantMax);
        }

        // An effect without particles still gets a moment on screen.
        return longest > 0f ? longest : 1f;
    }

    // Carries one cast from the caster to the target.
    private class Flight : MonoBehaviour
    {
        private SpellVisuals visuals;
        private GameObject projectile;
        private Transform target;
        private Vector3 start;
        private Vector3 end;
        private float progress;
        private Action onHit;

        public void Begin(SpellVisuals visuals, Transform target, Vector3 start, Action onHit)
        {
            this.visuals = visuals;
            this.target = target;
            this.start = start;
            this.onHit = onHit;
            end = CenterOf(target);

            Face(PointAt(0.01f) - start);

            // Left where it was cast from, rather than carried along.
            if (visuals.muzzleEffect != null)
            {
                PlayOnce(visuals.muzzleEffect, start, transform.rotation);
            }

            if (visuals.projectileEffect != null)
            {
                projectile = Spawn(visuals.projectileEffect, start, transform.rotation, transform);
            }
        }

        private void Update()
        {
            if (target != null)
            {
                end = CenterOf(target);
            }

            // The time the whole trip takes: by distance for a projectile,
            // otherwise just the delay.
            float duration = visuals.projectileEffect != null
                ? Vector3.Distance(start, end) / visuals.speed
                : visuals.impactDelay;

            progress = duration > 0f ? Mathf.Clamp01(progress + Time.deltaTime / duration) : 1f;

            if (projectile != null)
            {
                Vector3 next = PointAt(progress);
                Face(next - transform.position);
                transform.position = next;
            }

            if (progress >= 1f)
            {
                Land();
            }
        }

        private Vector3 PointAt(float t)
        {
            Vector3 point = Vector3.Lerp(start, end, t);
            point.y += visuals.arcHeight * 4f * t * (1f - t);
            return point;
        }

        private void Face(Vector3 direction)
        {
            if (direction.sqrMagnitude > 0.000001f)
            {
                transform.rotation = Quaternion.LookRotation(direction);
            }
        }

        private void Land()
        {
            enabled = false;

            if (visuals.impactEffect != null)
            {
                PlayOnce(visuals.impactEffect, end, visuals.impactEffect.transform.rotation);
            }

            FadeOut();

            // Last, so an error in it can't leave the projectile behind.
            onHit?.Invoke();
        }

        // Stops the projectile but lets the particles and trails it already
        // left behind fade away, instead of vanishing all at once.
        private void FadeOut()
        {
            if (projectile == null)
            {
                Destroy(gameObject);
                return;
            }

            float linger = 0f;

            foreach (ParticleSystem system in projectile.GetComponentsInChildren<ParticleSystem>())
            {
                system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                linger = Mathf.Max(linger, system.main.startLifetime.constantMax);
            }

            foreach (TrailRenderer trail in projectile.GetComponentsInChildren<TrailRenderer>())
            {
                trail.emitting = false;
                linger = Mathf.Max(linger, trail.time);
            }

            foreach (MeshRenderer mesh in projectile.GetComponentsInChildren<MeshRenderer>())
            {
                mesh.enabled = false;
            }

            foreach (Light glow in projectile.GetComponentsInChildren<Light>())
            {
                glow.enabled = false;
            }

            Destroy(gameObject, linger);
        }
    }
}
