using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Phase 2 – Mouse-Driven Mixing
///
/// The player drags the mouse in circular motions over the bowl.
/// We track total arc-length of mouse movement inside the bowl collider.
/// A progress bar fills; when full the dough is mixed.
///
/// Quality: faster mixing (up to a point) = slightly better gluten; too fast = splatter penalty.
/// </summary>
public class MixingPhase : MonoBehaviour
{
    [Header("Settings")]
    public float requiredDistance   = 3000f;  // pixels of mouse travel to finish
    public float splatPenaltySpeed  = 800f;   // px/s — above this you're making a mess
    public float bowlRadiusUI       = 200f;   // radius of the bowl image in pixels

    [Header("UI References")]
    public RectTransform bowlRect;       // The bowl image rect
    public Image progressFill;           // Mixing progress bar fill
    public TMP_Text instructionText;
    public TMP_Text splatText;           // Shows splatter warnings
    public ParticleSystem flourPuffPS;   // Optional particle system for flour puffs

    private float travelledDistance;
    private float splatPenalty;
    private bool  phaseActive;
    private Vector2 lastMousePos;
    private bool  mouseWasDown;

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
        phaseActive = (phase == GameManager.BreadPhase.Mixing);
        gameObject.SetActive(phaseActive);
        if (phaseActive) Initialise();
    }

    void Initialise()
    {
        travelledDistance = 0f;
        splatPenalty      = 0f;
        mouseWasDown      = false;
        progressFill.fillAmount = 0f;
        instructionText.text = "Click and drag in circles to mix the dough!";
        splatText.text       = "";
    }

    void Update()
    {
        if (!phaseActive) return;

        bool mouseDown = Input.GetMouseButton(0);

        if (mouseDown)
        {
            Vector2 currentMousePos = Input.mousePosition;

            // Only track movement when cursor is over the bowl
            if (IsOverBowl(currentMousePos))
            {
                if (mouseWasDown)
                {
                    float delta = Vector2.Distance(currentMousePos, lastMousePos);
                    travelledDistance += delta;

                    // Speed penalty
                    float speed = delta / Time.deltaTime;
                    if (speed > splatPenaltySpeed)
                    {
                        float excess = (speed - splatPenaltySpeed) / splatPenaltySpeed;
                        splatPenalty += excess * Time.deltaTime * 5f;
                        splatText.text = $"<color=red>Whoa! You're making a mess! -{splatPenalty:F0}pts</color>";
                        if (flourPuffPS != null && !flourPuffPS.isPlaying) flourPuffPS.Play();
                        GameManager.Instance.ModifyScore(-excess * Time.deltaTime * 2f);
                    }
                    else
                    {
                        splatText.text = "";
                        if (flourPuffPS != null && flourPuffPS.isPlaying) flourPuffPS.Stop();
                    }
                }

                lastMousePos  = currentMousePos;
                mouseWasDown  = true;
            }
            else
            {
                mouseWasDown = false;
            }
        }
        else
        {
            mouseWasDown = false;
        }

        progressFill.fillAmount = Mathf.Clamp01(travelledDistance / requiredDistance);

        if (travelledDistance >= requiredDistance)
        {
            phaseActive = false;
            // Score: up to +10 based on how little splatter
            float scoreBonus = Mathf.Lerp(10f, 0f, Mathf.Clamp01(splatPenalty / 20f));
            GameManager.Instance.CompletePhase(scoreBonus);
        }
    }

    bool IsOverBowl(Vector2 screenPos)
    {
        // Convert screen position to local rect position
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            bowlRect, screenPos, null, out Vector2 localPoint);
        return localPoint.magnitude <= bowlRadiusUI;
    }
}
