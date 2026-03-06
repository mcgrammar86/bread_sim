using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Phase 10 – Eating + Score Screen
///
/// Animated bite sequence: bread slice fills with "bite" cutouts driven by
/// clicking on it.  After enough bites the bread is gone and the final score
/// and a comical rating are displayed.
/// </summary>
public class EatingPhase : MonoBehaviour
{
    [Header("Settings")]
    public int bitesRequired = 6;

    [Header("UI References")]
    public RectTransform breadSliceRect;
    public Image         breadImage;
    public TMP_Text      bitePromptText;
    public TMP_Text      biteCountText;
    public TMP_Text      finalScoreText;
    public TMP_Text      ratingText;
    public TMP_Text      instructionText;
    public GameObject    scorePanel;
    public AudioSource   crunchSound;  // optional

    private int   bitesDone;
    private bool  phaseActive;

    private static readonly (float minScore, string rating, string comment)[] Ratings =
    {
        (90f, "BREAD GOD",       "Artisan bakers bow before you."),
        (75f, "MASTER BAKER",    "A fine loaf! The bread community approves."),
        (60f, "DECENT DOUGHER",  "Edible! That's the important part."),
        (40f, "AMATEUR AMASSER", "It... mostly resembles bread."),
        (  0f, "DOUGH DISASTER",  "The yeast is ashamed. But hey, you tried."),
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
        phaseActive = (phase == GameManager.BreadPhase.Eating);
        gameObject.SetActive(phaseActive);
        if (phaseActive) Initialise();
    }

    void Initialise()
    {
        bitesDone    = 0;
        scorePanel.SetActive(false);
        breadImage.color = Color.white;
        breadSliceRect.localScale = Vector3.one;
        biteCountText.text   = $"0 / {bitesRequired} bites";
        instructionText.text = "Click the bread to EAT IT!";
        bitePromptText.text  = "CHOMP!";
    }

    void Update()
    {
        if (!phaseActive) return;

        if (Input.GetMouseButtonDown(0))
        {
            // Check if click is over the bread
            if (RectTransformUtility.RectangleContainsScreenPoint(breadSliceRect, Input.mousePosition))
            {
                TakeBite();
            }
        }
    }

    void TakeBite()
    {
        bitesDone++;
        biteCountText.text = $"{bitesDone} / {bitesRequired} bites";

        if (crunchSound != null) crunchSound.Play();

        // Shrink bread slightly per bite
        float scale = Mathf.Lerp(1f, 0f, (float)bitesDone / bitesRequired);
        breadSliceRect.localScale = Vector3.one * Mathf.Max(scale, 0.05f);

        // Change colour toward "eaten"
        breadImage.color = Color.Lerp(Color.white, new Color(0.8f, 0.6f, 0.3f, 0f),
                                      (float)bitesDone / bitesRequired);

        string[] munchSFX = { "NOM!", "CHOMP!", "CRUNCH!", "MUNCH!", "GNAW!" };
        bitePromptText.text = munchSFX[Random.Range(0, munchSFX.Length)];

        if (bitesDone >= bitesRequired)
        {
            phaseActive = false;
            GameManager.Instance.CompletePhase(5f);
            StartCoroutine(ShowScore());
        }
    }

    IEnumerator ShowScore()
    {
        yield return new WaitForSeconds(0.5f);
        scorePanel.SetActive(true);

        float score = GameManager.Instance.BreadScore;
        finalScoreText.text = $"Final Score: {score:F1} / 100";

        string rating  = "???";
        string comment = "";
        foreach (var (minScore, r, c) in Ratings)
        {
            if (score >= minScore) { rating = r; comment = c; break; }
        }

        ratingText.text = $"<b>{rating}</b>\n<size=60%>{comment}</size>";
    }
}
