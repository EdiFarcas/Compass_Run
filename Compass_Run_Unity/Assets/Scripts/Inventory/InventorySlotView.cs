using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CompassRun.Inventory
{
    /// <summary>
    /// Controls a single Roblox-inspired square hotbar slot styled in Compass Run's
    /// dark-translucent forest glassmorphism aesthetic:
    /// - Top-left slot number badge (1, 2, 3...)
    /// - Optional top-right warm amber dot when item is currently held in hand
    /// - Centered crisp vector icon
    /// - Short clean item name at the bottom (auto-fitted, never clips)
    /// - Smooth scale pop, gentle vertical lift, and luminous cyan border on selection
    /// </summary>
    public class InventorySlotView : MonoBehaviour
    {
        [Header("Referințe Slot")]
        [SerializeField] private RectTransform visualRoot;
        [SerializeField] private Image backgroundImage;
        [SerializeField] private Image topSheenImage;
        [SerializeField] private Image borderImage;
        [SerializeField] private Image bottomAccentBar;
        [SerializeField] private Image iconImage;
        [SerializeField] private Image equippedDotImage;
        [SerializeField] private TextMeshProUGUI numberLabel;
        [SerializeField] private TextMeshProUGUI nameLabel;
        [SerializeField] private Button slotButton;

        [Header("Paletă Forest Glassmorphism (aliniată cu SurvivalHUD)")]
        [SerializeField] private Color emptyBgColor = new Color(0.042f, 0.058f, 0.070f, 0.52f);
        [SerializeField] private Color occupiedBgColor = new Color(0.058f, 0.082f, 0.098f, 0.84f);
        [SerializeField] private Color selectedBgColor = new Color(0.095f, 0.150f, 0.184f, 0.94f);
        [SerializeField] private Color equippedBgColor = new Color(0.115f, 0.110f, 0.082f, 0.90f);

        [SerializeField] private Color emptyBorderColor = new Color(1f, 1f, 1f, 0.10f);
        [SerializeField] private Color occupiedBorderColor = new Color(1f, 1f, 1f, 0.22f);
        [SerializeField] private Color selectedBorderColor = new Color(0.220f, 0.741f, 0.973f, 0.96f);   // #38BDF8 Luminous Cyan
        [SerializeField] private Color equippedBorderColor = new Color(0.961f, 0.620f, 0.043f, 0.85f);   // #F59E0B Warm Amber

        [SerializeField] private Color emptyNumberColor = new Color(0.58f, 0.66f, 0.72f, 0.42f);
        [SerializeField] private Color occupiedNumberColor = new Color(0.74f, 0.82f, 0.88f, 0.84f);
        [SerializeField] private Color selectedNumberColor = new Color(0.45f, 0.86f, 1.00f, 1.00f);

        [SerializeField] private Color occupiedNameColor = new Color(0.88f, 0.93f, 0.96f, 0.92f);
        [SerializeField] private Color selectedNameColor = new Color(1.00f, 1.00f, 1.00f, 1.00f);

        [SerializeField] private Color equippedDotColor = new Color(0.961f, 0.620f, 0.043f, 1.00f);

        [Header("Animație Selecție")]
        [SerializeField] private float selectedScale = 1.075f;
        [SerializeField] private float selectedLiftPixels = 4.5f;
        [SerializeField] private float transitionSpeed = 14f;

        private int slotIndex;
        private bool isOccupied;
        private bool isSelected;
        private bool isEquippedInHand;
        private Color targetIconColor = Color.white;
        private Action<int> onClicked;

        private float currentScale = 1f;
        private float currentLift = 0f;
        private float currentAccentAlpha = 0f;

        public void ConfigureReferences(
            RectTransform visual,
            Image bg,
            Image sheen,
            Image border,
            Image accentBar,
            Image icon,
            Image equippedDot,
            TextMeshProUGUI numLabel,
            TextMeshProUGUI shortNameLabel,
            Button button)
        {
            visualRoot = visual;
            backgroundImage = bg;
            topSheenImage = sheen;
            borderImage = border;
            bottomAccentBar = accentBar;
            iconImage = icon;
            equippedDotImage = equippedDot;
            numberLabel = numLabel;
            nameLabel = shortNameLabel;
            slotButton = button;
        }

        public void Initialize(int index, Action<int> clickCallback)
        {
            slotIndex = index;
            onClicked = clickCallback;

            if (numberLabel != null)
                numberLabel.text = (index + 1).ToString();

            if (slotButton != null)
            {
                slotButton.onClick.RemoveAllListeners();
                slotButton.onClick.AddListener(HandleClick);
            }
        }

        public void SetSlotState(
            bool occupied,
            bool selected,
            bool equippedInHand,
            string shortName,
            Sprite iconSprite,
            Color iconTint,
            bool instant = false)
        {
            isOccupied = occupied;
            isSelected = selected;
            isEquippedInHand = occupied && equippedInHand;
            targetIconColor = iconTint;

            if (numberLabel != null)
                numberLabel.text = (slotIndex + 1).ToString();

            if (iconImage != null)
            {
                iconImage.enabled = occupied && iconSprite != null;
                if (iconSprite != null)
                    iconImage.sprite = iconSprite;
            }

            if (nameLabel != null)
            {
                nameLabel.enabled = occupied && !string.IsNullOrEmpty(shortName);
                nameLabel.text = occupied ? shortName : string.Empty;
                nameLabel.fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;
            }

            if (equippedDotImage != null)
            {
                equippedDotImage.enabled = isEquippedInHand;
                equippedDotImage.color = equippedDotColor;
            }

            if (instant)
                ApplyVisuals(1f);
        }

        private void Update()
        {
            float t = 1f - Mathf.Exp(-transitionSpeed * Time.unscaledDeltaTime);
            ApplyVisuals(t);
        }

        private void ApplyVisuals(float t)
        {
            bool highlighted = isSelected;
            float targetScaleVal = highlighted ? selectedScale : (isOccupied ? 1.0f : 0.96f);
            float targetLiftVal = highlighted ? selectedLiftPixels : 0f;

            currentScale = Mathf.Lerp(currentScale, targetScaleVal, t);
            currentLift = Mathf.Lerp(currentLift, targetLiftVal, t);

            if (visualRoot != null)
            {
                visualRoot.localScale = Vector3.one * currentScale;
                visualRoot.anchoredPosition = new Vector2(0f, currentLift);
            }

            Color targetBg = !isOccupied
                ? (isSelected ? Color.Lerp(emptyBgColor, selectedBgColor, 0.35f) : emptyBgColor)
                : (isSelected ? selectedBgColor : (isEquippedInHand ? equippedBgColor : occupiedBgColor));

            Color targetBorder = isSelected
                ? selectedBorderColor
                : (isEquippedInHand ? equippedBorderColor : (isOccupied ? occupiedBorderColor : emptyBorderColor));

            Color targetNum = isSelected
                ? selectedNumberColor
                : (isEquippedInHand ? equippedDotColor : (isOccupied ? occupiedNumberColor : emptyNumberColor));

            if (backgroundImage != null)
                backgroundImage.color = Color.Lerp(backgroundImage.color, targetBg, t);

            if (borderImage != null)
                borderImage.color = Color.Lerp(borderImage.color, targetBorder, t);

            if (topSheenImage != null)
            {
                float sheenAlpha = isSelected ? 0.085f : (isOccupied ? 0.048f : 0.022f);
                Color sc = topSheenImage.color;
                sc.a = Mathf.Lerp(sc.a, sheenAlpha, t);
                topSheenImage.color = sc;
            }

            if (numberLabel != null)
                numberLabel.color = Color.Lerp(numberLabel.color, targetNum, t);

            if (nameLabel != null && nameLabel.enabled)
            {
                Color targetName = isSelected ? selectedNameColor : occupiedNameColor;
                nameLabel.color = Color.Lerp(nameLabel.color, targetName, t);
            }

            if (iconImage != null && iconImage.enabled)
            {
                float iconAlpha = isSelected || isEquippedInHand ? 1f : 0.88f;
                Color desiredIcon = new Color(targetIconColor.r, targetIconColor.g, targetIconColor.b, iconAlpha);
                iconImage.color = Color.Lerp(iconImage.color, desiredIcon, t);
            }

            if (bottomAccentBar != null)
            {
                float targetBarAlpha = isSelected ? 0.98f : (isEquippedInHand ? 0.72f : 0f);
                currentAccentAlpha = Mathf.Lerp(currentAccentAlpha, targetBarAlpha, t);
                Color barColor = isSelected ? selectedBorderColor : equippedDotColor;
                barColor.a = currentAccentAlpha;
                bottomAccentBar.color = barColor;
            }
        }

        private void HandleClick()
        {
            onClicked?.Invoke(slotIndex);
        }
    }
}
