using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CompassRun.Hands
{
    /// <summary>
    /// Configures credible Left-hand, Right-hand, and Socket attach poses plus target finger closure
    /// for an XRGrabInteractable. Works identically for direct physical grabs, VRInventory equips,
    /// and RingSocketInteractor transfers.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(XRGrabInteractable))]
    public class XRHandHoldPose : MonoBehaviour, IXRSelectFilter
    {
        [Header("Attach Transforms")]
        [Tooltip("Attach transform used when held by the Right Hand.")]
        public Transform rightHandAttach;

        [Tooltip("Attach transform used when held by the Left Hand (falls back to Right Hand if null).")]
        public Transform leftHandAttach;

        [Tooltip("Attach transform used when placed in an XRSocketInteractor (null = object pivot center).")]
        public Transform socketAttach;

        [Tooltip("When true (e.g. Checkpoint Ring), reverts attachTransform to socketAttach when not held by a hand.")]
        public bool useSocketAttachWhenReleased = false;

        [Header("Hand Closure While Held")]
        [Range(0.45f, 1f)]
        [Tooltip("Minimum Grip animation value while this object is held (direct grab or equipped from inventory).")]
        public float heldGripValue = 0.90f;

        [Range(0f, 1f)]
        [Tooltip("Base Trigger finger curl while holding this object (index can curl further when Trigger is pressed).")]
        public float heldTriggerValue = 0.0f;

        private XRGrabInteractable grab;

        public bool canProcess => isActiveAndEnabled;

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
        }

        private void OnEnable()
        {
            if (grab == null)
                grab = GetComponent<XRGrabInteractable>();

            if (grab != null)
            {
                grab.selectFilters.Add(this);

                grab.hoverEntered.AddListener(OnHoverEntered);
                grab.hoverExited.AddListener(OnHoverExited);
                grab.selectExited.AddListener(OnSelectExited);

                if (useSocketAttachWhenReleased && !grab.isSelected)
                    grab.attachTransform = socketAttach;
                else if (!useSocketAttachWhenReleased && grab.attachTransform == null && rightHandAttach != null)
                    grab.attachTransform = rightHandAttach;
            }
        }

        private void OnDisable()
        {
            if (grab != null)
            {
                grab.selectFilters.Remove(this);
                grab.hoverEntered.RemoveListener(OnHoverEntered);
                grab.hoverExited.RemoveListener(OnHoverExited);
                grab.selectExited.RemoveListener(OnSelectExited);
            }
        }

        private void OnHoverEntered(HoverEnterEventArgs args)
        {
            if (grab == null || grab.isSelected || args.interactorObject == null)
                return;

            PrepareForInteractor(args.interactorObject);
        }

        private void OnHoverExited(HoverExitEventArgs args)
        {
            if (grab == null || grab.isSelected || !useSocketAttachWhenReleased)
                return;

            if (grab.interactorsHovering.Count == 0)
                grab.attachTransform = socketAttach;
        }

        private void OnSelectExited(SelectExitEventArgs args)
        {
            if (grab == null)
                return;

            if (!grab.isSelected && useSocketAttachWhenReleased)
                grab.attachTransform = socketAttach;
        }

        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            if (interactor != null)
                PrepareForInteractor(interactor);

            return true;
        }

        /// <summary>
        /// Selects the appropriate attachTransform (Left Hand, Right Hand, or Socket) before XRGrabInteractable.Grab runs.
        /// Called automatically during hover/select and explicitly by VRInventory before StartManualInteraction.
        /// </summary>
        public void PrepareForInteractor(IXRInteractor interactor)
        {
            if (grab == null)
                grab = GetComponent<XRGrabInteractable>();

            if (grab == null || interactor == null)
                return;

            if (interactor is XRSocketInteractor)
            {
                grab.attachTransform = socketAttach;
                return;
            }

            if (IsLeftInteractor(interactor))
                grab.attachTransform = leftHandAttach != null ? leftHandAttach : rightHandAttach;
            else
                grab.attachTransform = rightHandAttach != null ? rightHandAttach : leftHandAttach;
        }

        public static bool IsLeftInteractor(IXRInteractor interactor)
        {
            if (interactor == null || interactor.transform == null)
                return false;

            if (interactor is XRBaseInteractor baseInteractor &&
                baseInteractor.handedness == InteractorHandedness.Left)
                return true;

            Transform t = interactor.transform;
            int depth = 0;
            while (t != null && depth < 4)
            {
                string n = t.name.ToLowerInvariant();
                if (n.Contains("left")) return true;
                if (n.Contains("right")) return false;
                t = t.parent;
                depth++;
            }

            return false;
        }
    }
}
