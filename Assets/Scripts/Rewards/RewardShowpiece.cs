using System.Collections;
using UnityEngine;

/// <summary>
/// The model of a reward on its way to a case. It's drawn by the UI camera, on
/// the 3DUI layer, so it's always in front of the board: it grows at the top of
/// the screen, turns and floats like the items on the Merchant's plates, then
/// flies to where its place in the case is on screen. Only there does it step
/// into the case's own world, looking the same. Made by RewardPresenter.
///
/// The case is drawn by the main camera, so sizes and turns are converted: it
/// always looks as it would if the main camera were showing it.
/// </summary>
public class RewardShowpiece : MonoBehaviour
{
    private const string UiLayer = "3DUI";

    // How far in front of the UI camera it's held.
    private const float Depth = 10f;

    private Camera worldCamera;
    private Camera uiCamera;

    // From the middle of the base to the middle of the model, at its own size.
    private Vector3 baseToCenter;

    // Its size in the case, as a multiple of the model's own.
    private float caseScale = 1f;

    private Vector3 shownAt;
    private float shownScale;
    private float spinSpeed;
    private float floatHeight;
    private float floatDuration;
    private float angle;
    private float age;
    private float grown;
    private float growTime;
    private bool isIdle = true;

    public float Height => baseToCenter.y * 2f * caseScale;

    // Takes a model that's just been built, at its own size.
    public static RewardShowpiece Create(GameObject model, float caseScale, Vector3 casePoint, Camera worldCamera, RewardTable table)
    {
        PiecePivotUtility.StandOn(model.transform, Vector3.zero);
        PiecePivotUtility.TryGetModelBounds(model.transform, out Bounds bounds);

        GameObject root = new($"{model.name} (Reward)");
        root.transform.position = bounds.center;
        model.transform.SetParent(root.transform, true);

        RewardShowpiece piece = root.AddComponent<RewardShowpiece>();
        piece.worldCamera = worldCamera;
        piece.uiCamera = FindUiCamera(worldCamera);
        piece.baseToCenter = bounds.center;
        piece.caseScale = caseScale;
        piece.spinSpeed = table.spinSpeed;
        piece.floatDuration = Mathf.Max(0.01f, table.floatDuration);
        piece.growTime = Mathf.Max(0.01f, table.growTime);

        Camera ui = piece.uiCamera;
        piece.shownAt = ui.ViewportToWorldPoint(new Vector3(table.screenPosition.x, table.screenPosition.y, Depth));

        // As big on screen as it would be in the case.
        float ratio = PixelsPerUnit(worldCamera, casePoint) / Mathf.Max(0.0001f, PixelsPerUnit(ui, piece.shownAt));
        piece.shownScale = caseScale * ratio;
        piece.floatHeight = table.floatHeight * ratio;

        int layer = LayerMask.NameToLayer(UiLayer);

        if (ui != worldCamera && layer >= 0)
        {
            SetLayer(root.transform, layer);
        }

        piece.Idle();
        return piece;
    }

    // Where the middle of it is, in the case's world - for an arrow drawn
    // there to start from.
    public Vector3 CenterInWorld(Vector3 depthOf)
    {
        Vector3 screen = uiCamera.WorldToScreenPoint(transform.position);
        screen.z = Vector3.Dot(depthOf - worldCamera.transform.position, worldCamera.transform.forward);
        return worldCamera.ScreenToWorldPoint(screen);
    }

    // Where the middle of the model ends up, standing on a point of the case.
    public Vector3 CenterStandingOn(Vector3 point) => point + baseToCenter * caseScale;

    // Flies to stand on a point of the case, and stays there.
    public IEnumerator FlyTo(Vector3 standingPoint, int layer, float time, float arc)
    {
        isIdle = false;
        Vector3 target = CenterStandingOn(standingPoint);

        Vector3 screen = worldCamera.WorldToScreenPoint(target);
        screen.z = Depth;
        Vector3 end = uiCamera.ScreenToWorldPoint(screen);
        float endScale = caseScale * PixelsPerUnit(worldCamera, target) / Mathf.Max(0.0001f, PixelsPerUnit(uiCamera, end));

        Vector3 start = transform.position;
        Quaternion startRotation = transform.rotation;
        float startScale = transform.localScale.x;

        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / time);
            transform.position = Vector3.Lerp(start, end, k) + uiCamera.transform.up * (arc * Mathf.Sin(k * Mathf.PI));
            transform.rotation = Quaternion.Slerp(startRotation, View(), k);
            transform.localScale = Vector3.one * Mathf.Lerp(startScale, endScale, k);
            yield return null;
        }

        // From the UI camera's world into the case's.
        transform.SetPositionAndRotation(target, Quaternion.identity);
        transform.localScale = Vector3.one * caseScale;
        SetLayer(transform, layer);
    }

    // Turns the case camera's view of something into the UI camera's.
    private Quaternion View() => uiCamera.transform.rotation * Quaternion.Inverse(worldCamera.transform.rotation);

    private void Update()
    {
        if (isIdle)
        {
            Idle();
        }
    }

    private void Idle()
    {
        angle += spinSpeed * Time.deltaTime;
        age += Time.deltaTime;
        grown = Mathf.Clamp01(age / growTime);

        Quaternion view = View();
        float wave = Mathf.Sin(age * Mathf.PI * 2f / floatDuration);

        transform.position = shownAt + view * Vector3.up * (wave * floatHeight);
        transform.rotation = view * Quaternion.Euler(0f, angle, 0f);
        transform.localScale = Vector3.one * (shownScale * Mathf.SmoothStep(0f, 1f, grown));
    }

    private static float PixelsPerUnit(Camera cam, Vector3 point) =>
        Vector2.Distance(cam.WorldToScreenPoint(point + cam.transform.up), cam.WorldToScreenPoint(point));

    // The camera that draws the 3DUI layer and isn't the main one - or the
    // main one, in a scene without.
    private static Camera FindUiCamera(Camera main)
    {
        int layer = LayerMask.NameToLayer(UiLayer);

        foreach (Camera cam in Camera.allCameras)
        {
            if (layer >= 0 && cam != main && (cam.cullingMask & (1 << layer)) != 0)
            {
                return cam;
            }
        }

        return main;
    }

    private static void SetLayer(Transform root, int layer)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            child.gameObject.layer = layer;
        }
    }
}
