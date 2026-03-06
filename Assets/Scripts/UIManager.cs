using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Manages the persistent HUD elements:
///   • Phase title banner
///   • Global score display
///   • Phase transition fade
/// </summary>
public class UIManager : MonoBehaviour
{
    [Header("Persistent HUD")]
    public TMP_Text  phaseTitleText;
    public TMP_Text  globalScoreText;
    public Image     fadePanel;        // Full-screen black panel for transitions

    [Header("Transition")]
    public float fadeDuration = 0.4f;

    private static readonly string[] PhaseTitles =
    {
        "Measure & Combine",
        "Mix It Up",
        "First Proof — Patience!",
        "KNEAD!",
        "Second Proof",
        "Shape the Loaf",
        "Bake",
        "Slice",
        "Butter",
        "EAT!",
        "Done",
    };

    void OnEnable()
    {
        GameManager.Instance.OnPhaseChanged.AddListener(OnPhaseChanged);
    }

    void OnDisable()
    {
        GameManager.Instance.OnPhaseChanged.RemoveListener(OnPhaseChanged);
    }

    void OnPhaseChanged(GameManager.BreadPhase phase)
    {
        int idx = (int)phase;
        phaseTitleText.text = idx < PhaseTitles.Length ? PhaseTitles[idx] : "";
        StartCoroutine(FadeTransition());
    }

    void Update()
    {
        if (GameManager.Instance != null)
            globalScoreText.text = $"Score: {GameManager.Instance.BreadScore:F0}";
    }

    System.Collections.IEnumerator FadeTransition()
    {
        // Fade out
        for (float t = 0; t < fadeDuration; t += Time.deltaTime)
        {
            fadePanel.color = new Color(0, 0, 0, t / fadeDuration);
            yield return null;
        }
        fadePanel.color = new Color(0, 0, 0, 1);
        yield return new WaitForSeconds(0.1f);

        // Fade in
        for (float t = 0; t < fadeDuration; t += Time.deltaTime)
        {
            fadePanel.color = new Color(0, 0, 0, 1f - t / fadeDuration);
            yield return null;
        }
        fadePanel.color = new Color(0, 0, 0, 0);
    }
}
