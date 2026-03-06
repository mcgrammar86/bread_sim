using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Phase 7 – Baking
///
/// A temperature dial (mouse-driven) controls the oven.  The player must
/// hold the temperature within the ideal range for the required duration.
/// Too hot → burned (score penalty + visual).
/// Too cold → underbaked (never finishes until temp is raised).
///
/// The bread sprite animates: pale → golden → dark → burned.
/// </summary>
public class BakingPhase : MonoBehaviour
{
    [Header("Settings")]
    public float idealTempMin   = 190f;   // °C
    public float idealTempMax   = 220f;
    public float minTemp        = 100f;
    public float maxTemp        = 280f;
    public float bakeDuration   = 20f;    // seconds of in-range time needed
    public float burnThreshold  = 240f;   // above this = burning fast

    [Header("UI References")]
    public Slider tempSlider;
    public TMP_Text tempLabel;
    public Image breadImage;
    public Image ovenGlow;               // Tinted red/orange based on temp
    public Image bakeProgressFill;
    public TMP_Text statusText;
    public TMP_Text instructionText;

    [Header("Bread Color Gradient")]
    public Gradient breadColorGradient; // 0=pale dough, 0.5=golden, 0.8=dark, 1=burned black

    private float bakeProgress;          // 0-1
    private float burnAccumulator;
    private bool  phaseActive;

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
        phaseActive = (phase == GameManager.BreadPhase.Baking);
        gameObject.SetActive(phaseActive);
        if (phaseActive) Initialise();
    }

    void Initialise()
    {
        bakeProgress     = 0f;
        burnAccumulator  = 0f;
        tempSlider.minValue = minTemp;
        tempSlider.maxValue = maxTemp;
        tempSlider.value    = minTemp;
        bakeProgressFill.fillAmount = 0f;
        instructionText.text = $"Set oven temp between {idealTempMin}°C–{idealTempMax}°C and hold it there!";
        UpdateBreadVisual();
    }

    void Update()
    {
        if (!phaseActive) return;

        float temp = tempSlider.value;
        tempLabel.text = $"{temp:F0}°C";

        // Oven glow colour
        float glowT = Mathf.InverseLerp(minTemp, maxTemp, temp);
        ovenGlow.color = Color.Lerp(new Color(0.3f, 0.1f, 0f, 0.3f),
                                     new Color(1f,   0.3f, 0f, 0.8f), glowT);

        bool inRange = temp >= idealTempMin && temp <= idealTempMax;

        if (inRange)
        {
            bakeProgress += Time.deltaTime / bakeDuration;
            statusText.text = "<color=green>Perfect temperature!</color>";
        }
        else if (temp > burnThreshold)
        {
            burnAccumulator += Time.deltaTime;
            bakeProgress    += Time.deltaTime / bakeDuration * 0.3f; // still bakes, badly
            statusText.text  = "<color=red>IT'S BURNING!!! TURN IT DOWN!</color>";
            GameManager.Instance.ModifyScore(-Time.deltaTime * 3f);
        }
        else if (temp < idealTempMin)
        {
            statusText.text = "<color=#aaaaff>Too cold — turn it up!</color>";
            // No progress below ideal
        }
        else // too hot but not burning
        {
            bakeProgress += Time.deltaTime / bakeDuration * 0.6f;
            statusText.text = "<color=orange>A bit hot — ease off slightly.</color>";
        }

        bakeProgress = Mathf.Clamp01(bakeProgress);
        bakeProgressFill.fillAmount = bakeProgress;
        UpdateBreadVisual();

        if (bakeProgress >= 1f)
        {
            phaseActive = false;
            // Score: −burnAccumulator penalty, capped
            float penalty = Mathf.Clamp(burnAccumulator * 2f, 0f, 15f);
            GameManager.Instance.CompletePhase(10f - penalty);
        }
    }

    void UpdateBreadVisual()
    {
        // Bread colour tracks bake progress
        float burnT = Mathf.Clamp01(bakeProgress + burnAccumulator * 0.1f);
        breadImage.color = breadColorGradient.Evaluate(burnT);
    }
}
