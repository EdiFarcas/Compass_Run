using System;
using System.Collections.Generic;
using System.IO;
using CompassRun.Course;
using CompassRun.Locomotion;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

public static class GroundedMovementChecks
{
    const string ActiveKey = "GroundedMovementChecksActive";
    const string ReportPath = "/tmp/compass-grounded-checks.txt";
    static readonly List<string> report = new();
    static GroundedXRDeviceSimulator simulator;
    static XROrigin origin;
    static CharacterController body;
    static ContinuousMoveProvider provider;
    static Keyboard keyboard;
    static Vector3 headPose, handPose, stoppedPosition;
    static int stage;
    static double next, deadline;
    static Key[] held = Array.Empty<Key>();
    static bool headLook;
    static bool previousRunInBackground;

    [MenuItem("Tools/Compass Run/Run Grounded Movement Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorSceneManager.GetActiveScene().isDirty)
        { Debug.LogWarning("Stop Play and save the scene before movement checks."); return; }
        EditorSceneManager.OpenScene("Assets/Scenes/SimulareVR.unity");
        SessionState.SetBool(ActiveKey, true);
        EditorApplication.isPaused = false;
        EditorApplication.isPlaying = true;
    }

    [InitializeOnLoadMethod]
    static void Subscribe()
    {
        EditorApplication.playModeStateChanged -= State;
        EditorApplication.playModeStateChanged += State;
    }

    static void State(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ActiveKey, false))
        {
            previousRunInBackground = Application.runInBackground;
            Application.runInBackground = true;
            stage = 0; next = 0; deadline = EditorApplication.timeSinceStartup + 45;
            report.Clear(); held = Array.Empty<Key>(); headLook = false;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }
        if (state == PlayModeStateChange.ExitingPlayMode && SessionState.GetBool(ActiveKey, false))
        {
            Application.runInBackground = previousRunInBackground;
            EditorApplication.update -= Tick;
        }
    }

    static void Check(bool success, string description)
    {
        if (!success) throw new Exception(description);
        report.Add("PASS " + description);
    }

    static void Wait(double seconds, params Key[] keys)
    {
        held = keys; next = EditorApplication.timeSinceStartup + seconds; stage++;
    }

    static void Place(Vector3 position)
    {
        body.enabled = false;
        origin.transform.SetPositionAndRotation(position, Quaternion.identity);
        body.enabled = true;
        Physics.SyncTransforms();
    }

    static void Finish(Exception error = null)
    {
        if (keyboard != null) InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        if (Mouse.current != null) InputSystem.QueueStateEvent(Mouse.current, new MouseState());
        if (error != null) { report.Add("FAIL stage " + stage + ": " + error); Debug.LogException(error); }
        else Debug.Log("GROUNDED MOVEMENT CHECKS PASSED (" + report.Count + ")");
        File.WriteAllLines(ReportPath, report);
        Application.runInBackground = previousRunInBackground;
        SessionState.SetBool(ActiveKey, false);
        EditorApplication.update -= Tick;
        EditorApplication.isPlaying = false;
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Movement checks timed out");
            keyboard ??= Keyboard.current;
            if (keyboard != null) InputSystem.QueueStateEvent(keyboard, new KeyboardState(held));
            if (Mouse.current != null)
                InputSystem.QueueStateEvent(Mouse.current, new MouseState { buttons = headLook ? (ushort)2 : (ushort)0 });
            if (Time.timeSinceLevelLoad < 4 || EditorApplication.timeSinceStartup < next) return;
            switch (stage)
            {
                case 0:
                    simulator = UnityEngine.Object.FindAnyObjectByType<GroundedXRDeviceSimulator>();
                    Check(simulator != null, "scene uses grounded simulator with original lab controller bindings");
                    origin = UnityEngine.Object.FindAnyObjectByType<XROrigin>();
                    body = origin.GetComponent<CharacterController>();
                    provider = origin.GetComponentInChildren<ContinuousMoveProvider>();
                    Check(body.enabled && !provider.enableFly && provider.gravityProvider.useGravity,
                        "CharacterController and gravity enabled; flying disabled");
                    report.Add("capsule height=" + body.height + " center=" + body.center + " cameraHeight=" + origin.CameraInOriginSpaceHeight);
                    Check(Mathf.Abs(body.height - origin.CameraInOriginSpaceHeight) < .05f && Mathf.Abs(body.center.y - (body.height * .5f + body.skinWidth)) < .05f,
                        "body capsule extends from feet to eye height");
                    // Isolated physics arena; real scene, XRI providers and simulator remain active.
                    var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    floor.name = "GroundedCheckFloor";
                    floor.transform.position = new Vector3(2000, -.5f, 2000);
                    floor.transform.localScale = new Vector3(16, 1, 16);
                    var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    wall.name = "GroundedCheckWall";
                    wall.transform.position = new Vector3(2000, 1.5f, 2002);
                    wall.transform.localScale = new Vector3(12, 3, .3f);
                    Place(new Vector3(2000, 2, 2000));
                    Wait(2);
                    break;
                case 1:
                    report.Add("feet after gravity=" + origin.transform.position.y);
                    Check(Mathf.Abs(origin.transform.position.y) < .1f, "gravity lands body on floor without sinking or hovering");
                    headPose = origin.Camera.transform.localPosition;
                    Wait(.8, Key.Q);
                    break;
                case 2:
                    Check(Vector3.Distance(headPose, origin.Camera.transform.localPosition) < .02f && Mathf.Abs(origin.transform.position.y) < .1f,
                        "holding Q cannot lower camera through floor");
                    Wait(.8, Key.E);
                    break;
                case 3:
                    Check(Vector3.Distance(headPose, origin.Camera.transform.localPosition) < .02f && Mathf.Abs(origin.transform.position.y) < .1f,
                        "holding E cannot make player fly");
                    Wait(1.3, Key.W);
                    break;
                case 4:
                    report.Add("wall stop=" + origin.transform.position);
                    Check(origin.transform.position.z > 2001 && origin.transform.position.z < 2001.65f,
                        "real WASD moves body and stops at wall collider");
                    stoppedPosition = origin.transform.position;
                    Wait(.7, Key.W);
                    break;
                case 5:
                    Check(Mathf.Abs(origin.transform.position.z - stoppedPosition.z) < .08f,
                        "continued walking does not push camera through wall");
                    Wait(.7, Key.W, Key.D);
                    break;
                case 6:
                    Check(origin.transform.position.x > stoppedPosition.x + .3f && origin.transform.position.z < 2001.65f,
                        "body slides along wall instead of passing through it");
                    simulator.axis2DTargets = XRDeviceSimulator.Axis2DTargets.Position;
                    Wait(.12, Key.T);
                    break;
                case 7:
                    Check(simulator.manipulatingLeftController, "T still selects simulated left controller");
                    handPose = origin.CameraFloorOffsetObject.transform.Find("Left Controller").localPosition;
                    stoppedPosition = origin.transform.position;
                    Wait(.7, Key.E);
                    break;
                case 8:
                    var hand = origin.CameraFloorOffsetObject.transform.Find("Left Controller");
                    Check(hand.localPosition.y > handPose.y + .05f, "E still raises selected hand for grabbing");
                    Check(Vector3.Distance(headPose, origin.Camera.transform.localPosition) < .02f &&
                          Vector3.Distance(stoppedPosition, origin.transform.position) < .1f,
                        "hand manipulation does not translate player or camera");
                    Wait(.12, Key.T);
                    break;
                case 9:
                    Check(simulator.manipulatingFPS, "T returns to grounded body movement");
                    provider.enabled = false;
                    stoppedPosition = origin.transform.position;
                    Wait(.7, Key.S);
                    break;
                case 10:
                    Check(Vector3.Distance(stoppedPosition, origin.transform.position) < .1f,
                        "disabled locomotion blocks desktop walking, as required by survival death state");
                    provider.enabled = true;
                    Place(new Vector3(2000, 3, 2000));
                    Wait(2);
                    break;
                case 11:
                    Check(Mathf.Abs(origin.transform.position.y) < .1f, "gravity still works after teleport and provider re-enable");
                    UnityEngine.Object.FindAnyObjectByType<CourseSession>().ResetSession();
                    Wait(1.5);
                    break;
                case 12:
                    var terrain = Terrain.activeTerrain;
                    float ground = terrain.SampleHeight(origin.transform.position) + terrain.transform.position.y;
                    report.Add("reset feet=" + origin.transform.position.y + " terrain=" + ground);
                    Check(Mathf.Abs(origin.transform.position.y - ground) < .2f,
                        "course reset returns grounded player to generated terrain at cabin");
                    headPose = origin.Camera.transform.localPosition;
                    headLook = true;
                    Wait(.8, Key.Q);
                    break;
                case 13:
                    Check(Vector3.Distance(headPose, origin.Camera.transform.localPosition) < .02f,
                        "right-mouse head mode plus Q cannot bypass body collisions");
                    Wait(.8, Key.E);
                    break;
                case 14:
                    Check(Vector3.Distance(headPose, origin.Camera.transform.localPosition) < .02f,
                        "right-mouse head mode plus E cannot fly");
                    headLook = false;
                    Place(new Vector3(2000, .1f, 2000));
                    // Reproduce fast Play Mode restoring a new serialized reader
                    // while the simulator still has its previous nonserialized cache.
                    provider.leftHandMoveInput = new XRInputValueReader<Vector2>
                    { inputSourceMode = XRInputValueReader.InputSourceMode.ManualValue };
                    Wait(.3);
                    break;
                case 15:
                    Check(ReferenceEquals(provider.leftHandMoveInput.bypass, simulator),
                        "restored input reader reconnects to simulator automatically");
                    stoppedPosition = origin.transform.position;
                    Wait(.8, Key.S);
                    break;
                case 16:
                    Check(Vector3.Distance(stoppedPosition, origin.transform.position) > .5f,
                        "real WASD still moves after serialized input reader replacement");
                    Finish();
                    break;
            }
        }
        catch (Exception error) { Finish(error); }
    }
}
