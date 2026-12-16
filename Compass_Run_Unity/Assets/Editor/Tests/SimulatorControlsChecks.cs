using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CompassRun.Locomotion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public static class SimulatorControlsChecks
{
    const string ActiveKey = "SimulatorControlsChecksActive";
    static readonly List<string> report = new();
    static VRInventory inventory;
    static GroundedXRDeviceSimulator simulator;
    static NearFarInteractor hand;
    static XRGrabInteractable whistle, spray, compass;
    static int stage;
    static double next, deadline;
    static Key[] keys = Array.Empty<Key>();
    static bool click, background;

    [MenuItem("Tools/Compass Run/Run Simulator Keyboard Controls Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorSceneManager.GetActiveScene().isDirty)
        { Debug.LogWarning("Stop Play and save the scene before keyboard checks."); return; }
        EditorSceneManager.OpenScene("Assets/Scenes/SimulareVR.unity");
        SessionState.SetBool(ActiveKey, true);
        EditorApplication.isPaused = false; EditorApplication.isPlaying = true;
    }

    [InitializeOnLoadMethod] static void Subscribe()
    { EditorApplication.playModeStateChanged -= State; EditorApplication.playModeStateChanged += State; }
    static void State(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ActiveKey, false))
        {
            background = Application.runInBackground; Application.runInBackground = true;
            stage = 0; next = 0; deadline = EditorApplication.timeSinceStartup + 40;
            report.Clear(); keys = Array.Empty<Key>(); click = false;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }
        if (state == PlayModeStateChange.ExitingPlayMode) EditorApplication.update -= Tick;
    }
    static void Check(bool success, string description)
    { if (!success) throw new Exception(description); report.Add("PASS " + description); }
    static void Wait(double delay, params Key[] held)
    { keys = held; next = EditorApplication.timeSinceStartup + delay; stage++; }
    static void Place(XRGrabInteractable item)
    {
        item.GetComponent<Rigidbody>().isKinematic = true;
        var collider = item.colliders.First(c => c.enabled && !c.isTrigger);
        item.transform.position += hand.nearInteractionCaster.effectiveCastOrigin.position - collider.bounds.center;
        Physics.SyncTransforms();
    }
    static void Finish(Exception error = null)
    {
        if (Keyboard.current != null) InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        if (Mouse.current != null) InputSystem.QueueStateEvent(Mouse.current, new MouseState());
        Application.runInBackground = background;
        if (error != null) { report.Add("FAIL stage " + stage + ": " + error); Debug.LogException(error); }
        else Debug.Log("SIMULATOR KEYBOARD CONTROLS CHECKS PASSED (" + report.Count + ")");
        File.WriteAllLines("/tmp/compass-simulator-controls-checks.txt", report);
        SessionState.SetBool(ActiveKey, false); EditorApplication.update -= Tick; EditorApplication.isPlaying = false;
    }
    static void Tick()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Keyboard checks timed out");
            if (Keyboard.current != null) InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(keys));
            if (Mouse.current != null) InputSystem.QueueStateEvent(Mouse.current, new MouseState { buttons = click ? (ushort)1 : (ushort)0 });
            if (Time.timeSinceLevelLoad < 3 || EditorApplication.timeSinceStartup < next) return;
            switch (stage)
            {
                case 0:
                    inventory = UnityEngine.Object.FindAnyObjectByType<VRInventory>();
                    simulator = UnityEngine.Object.FindAnyObjectByType<GroundedXRDeviceSimulator>();
                    hand = (NearFarInteractor)inventory.rightHandInteractor;
                    whistle = UnityEngine.Object.FindObjectsByType<XRGrabInteractable>().Single(i => i.name == "Fluier");
                    spray = UnityEngine.Object.FindObjectsByType<XRGrabInteractable>().Single(i => i.name == "Spray_Ursi");
                    Wait(.2, Key.U); break;
                case 1:
                    Check(simulator.manipulatingFPS, "U selects body mode");
                    Place(whistle); Wait(.3); break;
                case 2:
                    Check(hand.interactablesHovered.Contains(whistle), "right hand detects whistle collider");
                    Wait(.3, Key.G); break;
                case 3:
                    Check(hand.IsSelecting((IXRSelectInteractable)whistle) && !hand.isPerformingManualInteraction,
                        "keyboard G physically grabs in body mode without selecting a controller");
                    Check(!inventory.leftHandInteractor.hasSelection, "body-mode G only uses right hand");
                    Wait(.3); break;
                case 4:
                    Check(!whistle.isSelected, "releasing keyboard G drops body-mode grab");
                    Wait(.2, Key.Y); break;
                case 5:
                    Check(simulator.manipulatingRightController, "Y still selects right controller");
                    Place(whistle); Wait(.3); break;
                case 6:
                    Check(hand.interactablesHovered.Contains(whistle), "selected right hand still hovers whistle");
                    Wait(.3, Key.G); break;
                case 7:
                    Check(hand.IsSelecting((IXRSelectInteractable)whistle), "keyboard G still grabs in selected-controller mode");
                    Wait(.2, Key.G, Key.F2); break;
                case 8:
                    Check(inventory.IsStored(whistle) && !hand.hasSelection, "keyboard F2 stores held whistle");
                    Wait(.2); break;
                case 9: Wait(.2, Key.F1); break;
                case 10:
                    Check(hand.IsSelecting((IXRSelectInteractable)whistle) && hand.isPerformingManualInteraction,
                        "keyboard F1 equips stored whistle in hand");
                    Wait(.2, Key.U); break;
                case 11: click = true; Wait(.15); break;
                case 12:
                    Check(whistle.GetComponentInChildren<AudioSource>().isPlaying, "mouse left click activates equipped whistle in body mode");
                    click = false; Wait(.2, Key.G); break;
                case 13: Wait(.3); break;
                case 14:
                    Check(!whistle.isSelected && !hand.isPerformingManualInteraction,
                        "holding and releasing keyboard G drops inventory-equipped item");
                    Place(spray); Wait(.3); break;
                case 15: Wait(.3, Key.G); break;
                case 16:
                    Check(hand.IsSelecting((IXRSelectInteractable)spray), "keyboard G grabs spray in body mode");
                    click = true; Wait(.2, Key.G); break;
                case 17:
                    Check(spray.GetComponentInChildren<ParticleSystem>().isEmitting, "mouse left click activates spray smoke");
                    click = false; Wait(.2, Key.G, Key.F2); break;
                case 18:
                    Check(inventory.IsStored(spray) && !spray.GetComponentInChildren<ParticleSystem>(true).isEmitting,
                        "keyboard F2 stores spray and stops smoke");
                    Wait(.2); break;
                case 19: Wait(.2, Key.F1); break;
                case 20:
                    Check(hand.IsSelecting((IXRSelectInteractable)spray), "keyboard F1 re-equips spray");
                    click = true; Wait(.2); break;
                case 21:
                    Check(spray.GetComponentInChildren<ParticleSystem>().isEmitting,
                        "mouse activates inventory-equipped spray without holding G");
                    click = false; Wait(.2, Key.F2); break;
                case 22:
                    Check(inventory.IsStored(spray), "keyboard F2 stores equipped spray again");
                    Wait(.2); break;
                case 23: Wait(.2, Key.F3); break;
                case 24: Wait(.2); break;
                case 25: Wait(.2, Key.F1); break;
                case 26:
                    Check(hand.IsSelecting((IXRSelectInteractable)spray), "F3 keeps occupied slot when only spray remains; F1 equips it");
                    Wait(.2, Key.F2); break;
                case 27:
                    hand = (NearFarInteractor)inventory.leftHandInteractor;
                    compass = UnityEngine.Object.FindObjectsByType<XRGrabInteractable>().Single(i => i.name == "Busola");
                    Place(compass); Wait(.2, Key.T); break;
                case 28:
                    Check(simulator.manipulatingLeftController && hand.interactablesHovered.Contains(compass),
                        "T selects left controller and its caster detects compass");
                    Wait(.3, Key.G); break;
                case 29:
                    Check(hand.IsSelecting((IXRSelectInteractable)compass) && !inventory.rightHandInteractor.hasSelection,
                        "keyboard G physically grabs with selected left hand only");
                    Wait(.3); break;
                case 30:
                    Check(!compass.isSelected, "keyboard G release drops left-hand grab");
                    Place(compass); Wait(.3, Key.G); break;
                case 31: Wait(.2, Key.G, Key.F2); break;
                case 32:
                    Check(inventory.IsStored(compass) && !hand.hasSelection, "keyboard F2 stores left-hand object");
                    Wait(.2); break;
                case 33: Wait(.2, Key.F3); break;
                case 34: Wait(.2); break;
                case 35: Wait(.2, Key.F1); break;
                case 36:
                    Check(inventory.rightHandInteractor.IsSelecting((IXRSelectInteractable)spray),
                        "F3 cycles between two occupied slots and F1 equips chosen spray");
                    Finish(); break;
            }
        }
        catch (Exception error) { Finish(error); }
    }
}
