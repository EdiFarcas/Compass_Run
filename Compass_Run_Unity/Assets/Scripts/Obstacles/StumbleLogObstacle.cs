using CompassRun.Survival;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace CompassRun.Obstacles
{
    /// <summary>
    /// Obstacol de tip buștean căzut pe traseu, cu zonă de ocolire laterală:
    /// - detectează traversarea atât în VR (DynamicMoveProvider / room-scale), cât și în XR Device Simulator (WASD) / Desktop,
    /// - declanșează reacția de împiedicare (animație mâini, sunet, încetinire temporară, cameră stabilă),
    /// - previne declanșările repetate (histerezis la ieșire, cooldown și limită per încercare),
    /// - se resetează complet la reluarea cursei.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StumbleLogObstacle : MonoBehaviour
    {
        [Header("Dimensiuni & Zonă de Traversare")]
        [Tooltip("Lungimea bușteanului de-a latul potecii (metri).")]
        [Min(0.6f)]
        [SerializeField] private float logLength = 2.2f;

        [Tooltip("Grosimea / înălțimea vizibilă a bușteanului (metri).")]
        [Min(0.12f)]
        [SerializeField] private float logDiameter = 0.34f;

        [Tooltip("Adâncimea zonei de detecție de-a lungul potecii (metri).")]
        [Min(0.25f)]
        [SerializeField] private float triggerDepth = 0.72f;

        [Tooltip("Înălțimea collider-ului trigger (metri).")]
        [Min(0.5f)]
        [SerializeField] private float triggerHeight = 1.4f;

        [Tooltip("Cât de mult intră baza bușteanului în sol ca să nu plutească pe pante (metri).")]
        [Range(0f, 0.25f)]
        [SerializeField] private float groundSinkDepth = 0.08f;

        [Tooltip("Marja de înălțime a picioarelor peste buștean (săritura clară peste buștean nu declanșează împiedicarea).")]
        [Min(0.05f)]
        [SerializeField] private float jumpClearance = 0.25f;

        [Header("Protecție Anti-Declanșări Repetate")]
        [Tooltip("Timp minim (secunde) înainte ca obstacolul să poată declanșa din nou după o împiedicare.")]
        [Min(0.5f)]
        [SerializeField] private float retriggerCooldown = 2.5f;

        [Tooltip("Jucătorul trebuie să iasă complet din zona bușteanului (cu margine de histerezis) înainte de o nouă declanșare.")]
        [SerializeField] private bool requireExitBeforeRetrigger = true;

        [Tooltip("Marginea suplimentară pe lungimea bușteanului pentru considerarea ieșirii din zonă.")]
        [Min(0.1f)]
        [SerializeField] private float exitPaddingX = 0.45f;

        [Tooltip("Marginea suplimentară de-a lungul potecii pentru considerarea ieșirii din zonă.")]
        [Min(0.1f)]
        [SerializeField] private float exitPaddingZ = 0.65f;

        [Tooltip("Număr maxim de declanșări pe aceeași încercare (0 = nelimitat după ieșire + cooldown; 1 = o singură dată până la reset).")]
        [Min(0)]
        [SerializeField] private int maxTriggersPerAttempt = 0;

        [Tooltip("Deplasarea maximă într-un singur frame considerată mers real (deplasările mai mari sunt teleportări/resetări).")]
        [Min(0.5f)]
        [SerializeField] private float maxCrossingStepDistance = 3.0f;

        [Header("Reacție Corectă (Încetinire + Privit în Jos)")]
        [Tooltip("Dacă jucătorul încetinește mult pasul ȘI privește în jos spre buștean, poate păși atent peste el fără să cadă.")]
        [SerializeField] private bool allowCarefulStepOver = true;

        [Tooltip("Unghi minim de privire în jos (grade sub orizont) pentru traversare atentă.")]
        [Range(15f, 75f)]
        [SerializeField] private float carefulLookDownAngle = 42f;

        [Tooltip("Viteza orizontală maximă (m/s) pentru a considera că jucătorul a încetinit pasul conștient.")]
        [Min(0.1f)]
        [SerializeField] private float carefulMaxSpeed = 0.85f;

        [Header("Audio & Mesaj")]
        [Tooltip("Sunet opțional specific acestui buștean (dacă lipsește, se folosește cel din PlayerStumbleController).")]
        [SerializeField] private AudioClip stumbleSound;

        [SerializeField] private string hazardMessage = "Te-ai împiedicat de buștean! +15s penalizare. Încetinește și ocolește obstacolul!";

        // Referințe runtime
        private BoxCollider triggerCollider;
        private XROrigin xrOrigin;
        private Camera playerCamera;
        private SurvivalManager survivalManager;
        private PlayerStumbleController stumbleController;

        // Stare internă anti-repetare și urmărire traversare
        private int triggersThisAttempt;
        private float cooldownRemaining;
        private bool awaitingExit;
        private bool hasPrevLocalPos;
        private Vector3 prevLocalPos;
        private float bypassSideSign = -1f;
        private float bypassLaneOffset = 1.65f;

        // Proprietăți publice read-only (utile pentru verificare, HUD și teste automate)
        public float LogLength => logLength;
        public float LogDiameter => logDiameter;
        public float TriggerDepth => triggerDepth;
        public int TriggersThisAttempt => triggersThisAttempt;
        public bool IsAwaitingExit => awaitingExit;
        public float CooldownRemaining => cooldownRemaining;
        public bool CanTriggerNow =>
            cooldownRemaining <= 0f &&
            !awaitingExit &&
            (maxTriggersPerAttempt <= 0 || triggersThisAttempt < maxTriggersPerAttempt);

        /// <summary>Punctul central al coridorului liber de ocolire laterală a bușteanului.</summary>
        public Vector3 BypassWorldPosition => transform.position + transform.right * (bypassSideSign * (logLength * 0.5f + bypassLaneOffset * 0.6f));

        private void Awake()
        {
            EnsureTriggerCollider();
            ResolvePlayerReferences();
        }

        private void Start()
        {
            EnsureTriggerCollider();
            ResolvePlayerReferences();
        }

        private void Update()
        {
            if (cooldownRemaining > 0f)
                cooldownRemaining = Mathf.Max(0f, cooldownRemaining - Time.deltaTime);

            if (playerCamera == null || xrOrigin == null)
                ResolvePlayerReferences();

            if (!TryGetPlayerHeadPosition(out Vector3 playerHeadWorld))
                return;

            Vector3 localPos = transform.InverseTransformPoint(playerHeadWorld);
            float halfX = logLength * 0.5f;
            float halfZ = triggerDepth * 0.5f;

            bool outsideExitZone =
                Mathf.Abs(localPos.x) > halfX + exitPaddingX ||
                Mathf.Abs(localPos.z) > halfZ + exitPaddingZ;

            if (awaitingExit && outsideExitZone)
                awaitingExit = false;

            if (!hasPrevLocalPos)
            {
                prevLocalPos = localPos;
                hasPrevLocalPos = true;

                // Dacă jucătorul a apărut deja exact peste buștean, cerem ieșirea înainte de declanșare
                if (!outsideExitZone && requireExitBeforeRetrigger)
                    awaitingExit = true;
                return;
            }

            Vector2 prevXZ = new Vector2(prevLocalPos.x, prevLocalPos.z);
            Vector2 currXZ = new Vector2(localPos.x, localPos.z);
            float stepDist = Vector2.Distance(prevXZ, currXZ);

            // Ignorăm teleportările mari (ex. repoziționare Start / ResetSession)
            if (stepDist > maxCrossingStepDistance)
            {
                prevLocalPos = localPos;
                return;
            }

            bool feetLowEnough = GetEstimatedFootLocalY(playerHeadWorld) <= logDiameter + jumpClearance;
            float dt = Mathf.Max(0.0001f, Time.deltaTime);
            lastHorizontalSpeed = stepDist / dt;

            if (feetLowEnough && stepDist > 0.004f)
            {
                bool insideEnterZone = Mathf.Abs(localPos.x) <= halfX && Mathf.Abs(localPos.z) <= halfZ;
                bool crossedCenterLine = SegmentCrossesLogCenter(prevXZ, currXZ, halfX);

                if ((insideEnterZone || crossedCenterLine) && !IsCarefullySteppingOver(lastHorizontalSpeed))
                    TryTriggerFromCrossing();
            }

            prevLocalPos = localPos;
        }

        private float lastHorizontalSpeed;

        private bool IsCarefullySteppingOver(float horizontalSpeed)
        {
            if (!allowCarefulStepOver || playerCamera == null)
                return false;

            // 0° = privire la orizont, 45° = privire în jos spre sol, 90° = privire direct la picioare
            float lookDownDegrees = 90f - Vector3.Angle(Vector3.down, playerCamera.transform.forward);
            return lookDownDegrees >= carefulLookDownAngle && horizontalSpeed <= carefulMaxSpeed;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other == null)
                return;

            if (!IsPlayerCollider(other))
                return;

            if (TryGetPlayerHeadPosition(out Vector3 headWorld))
            {
                Vector3 localPos = transform.InverseTransformPoint(headWorld);
                if (Mathf.Abs(localPos.x) > logLength * 0.5f + 0.15f)
                    return;

                if (GetEstimatedFootLocalY(headWorld) > logDiameter + jumpClearance)
                    return;

                if (IsCarefullySteppingOver(lastHorizontalSpeed))
                    return;
            }

            TryTriggerFromCrossing();
        }

        private void OnTriggerExit(Collider other)
        {
            if (other == null || !IsPlayerCollider(other))
                return;

            if (TryGetPlayerHeadPosition(out Vector3 headWorld))
            {
                Vector3 localPos = transform.InverseTransformPoint(headWorld);
                if (Mathf.Abs(localPos.x) > logLength * 0.5f + exitPaddingX ||
                    Mathf.Abs(localPos.z) > triggerDepth * 0.5f + exitPaddingZ)
                {
                    awaitingExit = false;
                }
            }
            else
            {
                awaitingExit = false;
            }
        }

        /// <summary>
        /// Configurează dimensiunile, sunetul, latura de ocolire și normalizarea modelului vizual al bușteanului.
        /// </summary>
        public void Configure(
            float length,
            float diameter,
            float bypassSign,
            AudioClip clip = null,
            GameObject visualRoot = null)
        {
            logLength = Mathf.Max(0.6f, length);
            logDiameter = Mathf.Max(0.12f, diameter);
            bypassSideSign = bypassSign >= 0f ? 1f : -1f;

            if (clip != null)
                stumbleSound = clip;

            EnsureTriggerCollider();

            if (visualRoot != null)
                NormalizeVisualModel(visualRoot);

            ResolvePlayerReferences();
            if (stumbleController != null && stumbleSound != null)
                stumbleController.SetDefaultClipIfMissing(stumbleSound);
        }

        /// <summary>
        /// Resetează complet starea obstacolului la reluarea cursei.
        /// </summary>
        public void ResetObstacle()
        {
            triggersThisAttempt = 0;
            cooldownRemaining = 0f;
            awaitingExit = false;
            hasPrevLocalPos = false;
        }

        /// <summary>
        /// Curăță camerele/luminile/collider-ele solide importate din FBX și aliniază bușteanul
        /// orizontal de-a latul potecii, așezat curat pe sol.
        /// </summary>
        public void NormalizeVisualModel(GameObject visualRoot)
        {
            if (visualRoot == null)
                return;

            StripImportedExtras(visualRoot);

            Transform visual = visualRoot.transform;
            visual.SetParent(transform, false);
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            visual.localScale = Vector3.one;

            if (!TryComputeLocalBounds(visual, out Bounds rawBounds))
                return;

            Vector3 size = rawBounds.size;
            if (size.sqrMagnitude < 0.000001f)
                return;

            // 1. Orientăm axa cea mai lungă a bușteanului pe axa locală X (de-a latul potecii)
            if (size.z >= size.x && size.z >= size.y)
                visual.localRotation = Quaternion.Euler(0f, 90f, 0f);
            else if (size.y >= size.x && size.y >= size.z)
                visual.localRotation = Quaternion.Euler(0f, 0f, 90f);

            if (!TryComputeLocalBounds(visual, out Bounds alignedBounds))
                return;

            // 2. Culcăm bușteanul pe partea cea mai plată (axa cea mai mică pe Y, curbura/crengile întinse orizontal pe Z)
            if (alignedBounds.size.y > alignedBounds.size.z)
            {
                visual.localRotation = Quaternion.Euler(90f, 0f, 0f) * visual.localRotation;
                if (!TryComputeLocalBounds(visual, out alignedBounds))
                    return;
            }

            Vector3 alignedSize = alignedBounds.size;
            float uniformScale = alignedSize.x > 0.0001f ? logLength / alignedSize.x : 1f;
            float uniformHeight = alignedSize.y * uniformScale;

            float finalScaleX = uniformScale;
            float finalScaleY = uniformScale;
            float finalScaleZ = uniformScale;

            // Păstrăm scala uniformă (proporții reale de fotogrammetrie) dacă înălțimea rezultată e naturală;
            // ajustăm vertical doar dacă modelul ar fi prea subțire sau prea înalt pentru obstacolul de împiedicare.
            float minReasonableHeight = Mathf.Max(0.24f, logDiameter * 0.65f);
            float maxReasonableHeight = Mathf.Max(0.55f, logDiameter * 1.45f);
            if (alignedSize.y > 0.0001f && (uniformHeight < minReasonableHeight || uniformHeight > maxReasonableHeight))
            {
                float targetHeight = Mathf.Clamp(uniformHeight, minReasonableHeight, maxReasonableHeight);
                finalScaleY = targetHeight / alignedSize.y;
                finalScaleZ = Mathf.Lerp(uniformScale, finalScaleY, 0.5f);
            }

            // Aplicăm scala în sistemul local al lui visualRoot (ținând cont de rotația aleasă)
            Vector3 invAxisScale = Quaternion.Inverse(visual.localRotation) * new Vector3(finalScaleX, finalScaleY, finalScaleZ);
            visual.localScale = new Vector3(Mathf.Abs(invAxisScale.x), Mathf.Abs(invAxisScale.y), Mathf.Abs(invAxisScale.z));

            if (!TryComputeLocalBounds(visual, out Bounds scaledBounds))
                return;

            // Centrăm bușteanul pe X/Z și îi îngropăm ușor baza în teren ca să nu plutească pe pante
            Vector3 shift = new Vector3(
                -scaledBounds.center.x,
                -scaledBounds.min.y - groundSinkDepth,
                -scaledBounds.center.z
            );
            visual.localPosition += shift;
        }

        private void TryTriggerFromCrossing()
        {
            if (survivalManager != null && survivalManager.IsDead)
                return;

            if (!CanTriggerNow)
                return;

            if (stumbleController == null)
                stumbleController = PlayerStumbleController.EnsureInstance();

            if (stumbleController == null)
                return;

            if (stumbleController.TryTriggerStumble(stumbleSound, hazardMessage))
            {
                triggersThisAttempt++;
                cooldownRemaining = retriggerCooldown;
                if (requireExitBeforeRetrigger)
                    awaitingExit = true;
            }
        }

        private void EnsureTriggerCollider()
        {
            triggerCollider = GetComponent<BoxCollider>();
            if (triggerCollider == null)
                triggerCollider = gameObject.AddComponent<BoxCollider>();

            triggerCollider.isTrigger = true;
            triggerCollider.size = new Vector3(logLength, triggerHeight, triggerDepth);
            triggerCollider.center = new Vector3(0f, triggerHeight * 0.5f, 0f);
        }

        private void ResolvePlayerReferences()
        {
            if (xrOrigin == null)
                xrOrigin = FindAnyObjectByType<XROrigin>();

            if (playerCamera == null)
                playerCamera = xrOrigin != null && xrOrigin.Camera != null ? xrOrigin.Camera : Camera.main;

            if (survivalManager == null)
                survivalManager = SurvivalManager.Instance != null ? SurvivalManager.Instance : FindAnyObjectByType<SurvivalManager>();

            if (stumbleController == null)
                stumbleController = PlayerStumbleController.Instance != null
                    ? PlayerStumbleController.Instance
                    : FindAnyObjectByType<PlayerStumbleController>();
        }

        private bool TryGetPlayerHeadPosition(out Vector3 worldPos)
        {
            if (playerCamera != null)
            {
                worldPos = playerCamera.transform.position;
                return true;
            }

            if (xrOrigin != null)
            {
                worldPos = xrOrigin.transform.position + Vector3.up * 1.6f;
                return true;
            }

            worldPos = Vector3.zero;
            return false;
        }

        private float GetEstimatedFootLocalY(Vector3 playerHeadWorld)
        {
            float estimatedHeadHeight = xrOrigin != null ? Mathf.Max(1.1f, xrOrigin.CameraYOffset) : 1.6f;
            float footWorldY = playerHeadWorld.y - estimatedHeadHeight;

            if (xrOrigin != null)
                footWorldY = Mathf.Min(footWorldY, xrOrigin.transform.position.y);

            Vector3 footWorld = new Vector3(playerHeadWorld.x, footWorldY, playerHeadWorld.z);
            return transform.InverseTransformPoint(footWorld).y;
        }

        private bool IsPlayerCollider(Collider other)
        {
            if (other.CompareTag("Player"))
                return true;

            if (xrOrigin != null && other.transform.IsChildOf(xrOrigin.transform))
                return true;

            return other.GetComponentInParent<XROrigin>() != null ||
                   other.GetComponentInParent<DesktopPlayer>() != null;
        }

        private static bool SegmentCrossesLogCenter(Vector2 a, Vector2 b, float halfX)
        {
            // Verifică dacă segmentul de mers a traversat linia bușteanului (z = 0) în intervalul [-halfX, +halfX]
            if ((a.y < 0f && b.y < 0f) || (a.y > 0f && b.y > 0f))
                return false;

            float dz = b.y - a.y;
            if (Mathf.Abs(dz) < 0.0001f)
                return false;

            float t = Mathf.Clamp01(-a.y / dz);
            float crossX = Mathf.Lerp(a.x, b.x, t);
            return Mathf.Abs(crossX) <= halfX;
        }

        private static void StripImportedExtras(GameObject root)
        {
            // Modelele exportate din Blender (ex. Bustean.fbx) pot include Camera / Light / Collider solid
            foreach (Camera cam in root.GetComponentsInChildren<Camera>(true))
            {
                cam.enabled = false;
                if (Application.isPlaying) Destroy(cam); else DestroyImmediate(cam);
            }

            foreach (AudioListener listener in root.GetComponentsInChildren<AudioListener>(true))
            {
                listener.enabled = false;
                if (Application.isPlaying) Destroy(listener); else DestroyImmediate(listener);
            }

            foreach (Light lightComp in root.GetComponentsInChildren<Light>(true))
            {
                lightComp.enabled = false;
                if (Application.isPlaying) Destroy(lightComp); else DestroyImmediate(lightComp);
            }

            foreach (Collider col in root.GetComponentsInChildren<Collider>(true))
            {
                col.enabled = false;
                if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
            }
        }

        private bool TryComputeLocalBounds(Transform visualRoot, out Bounds localBounds)
        {
            MeshFilter[] filters = visualRoot.GetComponentsInChildren<MeshFilter>(true);
            bool hasBounds = false;
            localBounds = default;

            foreach (MeshFilter mf in filters)
            {
                if (mf == null || mf.sharedMesh == null)
                    continue;

                Bounds meshBounds = mf.sharedMesh.bounds;
                Vector3 min = meshBounds.min;
                Vector3 max = meshBounds.max;

                for (int ix = 0; ix < 2; ix++)
                for (int iy = 0; iy < 2; iy++)
                for (int iz = 0; iz < 2; iz++)
                {
                    Vector3 corner = new Vector3(
                        ix == 0 ? min.x : max.x,
                        iy == 0 ? min.y : max.y,
                        iz == 0 ? min.z : max.z
                    );
                    Vector3 worldCorner = mf.transform.TransformPoint(corner);
                    Vector3 rootLocalCorner = transform.InverseTransformPoint(worldCorner);

                    if (!hasBounds)
                    {
                        localBounds = new Bounds(rootLocalCorner, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        localBounds.Encapsulate(rootLocalCorner);
                    }
                }
            }

            return hasBounds;
        }

        private void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;

            // Zona de declanșare a împiedicării (portocaliu)
            Gizmos.color = new Color(1f, 0.45f, 0.1f, 0.35f);
            Vector3 triggerCenter = new Vector3(0f, triggerHeight * 0.5f, 0f);
            Vector3 triggerSize = new Vector3(logLength, triggerHeight, triggerDepth);
            Gizmos.DrawCube(triggerCenter, triggerSize);

            Gizmos.color = new Color(1f, 0.55f, 0.15f, 0.9f);
            Gizmos.DrawWireCube(triggerCenter, triggerSize);

            // Coridorul liber de ocolire (verde)
            Gizmos.color = new Color(0.2f, 0.9f, 0.4f, 0.3f);
            Vector3 bypassCenter = new Vector3(bypassSideSign * (logLength * 0.5f + bypassLaneOffset * 0.55f), 0.15f, 0f);
            Vector3 bypassSize = new Vector3(bypassLaneOffset, 0.3f, triggerDepth * 1.8f);
            Gizmos.DrawCube(bypassCenter, bypassSize);

            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
