using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Phase 1 – Measuring & Combining Ingredients
///
/// The player is shown a recipe. Each ingredient has a target amount and a
/// slider/input representing how much they are adding.  Once every ingredient
/// is within tolerance, a "Combine!" button becomes active.
/// </summary>
public class MeasuringPhase : MonoBehaviour
{
    [System.Serializable]
    public class Ingredient
    {
        public string name;
        public float targetAmount;          // e.g. 500 (grams / ml)
        public string unit;                 // "g", "ml", "tsp"
        [Range(0f, 1f)] public float tolerance = 0.05f; // ±5 % is fine

        [HideInInspector] public Slider slider;
        [HideInInspector] public TMP_Text label;
        [HideInInspector] public Image indicator;   // green = good, red = wrong
    }

    [Header("Ingredients")]
    public List<Ingredient> ingredients = new List<Ingredient>
    {
        new Ingredient { name = "Flour",        targetAmount = 500, unit = "g"   },
        new Ingredient { name = "Water",        targetAmount = 325, unit = "ml"  },
        new Ingredient { name = "Salt",         targetAmount = 10,  unit = "g"   },
        new Ingredient { name = "Yeast",        targetAmount = 7,   unit = "g"   },
        new Ingredient { name = "Sugar",        targetAmount = 5,   unit = "g"   },
        new Ingredient { name = "Butter",       targetAmount = 30,  unit = "g"   },
    };

    [Header("UI References")]
    public Transform ingredientListParent;   // Vertical layout group
    public GameObject ingredientRowPrefab;   // Prefab: Slider + Label + Indicator
    public Button combineButton;
    public TMP_Text instructionText;

    private bool phaseActive;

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
        phaseActive = (phase == GameManager.BreadPhase.Measuring);
        gameObject.SetActive(phaseActive);

        if (phaseActive) Initialise();
    }

    void Initialise()
    {
        // Clear old rows
        foreach (Transform child in ingredientListParent)
            Destroy(child.gameObject);

        foreach (var ing in ingredients)
        {
            var row = Instantiate(ingredientRowPrefab, ingredientListParent);
            ing.slider    = row.GetComponentInChildren<Slider>();
            ing.label     = row.GetComponentInChildren<TMP_Text>();
            ing.indicator = row.transform.Find("Indicator").GetComponent<Image>();

            ing.slider.minValue = 0;
            ing.slider.maxValue = ing.targetAmount * 2f;
            ing.slider.value    = 0;
            ing.label.text      = $"{ing.name}: 0 {ing.unit} / {ing.targetAmount} {ing.unit}";
            ing.indicator.color = Color.red;

            ing.slider.onValueChanged.AddListener(_ => Refresh());
        }

        combineButton.interactable = false;
        combineButton.onClick.RemoveAllListeners();
        combineButton.onClick.AddListener(OnCombine);

        instructionText.text = "Measure each ingredient carefully!\nGet within 5% of the target amount.";
    }

    void Refresh()
    {
        bool allGood = true;
        foreach (var ing in ingredients)
        {
            float amount = ing.slider.value;
            ing.label.text = $"{ing.name}: {amount:F0} {ing.unit} / {ing.targetAmount} {ing.unit}";

            float ratio = amount / ing.targetAmount;
            bool ok = ratio >= (1f - ing.tolerance) && ratio <= (1f + ing.tolerance);
            ing.indicator.color = ok ? Color.green : Color.red;
            if (!ok) allGood = false;
        }
        combineButton.interactable = allGood;
    }

    void OnCombine()
    {
        // Score bonus for precision
        float totalError = 0f;
        foreach (var ing in ingredients)
            totalError += Mathf.Abs(ing.slider.value - ing.targetAmount) / ing.targetAmount;

        float avgError = totalError / ingredients.Count;
        float scoreBonus = Mathf.Lerp(10f, 0f, avgError / 0.05f);

        GameManager.Instance.CompletePhase(scoreBonus);
    }
}
