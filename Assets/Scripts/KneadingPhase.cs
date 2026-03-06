using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Phase 4 – Comical Keyboard Mashing: Kneading
///
/// Every unique key pressed within a short window counts as one "knead".
/// Mashing the same key repeatedly gives diminishing returns.
/// The dough reacts visually — it squishes with each press.
/// A rhythm bonus is awarded for consistent timing.
/// </summary>
public class KneadingPhase : MonoBehaviour
{
    [Header("Settings")]
    public int   kneadsRequired     = 60;
    public float sameKeyTimeout     = 0.5f;   // same key counts again after this long
    public float rhythmWindow       = 0.3f;   // seconds — press within this of expected = rhythm bonus
    public float idealRhythmBPM     = 120f;   // target cadence

    [Header("UI References")]
    public RectTransform doughRect;
    public Image progressFill;
    public TMP_Text kneadCountText;
    public TMP_Text comboText;
    public TMP_Text instructionText;
    public TMP_Text rhythmText;

    [Header("Squish Animation")]
    public float squishAmount   = 0.15f;  // how much to squish on press
    public float squishDuration = 0.1f;

    // Tracking
    private int   kneadCount;
    private int   rhythmStreak;
    private float lastKneadTime;
    private float idealInterval;
    private Dictionary<KeyCode, float> lastKeyTimes = new Dictionary<KeyCode, float>();
    private bool  phaseActive;
    private Coroutine squishCoroutine;

    // Comical encouragement messages
    private static readonly string[] Encouragements = {
        "YEAH! PUT YOUR BACK INTO IT!",
        "MY GRANDMA KNEADS FASTER THAN YOU!",
        "THE GLUTEN DEMANDS IT!",
        "SHOW THAT DOUGH WHO'S BOSS!",
        "IS THAT ALL YOU'VE GOT?!",
        "YOUR FINGERS ARE YOUR DESTINY!",
        "KNEAD IT LIKE YOU MEAN IT!",
        "THE BREAD GODS ARE WATCHING!",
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
        phaseActive = (phase == GameManager.BreadPhase.Kneading);
        gameObject.SetActive(phaseActive);
        if (phaseActive) Initialise();
    }

    void Initialise()
    {
        kneadCount   = 0;
        rhythmStreak = 0;
        lastKneadTime = 0f;
        idealInterval = 60f / idealRhythmBPM;
        lastKeyTimes.Clear();

        progressFill.fillAmount = 0f;
        kneadCountText.text     = $"0 / {kneadsRequired} kneads";
        comboText.text          = "";
        rhythmText.text         = "";
        instructionText.text    = "MASH THOSE KEYS to knead the dough!\nVariety is the spice of bread.";
    }

    void Update()
    {
        if (!phaseActive) return;

        // Detect any key press
        if (Input.anyKeyDown)
        {
            foreach (KeyCode kc in System.Enum.GetValues(typeof(KeyCode)))
            {
                // Skip mouse buttons and special keys
                if ((int)kc >= (int)KeyCode.Mouse0) continue;
                if (kc == KeyCode.Escape) continue;

                if (Input.GetKeyDown(kc))
                {
                    TryKnead(kc);
                    break;
                }
            }
        }
    }

    void TryKnead(KeyCode key)
    {
        float now = Time.time;

        // Check same-key cooldown
        if (lastKeyTimes.TryGetValue(key, out float lastTime))
        {
            if (now - lastTime < sameKeyTimeout)
            {
                comboText.text = $"<color=grey>({key} already used — mix it up!)</color>";
                return;
            }
        }
        lastKeyTimes[key] = now;

        // Rhythm check
        bool inRhythm = false;
        if (lastKneadTime > 0f)
        {
            float gap = now - lastKneadTime;
            float diff = Mathf.Abs(gap - idealInterval);
            if (diff <= rhythmWindow)
            {
                rhythmStreak++;
                inRhythm = true;
                if (rhythmStreak >= 5)
                    rhythmText.text = $"<color=yellow>RHYTHM MASTER x{rhythmStreak}!</color>";
            }
            else
            {
                rhythmStreak = 0;
                rhythmText.text = "";
            }
        }
        lastKneadTime = now;

        kneadCount++;
        float bonus = inRhythm && rhythmStreak >= 5 ? 2f : 1f;
        // Count towards virtual knead value; display is just raw count
        progressFill.fillAmount = Mathf.Clamp01((float)kneadCount / kneadsRequired);
        kneadCountText.text     = $"{kneadCount} / {kneadsRequired} kneads";

        // Random encouragement every 10 kneads
        if (kneadCount % 10 == 0)
            comboText.text = Encouragements[Random.Range(0, Encouragements.Length)];

        // Squish animation
        if (squishCoroutine != null) StopCoroutine(squishCoroutine);
        squishCoroutine = StartCoroutine(SquishDough());

        if (kneadCount >= kneadsRequired)
        {
            phaseActive = false;
            float scoreBonus = Mathf.Clamp(rhythmStreak * 0.5f, 0f, 10f);
            GameManager.Instance.CompletePhase(scoreBonus);
        }
    }

    IEnumerator SquishDough()
    {
        Vector3 originalScale = Vector3.one;
        Vector3 squished      = new Vector3(1f + squishAmount, 1f - squishAmount, 1f);

        doughRect.localScale = squished;
        float t = 0f;
        while (t < squishDuration)
        {
            t += Time.deltaTime;
            doughRect.localScale = Vector3.Lerp(squished, originalScale, t / squishDuration);
            yield return null;
        }
        doughRect.localScale = originalScale;
    }
}
