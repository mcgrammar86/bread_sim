using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Central state machine for the Bread Simulator.
/// Each phase script listens for OnPhaseChanged and activates/deactivates itself.
/// Call GameManager.Instance.CompletePhase() to advance.
/// </summary>
public class GameManager : MonoBehaviour
{
    public enum BreadPhase
    {
        Measuring,
        Mixing,
        FirstProof,
        Kneading,
        SecondProof,
        Shaping,
        Baking,
        Slicing,
        Buttering,
        Eating,
        Done
    }

    public static GameManager Instance { get; private set; }

    [Header("Current Phase (read-only)")]
    [SerializeField] private BreadPhase currentPhase = BreadPhase.Measuring;
    public BreadPhase CurrentPhase => currentPhase;

    // Raised whenever the phase changes. Passes the new phase.
    public UnityEvent<BreadPhase> OnPhaseChanged = new UnityEvent<BreadPhase>();

    // Bread quality score accumulated across phases (0-100)
    public float BreadScore { get; private set; } = 50f;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    void Start()
    {
        OnPhaseChanged.Invoke(currentPhase);
    }

    /// <summary>Call from any phase script when it is finished.</summary>
    public void CompletePhase(float phaseScoreContribution = 0f)
    {
        BreadScore = Mathf.Clamp(BreadScore + phaseScoreContribution, 0f, 100f);

        if (currentPhase == BreadPhase.Done) return;

        currentPhase = (BreadPhase)((int)currentPhase + 1);
        Debug.Log($"[GameManager] Phase -> {currentPhase}  Score: {BreadScore:F1}");
        OnPhaseChanged.Invoke(currentPhase);
    }

    /// <summary>Add or remove quality points mid-phase.</summary>
    public void ModifyScore(float delta)
    {
        BreadScore = Mathf.Clamp(BreadScore + delta, 0f, 100f);
    }
}
