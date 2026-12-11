using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Put on the text that shows the Green currency (a 3D TextMesh or a
/// TextMeshPro text). Keeps it in sync with GreenCurrency, and "bounces" it
/// each time currency is earned.
/// </summary>
public class GreenCurrencyText : MonoBehaviour
{
    [Tooltip("What the player starts the game with. Only applied the first time any scene with this text loads - after that the running total carries over.")]
    [SerializeField, Min(0)] private int startingAmount = 0;

    [Header("Bounce")]
    [Tooltip("How much bigger the text gets at the peak of the bounce, as a fraction (0.3 = 30% bigger).")]
    [SerializeField, Min(0f)] private float bounceStrength = 0.35f;

    [Tooltip("Seconds the bounce takes.")]
    [SerializeField, Min(0.01f)] private float bounceDuration = 0.2f;

    private TextMesh textMesh;
    private TMP_Text tmpText;
    private Vector3 baseScale;
    private Coroutine bounceRoutine;

    private void Awake()
    {
        textMesh = GetComponent<TextMesh>();
        tmpText = GetComponent<TMP_Text>();
        baseScale = transform.localScale;

        if (textMesh == null && tmpText == null)
        {
            Debug.LogWarning("GreenCurrencyText: needs a TextMesh or a TextMeshPro text on the same object.", this);
        }
    }

    private void OnEnable()
    {
        GreenCurrency.Initialize(startingAmount);
        GreenCurrency.Changed += SetText;
        GreenCurrency.Earned += HandleEarned;
        SetText(GreenCurrency.Total);
    }

    private void OnDisable()
    {
        GreenCurrency.Changed -= SetText;
        GreenCurrency.Earned -= HandleEarned;
        transform.localScale = baseScale;
        bounceRoutine = null;
    }

    private void SetText(int total)
    {
        string value = total.ToString();

        if (textMesh != null)
        {
            textMesh.text = value;
        }

        if (tmpText != null)
        {
            tmpText.text = value;
        }
    }

    private void HandleEarned(int amount)
    {
        if (bounceRoutine != null)
        {
            StopCoroutine(bounceRoutine);
        }

        bounceRoutine = StartCoroutine(Bounce());
    }

    private IEnumerator Bounce()
    {
        for (float t = 0f; t < bounceDuration; t += Time.deltaTime)
        {
            float pulse = Mathf.Sin(t / bounceDuration * Mathf.PI);
            transform.localScale = baseScale * (1f + bounceStrength * pulse);
            yield return null;
        }

        transform.localScale = baseScale;
        bounceRoutine = null;
    }
}
