using System;
using System.Globalization;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CompassRun.Survival
{
    /// <summary>
    /// Interactive 3D Water Bottle (1.5 L = 1500 ml = 1 full body hydration refill of 5 units, 300 ml/unit).
    /// Supports VR grab + Trigger activate, VR bring-to-mouth drinking, and PC/XR Device Simulator key (F4).
    /// Displays live percentage and liters remaining on a readable World-Space mini-HUD ("100% / 1,5 L" -> "87% / 1,3 L")
    /// and scales the interior liquid cylinder smoothly in real time.
    /// </summary>
    [DisallowMultipleComponent]
    public class WaterBottle : MonoBehaviour
    {
        private static readonly CultureInfo RoCulture = CultureInfo.GetCultureInfo("ro-RO");

        [Header("Referințe (auto-detectate dacă sunt goale)")]
        [SerializeField] private SurvivalManager survivalManager;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private XRGrabInteractable grabInteractable;
        [SerializeField] private Rigidbody bottleRigidbody;

        [Header("Stabilitate pe masa de Start")]
        [Tooltip("Păstrează sticla fixă (kinematic, fără gravitație) pe masa de Start până când jucătorul o apucă prima dată, ca să se mute sigur cu TrailGenerator.")]
        [SerializeField] private bool freezeOnTableUntilGrabbed = true;

        [Tooltip("Activează gravitația și fizica dinamică după ce jucătorul apucă și eliberează sticla.")]
        [SerializeField] private bool enablePhysicsAfterRelease = true;

        [Header("Capacitate & Matematică (1,5 L = 1 umplere completă / 5 unități)")]
        [Tooltip("Capacitatea totală a sticlei în mililitri. 1500 ml = 1,5 L = 100% (echivalent 5 unități hidratare -> 300 ml/unitate).")]
        [Min(100f)]
        [SerializeField] private float maxVolumeMl = 1500f;

        [Tooltip("Cantitatea băută la o înghițitură în mililitri. Implicit: 200 ml (0,2 L).")]
        [Min(10f)]
        [SerializeField] private float sipVolumeMl = 200f;

        [Tooltip("Pauză scurtă (secunde) între două înghițituri consecutive.")]
        [Min(0.1f)]
        [SerializeField] private float drinkCooldownSeconds = 0.85f;

        [Header("Interacțiune VR & PC (XR Device Simulator)")]
        [Tooltip("Distanța maximă față de cameră (gură) la care jucătorul bea automat când ține sticla în mână în VR.")]
        [Range(0.15f, 0.65f)]
        [SerializeField] private float mouthDrinkDistance = 0.34f;

        [Tooltip("Tastă comodă pentru a bea din sticlă în XR Device Simulator / PC.")]
        [SerializeField] private Key pcDrinkKey = Key.F4;

        [Tooltip("Distanța maximă la care tasta de băut pe PC funcționează când jucătorul se află lângă sticlă.")]
        [Range(0.5f, 5f)]
        [SerializeField] private float pcInteractDistance = 2.8f;

        [Tooltip("Unghiul minim (dot product) pentru a considera că jucătorul privește spre sticlă când e mai departe de 1,6 m.")]
        [Range(0f, 0.95f)]
        [SerializeField] private float lookAtDotThreshold = 0.45f;

        [Header("Vizual 3D Lichid & Mini-HUD World-Space")]
        [Tooltip("Transform-ul pivot plasat la baza interioară a lichidului (se scalează pe Y de la 1 la 0).")]
        [SerializeField] private Transform liquidPivot;

        [Tooltip("Renderer-ul cilindrului de lichid (ascuns când sticla ajunge la 0%).")]
        [SerializeField] private Renderer liquidRenderer;

        [Tooltip("Transform-ul Canvas-ului World Space de pe sticlă (orientat lizibil spre jucător).")]
        [SerializeField] private Transform labelCanvasTransform;

        [Tooltip("Offset în world-space (față de poziția sticlei) pentru mini-HUD-ul de pe sticlă.")]
        [SerializeField] private Vector3 labelWorldOffset = new Vector3(0f, 0.21f, 0f);

        [SerializeField] private TextMeshProUGUI volumeLabelText;
        [SerializeField] private Image labelBorderImage;
        [SerializeField] private Image labelDropIcon;

        [Header("Culori Mini-HUD")]
        [SerializeField] private Color fullAccentColor = new Color(0.220f, 0.741f, 0.973f, 1f);
        [SerializeField] private Color emptyAccentColor = new Color(0.58f, 0.64f, 0.68f, 0.85f);

        private float currentVolumeMl;
        private float displayedFill = 1f;
        private float nextDrinkAllowedTime;
        private bool hasBeenGrabbed;
        private bool pendingEnablePhysicsAfterRelease;

        public event System.Action<WaterBottle, float> Drank;
        public float MaxVolumeMl => maxVolumeMl;
        public float CurrentVolumeMl => currentVolumeMl;
        public float ConsumedVolumeMl => Mathf.Max(0f, maxVolumeMl - currentVolumeMl);
        public float SessionConsumedMl { get; private set; }
        public float VolumeNormalized => maxVolumeMl > 0.01f ? Mathf.Clamp01(currentVolumeMl / maxVolumeMl) : 0f;
        public bool IsEmpty => currentVolumeMl <= 0.5f;

        /// <summary>Declanșat după fiecare înghițitură reală: (mlBautiAcum, mlRamasiInSticla).</summary>
        public event Action<float, float> OnWaterConsumed;

        private void Awake()
        {
            ResolveReferences();
            currentVolumeMl = maxVolumeMl;
            displayedFill = 1f;

            if (freezeOnTableUntilGrabbed && !hasBeenGrabbed)
                ApplyTableRestPhysics();

            UpdateVisuals(immediate: true);
        }

        private void Start()
        {
            // Re-confirmăm starea kinematic după eventualele mutări ale zonei Start din TrailGenerator.Start()
            if (freezeOnTableUntilGrabbed && !hasBeenGrabbed)
                ApplyTableRestPhysics();
        }

        private void OnEnable()
        {
            ResolveReferences();

            if (grabInteractable != null)
            {
                grabInteractable.activated.AddListener(OnBottleActivated);
                grabInteractable.selectEntered.AddListener(OnBottleGrabbed);
                grabInteractable.selectExited.AddListener(OnBottleReleased);
            }

            if (survivalManager != null)
                survivalManager.OnStateReset += HandleSurvivalReset;
        }

        private void OnDisable()
        {
            if (grabInteractable != null)
            {
                grabInteractable.activated.RemoveListener(OnBottleActivated);
                grabInteractable.selectEntered.RemoveListener(OnBottleGrabbed);
                grabInteractable.selectExited.RemoveListener(OnBottleReleased);
            }

            if (survivalManager != null)
                survivalManager.OnStateReset -= HandleSurvivalReset;
        }

        private void FixedUpdate()
        {
            if (pendingEnablePhysicsAfterRelease)
            {
                pendingEnablePhysicsAfterRelease = false;
                if (grabInteractable == null || !grabInteractable.isSelected)
                    EnableDynamicPhysics();
            }
        }

        private void Update()
        {
            if (survivalManager == null || playerCamera == null)
                ResolveReferences();

            HandleMouthProximityDrink();
            HandlePCKeyboardDrink();
            UpdateVisuals(immediate: false);
        }

        private void LateUpdate()
        {
            UpdateLabelBillboard();
        }

        private void ResolveReferences()
        {
            if (survivalManager == null)
                survivalManager = SurvivalManager.Instance != null ? SurvivalManager.Instance : FindAnyObjectByType<SurvivalManager>();

            if (playerCamera == null)
            {
                XROrigin origin = survivalManager != null && survivalManager.PlayerXROrigin != null
                    ? survivalManager.PlayerXROrigin
                    : FindAnyObjectByType<XROrigin>();
                playerCamera = origin != null && origin.Camera != null ? origin.Camera : Camera.main;
            }

            if (grabInteractable == null)
                grabInteractable = GetComponent<XRGrabInteractable>();

            if (bottleRigidbody == null)
                bottleRigidbody = GetComponent<Rigidbody>();
        }

        private void ApplyTableRestPhysics()
        {
            if (bottleRigidbody == null)
                return;

            bottleRigidbody.isKinematic = true;
            bottleRigidbody.useGravity = false;
            bottleRigidbody.interpolation = RigidbodyInterpolation.None;
            bottleRigidbody.collisionDetectionMode = CollisionDetectionMode.Discrete;
        }

        private void EnableDynamicPhysics()
        {
            if (bottleRigidbody == null)
                return;

            bottleRigidbody.isKinematic = false;
            bottleRigidbody.useGravity = true;
            bottleRigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            bottleRigidbody.interpolation = RigidbodyInterpolation.Interpolate;
        }

        private void OnBottleGrabbed(SelectEnterEventArgs args)
        {
            hasBeenGrabbed = true;
            pendingEnablePhysicsAfterRelease = false;
        }

        private void OnBottleReleased(SelectExitEventArgs args)
        {
            if (!enablePhysicsAfterRelease)
                return;

            EnableDynamicPhysics();
            // Confirmăm și la următorul FixedUpdate în cazul în care XRGrabInteractable.Drop() restaurează starea inițială kinematic
            pendingEnablePhysicsAfterRelease = true;
        }

        private void OnBottleActivated(ActivateEventArgs args)
        {
            TryDrinkSip();
        }

        /// <summary>
        /// În VR: dacă jucătorul ține sticla în mână și o aduce aproape de cameră (gură), bea o înghițitură.
        /// </summary>
        private void HandleMouthProximityDrink()
        {
            if (grabInteractable == null || !grabInteractable.isSelected || playerCamera == null)
                return;

            float distToMouth = Vector3.Distance(transform.position, playerCamera.transform.position);
            if (distToMouth <= mouthDrinkDistance && Time.time >= nextDrinkAllowedTime)
            {
                TryDrinkSip();
            }
        }

        /// <summary>
        /// În XR Device Simulator / PC: apasă tasta F4 când ții sticla sau când ești lângă ea / o privești.
        /// </summary>
        private void HandlePCKeyboardDrink()
        {
            if (pcDrinkKey == Key.None)
                return;

            Keyboard kb = Keyboard.current;
            if (kb == null || !kb[pcDrinkKey].wasPressedThisFrame)
                return;

            bool isHeld = grabInteractable != null && grabInteractable.isSelected;
            if (!isHeld)
            {
                if (playerCamera == null)
                    return;

                Vector3 toBottle = transform.position - playerCamera.transform.position;
                float dist = toBottle.magnitude;
                if (dist > pcInteractDistance)
                    return;

                // Dacă nu e foarte aproape (< 1,6 m), verificăm că jucătorul chiar privește spre sticlă
                if (dist > 1.6f)
                {
                    float dot = Vector3.Dot(playerCamera.transform.forward, toBottle.normalized);
                    if (dot < lookAtDotThreshold)
                        return;
                }
            }

            TryDrinkSip();
        }

        /// <summary>
        /// Încearcă să bea o înghițitură (default 200 ml). Nu consumă apă dacă hidratarea este deja 5/5;
        /// dacă mai lipsește mai puțin de 200 ml până la plin, bea exact cât este necesar.
        /// </summary>
        public bool TryDrinkSip()
        {
            if (Time.time < nextDrinkAllowedTime)
                return false;

            ResolveReferences();
            if (survivalManager == null || survivalManager.IsDead || survivalManager.SessionPaused)
                return false;

            nextDrinkAllowedTime = Time.time + drinkCooldownSeconds;

            if (IsEmpty)
            {
                Debug.Log("[WaterBottle] Sticla este goală (0% / 0,0 L).", this);
                return false;
            }

            float missingThirst = survivalManager.MissingThirst;
            if (missingThirst <= 0.001f)
            {
                Debug.Log($"[WaterBottle] Hidratarea este deja la maxim ({survivalManager.MaxThirst:0}/{survivalManager.MaxThirst:0}) — nu s-a consumat apă.", this);
                return false;
            }

            // 1500 ml = 5 unități de hidratare => 300 ml per unitate
            float mlPerThirstUnit = maxVolumeMl / Mathf.Max(0.01f, survivalManager.MaxThirst);
            float neededMl = missingThirst * mlPerThirstUnit;
            float drinkMl = Mathf.Min(sipVolumeMl, currentVolumeMl, neededMl);

            if (drinkMl <= 0.5f)
                return false;

            float thirstToAdd = drinkMl / mlPerThirstUnit;
            float absorbedThirst = survivalManager.RestoreThirst(thirstToAdd);
            float consumedMl = absorbedThirst * mlPerThirstUnit;

            currentVolumeMl = Mathf.Max(0f, currentVolumeMl - consumedMl);
            if (currentVolumeMl <= 0.5f)
                currentVolumeMl = 0f;

            SessionConsumedMl += consumedMl;
            UpdateLabelText();
            OnWaterConsumed?.Invoke(consumedMl, currentVolumeMl);

            int percent = GetRemainingPercent();
            string litersFormatted = GetRemainingLitersFormatted();
            Debug.Log($"[WaterBottle] Ai băut {Mathf.RoundToInt(consumedMl)} ml — Rămas: {percent}% ({litersFormatted} L)", this);

            Drank?.Invoke(this, consumedMl);
            return true;
        }

        /// <summary>Reumple sticla la 100% (1,5 L) — apelat la resetarea completă a stării Survival.</summary>
        public void RefillBottle()
        {
            currentVolumeMl = maxVolumeMl;
            SessionConsumedMl = 0f;
            displayedFill = 1f;
            nextDrinkAllowedTime = 0f;
            UpdateVisuals(immediate: true);
        }

        public void ResetForSession()
        {
            RefillBottle();
            hasBeenGrabbed = false;
            pendingEnablePhysicsAfterRelease = false;
            if (freezeOnTableUntilGrabbed) ApplyTableRestPhysics();
        }

        private void HandleSurvivalReset()
        {
            RefillBottle();
        }

        private void UpdateVisuals(bool immediate)
        {
            float targetFill = VolumeNormalized;
            displayedFill = immediate
                ? targetFill
                : Mathf.MoveTowards(displayedFill, targetFill, 3.2f * Time.deltaTime);

            if (liquidPivot != null)
            {
                Vector3 s = liquidPivot.localScale;
                s.y = Mathf.Max(0.0001f, displayedFill);
                liquidPivot.localScale = s;
            }

            if (liquidRenderer != null)
                liquidRenderer.enabled = displayedFill > 0.003f;

            if (immediate)
                UpdateLabelText();
        }

        private void UpdateLabelText()
        {
            int percent = GetRemainingPercent();
            string litersFormatted = GetRemainingLitersFormatted();

            if (volumeLabelText != null)
                volumeLabelText.text = $"{percent}% / {litersFormatted} L";

            Color accent = IsEmpty ? emptyAccentColor : fullAccentColor;
            if (labelDropIcon != null)
                labelDropIcon.color = accent;

            if (labelBorderImage != null)
            {
                Color borderCol = IsEmpty
                    ? new Color(0.65f, 0.70f, 0.75f, 0.28f)
                    : new Color(0.32f, 0.82f, 0.99f, 0.45f);
                labelBorderImage.color = borderCol;
            }
        }

        private void UpdateLabelBillboard()
        {
            if (labelCanvasTransform == null || playerCamera == null)
                return;

            // Poziționăm mini-HUD-ul curat deasupra sticlei (în coordonate world ca să rămână drept chiar dacă sticla e înclinată)
            labelCanvasTransform.position = transform.position + labelWorldOffset;

            Vector3 dirFromCamera = labelCanvasTransform.position - playerCamera.transform.position;
            if (dirFromCamera.sqrMagnitude > 0.0001f)
            {
                labelCanvasTransform.rotation = Quaternion.LookRotation(dirFromCamera.normalized, Vector3.up);
            }
        }

        private int GetRemainingPercent()
        {
            if (maxVolumeMl <= 0.01f)
                return 0;

            return Mathf.Clamp(Mathf.RoundToInt((currentVolumeMl / maxVolumeMl) * 100f), 0, 100);
        }

        private string GetRemainingLitersFormatted()
        {
            float liters = currentVolumeMl / 1000f;
            return liters.ToString("0.0", RoCulture);
        }

        [ContextMenu("Debug: Bea o înghițitură (200 ml)")]
        public void DebugDrinkSip()
        {
            nextDrinkAllowedTime = 0f;
            TryDrinkSip();
        }
    }
}
