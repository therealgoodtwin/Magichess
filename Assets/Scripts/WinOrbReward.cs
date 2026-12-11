using System.Collections;
using UnityEngine;

/// <summary>
/// Put on the manager object. Play() spawns a random number of Green Orbs at
/// the King's feet and sends them one by one in an arc to the Green currency
/// on screen. Each orb adds 1 to GreenCurrency when it lands (which makes
/// GreenCurrencyText update and bounce). NormalWinCondition plays this on a
/// win and waits for it to finish.
/// </summary>
public class WinOrbReward : MonoBehaviour
{
    [Header("Orbs")]
    [Tooltip("The Green Orb to spawn (a prefab, or the one in the Currency UI). It's copied, and the copy is put on the King's layer so the battle camera can see it.")]
    [SerializeField] private GameObject orbPrefab;

    [Tooltip("The fewest orbs a win can give.")]
    [SerializeField, Min(0)] private int minOrbs = 3;

    [Tooltip("The most orbs a win can give.")]
    [SerializeField, Min(0)] private int maxOrbs = 6;

    [Tooltip("Multiplies the orb's own scale.")]
    [SerializeField, Min(0.01f)] private float orbScale = 1f;

    [Tooltip("Where the orbs appear, relative to the King's position (his base).")]
    [SerializeField] private Vector3 spawnOffset = new Vector3(0f, 0.2f, 0f);

    [Header("Flight")]
    [Tooltip("The Green currency's orb in the Currency UI - what the orbs fly towards.")]
    [SerializeField] private Transform target;

    [Tooltip("Seconds each orb takes to fly to the currency.")]
    [SerializeField, Min(0.05f)] private float flightDuration = 0.8f;

    [Tooltip("Seconds between one orb launching and the next.")]
    [SerializeField, Min(0f)] private float launchInterval = 0.25f;

    [Tooltip("How high the arc rises above the straight line, in world units.")]
    [SerializeField, Min(0f)] private float arcHeight = 2f;

    [Tooltip("Shape of each orb's speed over its flight. Left to right is the start to the end of the flight.")]
    [SerializeField] private AnimationCurve flightEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Tooltip("Seconds to linger after the last orb lands.")]
    [SerializeField, Min(0f)] private float endPause = 0.4f;

    private Camera uiCamera;

    public bool IsPlaying { get; private set; }

    public void Play()
    {
        if (!IsPlaying)
        {
            StartCoroutine(Run());
        }
    }

    private void OnValidate()
    {
        if (maxOrbs < minOrbs)
        {
            maxOrbs = minOrbs;
        }
    }

    private IEnumerator Run()
    {
        IsPlaying = true;

        Camera mainCamera = Camera.main;
        PlayerController king = FindFirstObjectByType<PlayerController>();

        if (orbPrefab == null || target == null || mainCamera == null || king == null)
        {
            Debug.LogWarning("WinOrbReward: needs an Orb Prefab, a Target, a main camera and a King in the scene - no orbs spawned.", this);
            GreenCurrency.Add(Random.Range(minOrbs, maxOrbs + 1));
            IsPlaying = false;
            yield break;
        }

        uiCamera = FindUiCamera(mainCamera);

        int count = Random.Range(minOrbs, maxOrbs + 1);
        int landed = 0;
        Vector3 start = king.transform.position + spawnOffset;

        for (int i = 0; i < count; i++)
        {
            StartCoroutine(Fly(mainCamera, start, king.gameObject.layer, () => landed++));
            yield return new WaitForSeconds(launchInterval);
        }

        while (landed < count)
        {
            yield return null;
        }

        yield return new WaitForSeconds(endPause);
        IsPlaying = false;
    }

    private IEnumerator Fly(Camera mainCamera, Vector3 start, int layer, System.Action onLanded)
    {
        GameObject orb = Instantiate(orbPrefab, start, Quaternion.identity);
        orb.SetActive(true);
        orb.transform.localScale = orbPrefab.transform.lossyScale * orbScale;
        SetLayerRecursively(orb, layer);

        float depth = Mathf.Max(0.1f, Vector3.Dot(start - mainCamera.transform.position, mainCamera.transform.forward));

        for (float t = 0f; t < flightDuration; t += Time.deltaTime)
        {
            float k = flightEase.Evaluate(t / flightDuration);
            Vector3 end = TargetWorldPosition(mainCamera, depth);
            Vector3 arc = mainCamera.transform.up * (arcHeight * Mathf.Sin(k * Mathf.PI));

            orb.transform.position = Vector3.LerpUnclamped(start, end, k) + arc;
            yield return null;
        }

        Destroy(orb);
        GreenCurrency.Add(1);
        onLanded();
    }

    // The currency lives on its own layer, drawn by its own camera, so its
    // spot on screen is turned into a point in the battle camera's world.
    private Vector3 TargetWorldPosition(Camera mainCamera, float depth)
    {
        Camera cam = uiCamera != null ? uiCamera : mainCamera;
        Vector3 screen = cam.WorldToScreenPoint(target.position);
        screen.z = depth;
        return mainCamera.ScreenToWorldPoint(screen);
    }

    private Camera FindUiCamera(Camera mainCamera)
    {
        int mask = 1 << target.gameObject.layer;

        foreach (Camera cam in Camera.allCameras)
        {
            if (cam != mainCamera && (cam.cullingMask & mask) != 0)
            {
                return cam;
            }
        }

        return mainCamera;
    }

    private static void SetLayerRecursively(GameObject root, int layer)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            child.gameObject.layer = layer;
        }
    }
}
