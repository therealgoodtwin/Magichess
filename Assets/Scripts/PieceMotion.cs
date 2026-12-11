using System;
using UnityEngine;

/// <summary>
/// Moves one piece about in the Main Menu's cases: flying it off, dropping
/// it in, hopping it from one case to another, and bouncing it on the spot to
/// show it's been picked. It's added to a piece by whatever moves it (see
/// Of), so there's nothing to set up.
///
/// While neither moving nor bouncing it leaves the piece alone.
/// </summary>
public class PieceMotion : MonoBehaviour
{
    public enum Ease
    {
        // Starts slow and speeds up - for flying off.
        SpeedUp,

        // Starts fast and slows to a stop - for landing.
        SlowDown,

        // Slow at both ends - for hops.
        Smooth
    }

    private bool isMoving;
    private Vector3 from;
    private Vector3 to;
    private float startTime;
    private float duration;
    private Ease ease;
    private float arcHeight;
    private Action arrived;

    private bool isBouncing;
    private float bounceHeight;
    private float bounceDuration;
    private float bounceStartTime;

    // Where the piece stands when it isn't in the air: bouncing goes up
    // from here and comes back down to it.
    private Vector3 rest;

    // The piece's PieceMotion, added the first time it's needed.
    public static PieceMotion Of(Component piece)
    {
        return piece.TryGetComponent(out PieceMotion motion) ? motion : piece.gameObject.AddComponent<PieceMotion>();
    }

    // Moves the piece from where it is now to target, in place of any move
    // it was making. With an arc height it goes up and over on the way. It
    // waits where it is for delay seconds first. Arrived runs as it gets
    // there.
    public void MoveTo(Vector3 target, float seconds, Ease easing, float arc = 0f, float delay = 0f, Action onArrived = null)
    {
        isMoving = true;
        from = transform.position;
        to = target;
        startTime = Time.time + delay;
        duration = seconds;
        ease = easing;
        arcHeight = arc;
        arrived = onArrived;
    }

    // Bounces up and down on the spot until StopBouncing. While it's moving,
    // the bouncing waits until it lands.
    public void StartBouncing(float height, float seconds)
    {
        bounceHeight = height;
        bounceDuration = Mathf.Max(0.01f, seconds);

        if (isBouncing)
        {
            return;
        }

        isBouncing = true;
        bounceStartTime = Time.time;

        if (!isMoving)
        {
            rest = transform.position;
        }
    }

    public void StopBouncing()
    {
        if (!isBouncing)
        {
            return;
        }

        isBouncing = false;

        if (!isMoving)
        {
            transform.position = rest;
        }
    }

    private void Update()
    {
        if (isMoving)
        {
            Move();
            return;
        }

        if (isBouncing)
        {
            // Like a ball: quick off the ground, rounded at the top.
            float phase = (Time.time - bounceStartTime) / bounceDuration;
            transform.position = rest + Vector3.up * (bounceHeight * Mathf.Abs(Mathf.Sin(phase * Mathf.PI)));
        }
    }

    private void Move()
    {
        float elapsed = Time.time - startTime;

        // Still waiting to set off.
        if (elapsed < 0f)
        {
            return;
        }

        float t = duration > 0f ? Mathf.Clamp01(elapsed / duration) : 1f;
        float eased = ease switch
        {
            Ease.SpeedUp => t * t,
            Ease.SlowDown => 1f - (1f - t) * (1f - t) * (1f - t),
            _ => Mathf.SmoothStep(0f, 1f, t)
        };

        transform.position = Vector3.LerpUnclamped(from, to, eased) + Vector3.up * (arcHeight * 4f * t * (1f - t));

        if (t < 1f)
        {
            return;
        }

        isMoving = false;
        rest = to;
        bounceStartTime = Time.time;

        // Cleared first: what it runs may start the next move.
        Action done = arrived;
        arrived = null;
        done?.Invoke();
    }
}
