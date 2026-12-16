using System;
using CompassRun.Course;
using CompassRun.Survival;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

namespace CompassRun.Obstacles
{
    /// <summary>
    /// Gestionează reacția completă la împiedicarea de buștean:
    /// - coborâre bruscă a camerei (VR-safe printr-un nod intermediar CameraStumbleOffset),
    /// - întunecare la margini (URP Vignette),
    /// - sunet puternic de căzătură / lemn,
    /// - penalizare de +15 secunde la cronometrul cursei,
    /// - animație scurtă de redresare a mâinilor + încetinire temporară,
    /// - protecție anti-suprapunere și resetare completă la reluarea cursei.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerStumbleController : MonoBehaviour
    {
        public static PlayerStumbleController Instance { get; private set; }

        [Header("Referințe (auto-detectate dacă sunt goale)")]
        [SerializeField] private XROrigin xrOrigin;
        [SerializeField] private Camera targetCamera;
        [SerializeField] private SurvivalManager survivalManager;
        [SerializeField] private CourseSession courseSession;
        [SerializeField] private ContinuousMoveProvider moveProvider;
        [SerializeField] private DesktopPlayer desktopPlayer;
        [SerializeField] private Transform leftHandVisual;
        [SerializeField] private Transform rightHandVisual;

        [Header("Penalizare Timp & Încetinire Temporară")]
        [Tooltip("Penalizarea adăugată la cronometrul cursei la împiedicare (secunde).")]
        [Min(0f)]
        [SerializeField] private float timePenaltySeconds = 15f;

        [Tooltip("Multiplicatorul de viteză aplicat pe durata împiedicării (0.30 = 30% din viteza normală).")]
        [Range(0.15f, 0.85f)]
        [SerializeField] private float slowdownMultiplier = 0.30f;

        [Tooltip("Durata în secunde cât jucătorul rămâne încetinit după împiedicare.")]
        [Min(0.2f)]
        [SerializeField] private float slowdownDuration = 1.6f;

        [Tooltip("Durata în secunde în care viteza revine lin la 100%.")]
        [Min(0.05f)]
        [SerializeField] private float recoveryDuration = 0.5f;

        [Header("Coborâre Bruscă a Camerei (VR-Safe)")]
        [Tooltip("Activează coborârea bruscă a camerei la împiedicare (prin CameraStumbleOffset, fără conflict cu TrackedPoseDriver).")]
        [SerializeField] private bool enableCameraDip = true;

        [Tooltip("Cât coboară camera brusc pe verticală (metri, strict vertical fără rotație ca să nu iasă din hartă).")]
        [Range(0f, 0.8f)]
        [SerializeField] private float cameraDipDepth = 0.42f;

        [Tooltip("Durata coborârii bruște (secunde).")]
        [Min(0.04f)]
        [SerializeField] private float cameraDipDownDuration = 0.14f;

        [Tooltip("Cât timp rămâne jos camera în momentul impactului (secunde).")]
        [Min(0f)]
        [SerializeField] private float cameraDipHoldDuration = 0.22f;

        [Tooltip("Durata ridicării line înapoi la înălțimea normală (secunde).")]
        [Min(0.1f)]
        [SerializeField] private float cameraDipRecoverDuration = 0.62f;

        [Header("Întunecare la Margini (URP Vignette)")]
        [SerializeField] private bool enableVignette = true;
        [SerializeField] private Color vignetteColor = new Color(0.02f, 0.01f, 0.01f, 1f);

        [Range(0.1f, 0.9f)]
        [SerializeField] private float vignettePeakIntensity = 0.68f;

        [Range(0.1f, 1f)]
        [SerializeField] private float vignetteSmoothness = 0.42f;

        [Min(0.03f)]
        [SerializeField] private float vignetteFadeInDuration = 0.09f;

        [Min(0f)]
        [SerializeField] private float vignetteHoldDuration = 0.28f;

        [Min(0.1f)]
        [SerializeField] private float vignetteFadeOutDuration = 0.88f;

        [Header("Animație Scurtă a Mâinilor")]
        [Tooltip("Durata totală a mișcării reflexe de echilibrare a mâinilor (secunde).")]
        [Min(0.2f)]
        [SerializeField] private float handAnimationDuration = 0.92f;

        [Tooltip("Amplitudinea deplasării mâinilor (x = lateral exterior, y = coborâre, z = înainte) în metri.")]
        [SerializeField] private Vector3 handPeakPositionOffset = new Vector3(0.11f, -0.14f, 0.24f);

        [Tooltip("Rotația maximă a mâinilor (grade: pitch înainte, yaw exterior, roll).")]
        [SerializeField] private Vector3 handPeakEulerOffset = new Vector3(42f, 18f, 24f);

        [Tooltip("Decalaj scurt între mâna stângă și cea dreaptă pentru un gest natural.")]
        [Range(0f, 0.12f)]
        [SerializeField] private float handAsymmetryDelay = 0.045f;

        [Header("Audio & Haptics")]
        [Tooltip("Sunetul de căzătură / impact redat la împiedicare (dacă lipsește, se generează automat un sunet procedural).")]
        [SerializeField] private AudioClip defaultStumbleClip;

        [Range(0f, 1f)]
        [SerializeField] private float audioVolume = 1f;

        [Range(0f, 1f)]
        [SerializeField] private float hapticAmplitude = 0.85f;

        [Min(0f)]
        [SerializeField] private float hapticDuration = 0.26f;

        [Header("Protecție Anti-Repetare & Mesaj HUD")]
        [Tooltip("Pauză minimă după finalizarea unei împiedicări înainte ca alta să poată porni.")]
        [Min(0f)]
        [SerializeField] private float postStumbleGraceCooldown = 0.5f;

        [SerializeField] private string defaultHazardMessage = "Te-ai împiedicat de buștean! +15s penalizare. Încetinește și ocolește obstacolul!";

        // Stare internă
        private bool isStumbling;
        private bool isHandAnimating;
        private bool isCameraDipping;
        private bool isVignetteActive;
        private float stumbleElapsed;
        private float handAnimElapsed;
        private float cameraDipElapsed;
        private float vignetteElapsed;
        private float currentSpeedMultiplier = 1f;
        private float currentCameraDipDepth;
        private float currentVignetteWeight;
        private float nextAllowedStumbleTime;
        private int stumbleCount;

        // Pivot-uri VR-safe (mâini + cameră)
        private Transform leftHandPivot;
        private Transform rightHandPivot;
        private Transform cameraDipPivot;
        private HapticImpulsePlayer leftHaptics;
        private HapticImpulsePlayer rightHaptics;

        // URP Vignette runtime
        private Volume vignetteVolume;
        private VolumeProfile runtimeVignetteProfile;
        private Vignette vignetteOverride;

        // Audio
        private AudioSource audioSource;
        private AudioClip proceduralFallbackClip;

        // Siguranță sol / prevenire cădere din hartă
        private GravityProvider gravityProvider;
        private CharacterController characterController;
        private TrailGenerator trailGenerator;
        private float postStumbleSafetyTimer;

        // Fallback viteză dacă SurvivalManager nu există în scenă
        private bool hasFallbackMoveBase;
        private float fallbackBaseMoveSpeed = 2.5f;
        private bool hasFallbackDesktopBase;
        private float fallbackBaseDesktopSpeed = 3.5f;
#pragma warning disable CS0618
        private XRDeviceSimulator xrDeviceSimulator;
#pragma warning restore CS0618
        private bool hasFallbackSimBase;
        private float fallbackBaseSimX = 0.2f;
        private float fallbackBaseSimZ = 0.2f;

        // Proprietăți publice read-only (utile pentru HUD / teste automate)
        public bool IsStumbling => isStumbling;
        public bool IsHandAnimating => isHandAnimating;
        public bool IsCameraDipping => isCameraDipping;
        public bool IsVignetteActive => isVignetteActive;
        public float CurrentSpeedMultiplier => currentSpeedMultiplier;
        public float CurrentCameraDipDepth => currentCameraDipDepth;
        public float CurrentVignetteWeight => currentVignetteWeight;
        public float TimePenaltySeconds => timePenaltySeconds;
        public int StumbleCount => stumbleCount;
        public float SlowdownMultiplier => slowdownMultiplier;
        public float SlowdownDuration => slowdownDuration;
        public float RecoveryDuration => recoveryDuration;
        public float HandAnimationDuration => handAnimationDuration;
        public Transform LeftHandPivot => leftHandPivot;
        public Transform RightHandPivot => rightHandPivot;
        public Transform CameraDipPivot => cameraDipPivot;
        public Volume StumbleVignetteVolume => vignetteVolume;
        public AudioSource StumbleAudioSource => audioSource;
        public AudioClip LastPlayedClip { get; private set; }

        public event Action OnStumbleTriggered;
        public event Action OnStumbleFinished;
        public event Action OnStumbleReset;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[PlayerStumbleController] Există deja o instanță activă; duplicatul a fost dezactivat.", this);
                enabled = false;
                return;
            }

            Instance = this;
            SetupAudioSource();
            ResolveReferences();
            EnsureHandPivots();
            EnsureCameraDipRig();
            EnsureVignetteVolume();
        }

        private void Start()
        {
            ResolveReferences();
            EnsureHandPivots();
            EnsureCameraDipRig();
            EnsureVignetteVolume();
        }

        private void OnDisable()
        {
            ResetStumbleState();
        }

        private void OnDestroy()
        {
            ResetStumbleState();

            if (proceduralFallbackClip != null)
            {
                Destroy(proceduralFallbackClip);
                proceduralFallbackClip = null;
            }

            if (runtimeVignetteProfile != null)
            {
                Destroy(runtimeVignetteProfile);
                runtimeVignetteProfile = null;
            }

            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (!isStumbling && !isHandAnimating && !isCameraDipping && !isVignetteActive)
                return;

            if (survivalManager != null && survivalManager.IsDead)
            {
                ResetStumbleState();
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            if (isStumbling)
                UpdateSlowdown(dt);

            if (isHandAnimating)
                UpdateHandAnimation(dt);

            if (isCameraDipping)
                UpdateCameraDip(dt);

            if (isVignetteActive)
                UpdateVignette(dt);
        }

        private void LateUpdate()
        {
            if (isStumbling || isHandAnimating || isCameraDipping || isVignetteActive)
            {
                postStumbleSafetyTimer = 1.5f;
                EnsurePlayerOnTerrain();
            }
            else if (postStumbleSafetyTimer > 0f)
            {
                postStumbleSafetyTimer = Mathf.Max(0f, postStumbleSafetyTimer - Time.deltaTime);
                EnsurePlayerOnTerrain();
            }
        }

        /// <summary>
        /// Asigură existența unui PlayerStumbleController în scenă (pe XR Origin sau pe un GameObject dedicat).
        /// </summary>
        public static PlayerStumbleController EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            PlayerStumbleController existing = FindAnyObjectByType<PlayerStumbleController>();
            if (existing != null)
                return existing;

            XROrigin origin = FindAnyObjectByType<XROrigin>();
            if (origin != null)
                return origin.gameObject.AddComponent<PlayerStumbleController>();

            GameObject go = new GameObject("PlayerStumbleController");
            return go.AddComponent<PlayerStumbleController>();
        }

        /// <summary>
        /// Setează clipul implicit dacă nu a fost configurat deja în Inspector.
        /// </summary>
        public void SetDefaultClipIfMissing(AudioClip clip)
        {
            if (defaultStumbleClip == null && clip != null)
                defaultStumbleClip = clip;
        }

        /// <summary>
        /// Declanșează reacția completă de împiedicare: coborârea bruscă a camerei,
        /// Vignette de întunecare, sunet de căzătură, penalizare +15s, animație mâini și încetinire temporară.
        /// </summary>
        public bool TryTriggerStumble(AudioClip overrideClip = null, string hazardMessage = null)
        {
            ResolveReferences();
            EnsureHandPivots();
            EnsureCameraDipRig();
            EnsureVignetteVolume();

            if (survivalManager != null && survivalManager.IsDead)
                return false;

            if (isStumbling || Time.time < nextAllowedStumbleTime)
                return false;

            isStumbling = true;
            isHandAnimating = true;
            isCameraDipping = enableCameraDip && cameraDipDepth > 0.001f;
            isVignetteActive = enableVignette && vignetteVolume != null;
            stumbleElapsed = 0f;
            handAnimElapsed = 0f;
            cameraDipElapsed = 0f;
            vignetteElapsed = 0f;
            stumbleCount++;

            ApplySpeedMultiplier(slowdownMultiplier, instant: true);
            PlayStumbleSound(overrideClip);
            TriggerHaptics();

            // Aplicăm imediat primul impuls vizual ca efectele să fie vizibile încă din frame-ul impactului
            if (isCameraDipping)
                UpdateCameraDip(0.02f);
            if (isVignetteActive)
                UpdateVignette(0.02f);

            if (courseSession != null && courseSession.State == CourseState.Running)
            {
                string message = string.IsNullOrWhiteSpace(hazardMessage) ? defaultHazardMessage : hazardMessage;
                courseSession.RecordStumble(message, "fallen_log", bypassCooldown: true);
                if (timePenaltySeconds > 0f)
                    courseSession.AddTimePenalty(timePenaltySeconds, message);
                else if (!string.IsNullOrWhiteSpace(message))
                    courseSession.NotifyHazard(message);
            }

            OnStumbleTriggered?.Invoke();
            return true;
        }

        /// <summary>
        /// Oprește imediat orice împiedicare activă, readuce viteza la 100%,
        /// readuce camera și mâinile la poziția normală, stinge Vignette-ul, oprește sunetul și șterge cooldown-ul.
        /// </summary>
        public void ResetStumbleState()
        {
            isStumbling = false;
            isHandAnimating = false;
            isCameraDipping = false;
            isVignetteActive = false;
            stumbleElapsed = 0f;
            handAnimElapsed = 0f;
            cameraDipElapsed = 0f;
            vignetteElapsed = 0f;
            currentCameraDipDepth = 0f;
            currentVignetteWeight = 0f;
            nextAllowedStumbleTime = 0f;

            ApplySpeedMultiplier(1f, instant: true);
            ResetHandPivots();
            ResetCameraDipPivot();
            ResetVignette();

            if (audioSource != null)
                audioSource.Stop();
            LastPlayedClip = null;

            OnStumbleReset?.Invoke();
        }

        private void UpdateSlowdown(float dt)
        {
            stumbleElapsed += dt;

            if (stumbleElapsed <= slowdownDuration)
            {
                ApplySpeedMultiplier(slowdownMultiplier, instant: false);
                return;
            }

            float recoveryElapsed = stumbleElapsed - slowdownDuration;
            float recoveryT = recoveryDuration > 0.001f
                ? Mathf.Clamp01(recoveryElapsed / recoveryDuration)
                : 1f;

            float eased = recoveryT * recoveryT * (3f - 2f * recoveryT);
            float nextMultiplier = Mathf.Lerp(slowdownMultiplier, 1f, eased);
            ApplySpeedMultiplier(nextMultiplier, instant: recoveryT >= 1f);

            if (recoveryT >= 1f)
            {
                isStumbling = false;
                nextAllowedStumbleTime = Time.time + postStumbleGraceCooldown;
                ApplySpeedMultiplier(1f, instant: true);
                OnStumbleFinished?.Invoke();
            }
        }

        private void UpdateCameraDip(float dt)
        {
            if (cameraDipPivot == null)
            {
                isCameraDipping = false;
                currentCameraDipDepth = 0f;
                return;
            }

            cameraDipElapsed += dt;
            float totalDuration = cameraDipDownDuration + cameraDipHoldDuration + cameraDipRecoverDuration;
            float weight;

            if (cameraDipElapsed < cameraDipDownDuration)
            {
                float u = Mathf.Clamp01(cameraDipElapsed / Mathf.Max(0.01f, cameraDipDownDuration));
                // Coborâre bruscă (ease-out rapid la impact)
                weight = 1f - Mathf.Pow(1f - u, 3f);
            }
            else if (cameraDipElapsed < cameraDipDownDuration + cameraDipHoldDuration)
            {
                weight = 1f;
            }
            else if (cameraDipElapsed < totalDuration)
            {
                float u = Mathf.Clamp01((cameraDipElapsed - cameraDipDownDuration - cameraDipHoldDuration) / Mathf.Max(0.01f, cameraDipRecoverDuration));
                // Ridicare lină (smoothstep invers)
                float smooth = u * u * (3f - 2f * u);
                weight = 1f - smooth;
            }
            else
            {
                isCameraDipping = false;
                ResetCameraDipPivot();
                EnsurePlayerOnTerrain();
                return;
            }

            // IMPORTANT: CameraStumbleOffset este părinte peste Main Camera. În XR Device Simulator,
            // Main Camera.localPosition poate fi la zeci de metri de origine; rotirea părintelui ar
            // balansa camera sub teren (efect de pendul) și ar declanșa căderea din hartă.
            // Aplicăm STRICT translație verticală (fără rotație pe părinte), limitată deasupra solului.
            float vrDepthScale = XRSettings.isDeviceActive ? 0.72f : 1f;
            float desiredDip = cameraDipDepth * vrDepthScale * weight;

            if (TrySampleGroundHeightUnderPlayer(out float groundY) && targetCamera != null)
            {
                float restCameraY = targetCamera.transform.position.y + currentCameraDipDepth;
                float maxSafeDip = Mathf.Max(0f, restCameraY - (groundY + 0.65f));
                desiredDip = Mathf.Min(desiredDip, maxSafeDip);
            }

            currentCameraDipDepth = desiredDip;
            cameraDipPivot.localPosition = new Vector3(0f, -currentCameraDipDepth, 0f);
            cameraDipPivot.localRotation = Quaternion.identity;
        }

        private void UpdateVignette(float dt)
        {
            if (vignetteVolume == null || vignetteOverride == null)
            {
                isVignetteActive = false;
                currentVignetteWeight = 0f;
                return;
            }

            vignetteElapsed += dt;
            float totalDuration = vignetteFadeInDuration + vignetteHoldDuration + vignetteFadeOutDuration;
            float weight;

            if (vignetteElapsed < vignetteFadeInDuration)
            {
                float u = Mathf.Clamp01(vignetteElapsed / Mathf.Max(0.01f, vignetteFadeInDuration));
                weight = 1f - Mathf.Pow(1f - u, 2f);
            }
            else if (vignetteElapsed < vignetteFadeInDuration + vignetteHoldDuration)
            {
                weight = 1f;
            }
            else if (vignetteElapsed < totalDuration)
            {
                float u = Mathf.Clamp01((vignetteElapsed - vignetteFadeInDuration - vignetteHoldDuration) / Mathf.Max(0.01f, vignetteFadeOutDuration));
                float smooth = u * u * (3f - 2f * u);
                weight = 1f - smooth;
            }
            else
            {
                isVignetteActive = false;
                ResetVignette();
                return;
            }

            currentVignetteWeight = weight;
            vignetteVolume.enabled = weight > 0.002f;
            vignetteVolume.weight = weight;
            vignetteOverride.intensity.value = vignettePeakIntensity;
        }

        private void UpdateHandAnimation(float dt)
        {
            handAnimElapsed += dt;
            float totalDuration = handAnimationDuration + handAsymmetryDelay;

            ApplyHandPose(leftHandPivot, handAnimElapsed, sideSign: -1f);
            ApplyHandPose(rightHandPivot, handAnimElapsed - handAsymmetryDelay, sideSign: 1f);

            if (handAnimElapsed >= totalDuration)
            {
                isHandAnimating = false;
                ResetHandPivots();
            }
        }

        private void ApplyHandPose(Transform pivot, float elapsed, float sideSign)
        {
            if (pivot == null)
                return;

            if (elapsed <= 0f || handAnimationDuration <= 0.001f)
            {
                pivot.localPosition = Vector3.zero;
                pivot.localRotation = Quaternion.identity;
                return;
            }

            float t = Mathf.Clamp01(elapsed / handAnimationDuration);
            if (t >= 1f)
            {
                pivot.localPosition = Vector3.zero;
                pivot.localRotation = Quaternion.identity;
                return;
            }

            const float peakT = 0.25f;
            float primary;
            float recoveryBounce = 0f;

            if (t < peakT)
            {
                float u = t / peakT;
                primary = 1f - Mathf.Pow(1f - u, 3f);
            }
            else
            {
                float u = (t - peakT) / (1f - peakT);
                float decay = 1f - u;
                primary = decay * decay * (3f - 2f * decay);
                recoveryBounce = Mathf.Sin(u * Mathf.PI * 2f) * decay * 0.2f;
            }

            Vector3 localPos = new Vector3(
                sideSign * handPeakPositionOffset.x * primary,
                handPeakPositionOffset.y * primary + Mathf.Abs(handPeakPositionOffset.y) * 0.35f * recoveryBounce,
                handPeakPositionOffset.z * (primary + recoveryBounce * 0.35f)
            );

            Vector3 localEuler = new Vector3(
                handPeakEulerOffset.x * primary - handPeakEulerOffset.x * 0.25f * recoveryBounce,
                sideSign * handPeakEulerOffset.y * primary,
                -sideSign * handPeakEulerOffset.z * (primary + recoveryBounce * 0.4f)
            );

            pivot.localPosition = localPos;
            pivot.localRotation = Quaternion.Euler(localEuler);
        }

        private void ResetHandPivots()
        {
            if (leftHandPivot != null)
            {
                leftHandPivot.localPosition = Vector3.zero;
                leftHandPivot.localRotation = Quaternion.identity;
            }

            if (rightHandPivot != null)
            {
                rightHandPivot.localPosition = Vector3.zero;
                rightHandPivot.localRotation = Quaternion.identity;
            }
        }

        private void ResetCameraDipPivot()
        {
            currentCameraDipDepth = 0f;
            if (cameraDipPivot != null)
            {
                cameraDipPivot.localPosition = Vector3.zero;
                cameraDipPivot.localRotation = Quaternion.identity;
            }
        }

        private void ResetVignette()
        {
            currentVignetteWeight = 0f;
            if (vignetteVolume != null)
            {
                vignetteVolume.weight = 0f;
                vignetteVolume.enabled = false;
            }
        }

        private void ApplySpeedMultiplier(float multiplier, bool instant)
        {
            currentSpeedMultiplier = Mathf.Clamp(multiplier, 0.05f, 1f);

            if (survivalManager != null)
            {
                survivalManager.SetExternalSpeedMultiplier(currentSpeedMultiplier, instant);
            }
            else
            {
                if (moveProvider != null && hasFallbackMoveBase)
                    moveProvider.moveSpeed = fallbackBaseMoveSpeed * currentSpeedMultiplier;

#pragma warning disable CS0618
                if (xrDeviceSimulator != null && hasFallbackSimBase)
                {
                    xrDeviceSimulator.keyboardXTranslateSpeed = fallbackBaseSimX * currentSpeedMultiplier;
                    xrDeviceSimulator.keyboardZTranslateSpeed = fallbackBaseSimZ * currentSpeedMultiplier;
                }
#pragma warning restore CS0618
            }

            if (desktopPlayer != null && hasFallbackDesktopBase)
                desktopPlayer.speed = fallbackBaseDesktopSpeed * currentSpeedMultiplier;
        }

        private void PlayStumbleSound(AudioClip overrideClip)
        {
            if (audioSource == null)
                SetupAudioSource();

            AudioClip clipToPlay = overrideClip != null
                ? overrideClip
                : (defaultStumbleClip != null ? defaultStumbleClip : GetOrCreateProceduralClip());

            if (clipToPlay != null && audioSource != null)
            {
                audioSource.volume = audioVolume;
                audioSource.pitch = UnityEngine.Random.Range(0.95f, 1.04f);
                audioSource.PlayOneShot(clipToPlay, 1f);
                LastPlayedClip = clipToPlay;
            }
        }

        private void TriggerHaptics()
        {
            if (hapticAmplitude <= 0.001f || hapticDuration <= 0.001f)
                return;

            if (leftHaptics != null)
                leftHaptics.SendHapticImpulse(hapticAmplitude, hapticDuration);

            if (rightHaptics != null)
                rightHaptics.SendHapticImpulse(hapticAmplitude, hapticDuration);
        }

        private void SetupAudioSource()
        {
            if (audioSource != null)
                return;

            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
            audioSource.volume = audioVolume;
        }

        private void ResolveReferences()
        {
            if (xrOrigin == null)
                xrOrigin = GetComponentInParent<XROrigin>() ?? FindAnyObjectByType<XROrigin>();

            if (targetCamera == null)
            {
                if (xrOrigin != null && xrOrigin.Camera != null)
                    targetCamera = xrOrigin.Camera;
                else
                    targetCamera = Camera.main;
            }

            if (survivalManager == null)
                survivalManager = SurvivalManager.Instance != null ? SurvivalManager.Instance : FindAnyObjectByType<SurvivalManager>();

            if (courseSession == null)
                courseSession = FindAnyObjectByType<CourseSession>();

            if (trailGenerator == null)
                trailGenerator = FindAnyObjectByType<TrailGenerator>();

            if (xrOrigin != null)
            {
                if (characterController == null)
                    characterController = xrOrigin.GetComponent<CharacterController>();
                if (gravityProvider == null)
                    gravityProvider = xrOrigin.GetComponentInChildren<GravityProvider>(true);
            }

            if (gravityProvider == null)
                gravityProvider = FindAnyObjectByType<GravityProvider>();

            if (moveProvider == null)
            {
                if (xrOrigin != null)
                    moveProvider = xrOrigin.GetComponentInChildren<ContinuousMoveProvider>(true);
                if (moveProvider == null)
                    moveProvider = FindAnyObjectByType<ContinuousMoveProvider>();
            }

            if (moveProvider != null && !hasFallbackMoveBase)
            {
                fallbackBaseMoveSpeed = Mathf.Max(0.1f, moveProvider.moveSpeed);
                hasFallbackMoveBase = true;
            }

            if (desktopPlayer == null)
                desktopPlayer = FindAnyObjectByType<DesktopPlayer>();

            if (desktopPlayer != null && !hasFallbackDesktopBase)
            {
                fallbackBaseDesktopSpeed = Mathf.Max(0.1f, desktopPlayer.speed);
                hasFallbackDesktopBase = true;
            }

#pragma warning disable CS0618
            if (xrDeviceSimulator == null)
                xrDeviceSimulator = FindAnyObjectByType<XRDeviceSimulator>();

            if (xrDeviceSimulator != null && !hasFallbackSimBase)
            {
                fallbackBaseSimX = Mathf.Max(0.01f, xrDeviceSimulator.keyboardXTranslateSpeed);
                fallbackBaseSimZ = Mathf.Max(0.01f, xrDeviceSimulator.keyboardZTranslateSpeed);
                hasFallbackSimBase = true;
            }
#pragma warning restore CS0618
        }

        private bool TrySampleGroundHeightUnderPlayer(out float groundY)
        {
            groundY = 0f;
            Terrain activeTerrain = trailGenerator != null && trailGenerator.terrain != null
                ? trailGenerator.terrain
                : Terrain.activeTerrain;

            if (activeTerrain == null)
                return false;

            Vector3 samplePos = targetCamera != null
                ? targetCamera.transform.position
                : (xrOrigin != null ? xrOrigin.transform.position : transform.position);

            groundY = activeTerrain.SampleHeight(samplePos) + activeTerrain.transform.position.y;
            return true;
        }

        /// <summary>
        /// Garantează că jucătorul rămâne întotdeauna pe teren (în interiorul hărții)
        /// atât în timpul animației de împiedicare, cât și imediat după aceasta.
        /// </summary>
        public void EnsurePlayerOnTerrain()
        {
            if (xrOrigin == null)
                return;

            if (!TrySampleGroundHeightUnderPlayer(out float groundY))
                return;

            float originY = xrOrigin.transform.position.y;
            float camY = targetCamera != null ? targetCamera.transform.position.y : originY + xrOrigin.CameraYOffset;

            bool originBelowGround = originY < groundY - 0.15f;
            bool cameraTooLow = camY < groundY + 0.45f;

            if (!originBelowGround && !cameraTooLow)
                return;

            float liftForOrigin = (groundY + 0.05f) - originY;
            float liftForCamera = (groundY + 0.55f) - camY;
            float liftY = Mathf.Max(liftForOrigin, liftForCamera);

            if (liftY <= 0.005f)
                return;

            bool ccWasEnabled = characterController != null && characterController.enabled;
            if (characterController != null)
                characterController.enabled = false;

            xrOrigin.transform.position += new Vector3(0f, liftY, 0f);

            if (characterController != null)
                characterController.enabled = ccWasEnabled;

            if (gravityProvider != null)
                gravityProvider.ResetFallForce();

            Physics.SyncTransforms();
        }

        /// <summary>
        /// Inserează un nod intermediar CameraStumbleOffset deasupra lui CameraShakeOffset / Main Camera
        /// astfel încât coborârea bruscă a camerei să nu intre în conflict cu TrackedPoseDriver sau SurvivalCriticalEffects.
        /// </summary>
        private void EnsureCameraDipRig()
        {
            if (cameraDipPivot != null || targetCamera == null)
                return;

            Transform childToWrap = targetCamera.transform;
            if (childToWrap.parent != null && childToWrap.parent.name == "CameraShakeOffset")
                childToWrap = childToWrap.parent;

            Transform parent = childToWrap.parent;
            if (parent != null && parent.name == "CameraStumbleOffset")
            {
                cameraDipPivot = parent;
                return;
            }

            GameObject pivotGo = new GameObject("CameraStumbleOffset");
            cameraDipPivot = pivotGo.transform;
            cameraDipPivot.SetParent(parent, false);
            cameraDipPivot.localPosition = Vector3.zero;
            cameraDipPivot.localRotation = Quaternion.identity;
            cameraDipPivot.localScale = Vector3.one;

            Vector3 prevLocalPos = childToWrap.localPosition;
            Quaternion prevLocalRot = childToWrap.localRotation;
            Vector3 prevLocalScale = childToWrap.localScale;

            childToWrap.SetParent(cameraDipPivot, false);
            childToWrap.localPosition = prevLocalPos;
            childToWrap.localRotation = prevLocalRot;
            childToWrap.localScale = prevLocalScale;
        }

        /// <summary>
        /// Creează un URP Global Volume dedicat (prioritate 120) pentru întunecarea la margini (Vignette)
        /// și activează post-procesarea pe camera principală.
        /// </summary>
        private void EnsureVignetteVolume()
        {
            if (targetCamera != null)
            {
                UniversalAdditionalCameraData camData = targetCamera.GetUniversalAdditionalCameraData();
                if (camData != null && !camData.renderPostProcessing)
                    camData.renderPostProcessing = true;
            }

            if (vignetteVolume != null && vignetteOverride != null)
                return;

            GameObject volumeGo = new GameObject("StumbleVignetteVolume");
            volumeGo.transform.SetParent(transform, false);
            vignetteVolume = volumeGo.AddComponent<Volume>();
            vignetteVolume.isGlobal = true;
            vignetteVolume.priority = 120f;
            vignetteVolume.weight = 0f;

            runtimeVignetteProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            runtimeVignetteProfile.name = "StumbleVignetteRuntimeProfile";
            vignetteVolume.profile = runtimeVignetteProfile;

            vignetteOverride = runtimeVignetteProfile.Add<Vignette>(true);
            vignetteOverride.active = true;
            vignetteOverride.color.overrideState = true;
            vignetteOverride.color.value = vignetteColor;
            vignetteOverride.intensity.overrideState = true;
            vignetteOverride.intensity.value = vignettePeakIntensity;
            vignetteOverride.smoothness.overrideState = true;
            vignetteOverride.smoothness.value = vignetteSmoothness;
            vignetteOverride.rounded.overrideState = true;
            vignetteOverride.rounded.value = false;

            vignetteVolume.enabled = false;
        }

        private void EnsureHandPivots()
        {
            if (xrOrigin == null)
                return;

            if (leftHandVisual == null)
                leftHandVisual = FindControllerVisual(xrOrigin.transform, isLeft: true);

            if (rightHandVisual == null)
                rightHandVisual = FindControllerVisual(xrOrigin.transform, isLeft: false);

            if (leftHandPivot == null && leftHandVisual != null)
                leftHandPivot = EnsureVisualPivot(leftHandVisual, "LeftHandStumblePivot");

            if (rightHandPivot == null && rightHandVisual != null)
                rightHandPivot = EnsureVisualPivot(rightHandVisual, "RightHandStumblePivot");

            if (leftHaptics == null && leftHandVisual != null)
                leftHaptics = leftHandVisual.GetComponentInParent<HapticImpulsePlayer>();

            if (rightHaptics == null && rightHandVisual != null)
                rightHaptics = rightHandVisual.GetComponentInParent<HapticImpulsePlayer>();
        }

        private static Transform FindControllerVisual(Transform root, bool isLeft)
        {
            string exactVisualName = isLeft ? "Left Controller Visual" : "Right Controller Visual";
            string controllerName = isLeft ? "Left Controller" : "Right Controller";

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == exactVisualName)
                    return t;
            }

            Transform controllerRoot = null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.Equals(controllerName, StringComparison.OrdinalIgnoreCase))
                {
                    controllerRoot = t;
                    break;
                }
            }

            if (controllerRoot == null)
                return null;

            for (int i = 0; i < controllerRoot.childCount; i++)
            {
                Transform child = controllerRoot.GetChild(i);
                if (child.GetComponent<XRBaseInteractor>() != null)
                    continue;

                if (child.name.IndexOf("Visual", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    child.name.IndexOf("Hand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    child.GetComponentInChildren<MeshRenderer>(true) != null)
                {
                    return child;
                }
            }

            return null;
        }

        private static Transform EnsureVisualPivot(Transform visual, string pivotName)
        {
            if (visual == null)
                return null;

            Transform parent = visual.parent;
            if (parent != null && parent.name == pivotName)
                return parent;

            GameObject pivotGo = new GameObject(pivotName);
            Transform pivot = pivotGo.transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = Vector3.zero;
            pivot.localRotation = Quaternion.identity;
            pivot.localScale = Vector3.one;

            Vector3 prevLocalPos = visual.localPosition;
            Quaternion prevLocalRot = visual.localRotation;
            Vector3 prevLocalScale = visual.localScale;

            visual.SetParent(pivot, false);
            visual.localPosition = prevLocalPos;
            visual.localRotation = prevLocalRot;
            visual.localScale = prevLocalScale;

            return pivot;
        }

        private AudioClip GetOrCreateProceduralClip()
        {
            if (proceduralFallbackClip != null)
                return proceduralFallbackClip;

            const int sampleRate = 22050;
            const float duration = 0.85f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            float[] samples = new float[count];
            var rng = new System.Random(2026);
            float lpNoise = 0f;
            float midNoise = 0f;
            float hpPrev = 0f;
            float hpOut = 0f;
            float peak = 0.0001f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lpNoise = lpNoise * 0.90f + white * 0.10f;
                midNoise = midNoise * 0.72f + white * 0.28f;
                hpOut = 0.82f * (hpOut + white - hpPrev);
                hpPrev = white;

                float val = 0f;

                if (t < 0.20f)
                {
                    float env = Mathf.Exp(-t * 22f) * Mathf.Min(1f, t / 0.0025f);
                    float wood = 0.55f * Mathf.Sin(2f * Mathf.PI * (155f - 45f * t) * t)
                               + 0.35f * Mathf.Sin(2f * Mathf.PI * 310f * t)
                               + 0.22f * Mathf.Sin(2f * Mathf.PI * 560f * t);
                    float snapEnv = Mathf.Exp(-t * 38f) * Mathf.Min(1f, t / 0.0015f);
                    val += wood * env * 0.80f + hpOut * snapEnv * 0.65f;
                }

                if (t >= 0.16f)
                {
                    float dt = t - 0.16f;
                    float thudEnv = Mathf.Exp(-dt * 11.5f) * Mathf.Min(1f, dt / 0.006f);
                    float pitch = 98f * Mathf.Exp(-dt * 5f) + 42f;
                    float subThud = Mathf.Sin(2f * Mathf.PI * pitch * dt);
                    float bodyImpact = Mathf.Sin(2f * Mathf.PI * (130f - 60f * Mathf.Min(dt, 0.3f)) * dt);
                    val += (subThud * 0.85f + bodyImpact * 0.45f) * thudEnv * 1.15f;

                    float rustleEnv = Mathf.Exp(-dt * 5.5f) * Mathf.Min(1f, dt / 0.015f);
                    val += (lpNoise * 0.55f + midNoise * 0.35f + hpOut * 0.18f) * rustleEnv * 0.72f;
                }

                if (t >= 0.34f)
                {
                    float dt = t - 0.34f;
                    float braceEnv = Mathf.Exp(-dt * 15f) * Mathf.Min(1f, dt / 0.008f);
                    float brace = Mathf.Sin(2f * Mathf.PI * (78f - 25f * Mathf.Min(dt, 0.25f)) * dt);
                    val += (brace * 0.55f + lpNoise * 0.30f) * braceEnv * 0.55f;
                }

                if (t > duration - 0.08f)
                    val *= Mathf.Max(0f, (duration - t) / 0.08f);

                samples[i] = val;
                float abs = Mathf.Abs(val);
                if (abs > peak)
                    peak = abs;
            }

            float gain = 0.95f / peak;
            for (int i = 0; i < count; i++)
                samples[i] *= gain;

            proceduralFallbackClip = AudioClip.Create("ProceduralStumbleFall", count, 1, sampleRate, false);
            proceduralFallbackClip.SetData(samples, 0);
            return proceduralFallbackClip;
        }

        [ContextMenu("Test: Declanșează Împiedicare")]
        public void DebugTriggerStumble()
        {
            TryTriggerStumble();
        }

        [ContextMenu("Test: Resetează Împiedicare")]
        public void DebugResetStumble()
        {
            ResetStumbleState();
        }
    }
}
