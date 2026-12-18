using System;
using UnityEngine;

/// <summary>
/// A spell's display prefab standing in the world, turning and bobbing
/// slowly like the item on a Shop Plate. It can also be sent flying along
/// an arc - into its tile, or off to a piece, shrinking away as it lands.
/// Made by SpellInventoryCase and ShopTile.
/// </summary>
public class SpellDisplay : MonoBehaviour
{
    private float halfHeight;
    private Vector3 rest;
    private float spinSpeed;
    private float floatHeight;
    private float floatDuration;
    private float phase;

    private bool isFlying;
    private Vector3 flightFrom;
    private Vector3 flightTo;
    private float flightArc;
    private float flightTime;
    private float flightElapsed;
    private float scaleFrom;
    private float scaleTo;
    private Action flightDone;

    // The middle of the model, wherever it is in its float.
    public Vector3 Center => transform.position + Vector3.up * (halfHeight * transform.localScale.x);

    // Stands the model on anchor (the middle of its base), centred over it.
    public static SpellDisplay Create(GameObject prefab, Vector3 anchor, float scale, int layer, float spin, float height, float duration)
    {
        GameObject root = new($"{prefab.name} (Spell)");
        root.layer = layer;
        root.transform.position = anchor;
        root.transform.localScale = Vector3.one * scale;

        GameObject model = ShopPlate.BuildModel(prefab, root.transform, 1f, layer);
        SpellDisplay display = root.AddComponent<SpellDisplay>();

        if (ShopPlate.TryGetBounds(model, out Bounds bounds))
        {
            model.transform.position += new Vector3(anchor.x - bounds.center.x, anchor.y - bounds.min.y, anchor.z - bounds.center.z);
            display.halfHeight = bounds.size.y * 0.5f / Mathf.Max(scale, 0.0001f);
        }

        display.rest = anchor;
        display.spinSpeed = spin;
        display.floatHeight = height;
        display.floatDuration = Mathf.Max(0.01f, duration);
        display.phase = UnityEngine.Random.value * Mathf.PI * 2f;
        return display;
    }

    // The same, with the middle of the model on a point.
    public static SpellDisplay CreateCentered(GameObject prefab, Vector3 center, float scale, int layer, float spin)
    {
        SpellDisplay display = Create(prefab, center, scale, layer, spin, 0f, 1f);
        display.transform.position = center - Vector3.up * (display.halfHeight * scale);
        return display;
    }

    // Whether a ray (a click) passes through the model.
    public bool IsHitBy(Ray ray, out float distance)
    {
        distance = 0f;
        return ShopPlate.TryGetBounds(gameObject, out Bounds bounds) && bounds.IntersectRay(ray, out distance);
    }

    // Sends it from where it is to a point, along an arc, changing size as it
    // goes. onDone runs on landing; whatever the display is for after that is
    // up to the caller.
    public void FlyTo(Vector3 toCenter, float arc, float time, float toScale, Action onDone)
    {
        Fly(Center, toCenter, arc, time, transform.localScale.x, toScale, onDone);
    }

    public void Fly(Vector3 fromCenter, Vector3 toCenter, float arc, float time, float fromScale, float toScale, Action onDone)
    {
        flightFrom = fromCenter;
        flightTo = toCenter;
        flightArc = arc;
        flightTime = Mathf.Max(0.01f, time);
        flightElapsed = 0f;
        scaleFrom = fromScale;
        scaleTo = toScale;
        flightDone = onDone;
        isFlying = true;
        ApplyFlight(0f);
    }

    private void Update()
    {
        transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);

        if (isFlying)
        {
            flightElapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(flightElapsed / flightTime);
            ApplyFlight(Mathf.SmoothStep(0f, 1f, progress));

            if (progress >= 1f)
            {
                isFlying = false;

                // It settles into its float from the middle of a bob.
                rest = transform.position;
                phase = -Time.time * Mathf.PI * 2f / floatDuration;

                Action done = flightDone;
                flightDone = null;
                done?.Invoke();
            }

            return;
        }

        float wave = Mathf.Sin(Time.time * Mathf.PI * 2f / floatDuration + phase);
        transform.position = rest + Vector3.up * (wave * floatHeight);
    }

    // Eased progress, 0 to 1: its middle is on the arc, and it's that size.
    private void ApplyFlight(float eased)
    {
        float scale = Mathf.Lerp(scaleFrom, scaleTo, eased);
        transform.localScale = Vector3.one * scale;
        transform.position = ShopArrow.PointOnArc(flightFrom, flightTo, flightArc, eased) - Vector3.up * (halfHeight * scale);
    }
}
