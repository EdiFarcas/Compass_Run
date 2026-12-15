using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CompassRun.Hands
{
    /// <summary>
    /// Drives the rigged 3D hand Animator from the parent XR controller's NearFarInteractor inputs
    /// (Grip & Trigger). Keeps the hand closed around any held object — including objects equipped
    /// from VRInventory via StartManualInteraction — and smoothly opens on release, store, or socket transfer.
    /// Also includes a seamless direct-bone fallback so finger animations remain rock-solid even when
    /// Enter Play Mode Options disables Scene Reload or an AnimatorController is refreshed.
    /// </summary>
    [DisallowMultipleComponent]
    public class XRHandAnimator : MonoBehaviour
    {
        private static readonly int GripHash = Animator.StringToHash("Grip");
        private static readonly int TriggerHash = Animator.StringToHash("Trigger");

        private static readonly string[] FingerBonePaths =
        {
            "Wrist/Thumb_1", "Wrist/Thumb_1/Thumb_2", "Wrist/Thumb_1/Thumb_2/Thumb_3",
            "Wrist/Index_1", "Wrist/Index_1/Index_2", "Wrist/Index_1/Index_2/Index_3",
            "Wrist/Middle_1", "Wrist/Middle_1/Middle_2", "Wrist/Middle_1/Middle_2/Middle_3",
            "Wrist/Ring_1", "Wrist/Ring_1/Ring_2", "Wrist/Ring_1/Ring_2/Ring_3",
            "Wrist/Pinky_1", "Wrist/Pinky_1/Pinky_2", "Wrist/Pinky_1/Pinky_2/Pinky_3"
        };

        [Header("Referințe XR & Animator (auto-detectate dacă sunt goale)")]
        [SerializeField] private Animator handAnimator;
        [SerializeField] private XRBaseInputInteractor handInteractor;

        [Header("Animație Mână")]
        [Range(0.45f, 1f)]
        [SerializeField] private float defaultHeldGripValue = 0.85f;

        [Min(1f)]
        [SerializeField] private float smoothingSpeed = 16f;

        private float currentGrip;
        private float currentTrigger;
        private float targetGrip;
        private float targetTrigger;
        private bool isHoldingObject;
        private bool isLeftHand;
        private Transform[] fingerBones;
        private bool triedRebind;

        public float CurrentGrip => currentGrip;
        public float CurrentTrigger => currentTrigger;
        public float TargetGrip => targetGrip;
        public float TargetTrigger => targetTrigger;
        public bool IsHoldingObject => isHoldingObject;
        public XRBaseInputInteractor HandInteractor => handInteractor;
        public Animator HandAnimator => handAnimator;

        private void Awake()
        {
            ResolveReferences();
            CacheFingerBones();
        }

        private void OnEnable()
        {
            triedRebind = false;
            ResolveReferences();
            CacheFingerBones();
            EvaluateTargets();
            currentGrip = targetGrip;
            currentTrigger = targetTrigger;
            ApplyToAnimator();
        }

        private void Update()
        {
            if (handAnimator == null || handInteractor == null)
                ResolveReferences();

            EvaluateTargets();

            float dt = Time.deltaTime;
            float t = dt > 0f ? 1f - Mathf.Exp(-smoothingSpeed * dt) : 1f;
            currentGrip = Mathf.Lerp(currentGrip, targetGrip, t);
            currentTrigger = Mathf.Lerp(currentTrigger, targetTrigger, t);

            if (Mathf.Abs(currentGrip - targetGrip) < 0.002f) currentGrip = targetGrip;
            if (Mathf.Abs(currentTrigger - targetTrigger) < 0.002f) currentTrigger = targetTrigger;

            ApplyToAnimator();
        }

        private void LateUpdate()
        {
            // Fallback guarantee: if the Animator isn't actively driving a controller (e.g. Reload Scene disabled
            // or controller asset was reloaded), drive the 15 finger bones directly with the exact same pose math.
            if (!IsAnimatorReady())
                ApplyDirectBonePose(currentGrip, currentTrigger);
        }

        public void SetReferences(Animator animator, XRBaseInputInteractor interactor)
        {
            handAnimator = animator;
            handInteractor = interactor;
        }

        /// <summary>Forces immediate convergence to the current target pose (useful for resets or automated checks).</summary>
        public void SnapToTargetPose()
        {
            EvaluateTargets();
            currentGrip = targetGrip;
            currentTrigger = targetTrigger;
            ApplyToAnimator();
            if (!IsAnimatorReady())
                ApplyDirectBonePose(currentGrip, currentTrigger);
        }

        private bool IsAnimatorReady()
        {
            return handAnimator != null &&
                   handAnimator.isActiveAndEnabled &&
                   handAnimator.runtimeAnimatorController != null &&
                   handAnimator.isInitialized;
        }

        private void ResolveReferences()
        {
            if (handAnimator == null)
                handAnimator = GetComponentInChildren<Animator>(true);

            isLeftHand = name.IndexOf("left", System.StringComparison.OrdinalIgnoreCase) >= 0;

            if (handInteractor == null && transform.parent != null)
            {
                NearFarInteractor nearFar = transform.parent.GetComponentInChildren<NearFarInteractor>(true);
                if (nearFar != null)
                {
                    handInteractor = nearFar;
                }
                else
                {
                    foreach (var candidate in transform.parent.GetComponentsInChildren<XRBaseInputInteractor>(true))
                    {
                        string lower = candidate.name.ToLowerInvariant();
                        if (lower.Contains("teleport") || lower.Contains("poke"))
                            continue;
                        handInteractor = candidate;
                        break;
                    }
                }
            }
        }

        private void CacheFingerBones()
        {
            if (fingerBones != null && fingerBones.Length == 15 && fingerBones[0] != null)
                return;

            fingerBones = new Transform[15];
            for (int i = 0; i < 15; i++)
                fingerBones[i] = transform.Find(FingerBonePaths[i]);
        }

        private void EvaluateTargets()
        {
            float rawGrip = 0f;
            float rawTrigger = 0f;
            isHoldingObject = false;
            float requiredHoldGrip = 0f;
            float requiredHoldTrigger = 0f;

            if (handInteractor != null)
            {
                rawGrip = ReadInputAxis(handInteractor.selectInput);
                rawTrigger = ReadInputAxis(handInteractor.activateInput);

                // hasSelection is true BOTH for physical/toggle grip grabs AND for VRInventory.StartManualInteraction equips!
                if (handInteractor.hasSelection)
                {
                    isHoldingObject = true;
                    requiredHoldGrip = defaultHeldGripValue;

                    IXRSelectInteractable selected = handInteractor.firstInteractableSelected;
                    if (selected != null && selected.transform != null)
                    {
                        XRHandHoldPose holdPose = selected.transform.GetComponent<XRHandHoldPose>();
                        if (holdPose != null)
                        {
                            requiredHoldGrip = holdPose.heldGripValue;
                            requiredHoldTrigger = holdPose.heldTriggerValue;
                        }
                    }
                }
            }

            targetGrip = Mathf.Clamp01(Mathf.Max(rawGrip, requiredHoldGrip));
            targetTrigger = Mathf.Clamp01(Mathf.Max(rawTrigger, requiredHoldTrigger));
        }

        private static float ReadInputAxis(UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader reader)
        {
            if (reader == null)
                return 0f;

            float val = reader.ReadValue();
            if (reader.ReadIsPerformed())
                val = Mathf.Max(val, 1f);

            return Mathf.Clamp01(val);
        }

        private void ApplyToAnimator()
        {
            if (handAnimator == null || !handAnimator.isActiveAndEnabled)
                return;

            if (handAnimator.runtimeAnimatorController != null && !handAnimator.isInitialized && !triedRebind)
            {
                triedRebind = true;
                handAnimator.Rebind();
            }

            if (!IsAnimatorReady())
                return;

            handAnimator.SetFloat(GripHash, currentGrip);
            handAnimator.SetFloat(TriggerHash, currentTrigger);
        }

        private void ApplyDirectBonePose(float grip, float trigger)
        {
            if (fingerBones == null || fingerBones.Length < 15)
                CacheFingerBones();

            float idxCurl = Mathf.Clamp01(Mathf.Max(grip * 0.85f, trigger));
            float thmCurl = Mathf.Clamp01(Mathf.Max(grip, trigger * 0.35f));
            float sideSign = isLeftHand ? -1f : 1f;

            SetBoneEuler(0, new Vector3(10f + 16f * thmCurl, sideSign * (6f + 42f * thmCurl), sideSign * (5f + 22f * thmCurl)));
            SetBoneEuler(1, new Vector3(6f + 14f * thmCurl, sideSign * (2f + 16f * thmCurl), sideSign * (4f + 14f * thmCurl)));
            SetBoneEuler(2, new Vector3(4f + 18f * thmCurl, 0f, sideSign * (2f + 10f * thmCurl)));

            SetBoneEuler(3, new Vector3(10f + 56f * idxCurl + 10f * trigger, 0f, 0f));
            SetBoneEuler(4, new Vector3(14f + 66f * idxCurl + 8f * trigger, 0f, 0f));
            SetBoneEuler(5, new Vector3(8f + 46f * idxCurl, 0f, 0f));

            SetBoneEuler(6, new Vector3(12f + 64f * grip, 0f, 0f));
            SetBoneEuler(7, new Vector3(16f + 72f * grip, 0f, 0f));
            SetBoneEuler(8, new Vector3(10f + 48f * grip, 0f, 0f));

            SetBoneEuler(9, new Vector3(14f + 66f * grip, 0f, 0f));
            SetBoneEuler(10, new Vector3(18f + 72f * grip, 0f, 0f));
            SetBoneEuler(11, new Vector3(10f + 48f * grip, 0f, 0f));

            SetBoneEuler(12, new Vector3(16f + 66f * grip, 0f, 0f));
            SetBoneEuler(13, new Vector3(18f + 70f * grip, 0f, 0f));
            SetBoneEuler(14, new Vector3(12f + 46f * grip, 0f, 0f));
        }

        private void SetBoneEuler(int idx, Vector3 euler)
        {
            Transform bt = fingerBones != null && idx < fingerBones.Length ? fingerBones[idx] : null;
            if (bt != null)
                bt.localRotation = Quaternion.Euler(euler);
        }
    }
}
