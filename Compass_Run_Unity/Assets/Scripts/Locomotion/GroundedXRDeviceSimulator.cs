using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

namespace CompassRun.Locomotion
{
    /// <summary>
    /// Keeps the lab simulator's hand controls, but routes desktop walking through
    /// the rig's existing locomotion provider, gravity and CharacterController.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class GroundedXRDeviceSimulator : XRDeviceSimulator, IXRInputValueReader<Vector2>
    {
        XRInputValueReader<Vector2> moveInput;
        IXRInputValueReader<Vector2> previousBypass;
        ContinuousMoveProvider moveProvider;

        protected override void Start()
        {
            base.Start();
            ConnectLocomotion();
        }

        void ConnectLocomotion()
        {
            if (moveProvider == null)
            {
                var origin = FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
                moveProvider = origin != null ? origin.GetComponentInChildren<ContinuousMoveProvider>(true) : null;
            }
            if (moveProvider == null)
                return;

            // Fast Enter Play Mode can restore serialized readers while leaving
            // this nonserialized cache alive. Rebind the live reader, not its old copy.
            var liveInput = moveProvider.leftHandMoveInput;
            if (!ReferenceEquals(moveInput, liveInput))
            {
                DisconnectLocomotion();
                moveInput = liveInput;
            }
            if (!ReferenceEquals(moveInput.bypass, this))
            {
                previousBypass = moveInput.bypass;
                moveInput.bypass = this;
            }
        }

        protected override void ProcessPoseInput()
        {
            ConnectLocomotion();
            float multiplier = keyboardBodyTranslateMultiplier;
            var keyboardSpeeds = new Vector3(keyboardXTranslateSpeed, keyboardYTranslateSpeed, keyboardZTranslateSpeed);
            var mouseSpeeds = new Vector3(mouseXTranslateSensitivity, mouseYTranslateSensitivity, mouseScrollTranslateSensitivity);
            // Prevent the original FPS path from translating tracked device poses.
            // The input reader below moves the whole rig through XRI instead.
            keyboardBodyTranslateMultiplier = 0f;
            // Keep the head action and mouse rotation for the sample UI, but never
            // let head-only or combined head/hand manipulation bypass collisions.
            if (HeadSelected)
            {
                keyboardXTranslateSpeed = keyboardYTranslateSpeed = keyboardZTranslateSpeed = 0f;
                mouseXTranslateSensitivity = mouseYTranslateSensitivity = mouseScrollTranslateSensitivity = 0f;
            }
            try
            {
                base.ProcessPoseInput();
            }
            finally
            {
                keyboardBodyTranslateMultiplier = multiplier;
                keyboardXTranslateSpeed = keyboardSpeeds.x;
                keyboardYTranslateSpeed = keyboardSpeeds.y;
                keyboardZTranslateSpeed = keyboardSpeeds.z;
                mouseXTranslateSensitivity = mouseSpeeds.x;
                mouseYTranslateSensitivity = mouseSpeeds.y;
                mouseScrollTranslateSensitivity = mouseSpeeds.z;
            }
        }

        public Vector2 ReadValue()
        {
            // XRInputValueReader's bypass recursion guard lets this read the
            // original thumbstick input without replacing its serialized bindings.
            Vector2 value = previousBypass != null ? previousBypass.ReadValue() :
                moveInput != null ? moveInput.ReadValue() : Vector2.zero;
            bool walkingMode = manipulatingFPS ||
                (HeadSelected && !manipulatingLeftDevice && !manipulatingRightDevice);
            if (isActiveAndEnabled && walkingMode && Time.time > 1f)
            {
                value += new Vector2(
                    keyboardXTranslateAction != null ? keyboardXTranslateAction.action.ReadValue<float>() : 0f,
                    keyboardZTranslateAction != null ? keyboardZTranslateAction.action.ReadValue<float>() : 0f);
            }
            return Vector2.ClampMagnitude(value, 1f);
        }

        bool HeadSelected => manipulateHeadAction != null && manipulateHeadAction.action.IsPressed();

        public bool TryReadValue(out Vector2 value)
        {
            value = ReadValue();
            return value != Vector2.zero;
        }

        void DisconnectLocomotion()
        {
            if (moveInput != null && ReferenceEquals(moveInput.bypass, this))
                moveInput.bypass = previousBypass;
            moveInput = null;
            previousBypass = null;
        }

        protected override void OnDisable()
        {
            DisconnectLocomotion();
            moveProvider = null;
            base.OnDisable();
        }
    }
}
