using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Phase 9 – Mouse-Driven Buttering
///
/// The player holds LMB and paints butter across the bread slice.
/// We use a RenderTexture-based approach: a small butter "brush" paints
/// yellow pixels onto a mask texture laid over the bread.
/// Coverage percentage drives completion.
///
/// For projects without a custom shader, we fall back to tracking mouse
/// distance painted across the bread rect.
/// </summary>
public class ButteringPhase : MonoBehaviour
{
    [Header("Settings")]
    [Range(0f, 1f)]
    public float coverageRequired = 0.80f;   // 80% of bread surface
    public float brushRadius      = 30f;     // pixels

    [Header("UI References")]
    public RectTransform breadSliceRect;
    public RawImage      butterMaskImage;   // RenderTexture target
    public Image         coverageFill;
    public TMP_Text      coverageText;
    public TMP_Text      feedbackText;
    public TMP_Text      instructionText;
    public Image         butterKnifeImage;  // Follows mouse

    [Header("Render Texture (assign in Inspector)")]
    public RenderTexture butterRT;          // e.g. 256x256

    private Texture2D    paintTexture;
    private int          texWidth, texHeight;
    private int          paintedPixels;
    private int          totalPixels;
    private bool         phaseActive;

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
        phaseActive = (phase == GameManager.BreadPhase.Buttering);
        gameObject.SetActive(phaseActive);
        if (phaseActive) Initialise();
    }

    void Initialise()
    {
        texWidth  = butterRT != null ? butterRT.width  : 256;
        texHeight = butterRT != null ? butterRT.height : 256;
        totalPixels = texWidth * texHeight;
        paintedPixels = 0;

        // Create a writable Texture2D and assign to RawImage
        paintTexture = new Texture2D(texWidth, texHeight, TextureFormat.RGBA32, false);
        Color[] clear = new Color[totalPixels];
        for (int i = 0; i < clear.Length; i++)
            clear[i] = new Color(1f, 1f, 1f, 0f); // transparent
        paintTexture.SetPixels(clear);
        paintTexture.Apply();

        if (butterMaskImage != null)
            butterMaskImage.texture = paintTexture;

        coverageFill.fillAmount = 0f;
        coverageText.text       = "0% buttered";
        feedbackText.text       = "";
        instructionText.text    = "Hold and drag to spread the butter!";
    }

    void Update()
    {
        if (!phaseActive) return;

        // Butter knife follows mouse
        if (butterKnifeImage != null)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                breadSliceRect.parent as RectTransform,
                Input.mousePosition, null, out Vector2 knifePos);
            butterKnifeImage.rectTransform.anchoredPosition = knifePos;
        }

        if (Input.GetMouseButton(0))
        {
            // Map screen position to texture UV
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                breadSliceRect, Input.mousePosition, null, out Vector2 localPos))
            {
                // localPos is in the rect's local space; normalise to 0-1
                Rect r = breadSliceRect.rect;
                float u = (localPos.x - r.xMin) / r.width;
                float v = (localPos.y - r.yMin) / r.height;

                if (u >= 0f && u <= 1f && v >= 0f && v <= 1f)
                    PaintAt(u, v);
            }
        }
    }

    void PaintAt(float u, float v)
    {
        int cx = Mathf.RoundToInt(u * texWidth);
        int cy = Mathf.RoundToInt(v * texHeight);
        int rad = Mathf.RoundToInt(brushRadius);
        int newPixels = 0;

        Color butterColor = new Color(1f, 0.9f, 0.4f, 0.85f); // warm yellow

        for (int x = cx - rad; x <= cx + rad; x++)
        {
            for (int y = cy - rad; y <= cy + rad; y++)
            {
                if (x < 0 || x >= texWidth || y < 0 || y >= texHeight) continue;
                if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > rad * rad) continue;

                Color existing = paintTexture.GetPixel(x, y);
                if (existing.a < 0.5f)
                {
                    paintTexture.SetPixel(x, y, butterColor);
                    newPixels++;
                }
            }
        }

        if (newPixels > 0)
        {
            paintedPixels += newPixels;
            paintTexture.Apply();

            float coverage = (float)paintedPixels / totalPixels;
            coverageFill.fillAmount = coverage;
            coverageText.text = $"{coverage * 100f:F0}% buttered";

            if (coverage >= 0.5f && coverage < 0.8f)
                feedbackText.text = "<color=yellow>Getting there... even coverage!</color>";
            else if (coverage >= 0.8f)
                feedbackText.text = "<color=green>LATHERED IN GLORY!</color>";

            if (coverage >= coverageRequired)
            {
                phaseActive = false;
                float bonus = Mathf.Lerp(5f, 10f, (coverage - coverageRequired) / (1f - coverageRequired));
                GameManager.Instance.CompletePhase(bonus);
            }
        }
    }
}
