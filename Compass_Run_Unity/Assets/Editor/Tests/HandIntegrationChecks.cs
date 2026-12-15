using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CompassRun.Checkpoints;
using CompassRun.Course;
using CompassRun.Hands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CompassRun.Editor.Tests
{
    /// <summary>
    /// End-to-end PlayMode verification for the rigged 3D hands, Grip/Trigger animations,
    /// inventory equip/store/release consistency across all 6 objects, and ring transfer into CheckpointSocket.
    /// </summary>
    public static class HandIntegrationChecks
    {
        private static readonly string ReportPath = Path.GetFullPath("Logs/hand-integration-checks.txt");
        private static readonly List<string> Report = new List<string>();
        private static int stage;
        private static double waitUntil;

        private static CourseSession session;
        private static VRInventory inventory;
        private static XRHandAnimator rightHandAnim;
        private static XRHandAnimator leftHandAnim;
        private static XRBaseInputInteractor rightInteractor;
        private static XRBaseInputInteractor leftInteractor;
        private static XRInputButtonReader.InputSourceMode savedRightSelectMode;
        private static XRInputButtonReader.InputSourceMode savedRightActivateMode;
        private static XRInputButtonReader.InputSourceMode savedLeftSelectMode;

        private static Quaternion idleRightIndexRot;
        private static Quaternion idleRightMiddleRot;
        private static XRGrabInteractable[] items;
        private static int itemIndex;
        private static XRGrabInteractable activeItem;
        private static CheckpointObjective cp1;
        private static XRGrabInteractable ringGrab;
        private static XRGrabInteractable toggleItem;
        private static Vector3 toggleSavedPos;
        private static Quaternion toggleSavedRot;
        private static bool toggleSavedKin;
        private static bool toggleSavedGrav;

        [MenuItem("Tools/Compass Run/Run Hand Integration Checks")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[HandIntegrationChecks] Stop Play Mode first.");
                return;
            }

            EditorSceneManager.OpenScene("Assets/Scenes/SimulareVR.unity", OpenSceneMode.Single);
            Report.Clear();
            stage = 0;
            SessionState.SetBool("HandChecksActive", true);
            SessionState.SetBool("HandChecksBatchQuit", Application.isBatchMode);
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPaused = false;
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        private static void Subscribe()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("HandChecksActive", false))
            {
                stage = 0;
                waitUntil = EditorApplication.timeSinceStartup + 2.5;
                EditorApplication.update -= Tick;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                EditorApplication.update -= Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool("HandChecksBatchQuit", false))
            {
                SessionState.SetBool("HandChecksBatchQuit", false);
                bool failed = SessionState.GetBool("HandChecksFailed", false);
                SessionState.SetBool("HandChecksFailed", false);
                EditorApplication.Exit(failed ? 1 : 0);
            }
        }

        private static void Check(bool condition, string description)
        {
            if (!condition)
                throw new Exception("FAILED: " + description);
            Report.Add("PASS " + description);
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused || Time.timeSinceLevelLoad < 4f || EditorApplication.timeSinceStartup < waitUntil)
                return;

            try
            {
                if (stage == 0)
                {
                    session = UnityEngine.Object.FindAnyObjectByType<CourseSession>();
                    inventory = UnityEngine.Object.FindAnyObjectByType<VRInventory>();
                    Check(session != null && session.IsReady, "CourseSession ready");
                    Check(inventory != null && inventory.rightHandInteractor != null && inventory.leftHandInteractor != null, "VRInventory & hand interactors found");

                    // 1. Verify legacy controller visuals are disabled and 3D hands are active & textured
                    GameObject rig = GameObject.Find("XR Origin (XR Rig)");
                    Check(rig != null, "XR Origin (XR Rig) present");
                    Transform legacyL = FindDescendant(rig.transform, "Left Controller Visual");
                    Transform legacyR = FindDescendant(rig.transform, "Right Controller Visual");
                    Check(legacyL != null && !legacyL.gameObject.activeSelf, "Left Controller Visual disabled (activeSelf=false)");
                    Check(legacyR != null && !legacyR.gameObject.activeSelf, "Right Controller Visual disabled (activeSelf=false)");

                    Transform handL = FindDescendant(rig.transform, "LeftHandVisual");
                    Transform handR = FindDescendant(rig.transform, "RightHandVisual");
                    Debug.Log($"[HandChecks] handL={(handL ? handL.name : "null")} activeSelf={(handL ? handL.gameObject.activeSelf : false)} activeInHierarchy={(handL ? handL.gameObject.activeInHierarchy : false)} parentActive={(handL && handL.parent ? handL.parent.gameObject.activeInHierarchy : false)} | handR={(handR ? handR.name : "null")} activeInHierarchy={(handR ? handR.gameObject.activeInHierarchy : false)}");
                    Check(handL != null && handL.gameObject.activeInHierarchy, $"LeftHandVisual active under Left Controller (found={handL != null}, activeSelf={handL != null && handL.gameObject.activeSelf}, parentActive={handL != null && handL.parent != null && handL.parent.gameObject.activeInHierarchy})");
                    Check(handR != null && handR.gameObject.activeInHierarchy, $"RightHandVisual active under Right Controller (found={handR != null}, activeSelf={handR != null && handR.gameObject.activeSelf}, parentActive={handR != null && handR.parent != null && handR.parent.gameObject.activeInHierarchy})");

                    leftHandAnim = handL.GetComponent<XRHandAnimator>();
                    rightHandAnim = handR.GetComponent<XRHandAnimator>();
                    Check(leftHandAnim != null && rightHandAnim != null, "Both hands have XRHandAnimator");

                    SkinnedMeshRenderer smrL = handL.GetComponentInChildren<SkinnedMeshRenderer>();
                    SkinnedMeshRenderer smrR = handR.GetComponentInChildren<SkinnedMeshRenderer>();
                    Check(smrL != null && smrL.sharedMesh != null && smrL.sharedMaterial != null && smrL.sharedMaterial.GetTexture("_BaseMap") != null, "Left hand has rigged mesh & skin texture");
                    Check(smrR != null && smrR.sharedMesh != null && smrR.sharedMaterial != null && smrR.sharedMaterial.GetTexture("_BaseMap") != null, "Right hand has rigged mesh & skin texture");
                    Check(smrR.sharedMesh.bounds.size.z < 0.16f && smrL.sharedMesh.bounds.size.z < 0.16f, $"Hands scaled sleekly smaller (R length={smrR.sharedMesh.bounds.size.z:F3}m, L length={smrL.sharedMesh.bounds.size.z:F3}m)");
                    Check(handR.localPosition.y < -0.05f && handL.localPosition.y < -0.05f, $"Hands positioned lower (R y={handR.localPosition.y:F3}m, L y={handL.localPosition.y:F3}m)");

                    rightInteractor = (XRBaseInputInteractor)inventory.rightHandInteractor;
                    leftInteractor = (XRBaseInputInteractor)inventory.leftHandInteractor;
                    Check(rightHandAnim.HandInteractor == rightInteractor && leftHandAnim.HandInteractor == leftInteractor, "Hand animators bound to existing XR controllers");
                    Check(rightInteractor.selectActionTrigger == XRBaseInputInteractor.InputTriggerType.Toggle && leftInteractor.selectActionTrigger == XRBaseInputInteractor.InputTriggerType.Toggle,
                        "Both hands use Toggle grip (press G once to grab & keep holding, press G again to release)");
                    float attachAlignDist = Vector3.Distance(handR.position, rightInteractor.GetAttachTransform(null).position);
                    Check(attachAlignDist < 0.015f, $"Lowered hand visual stays aligned with interactor attach (dist={attachAlignDist:F4}m)");

                    savedRightSelectMode = rightInteractor.selectInput.inputSourceMode;
                    savedRightActivateMode = rightInteractor.activateInput.inputSourceMode;
                    savedLeftSelectMode = leftInteractor.selectInput.inputSourceMode;

                    // Capture idle bone rotations
                    Transform idxBone = handR.Find("Wrist/Index_1");
                    Transform midBone = handR.Find("Wrist/Middle_1");
                    Check(idxBone != null && midBone != null, "Finger bones exist on RightHandVisual");
                    idleRightIndexRot = idxBone.localRotation;
                    idleRightMiddleRot = midBone.localRotation;
                    Check(rightHandAnim.CurrentGrip < 0.05f && rightHandAnim.CurrentTrigger < 0.05f, "Right hand starts open/idle");

                    // 2. Test Grip input animation on both hands
                    rightInteractor.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
                    rightInteractor.selectInput.QueueManualState(true, 1f);
                    leftInteractor.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
                    leftInteractor.selectInput.QueueManualState(true, 1f);

                    waitUntil = EditorApplication.timeSinceStartup + 0.35;
                    stage = 1;
                    return;
                }

                if (stage == 1)
                {
                    Transform midBone = rightHandAnim.transform.Find("Wrist/Middle_1");
                    float midDelta = Quaternion.Angle(idleRightMiddleRot, midBone.localRotation);
                    Check(rightHandAnim.CurrentGrip > 0.85f && leftHandAnim.CurrentGrip > 0.85f, $"Grip input closes both hands (R={rightHandAnim.CurrentGrip:F2}, L={leftHandAnim.CurrentGrip:F2})");
                    Check(midDelta > 35f, $"Grip animation bends finger bones (Middle_1 delta={midDelta:F1} deg)");

                    // Release Grip, press Trigger
                    rightInteractor.selectInput.QueueManualState(false, 0f);
                    leftInteractor.selectInput.QueueManualState(false, 0f);
                    rightInteractor.activateInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
                    rightInteractor.activateInput.QueueManualState(true, 1f);

                    waitUntil = EditorApplication.timeSinceStartup + 0.4;
                    stage = 2;
                    return;
                }

                if (stage == 2)
                {
                    Transform idxBone = rightHandAnim.transform.Find("Wrist/Index_1");
                    Transform midBone = rightHandAnim.transform.Find("Wrist/Middle_1");
                    float idxDelta = Quaternion.Angle(idleRightIndexRot, idxBone.localRotation);
                    float midDelta = Quaternion.Angle(idleRightMiddleRot, midBone.localRotation);
                    Check(rightHandAnim.CurrentGrip < 0.1f && rightHandAnim.CurrentTrigger > 0.85f, $"Trigger input drives Trigger without Grip (G={rightHandAnim.CurrentGrip:F2}, T={rightHandAnim.CurrentTrigger:F2})");
                    Check(idxDelta > 35f && midDelta < 12f, $"Trigger curls index only (Index delta={idxDelta:F1} deg, Middle delta={midDelta:F1} deg)");

                    // Release Trigger & restore modes before testing all 6 objects
                    rightInteractor.activateInput.QueueManualState(false, 0f);
                    rightInteractor.selectInput.inputSourceMode = savedRightSelectMode;
                    rightInteractor.activateInput.inputSourceMode = savedRightActivateMode;
                    leftInteractor.selectInput.inputSourceMode = savedLeftSelectMode;

                    items = UnityEngine.Object.FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Exclude)
                        .OrderBy(g => g.name).ToArray();
                    Check(items.Length == 6, $"All 6 grabbable objects present (found {items.Length}: {string.Join(", ", items.Select(i => i.name))})");
                    foreach (var g in items)
                    {
                        var hp = g.GetComponent<XRHandHoldPose>();
                        Check(hp != null && hp.rightHandAttach != null && hp.leftHandAttach != null && !g.useDynamicAttach,
                            $"Item '{g.name}' has Right/Left hand attach poses configured");
                    }

                    itemIndex = 0;
                    waitUntil = EditorApplication.timeSinceStartup + 0.35;
                    stage = 5;
                    return;
                }

                // 3. Real Toggle Grip (G) test: hover Busola -> tap G (press & release) -> stays held & hand closed -> tap G again -> drops & hand opens!
                if (stage == 5)
                {
                    toggleItem = items.First(g => g.name == "Busola");
                    toggleSavedPos = toggleItem.transform.position;
                    toggleSavedRot = toggleItem.transform.rotation;
                    Rigidbody rb = toggleItem.GetComponent<Rigidbody>();
                    toggleSavedKin = rb.isKinematic;
                    toggleSavedGrav = rb.useGravity;
                    rb.isKinematic = true;

                    NearFarInteractor near = (NearFarInteractor)rightInteractor;
                    Collider col = toggleItem.colliders.First(c => c.enabled && !c.isTrigger);
                    toggleItem.transform.position += near.nearInteractionCaster.effectiveCastOrigin.position - col.bounds.center;
                    Physics.SyncTransforms();

                    rightInteractor.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
                    rightInteractor.selectInput.QueueManualState(false, 0f);
                    waitUntil = EditorApplication.timeSinceStartup + 0.2;
                    stage = 6;
                    return;
                }

                if (stage == 6)
                {
                    Check(rightInteractor.interactablesHovered.Contains(toggleItem), "Toggle test: near caster hovers Busola at lowered hand position");
                    Rigidbody rb = toggleItem.GetComponent<Rigidbody>();
                    rb.isKinematic = toggleSavedKin;
                    if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }

                    // Tap G #1 (press)
                    rightInteractor.selectInput.QueueManualState(true, 1f);
                    waitUntil = EditorApplication.timeSinceStartup + 0.15;
                    stage = 7;
                    return;
                }

                if (stage == 7)
                {
                    Check(toggleItem.interactorsSelecting.Contains(rightInteractor), "Toggle test: first G press grabs Busola");
                    // Release G button — item MUST STAY HELD in hand!
                    rightInteractor.selectInput.QueueManualState(false, 0f);
                    waitUntil = EditorApplication.timeSinceStartup + 0.35;
                    stage = 8;
                    return;
                }

                if (stage == 8)
                {
                    Check(toggleItem.interactorsSelecting.Contains(rightInteractor) && rightInteractor.hasSelection, "Toggle test: releasing G keeps Busola held in hand!");
                    Check(rightHandAnim.IsHoldingObject && rightHandAnim.CurrentGrip >= 0.70f, $"Toggle test: hand stays closed after releasing G (Grip={rightHandAnim.CurrentGrip:F2})");

                    // Tap G #2 (press) -> must release/drop!
                    rightInteractor.selectInput.QueueManualState(true, 1f);
                    waitUntil = EditorApplication.timeSinceStartup + 0.15;
                    stage = 9;
                    return;
                }

                if (stage == 9)
                {
                    rightInteractor.selectInput.QueueManualState(false, 0f);
                    waitUntil = EditorApplication.timeSinceStartup + 0.35;
                    stage = 95;
                    return;
                }

                if (stage == 95)
                {
                    rightInteractor.selectInput.inputSourceMode = savedRightSelectMode;
                    Check(!toggleItem.isSelected && !rightInteractor.hasSelection, "Toggle test: second G press releases Busola");
                    Check(rightHandAnim.CurrentGrip < 0.1f, $"Toggle test: hand opens after second G release (Grip={rightHandAnim.CurrentGrip:F2})");

                    toggleItem.transform.SetPositionAndRotation(toggleSavedPos, toggleSavedRot);
                    Rigidbody rb = toggleItem.GetComponent<Rigidbody>();
                    rb.isKinematic = toggleSavedKin;
                    rb.useGravity = toggleSavedGrav;

                    stage = 10;
                    waitUntil = EditorApplication.timeSinceStartup + 0.1;
                    return;
                }

                // Loop over all 6 items: Direct Grab -> Store -> Equip (hand stays closed!) -> Grip Release (hand opens!)
                if (stage == 10)
                {
                    activeItem = items[itemIndex];
                    // Direct grab into Right Hand
                    var hp = activeItem.GetComponent<XRHandHoldPose>();
                    hp.PrepareForInteractor(rightInteractor);
                    rightInteractor.interactionManager.SelectEnter(rightInteractor, (IXRSelectInteractable)activeItem);

                    waitUntil = EditorApplication.timeSinceStartup + 0.25;
                    stage = 11;
                    return;
                }

                if (stage == 11)
                {
                    var hp = activeItem.GetComponent<XRHandHoldPose>();
                    Check(rightInteractor.hasSelection && rightHandAnim.IsHoldingObject, $"[{activeItem.name}] Direct grab holds item");
                    Check(rightHandAnim.CurrentGrip >= hp.heldGripValue - 0.08f, $"[{activeItem.name}] Hand closes on direct grab (Grip={rightHandAnim.CurrentGrip:F2}, expected>={hp.heldGripValue:F2})");

                    // Store into inventory
                    Check(inventory.TryStoreHeldItem() && inventory.IsStored(activeItem), $"[{activeItem.name}] Stores cleanly into VRInventory");
                    waitUntil = EditorApplication.timeSinceStartup + 0.3;
                    stage = 12;
                    return;
                }

                if (stage == 12)
                {
                    Check(!rightInteractor.hasSelection && rightHandAnim.CurrentGrip < 0.1f, $"[{activeItem.name}] Hand opens after storing (Grip={rightHandAnim.CurrentGrip:F2})");

                    // Equip from inventory WITHOUT physical grip button pressed
                    Check(inventory.TryEquipSelectedSlot(), $"[{activeItem.name}] Equips cleanly from VRInventory");
                    waitUntil = EditorApplication.timeSinceStartup + 0.35;
                    stage = 13;
                    return;
                }

                if (stage == 13)
                {
                    var hp = activeItem.GetComponent<XRHandHoldPose>();
                    Check(rightInteractor.hasSelection && rightInteractor.isPerformingManualInteraction, $"[{activeItem.name}] Equipped item remains held in hand");
                    Check(rightHandAnim.IsHoldingObject && rightHandAnim.CurrentGrip >= hp.heldGripValue - 0.08f,
                        $"[{activeItem.name}] Hand STAYS CLOSED when equipped from inventory (Grip={rightHandAnim.CurrentGrip:F2}, expected>={hp.heldGripValue:F2})");
                    Check(activeItem.attachTransform == hp.rightHandAttach, $"[{activeItem.name}] Equipped item uses RightHandAttach");

                    // Take over with physical grip then release to drop
                    rightInteractor.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
                    rightInteractor.selectInput.QueueManualState(true, 1f);
                    waitUntil = EditorApplication.timeSinceStartup + 0.12;
                    stage = 14;
                    return;
                }

                if (stage == 14)
                {
                    rightInteractor.selectInput.QueueManualState(false, 0f);
                    waitUntil = EditorApplication.timeSinceStartup + 0.35;
                    stage = 15;
                    return;
                }

                if (stage == 15)
                {
                    rightInteractor.selectInput.inputSourceMode = savedRightSelectMode;
                    Check(!rightInteractor.hasSelection && !activeItem.isSelected, $"[{activeItem.name}] Releasing physical grip drops equipped item");
                    Check(rightHandAnim.CurrentGrip < 0.1f && inventory.OccupiedCount == 0, $"[{activeItem.name}] Hand opens and slot frees on release (Grip={rightHandAnim.CurrentGrip:F2})");

                    itemIndex++;
                    if (itemIndex < items.Length)
                    {
                        stage = 10;
                        waitUntil = EditorApplication.timeSinceStartup + 0.08;
                        return;
                    }

                    // 4. Test Checkpoint Ring transfer from equipped hand into CP1 RingSocketInteractor!
                    session.ResetSession();
                    Check(session.TryStartSession(), "Course started for ring socket transfer test");
                    cp1 = UnityEngine.Object.FindObjectsByType<CheckpointObjective>(FindObjectsInactive.Exclude).OrderBy(c => c.CheckpointId).First();
                    ringGrab = UnityEngine.Object.FindAnyObjectByType<CheckpointRing>().GetComponent<XRGrabInteractable>();

                    ringGrab.GetComponent<XRHandHoldPose>().PrepareForInteractor(rightInteractor);
                    rightInteractor.interactionManager.SelectEnter(rightInteractor, (IXRSelectInteractable)ringGrab);
                    Check(inventory.TryStoreHeldItem() && inventory.TryEquipSelectedSlot(), "Ring stored and equipped from inventory");

                    waitUntil = EditorApplication.timeSinceStartup + 0.3;
                    stage = 20;
                    return;
                }

                if (stage == 20)
                {
                    Check(rightHandAnim.CurrentGrip > 0.75f && ringGrab.interactorsSelecting.Contains(rightInteractor), "Hand closed while holding equipped ring");

                    // Move controller/ring into CP1 socket capture zone so RingSocketInteractor takes it naturally!
                    var socket = cp1.GetComponent<RingSocketInteractor>();
                    Transform controllerT = rightInteractor.transform.parent;
                    controllerT.position = socket.transform.position;
                    ringGrab.transform.position = socket.transform.position;
                    Physics.SyncTransforms();

                    waitUntil = EditorApplication.timeSinceStartup + 0.4;
                    stage = 21;
                    return;
                }

                if (stage == 21)
                {
                    var socket = cp1.GetComponent<RingSocketInteractor>();
                    Check(cp1.IsCompleted && ringGrab.interactorsSelecting.Contains(socket), "Ring automatically transferred from equipped hand into CP1 socket");
                    Check(!rightInteractor.hasSelection && rightHandAnim.CurrentGrip < 0.1f, $"Hand opens after ring transfers to socket (Grip={rightHandAnim.CurrentGrip:F2})");
                    Check(inventory.OccupiedCount == 0, "Inventory ring slot freed after socket transfer");

                    Transform socketAttach = socket.attachTransform != null ? socket.attachTransform : socket.transform;
                    float distToSocketCenter = Vector3.Distance(ringGrab.transform.position, socketAttach.position);
                    Check(distToSocketCenter < 0.025f, $"Installed ring is centered in checkpoint socket (dist={distToSocketCenter:F4}m)");

                    session.ResetSession();
                    Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
                    File.WriteAllLines(ReportPath, Report);
                    Debug.Log($"HAND INTEGRATION CHECKS PASSED ({Report.Count} checks) -> {ReportPath}");
                    SessionState.SetBool("HandChecksActive", false);
                    SessionState.SetBool("HandChecksFailed", false);
                    EditorApplication.update -= Tick;
                    EditorApplication.isPlaying = false;
                }
            }
            catch (Exception ex)
            {
                Report.Add("FAIL " + ex);
                Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
                File.WriteAllLines(ReportPath, Report);
                Debug.LogException(ex);
                SessionState.SetBool("HandChecksActive", false);
                SessionState.SetBool("HandChecksFailed", true);
                EditorApplication.update -= Tick;
                EditorApplication.isPlaying = false;
            }
        }

        private static Transform FindDescendant(Transform root, string targetName)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == targetName) return t;
            }
            return null;
        }
    }
}
