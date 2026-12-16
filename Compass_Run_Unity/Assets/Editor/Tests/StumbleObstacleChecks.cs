using System;
using System.Collections.Generic;
using System.IO;
using CompassRun.Course;
using CompassRun.Obstacles;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

public static class StumbleObstacleChecks
{
    private static readonly List<string> Report = new List<string>();
    private static int stage;
    private static double waitUntil;
    private static CourseSession session;
    private static TrailGenerator generator;
    private static StumbleLogObstacle log;
    private static PlayerStumbleController stumble;
    private static ContinuousMoveProvider moveProvider;
    private static float baseMoveSpeed;
    private static Vector3 savedCamLocalPos;
    private static Quaternion savedCamLocalRot;
    private static Vector3 walkStart;
    private static Vector3 walkEnd;
    private static int walkStep;
    private static int walkStepsTotal;
    private static int nextStageAfterWalk;
    private static bool walkStopOnStumble;
    private static int walkInitialStumbleCount;
    private static float peakHandPosOffset;
    private static float peakHandAngleOffset;

    private static string ReportPath => Path.Combine(Path.GetTempPath(), "compass-stumble-checks.txt");

    [MenuItem("Tools/Compass Run/Run Stumble Obstacle Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorSceneManager.GetActiveScene().isDirty)
        {
            Debug.LogWarning("[StumbleObstacleChecks] Oprește Play Mode și salvează scena înainte de rularea testelor.");
            return;
        }

        EditorSceneManager.OpenScene("Assets/Scenes/SimulareVR.unity");
        Report.Clear();
        stage = 0;
        waitUntil = 0;
        SessionState.SetBool("StumbleChecksActive", true);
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
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("StumbleChecksActive", false))
        {
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            stage = 0;
        }

        if (state == PlayModeStateChange.ExitingPlayMode)
        {
            EditorApplication.update -= Tick;
        }
    }

    private static void Check(bool condition, string description)
    {
        if (!condition)
            throw new Exception(description);
        Report.Add("PASS " + description);
    }

    private static void MovePlayerToGroundPoint(Vector3 groundPoint)
    {
        Camera cam = Camera.main;
        XROrigin origin = UnityEngine.Object.FindAnyObjectByType<XROrigin>();
        if (cam == null || origin == null) return;

        float groundY = groundPoint.y;
        if (generator != null && generator.terrain != null)
            groundY = generator.terrain.SampleHeight(groundPoint) + generator.terrain.transform.position.y;

        Vector3 targetHead = new Vector3(groundPoint.x, groundY + origin.CameraYOffset, groundPoint.z);
        Vector3 delta = targetHead - cam.transform.position;
        origin.transform.position += delta;
        Physics.SyncTransforms();
    }

    private static void BeginWalk(Vector3 from, Vector3 to, int steps, int afterStage, bool stopOnStumble = false)
    {
        walkStart = from;
        walkEnd = to;
        walkStep = 0;
        walkStepsTotal = Mathf.Max(2, steps);
        nextStageAfterWalk = afterStage;
        walkStopOnStumble = stopOnStumble;
        walkInitialStumbleCount = stumble != null ? stumble.StumbleCount : 0;
        MovePlayerToGroundPoint(from);
        stage = 100;
    }

    private static void SampleHandPeaks()
    {
        if (stumble == null) return;
        if (stumble.LeftHandPivot != null)
        {
            peakHandPosOffset = Mathf.Max(peakHandPosOffset, stumble.LeftHandPivot.localPosition.magnitude);
            peakHandAngleOffset = Mathf.Max(peakHandAngleOffset, Quaternion.Angle(Quaternion.identity, stumble.LeftHandPivot.localRotation));
        }
        if (stumble.RightHandPivot != null)
        {
            peakHandPosOffset = Mathf.Max(peakHandPosOffset, stumble.RightHandPivot.localPosition.magnitude);
            peakHandAngleOffset = Mathf.Max(peakHandAngleOffset, Quaternion.Angle(Quaternion.identity, stumble.RightHandPivot.localRotation));
        }
    }

    private static void Tick()
    {
        if (EditorApplication.isPaused || !EditorApplication.isPlaying || Time.timeSinceLevelLoad < 3.5f || EditorApplication.timeSinceStartup < waitUntil)
            return;

        try
        {
            if (stage == 100)
            {
                if (walkStopOnStumble && stumble != null && stumble.StumbleCount > walkInitialStumbleCount)
                {
                    SampleHandPeaks();
                    stage = nextStageAfterWalk;
                    return;
                }

                walkStep++;
                float t = Mathf.Clamp01(walkStep / (float)walkStepsTotal);
                MovePlayerToGroundPoint(Vector3.Lerp(walkStart, walkEnd, t));
                if (walkStep >= walkStepsTotal)
                    stage = nextStageAfterWalk;
                return;
            }

            if (stage == 0)
            {
                session = UnityEngine.Object.FindAnyObjectByType<CourseSession>();
                generator = UnityEngine.Object.FindAnyObjectByType<TrailGenerator>();
                stumble = UnityEngine.Object.FindAnyObjectByType<PlayerStumbleController>();
                moveProvider = UnityEngine.Object.FindAnyObjectByType<ContinuousMoveProvider>();
                log = generator != null ? generator.ActiveStumbleLog : UnityEngine.Object.FindAnyObjectByType<StumbleLogObstacle>();

                Check(session != null && session.IsReady, "course session is ready");
                Check(log != null, "stumble log obstacle spawned on trail");
                Check(stumble != null, "player stumble controller is active");
                Check(log.GetComponentInChildren<MeshRenderer>() != null, "stumble log has visible mesh");
                Check(log.GetComponentInChildren<Camera>(true) == null && log.GetComponentInChildren<Light>(true) == null, "stumble log stripped imported camera and light");

                var box = log.GetComponent<BoxCollider>();
                Check(box != null && box.isTrigger, "stumble log uses non-blocking trigger collider");

                float distFromStart = Vector2.Distance(
                    new Vector2(log.transform.position.x, log.transform.position.z),
                    new Vector2(session.StartPosition.x, session.StartPosition.z));
                Check(distFromStart >= generator.startClearingRadius, "stumble log sits on trail outside cabin clearing");

                Check(session.TryStartSession(), "course started for stumble test");
                baseMoveSpeed = moveProvider != null ? moveProvider.moveSpeed : 2.5f;

                // 1. Ocolire laterală prin culoarul liber
                Vector3 bypassCenter = log.BypassWorldPosition;
                BeginWalk(bypassCenter - log.transform.forward * 1.6f, bypassCenter + log.transform.forward * 1.6f, 10, afterStage: 1);
                return;
            }

            if (stage == 1)
            {
                Check(stumble.StumbleCount == 0 && !stumble.IsStumbling, "bypassing around log does not trigger stumble");
                Check(Mathf.Approximately(stumble.CurrentSpeedMultiplier, 1f), "speed stays normal when bypassing log");
                Check(Mathf.Approximately((float)session.PenaltySeconds, 0f), "no time penalty when bypassing log");

                // 2. Traversare directă peste buștean
                XROrigin origin = UnityEngine.Object.FindAnyObjectByType<XROrigin>();
                Camera cam = Camera.main;
                savedCamLocalPos = origin != null && origin.CameraFloorOffsetObject != null
                    ? origin.CameraFloorOffsetObject.transform.localPosition
                    : cam.transform.localPosition;
                savedCamLocalRot = origin != null ? origin.transform.rotation : Quaternion.identity;
                peakHandPosOffset = 0f;
                peakHandAngleOffset = 0f;

                Vector3 center = log.transform.position;
                BeginWalk(center - log.transform.forward * 1.4f, center + log.transform.forward * 1.0f, 10, afterStage: 2, stopOnStumble: true);
                return;
            }

            if (stage == 2)
            {
                SampleHandPeaks();
                Check(stumble.IsStumbling && stumble.StumbleCount == 1 && log.TriggersThisAttempt == 1, "crossing log triggers stumble once");
                Check(session.StumbleCount == 1, "physical log crossing records exactly one scored stumble");
                Check(stumble.LeftHandPivot != null && stumble.RightHandPivot != null, "VR hand visual pivots are attached");
                Check(stumble.IsHandAnimating || peakHandPosOffset > 0.01f, "stumble starts short hand animation");
                Check(stumble.StumbleAudioSource != null && stumble.LastPlayedClip != null, "stumble plays fall and wood impact sound");
                Check(stumble.CurrentSpeedMultiplier < 0.6f, "stumble slows player movement temporarily");
                if (moveProvider != null)
                    Check(moveProvider.moveSpeed < baseMoveSpeed * 0.6f, "VR move provider speed drops during stumble");

                Check(stumble.CameraDipPivot != null && (stumble.IsCameraDipping || stumble.CurrentCameraDipDepth > 0.02f),
                    "camera dips sharply via CameraStumbleOffset on stumble");
                Check(Quaternion.Angle(Quaternion.identity, stumble.CameraDipPivot.localRotation) < 0.01f,
                    "CameraStumbleOffset keeps zero rotation so HMD offset never swings underground");
                Check(stumble.StumbleVignetteVolume != null && (stumble.IsVignetteActive || stumble.CurrentVignetteWeight > 0.05f),
                    "URP Vignette edge darkening activates on stumble");
                Check(Mathf.Approximately((float)session.PenaltySeconds, stumble.TimePenaltySeconds) && session.PenaltySeconds >= 14.9,
                    $"course receives +{stumble.TimePenaltySeconds:F0}s time penalty (actual={session.PenaltySeconds:F1}s)");

                XROrigin origin = UnityEngine.Object.FindAnyObjectByType<XROrigin>();
                Camera cam = Camera.main;
                bool originRotStable = origin == null || Quaternion.Angle(origin.transform.rotation, savedCamLocalRot) < 0.01f;
                Check(originRotStable, "XR Origin yaw/world orientation stays clean during camera dip");
                if (generator != null && generator.terrain != null && cam != null && origin != null)
                {
                    float groundY = generator.terrain.SampleHeight(cam.transform.position) + generator.terrain.transform.position.y;
                    Check(cam.transform.position.y >= groundY + 0.45f && origin.transform.position.y >= groundY - 0.2f,
                        $"player stays safely above terrain during stumble (camY={cam.transform.position.y:F2}, groundY={groundY:F2})");
                }

                stage = 3;
                return;
            }

            if (stage == 3)
            {
                SampleHandPeaks();
                if (stumble.IsHandAnimating && peakHandPosOffset < 0.03f && peakHandAngleOffset < 5f)
                    return;

                Check(peakHandPosOffset > 0.02f && peakHandAngleOffset > 3f,
                    $"hand visual pivots visibly animate during stumble (pos={peakHandPosOffset:F3}m, rot={peakHandAngleOffset:F1}deg)");

                // 3. Test anti-retrigger: traversare repetată imediat pe aceeași încercare
                Vector3 center = log.transform.position;
                BeginWalk(center + log.transform.forward * 0.9f, center - log.transform.forward * 0.9f, 8, afterStage: 4);
                return;
            }

            if (stage == 4)
            {
                Check(stumble.StumbleCount == 1 && log.TriggersThisAttempt == 1, "anti-retrigger blocks immediate repeated stumble");
                Check(Mathf.Approximately((float)session.PenaltySeconds, stumble.TimePenaltySeconds), "anti-retrigger prevents duplicate +15s penalty");

                // Ieșim complet din zona bușteanului și așteptăm recuperarea + cooldown-ul
                MovePlayerToGroundPoint(log.transform.position - log.transform.forward * 1.8f);
                waitUntil = EditorApplication.timeSinceStartup + Mathf.Max(stumble.SlowdownDuration + stumble.RecoveryDuration + 0.4f, log.CooldownRemaining + 0.4f);
                stage = 5;
                return;
            }

            if (stage == 5)
            {
                Check(!stumble.IsStumbling && !stumble.IsHandAnimating && !stumble.IsCameraDipping && !stumble.IsVignetteActive,
                    "stumble, camera dip, vignette and hand animation finish cleanly");
                Check(Mathf.Approximately(stumble.CurrentSpeedMultiplier, 1f), "speed multiplier returns to 100%");
                if (moveProvider != null)
                    Check(Mathf.Abs(moveProvider.moveSpeed - baseMoveSpeed) < 0.05f, "VR move provider restores full base speed");
                if (stumble.CameraDipPivot != null)
                    Check(stumble.CameraDipPivot.localPosition.magnitude < 0.001f && Quaternion.Angle(Quaternion.identity, stumble.CameraDipPivot.localRotation) < 0.1f,
                        "camera dip pivot returns cleanly to rest height");
                if (stumble.StumbleVignetteVolume != null)
                    Check(!stumble.StumbleVignetteVolume.enabled && stumble.StumbleVignetteVolume.weight < 0.001f,
                        "stumble vignette fades out completely");
                if (stumble.LeftHandPivot != null)
                    Check(stumble.LeftHandPivot.localPosition.magnitude < 0.001f && Quaternion.Angle(Quaternion.identity, stumble.LeftHandPivot.localRotation) < 0.1f, "left hand pivot returns to exact rest pose");
                if (stumble.RightHandPivot != null)
                    Check(stumble.RightHandPivot.localPosition.magnitude < 0.001f && Quaternion.Angle(Quaternion.identity, stumble.RightHandPivot.localRotation) < 0.1f, "right hand pivot returns to exact rest pose");
                if (generator != null && generator.terrain != null && Camera.main != null)
                {
                    XROrigin origin = UnityEngine.Object.FindAnyObjectByType<XROrigin>();
                    float groundY = generator.terrain.SampleHeight(Camera.main.transform.position) + generator.terrain.transform.position.y;
                    Check(Camera.main.transform.position.y >= groundY + 0.8f && (origin == null || origin.transform.position.y >= groundY - 0.2f),
                        "player stays positioned on the terrain map after stumble animation finishes");
                }

                // 3b. Retraversare intenționată după ieșire + cooldown -> se lovește din nou
                Check(log.CanTriggerNow, "obstacle is ready again after exiting zone and cooldown");
                Vector3 center = log.transform.position;
                BeginWalk(center - log.transform.forward * 1.6f, center + log.transform.forward * 1.0f, 10, afterStage: 51, stopOnStumble: true);
                return;
            }

            if (stage == 51)
            {
                Check(stumble.IsStumbling && log.TriggersThisAttempt == 2 && session.PenaltySeconds >= stumble.TimePenaltySeconds * 1.99f,
                    "re-crossing log after exit and cooldown triggers stumble and penalty again");

                // 4. Resetare completă la reluare + re-armare obstacol
                session.ResetSession();
                Check(Mathf.Approximately((float)session.PenaltySeconds, 0f), "course reset clears accumulated penalties");
                Check(log.TriggersThisAttempt == 0 && log.CanTriggerNow, "course reset rearms stumble obstacle");
                Check(session.TryStartSession(), "second attempt starts cleanly after reset");

                Vector3 center = log.transform.position;
                BeginWalk(center - log.transform.forward * 1.4f, center + log.transform.forward * 1.0f, 10, afterStage: 6, stopOnStumble: true);
                return;
            }

            if (stage == 6)
            {
                Check(stumble.IsStumbling && log.TriggersThisAttempt == 1 && session.PenaltySeconds >= 14.9,
                    "stumble and +15s penalty trigger again on second attempt after reset");

                // 5. Resetare chiar în mijlocul unei împiedicări active
                session.ResetSession();
                Check(!stumble.IsStumbling && !stumble.IsHandAnimating && !stumble.IsCameraDipping && !stumble.IsVignetteActive,
                    "mid-stumble reset stops slowdown, camera dip, vignette and hand animation immediately");
                Check(Mathf.Approximately((float)session.PenaltySeconds, 0f), "mid-stumble reset clears +15s penalty immediately");
                Check(Mathf.Approximately(stumble.CurrentSpeedMultiplier, 1f), "mid-stumble reset restores speed multiplier immediately");
                if (moveProvider != null)
                    Check(Mathf.Abs(moveProvider.moveSpeed - baseMoveSpeed) < 0.05f, "mid-stumble reset restores VR move speed immediately");
                if (stumble.CameraDipPivot != null)
                    Check(stumble.CameraDipPivot.localPosition.magnitude < 0.001f, "mid-stumble reset restores camera height immediately");
                if (stumble.StumbleVignetteVolume != null)
                    Check(!stumble.StumbleVignetteVolume.enabled && stumble.StumbleVignetteVolume.weight < 0.001f, "mid-stumble reset clears vignette immediately");
                Check(stumble.StumbleAudioSource == null || !stumble.StumbleAudioSource.isPlaying, "mid-stumble reset stops audio immediately");
                Check(log.TriggersThisAttempt == 0 && log.CanTriggerNow, "mid-stumble reset rearms obstacle");
                Check(session.StumbleCount == 0 && session.PenaltySeconds == 0, "reset clears scored log incidents and time penalties together");

                File.WriteAllLines(ReportPath, Report);
                Debug.Log("STUMBLE OBSTACLE CHECKS PASSED (" + Report.Count + " checks) -> " + ReportPath);
                SessionState.SetBool("StumbleChecksActive", false);
                EditorApplication.update -= Tick;
                EditorApplication.isPlaying = false;
            }
        }
        catch (Exception ex)
        {
            Report.Add("FAIL " + ex);
            File.WriteAllLines(ReportPath, Report);
            Debug.LogException(ex);
            SessionState.SetBool("StumbleChecksActive", false);
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
    }
}
