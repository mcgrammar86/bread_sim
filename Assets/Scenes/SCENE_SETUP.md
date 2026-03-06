# Bread Simulator – Unity Scene Setup Guide

## Unity Version
Tested with **Unity 2022 LTS** (URP or Built-in RP). Requires **TextMeshPro**.

---

## Hierarchy Structure

```
BreadSimulator (Scene root)
├── [Canvas] MainCanvas  (Screen Space – Overlay, Canvas Scaler: Scale With Screen, 1920×1080)
│   ├── FadePanel           → Image, full-screen black, starts alpha=0
│   ├── HUD
│   │   ├── PhaseTitleText  → TMP_Text (top-center)
│   │   └── GlobalScoreText → TMP_Text (top-right)
│   │
│   ├── MeasuringPanel      ← MeasuringPhase.cs
│   │   ├── InstructionText
│   │   ├── IngredientListParent  (Vertical Layout Group)
│   │   └── CombineButton
│   │
│   ├── MixingPanel         ← MixingPhase.cs
│   │   ├── BowlImage       (Circle sprite, ~400px diameter)
│   │   ├── ProgressBar     (Image, fillAmount)
│   │   ├── InstructionText
│   │   └── SplatText
│   │
│   ├── ProofingPanel_1     ← ProofingPhase.cs  (whichPhase = FirstProof)
│   │   ├── DoughImage
│   │   ├── TimerFill
│   │   ├── TimerText
│   │   ├── InstructionText
│   │   └── DeflateText
│   │
│   ├── KneadingPanel       ← KneadingPhase.cs
│   │   ├── DoughRect
│   │   ├── ProgressBar
│   │   ├── KneadCountText
│   │   ├── ComboText
│   │   ├── RhythmText
│   │   └── InstructionText
│   │
│   ├── ProofingPanel_2     ← ProofingPhase.cs  (whichPhase = SecondProof)
│   │   └── (same children as ProofingPanel_1)
│   │
│   ├── ShapingPanel        ← ShapingPhase.cs
│   │   ├── DoughRect
│   │   ├── SequenceDisplay
│   │   ├── PlayerInputDisplay
│   │   ├── FeedbackText
│   │   ├── InstructionText
│   │   ├── SequenceTimerFill
│   │   └── OverallProgressFill
│   │
│   ├── BakingPanel         ← BakingPhase.cs
│   │   ├── TempSlider      (min=100, max=280)
│   │   ├── TempLabel
│   │   ├── BreadImage
│   │   ├── OvenGlow        (full-panel semi-transparent Image)
│   │   ├── BakeProgressFill
│   │   ├── StatusText
│   │   └── InstructionText
│   │
│   ├── SlicingPanel        ← SlicingPhase.cs
│   │   ├── BreadRect
│   │   ├── GuideLineParent (empty RectTransform)
│   │   ├── SliceCountText
│   │   ├── FeedbackText
│   │   ├── InstructionText
│   │   └── KnifeImage      (follows mouse)
│   │
│   ├── ButteringPanel      ← ButteringPhase.cs
│   │   ├── BreadSliceRect
│   │   ├── ButterMaskImage (RawImage, assign RenderTexture 256×256)
│   │   ├── CoverageFill
│   │   ├── CoverageText
│   │   ├── FeedbackText
│   │   ├── InstructionText
│   │   └── ButterKnifeImage
│   │
│   └── EatingPanel         ← EatingPhase.cs
│       ├── BreadSliceRect
│       ├── BreadImage
│       ├── BitePromptText
│       ├── BiteCountText
│       ├── InstructionText
│       └── ScorePanel      (child panel, starts inactive)
│           ├── FinalScoreText
│           └── RatingText
│
├── GameManager             ← GameManager.cs (singleton, DontDestroyOnLoad)
└── UIManager               ← UIManager.cs
    (refs: PhaseTitleText, GlobalScoreText, FadePanel)
```

---

## Prefabs to Create

### IngredientRowPrefab
```
IngredientRow (Horizontal Layout Group)
├── Label (TMP_Text)
├── Slider
└── Indicator (Image, 30×30 circle)
```

### GuideLinePrefab
```
GuideLine (RectTransform)
└── Image  — white dotted line, 4px wide, height=breadHeight, alpha=0.6
```

### SliceLinePrefab
```
SliceLine (RectTransform)
└── Image  — yellow solid line, 4px wide
```

---

## Key Inspector Assignments

| Script | Field | Assign |
|---|---|---|
| GameManager | — | (auto-singleton) |
| UIManager | fadePanel | FadePanel Image |
| MeasuringPhase | ingredientListParent | IngredientListParent |
| MeasuringPhase | ingredientRowPrefab | IngredientRowPrefab |
| MixingPhase | bowlRect | BowlImage RectTransform |
| MixingPhase | bowlRadiusUI | ~200 (half BowlImage width) |
| ProofingPhase | whichPhase | FirstProof / SecondProof |
| BakingPhase | breadColorGradient | Pale→Golden→Dark Brown→Black |
| ButteringPhase | butterRT | 256×256 RenderTexture asset |
| SlicingPhase | slicesRequired | 5 |

---

## Game Flow Summary

| # | Phase | Input |
|---|---|---|
| 1 | Measuring | Sliders (mouse) + Combine button |
| 2 | Mixing | Click-drag circles in bowl (mouse) |
| 3 | First Proof | Wait / don't click (timer) |
| 4 | Kneading | **Keyboard mashing** (any keys, variety rewarded) |
| 5 | Second Proof | Wait again (timer) |
| 6 | Shaping | **Keyboard sequence mashing** |
| 7 | Baking | Temperature slider (mouse) |
| 8 | Slicing | Click-drag cuts (mouse) |
| 9 | Buttering | Click-drag paint (mouse) |
| 10 | Eating | Click bread repeatedly (mouse) |

---

## Score System

- Base score: **50**
- Each phase awards up to **+10** for quality play
- Penalties deducted for: splatter, burning, early poking, wrong keys, wonky cuts
- Final ratings: **Bread God / Master Baker / Decent Dougher / Amateur Amasser / Dough Disaster**
