using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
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
        NearFarInteractor rightHand, leftHand;
        DesktopButtonInput desktopGrip, desktopTrigger, leftGrip, leftTrigger;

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
            if (rightHand == null || leftHand == null)
            {
                var origin = moveProvider.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>();
                if (origin != null)
                    foreach (var hand in origin.GetComponentsInChildren<NearFarInteractor>(true))
                    {
                        if (hand.handedness == InteractorHandedness.Right) rightHand = hand;
                        else if (hand.handedness == InteractorHandedness.Left) leftHand = hand;
                    }
            }
            if (rightHand != null)
            {
                ConnectButton(ref desktopGrip, rightHand.selectInput, gripAction != null ? gripAction.action : null, false);
                ConnectButton(ref desktopTrigger, rightHand.activateInput, triggerAction != null ? triggerAction.action : null, false);
            }
            if (leftHand != null)
            {
                ConnectButton(ref leftGrip, leftHand.selectInput, gripAction != null ? gripAction.action : null, true);
                ConnectButton(ref leftTrigger, leftHand.activateInput, triggerAction != null ? triggerAction.action : null, true);
            }
        }

        void ConnectButton(ref DesktopButtonInput bridge, XRInputButtonReader reader, InputAction action, bool left)
        {
            if (bridge != null && ReferenceEquals(bridge.Reader, reader) && ReferenceEquals(reader.bypass, bridge))
                return;
            bridge?.Disconnect();
            bridge = new DesktopButtonInput(this, reader, action, left);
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
            if (isActiveAndEnabled && BodyControlMode && Time.time > 1f)
            {
                value += new Vector2(
                    keyboardXTranslateAction != null ? keyboardXTranslateAction.action.ReadValue<float>() : 0f,
                    keyboardZTranslateAction != null ? keyboardZTranslateAction.action.ReadValue<float>() : 0f);
            }
            return Vector2.ClampMagnitude(value, 1f);
        }

        bool HeadSelected => manipulateHeadAction != null && manipulateHeadAction.action.IsPressed();
        bool BodyControlMode => manipulatingFPS ||
            (HeadSelected && !manipulatingLeftDevice && !manipulatingRightDevice);

        /// <summary>
        /// Send simulator grip and trigger to the selected hand, or the right hand
        /// in body mode. Preserve original XR input outside those modes and manual
        /// button input used by integration tests.
        /// </summary>
        sealed class DesktopButtonInput : IXRInputButtonReader
        {
            public XRInputButtonReader Reader { get; }
            readonly GroundedXRDeviceSimulator owner;
            readonly InputAction action;
            readonly IXRInputButtonReader previous;
            readonly bool left;

            public DesktopButtonInput(GroundedXRDeviceSimulator owner, XRInputButtonReader reader, InputAction action, bool left)
            {
                this.owner = owner; Reader = reader; this.action = action; this.left = left;
                previous = reader.bypass; reader.bypass = this;
            }

            bool UseDesktop => owner.isActiveAndEnabled && action != null &&
                (left ? owner.manipulatingLeftController : owner.BodyControlMode || owner.manipulatingRightController) &&
                Reader.inputSourceMode != XRInputButtonReader.InputSourceMode.ManualValue;

            public bool ReadIsPerformed() => UseDesktop ? action.IsPressed() :
                previous != null ? previous.ReadIsPerformed() : Reader.ReadIsPerformed();
            public bool ReadWasPerformedThisFrame() => UseDesktop ? action.WasPressedThisFrame() :
                previous != null ? previous.ReadWasPerformedThisFrame() : Reader.ReadWasPerformedThisFrame();
            public bool ReadWasCompletedThisFrame() => UseDesktop ? action.WasReleasedThisFrame() :
                previous != null ? previous.ReadWasCompletedThisFrame() : Reader.ReadWasCompletedThisFrame();
            public float ReadValue() => UseDesktop ? action.ReadValue<float>() :
                previous != null ? previous.ReadValue() : Reader.ReadValue();
            public bool TryReadValue(out float value) { value = ReadValue(); return value != 0f; }
            public void Disconnect() { if (ReferenceEquals(Reader.bypass, this)) Reader.bypass = previous; }
        }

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
            desktopGrip?.Disconnect(); desktopTrigger?.Disconnect();
            leftGrip?.Disconnect(); leftTrigger?.Disconnect();
            desktopGrip = desktopTrigger = leftGrip = leftTrigger = null;
            rightHand = leftHand = null;
            moveProvider = null;
            base.OnDisable();
        }
    }
}
