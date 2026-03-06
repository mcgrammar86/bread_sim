using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Phase 8 – Mouse-Driven Slicing
///
/// Guide lines appear on the bread.  The player must click and drag a
/// straight cut across each guide line.  Accuracy of the cut angle vs the
/// guide angle earns or loses points.
///
/// Uses a LineRenderer-style UI approach: the player draws a line with the
/// mouse and we measure how close to straight / on-guide it is.
/// </summary>
public class SlicingPhase : MonoBehaviour
{
    [Header("Settings")]
    public int   slicesRequired  = 5;
    public float angleTolerance  = 15f;  // degrees off guide = ok

    [Header("UI References")]
    public RectTransform breadRect;
    public Transform     guideLineParent;
    public GameObject    guideLinePrefab;    // RectTransform Image, rotated
    public GameObject    sliceLinePrefab;    // Visual for player's cut
    public TMP_Text      sliceCountText;
    public TMP_Text      feedbackText;
    public TMP_Text      instructionText;
    public Image         knifeImage;         // Follows the mouse

    private List<RectTransform> guideLines = new List<RectTransform>();
    private int  slicesDone;
    private bool isDragging;
    private Vector2 dragStart;
    private bool phaseActive;

    private static readonly string[] SliceComments = {
        "CLEAN CUT!",
        "BREAD SURGERY!",
        "A KNIFE LIKE A LASER!",
        "RUSTIC... but okay.",
        "THE BREAD WEEPS WITH JOY.",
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
        phaseActive = (phase == GameManager.BreadPhase.Slicing);
        gameObject.SetActive(phaseActive);
        if (phaseActive) Initialise();
    }

    void Initialise()
    {
        slicesDone = 0;
        isDragging = false;

        // Clear old guides
        foreach (Transform child in guideLineParent)
            Destroy(child.gameObject);
        guideLines.Clear();

        // Spawn guide lines (evenly spaced vertical cuts)
        for (int i = 0; i < slicesRequired; i++)
        {
            var go   = Instantiate(guideLinePrefab, guideLineParent);
            var rt   = go.GetComponent<RectTransform>();
            float xPos = Mathf.Lerp(-breadRect.rect.width * 0.4f,
                                     breadRect.rect.width * 0.4f,
                                     (float)(i + 1) / (slicesRequired + 1));
            rt.anchoredPosition = new Vector2(xPos, 0f);
            rt.eulerAngles      = new Vector3(0, 0, 0); // vertical guides
            guideLines.Add(rt);
        }

        sliceCountText.text  = $"0 / {slicesRequired} slices";
        feedbackText.text    = "";
        instructionText.text = "Click and drag across each dotted guide line to slice!";
    }

    void Update()
    {
        if (!phaseActive) return;

        // Knife follows mouse
        if (knifeImage != null)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                breadRect.parent as RectTransform,
                Input.mousePosition, null,
                out Vector2 localPos);
            knifeImage.rectTransform.anchoredPosition = localPos;
        }

        if (Input.GetMouseButtonDown(0))
        {
            isDragging = true;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                breadRect, Input.mousePosition, null, out dragStart);
        }

        if (Input.GetMouseButtonUp(0) && isDragging)
        {
            isDragging = false;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                breadRect, Input.mousePosition, null, out Vector2 dragEnd);

            EvaluateCut(dragStart, dragEnd);
        }
    }

    void EvaluateCut(Vector2 start, Vector2 end)
    {
        Vector2 dir = end - start;
        if (dir.magnitude < 50f)
        {
            feedbackText.text = "<color=grey>Too short — drag all the way across!</color>";
            return;
        }

        float cutAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        // Find nearest uncut guide line
        float bestDist  = float.MaxValue;
        int   bestIndex = -1;
        for (int i = 0; i < guideLines.Count; i++)
        {
            if (guideLines[i] == null) continue;
            float dist = Mathf.Abs(start.x - guideLines[i].anchoredPosition.x);
            if (dist < bestDist) { bestDist = dist; bestIndex = i; }
        }

        if (bestIndex < 0 || bestDist > 80f)
        {
            feedbackText.text = "<color=orange>That's not near a guide line!</color>";
            return;
        }

        // Guide lines are vertical (90°); player should cut close to that
        float guideAngle = 90f;
        float angleDiff  = Mathf.Abs(Mathf.DeltaAngle(cutAngle, guideAngle));

        // Draw slice visual
        Instantiate(sliceLinePrefab, guideLineParent)
            .GetComponent<RectTransform>().anchoredPosition =
                guideLines[bestIndex].anchoredPosition;

        Destroy(guideLines[bestIndex].gameObject);
        guideLines[bestIndex] = null;
        slicesDone++;

        if (angleDiff <= angleTolerance)
        {
            float scoreBonus = Mathf.Lerp(3f, 0f, angleDiff / angleTolerance);
            GameManager.Instance.ModifyScore(scoreBonus);
            feedbackText.text = $"<color=green>{SliceComments[Random.Range(0, SliceComments.Length)]}</color>";
        }
        else
        {
            GameManager.Instance.ModifyScore(-1f);
            feedbackText.text = $"<color=orange>Wonky cut! ({angleDiff:F0}° off)</color>";
        }

        sliceCountText.text = $"{slicesDone} / {slicesRequired} slices";

        if (slicesDone >= slicesRequired)
        {
            phaseActive = false;
            GameManager.Instance.CompletePhase(5f);
        }
    }
}
