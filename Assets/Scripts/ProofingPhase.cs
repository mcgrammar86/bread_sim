using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Shared Proofing Phase — used for both First Proof and Second Proof.
///
/// The dough "rises" visually over a timer. The player must leave it alone.
/// Clicking the dough too early deflates it (score penalty).
///
/// Attach two of these to separate GameObjects and set whichPhase accordingly.
/// </summary>
public class ProofingPhase : MonoBehaviour
{
    [Header("Which proof is this?")]
    public GameManager.BreadPhase whichPhase = GameManager.BreadPhase.FirstProof;

    [Header("Settings")]
    public float proofDuration = 15f;   // seconds (short for fun; real bread = hours)
    public float earlyClickPenalty = 5f;

    [Header("UI References")]
    public RectTransform doughImage;     // Will be scaled up to simulate rising
    public Image timerFill;
    public TMP_Text timerText;
    public TMP_Text instructionText;
    public TMP_Text deflateText;

    [Header("Rise Animation")]
    public float startScale = 1f;
    public float endScale   = 1.6f;

    private float elapsed;
    private bool  phaseActive;
    private bool  risen;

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
        phaseActive = (phase == whichPhase);
        gameObject.SetActive(phaseActive);
        if (phaseActive) Initialise();
    }

    void Initialise()
    {
        elapsed = 0f;
        risen   = false;
        timerFill.fillAmount = 0f;
        doughImage.localScale = Vector3.one * startScale;
        deflateText.text = "";
        instructionText.text = whichPhase == GameManager.BreadPhase.FirstProof
            ? "Leave the dough alone to proof!\nDon't poke it... yet."
            : "Second proof! Patience, baker.";
    }

    void Update()
    {
        if (!phaseActive || risen) return;

        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / proofDuration);

        timerFill.fillAmount  = t;
        timerText.text        = $"{proofDuration - elapsed:F0}s";
        doughImage.localScale = Vector3.one * Mathf.Lerp(startScale, endScale, t);

        // Early poke penalty
        if (Input.GetMouseButtonDown(0) && t < 0.9f)
        {
            StartCoroutine(Deflate(t));
        }

        if (t >= 1f) FinishProofing();
    }

    IEnumerator Deflate(float proofRatio)
    {
        deflateText.text = "<color=orange>You poked it! It deflated a bit!</color>";
        GameManager.Instance.ModifyScore(-earlyClickPenalty);

        // Shrink and re-rise from current scale
        float currentElapsed = elapsed;
        float deflatedScale  = Mathf.Lerp(startScale, doughImage.localScale.x, 0.4f);
        doughImage.localScale = Vector3.one * deflatedScale;
        elapsed = currentElapsed * 0.6f; // set back the timer

        yield return new WaitForSeconds(2f);
        deflateText.text = "";
    }

    void FinishProofing()
    {
        risen = true;
        phaseActive = false;
        GameManager.Instance.CompletePhase(5f); // +5 for patience
    }
}
