using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CompassRun.Survival
{
    /// <summary>
    /// Controls the modern dark-translucent glassmorphism Thirst (Hydration) HUD in the bottom-right corner:
    /// - Human body silhouette masked with a smooth vertical cyan-blue water gradient that drops from top to bottom
    /// - Subtle animated water surface highlight at the current fill level
    /// - 5 fine level tick marks + crisp X/5 numeric readout
    /// - Discreet pulsing orange/red warning accent when hydration is critical (<= 1 unit or 0)
    /// </summary>
    [DisallowMultipleComponent]
    public class ThirstHUDController : MonoBehaviour
    {
        private static readonly CultureInfo RoCulture = CultureInfo.GetCultureInfo("ro-RO");

        [Header("Referință SurvivalManager (auto-detectată dacă este goală)")]
        [SerializeField] private SurvivalManager survivalManager;

        [Header("Elemente Card Glassmorphism Dreapta-Jos")]
        [SerializeField] private CanvasGroup thirstCanvasGroup;
        [SerializeField] private Image cardBorderImage;
        [SerializeField] private Image dropIconImage;
        [SerializeField] private TextMeshProUGUI valueLabel;

        [Header("Siluetă Umană & Strat de Apă")]
        [SerializeField] private Image silhouetteBodyBaseImage;
        [SerializeField] private Image silhouetteOutlineImage;
        [SerializeField] private Image waterFillImage;
        [SerializeField] private RectTransform waterSurfaceWaveRect;
        [SerializeField] private Image waterSurfaceWaveImage;

        [Header("5 Marcaje Fine de Nivel (de jos = 1 la sus = 5)")]
        [SerializeField] private List<Image> levelTickImages = new List<Image>();

        [Header("Paletă Modernă Hidratare & Avertizare Critică")]
        [SerializeField] private Color normalOutlineColor = new Color(0.76f, 0.93f, 1.00f, 0.52f);
        [SerializeField] private Color criticalOutlineColor = new Color(0.98f, 0.34f, 0.24f, 0.92f);
        [SerializeField] private Color normalWaterTint = Color.white;
        [SerializeField] private Color lowWaterTint = new Color(1.00f, 0.62f, 0.45f, 1f);
        [SerializeField] private Color dropNormalColor = new Color(0.220f, 0.741f, 0.973f, 1f);
        [SerializeField] private Color dropCriticalColor = new Color(0.98f, 0.36f, 0.25f, 1f);
        [SerializeField] private Color tickActiveColor = new Color(0.32f, 0.84f, 0.99f, 0.92f);
        [SerializeField] private Color tickEmptyColor = new Color(0.55f, 0.65f, 0.72f, 0.24f);
        [SerializeField] private Color cardBorderNormalColor = new Color(1f, 1f, 1f, 0.16f);
        [SerializeField] private Color cardBorderCriticalColor = new Color(0.95f, 0.38f, 0.22f, 0.65f);

        [Header("Animații & Tranziții")]
        [Min(1f)]
        [SerializeField] private float fillSmoothSpeed = 5.5f;

        [Min(0.5f)]
        [SerializeField] private float criticalPulseSpeed = 3.2f;

        [Min(0.1f)]
        [SerializeField] private float waveSpeed = 2.4f;

        private float targetThirst = 5f;
        private float maxThirst = 5f;
        private float displayedFill = 1f;
        private bool isDead;

        private void OnEnable()
        {
            ResolveManager();
            Subscribe();
            SyncImmediatelyFromManager();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            UpdateVisibility(dt);
            UpdateWaterFillAndWave(dt);
            UpdateLevelTicks(dt);
            UpdateCriticalAccents(dt);
        }

        private void ResolveManager()
        {
            if (survivalManager == null)
                survivalManager = SurvivalManager.Instance != null ? SurvivalManager.Instance : FindAnyObjectByType<SurvivalManager>();
        }

        private void Subscribe()
        {
            if (survivalManager == null)
                return;

            survivalManager.OnThirstChanged += HandleThirstChanged;
            survivalManager.OnPlayerDied += HandlePlayerDied;
            survivalManager.OnStateReset += HandleStateReset;
        }

        private void Unsubscribe()
        {
            if (survivalManager == null)
                return;

            survivalManager.OnThirstChanged -= HandleThirstChanged;
            survivalManager.OnPlayerDied -= HandlePlayerDied;
            survivalManager.OnStateReset -= HandleStateReset;
        }

        private void SyncImmediatelyFromManager()
        {
            if (survivalManager == null)
                return;

            maxThirst = Mathf.Max(0.01f, survivalManager.MaxThirst);
            targetThirst = survivalManager.CurrentThirst;
            displayedFill = Mathf.Clamp01(targetThirst / maxThirst);
            isDead = survivalManager.IsDead;

            RefreshValueText();
        }

        private void HandleThirstChanged(float current, float max)
        {
            maxThirst = Mathf.Max(0.01f, max);
            targetThirst = current;
            RefreshValueText();
        }

        private void HandlePlayerDied()
        {
            isDead = true;
        }

        private void HandleStateReset()
        {
            SyncImmediatelyFromManager();
        }

        private void RefreshValueText()
        {
            if (valueLabel == null)
                return;

            float rounded = Mathf.Round(targetThirst * 10f) / 10f;
            bool isWhole = Mathf.Abs(rounded - Mathf.Round(rounded)) < 0.05f;
            string currentStr = isWhole
                ? Mathf.RoundToInt(rounded).ToString(RoCulture)
                : rounded.ToString("0.0", RoCulture);
            string maxStr = Mathf.RoundToInt(maxThirst).ToString(RoCulture);

            valueLabel.text = $"{currentStr}/{maxStr}";
        }

        private void UpdateVisibility(float dt)
        {
            if (thirstCanvasGroup == null)
                return;

            float targetAlpha = isDead ? 0f : 1f;
            thirstCanvasGroup.alpha = Mathf.MoveTowards(thirstCanvasGroup.alpha, targetAlpha, 4.5f * dt);
        }

        private void UpdateWaterFillAndWave(float dt)
        {
            float targetFill = maxThirst > 0.01f ? Mathf.Clamp01(targetThirst / maxThirst) : 0f;
            displayedFill = Mathf.MoveTowards(displayedFill, targetFill, fillSmoothSpeed * dt);

            bool critical = !isDead && targetThirst <= (survivalManager != null ? survivalManager.ThirstCriticalThreshold : 1f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * criticalPulseSpeed * Mathf.PI);

            if (waterFillImage != null)
            {
                // Intervalul vertical efectiv al siluetei este [0.04, 0.95] din textură, astfel încât 0..1 corespunde exact din tălpi până în creștet
                float visualFill = displayedFill <= 0.001f ? 0f : Mathf.Lerp(0.045f, 0.955f, displayedFill);
                waterFillImage.fillAmount = visualFill;
                Color targetTint = critical
                    ? Color.Lerp(normalWaterTint, lowWaterTint, 0.35f + 0.45f * pulse)
                    : normalWaterTint;
                waterFillImage.color = Color.Lerp(waterFillImage.color, targetTint, 8f * dt);
            }

            if (waterSurfaceWaveRect != null && waterSurfaceWaveImage != null)
            {
                bool showWave = displayedFill > 0.025f && displayedFill < 0.985f;
                float targetWaveAlpha = showWave ? 0.85f : 0f;

                Color waveCol = waterSurfaceWaveImage.color;
                waveCol.a = Mathf.MoveTowards(waveCol.a, targetWaveAlpha, 5f * dt);
                waterSurfaceWaveImage.color = waveCol;

                if (waveCol.a > 0.01f)
                {
                    float visualY = Mathf.Lerp(0.045f, 0.955f, displayedFill);
                    float bob = Mathf.Sin(Time.unscaledTime * waveSpeed) * 0.006f;
                    waterSurfaceWaveRect.anchorMin = new Vector2(-0.15f, visualY + bob);
                    waterSurfaceWaveRect.anchorMax = new Vector2(1.15f, visualY + bob);

                    // Ușoară unduire orizontală lină
                    float swayX = Mathf.Sin(Time.unscaledTime * (waveSpeed * 0.85f)) * 7f;
                    waterSurfaceWaveRect.anchoredPosition = new Vector2(swayX, 0f);
                }
            }
        }

        private void UpdateLevelTicks(float dt)
        {
            if (levelTickImages == null || levelTickImages.Count == 0)
                return;

            bool critical = !isDead && targetThirst <= (survivalManager != null ? survivalManager.ThirstCriticalThreshold : 1f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * criticalPulseSpeed * Mathf.PI);

            for (int i = 0; i < levelTickImages.Count; i++)
            {
                Image tick = levelTickImages[i];
                if (tick == null)
                    continue;

                // i = 0 corespunde unității 1 (jos), i = 4 corespunde unității 5 (sus)
                float fillFraction = Mathf.Clamp01(targetThirst - i);
                Color activeCol = (critical && i == 0)
                    ? Color.Lerp(dropCriticalColor, new Color(1f, 0.58f, 0.25f, 1f), pulse)
                    : tickActiveColor;

                Color targetColor = Color.Lerp(tickEmptyColor, activeCol, fillFraction);
                if (critical && targetThirst <= 0.01f && i == 0)
                    targetColor = Color.Lerp(tickEmptyColor, new Color(0.95f, 0.28f, 0.22f, 0.65f), pulse);

                tick.color = Color.Lerp(tick.color, targetColor, 10f * dt);
            }
        }

        private void UpdateCriticalAccents(float dt)
        {
            bool critical = !isDead && targetThirst <= (survivalManager != null ? survivalManager.ThirstCriticalThreshold : 1f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * criticalPulseSpeed * Mathf.PI);

            if (silhouetteBodyBaseImage != null)
            {
                Color normalBase = new Color(0.75f, 0.90f, 0.96f, 0.14f);
                Color criticalBase = new Color(0.95f, 0.30f, 0.22f, 0.22f + 0.12f * pulse);
                silhouetteBodyBaseImage.color = Color.Lerp(silhouetteBodyBaseImage.color, critical ? criticalBase : normalBase, 8f * dt);
            }

            if (silhouetteOutlineImage != null)
            {
                Color targetOutline = critical
                    ? Color.Lerp(new Color(0.95f, 0.50f, 0.20f, 0.72f), criticalOutlineColor, pulse)
                    : normalOutlineColor;
                silhouetteOutlineImage.color = Color.Lerp(silhouetteOutlineImage.color, targetOutline, 8f * dt);
            }

            if (cardBorderImage != null)
            {
                Color targetBorder = critical
                    ? Color.Lerp(cardBorderNormalColor, cardBorderCriticalColor, 0.35f + 0.65f * pulse)
                    : cardBorderNormalColor;
                cardBorderImage.color = Color.Lerp(cardBorderImage.color, targetBorder, 8f * dt);
            }

            if (dropIconImage != null)
            {
                Color targetDrop = critical
                    ? Color.Lerp(new Color(0.98f, 0.56f, 0.20f, 1f), dropCriticalColor, pulse)
                    : dropNormalColor;
                dropIconImage.color = Color.Lerp(dropIconImage.color, targetDrop, 10f * dt);
                float iconScale = critical ? (1f + pulse * 0.12f) : 1f;
                dropIconImage.rectTransform.localScale = Vector3.one * iconScale;
            }

            if (valueLabel != null)
            {
                Color normalText = new Color(0.78f, 0.90f, 0.96f, 0.95f);
                Color targetText = critical
                    ? Color.Lerp(new Color(1f, 0.65f, 0.38f, 1f), new Color(1f, 0.38f, 0.30f, 1f), pulse)
                    : normalText;
                valueLabel.color = Color.Lerp(valueLabel.color, targetText, 8f * dt);
            }
        }
    }
}
