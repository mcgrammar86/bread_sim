using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Phase 6 – Comical Keyboard Mashing: Shaping
///
/// Shaping uses a sequence-based mash system.  Random key prompts appear on
/// screen (e.g. "→ → ↑ ← SPACE") and the player must hit them in order
/// within a time limit for maximum style points.  Missing keys costs time.
/// Completing all sequences shapes the loaf.
///
/// Visual: the dough rect morphs from a blob toward a clean oval.
/// </summary>
public class ShapingPhase : MonoBehaviour
{
    [Header("Settings")]
    public int   sequencesRequired  = 5;
    public int   keysPerSequence    = 6;
    public float sequenceTimeLimit  = 4f;    // seconds per sequence

    [Header("UI References")]
    public RectTransform doughRect;
    public TMP_Text sequenceDisplay;    // Shows the target keys
    public TMP_Text playerInputDisplay; // Shows what player typed so far
    public TMP_Text feedbackText;
    public TMP_Text instructionText;
    public Image sequenceTimerFill;
    public Image overallProgressFill;

    private static readonly KeyCode[] AllowedKeys = {
        KeyCode.A, KeyCode.B, KeyCode.C, KeyCode.D, KeyCode.E, KeyCode.F,
        KeyCode.G, KeyCode.H, KeyCode.I, KeyCode.J, KeyCode.K, KeyCode.L,
        KeyCode.M, KeyCode.N, KeyCode.O, KeyCode.P, KeyCode.Q, KeyCode.R,
        KeyCode.S, KeyCode.T, KeyCode.U, KeyCode.V, KeyCode.W, KeyCode.X,
        KeyCode.Y, KeyCode.Z, KeyCode.Space,
        KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow
    };

    private static readonly Dictionary<KeyCode, string> KeyLabels = new Dictionary<KeyCode, string> {
        { KeyCode.Space,      "SPC" }, { KeyCode.UpArrow,    "↑" },
        { KeyCode.DownArrow,  "↓" },  { KeyCode.LeftArrow,   "←" },
        { KeyCode.RightArrow, "→" }
    };

    private List<KeyCode> targetSequence = new List<KeyCode>();
    private int  currentIndex;
    private int  completedSequences;
    private float sequenceTimer;
    private bool  phaseActive;

    private static readonly string[] ShapeComments = {
        "FOLD! TUCK! TENSION!",
        "IMAGINE A BEAUTIFUL LOAF!",
        "YOU ARE THE BREAD WHISPERER!",
        "SURFACE TENSION IS KEY!",
        "PERFECT! PROBABLY!",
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
        phaseActive = (phase == GameManager.BreadPhase.Shaping);
        gameObject.SetActive(phaseActive);
        if (phaseActive) Initialise();
    }

    void Initialise()
    {
        completedSequences = 0;
        instructionText.text = "Type the key sequence to shape the dough!\nFaster = better score.";
        overallProgressFill.fillAmount = 0f;
        GenerateNewSequence();
    }

    void GenerateNewSequence()
    {
        targetSequence.Clear();
        for (int i = 0; i < keysPerSequence; i++)
            targetSequence.Add(AllowedKeys[Random.Range(0, AllowedKeys.Length)]);

        currentIndex  = 0;
        sequenceTimer = sequenceTimeLimit;
        feedbackText.text = "";
        RefreshDisplays();
    }

    string KeyName(KeyCode kc) =>
        KeyLabels.TryGetValue(kc, out string label) ? label : kc.ToString().ToUpper();

    void RefreshDisplays()
    {
        // Build coloured sequence string
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < targetSequence.Count; i++)
        {
            string k = KeyName(targetSequence[i]);
            if (i < currentIndex)
                sb.Append($"<color=green>[{k}]</color> ");
            else if (i == currentIndex)
                sb.Append($"<color=yellow><b>[{k}]</b></color> ");
            else
                sb.Append($"[{k}] ");
        }
        sequenceDisplay.text    = sb.ToString();
        playerInputDisplay.text = $"Progress: {currentIndex}/{keysPerSequence}";
    }

    void Update()
    {
        if (!phaseActive) return;

        sequenceTimer -= Time.deltaTime;
        sequenceTimerFill.fillAmount = Mathf.Clamp01(sequenceTimer / sequenceTimeLimit);

        if (sequenceTimer <= 0f)
        {
            // Ran out of time — restart this sequence with penalty
            feedbackText.text = "<color=red>Too slow! Try again!</color>";
            GameManager.Instance.ModifyScore(-3f);
            GenerateNewSequence();
            return;
        }

        foreach (KeyCode kc in AllowedKeys)
        {
            if (Input.GetKeyDown(kc))
            {
                HandleKeyPress(kc);
                break;
            }
        }
    }

    void HandleKeyPress(KeyCode kc)
    {
        if (kc == targetSequence[currentIndex])
        {
            currentIndex++;
            RefreshDisplays();

            if (currentIndex >= keysPerSequence)
            {
                // Sequence complete
                completedSequences++;
                float timeBonus = sequenceTimer / sequenceTimeLimit;
                GameManager.Instance.ModifyScore(timeBonus * 2f);

                feedbackText.text = ShapeComments[Random.Range(0, ShapeComments.Length)];
                overallProgressFill.fillAmount = (float)completedSequences / sequencesRequired;

                // Morph dough toward oval
                float t = (float)completedSequences / sequencesRequired;
                doughRect.localScale = new Vector3(
                    Mathf.Lerp(1.3f, 0.8f, t),
                    Mathf.Lerp(0.8f, 1.2f, t),
                    1f);

                if (completedSequences >= sequencesRequired)
                {
                    phaseActive = false;
                    GameManager.Instance.CompletePhase(5f);
                }
                else
                {
                    GenerateNewSequence();
                }
            }
        }
        else
        {
            // Wrong key — flash red and deduct time
            feedbackText.text = $"<color=red>Wrong! Needed [{KeyName(targetSequence[currentIndex])}]</color>";
            sequenceTimer -= 0.5f;
        }
    }
}
