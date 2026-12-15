using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CompassRun.Checkpoints;
using CompassRun.Course;
using CompassRun.Scenario;
using CompassRun.Survival;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public static class ScenarioIntegrationChecks
{
    const string ActiveKey = "ScenarioJournalChecksActive";
    const string ReportPath = "/tmp/compass-scenario-checks.txt";
    static readonly List<string> report = new List<string>();
    static readonly List<ReactionRecord> events = new List<ReactionRecord>();
    static CourseSession course;
    static ScenarioCoordinator scenario;
    static ReactionJournal journal;
    static FogManager fog;
    static StormManager storm;
    static CheckpointObjective[] checkpoints;
    static XRGrabInteractable ring;
    static string root, firstPath, firstContents;
    static int stage;
    static double deadline, waitUntil;
    static int beforeReset;

    [MenuItem("Tools/Compass Run/Run Scenario Journal Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorSceneManager.GetActiveScene().isDirty)
        { Debug.LogWarning("Stop Play and save the scene before scenario checks."); return; }
        EditorSceneManager.OpenScene("Assets/Scenes/SimulareVR.unity");
        SessionState.SetString("ScenarioJournalTestDirectory", Path.Combine(Application.temporaryCachePath, "ScenarioChecks", Guid.NewGuid().ToString("N")));
        SessionState.SetBool(ActiveKey, true);
        Subscribe(); EditorApplication.isPaused = false; EditorApplication.isPlaying = true;
    }
    [InitializeOnLoadMethod] static void Subscribe() { EditorApplication.playModeStateChanged -= State; EditorApplication.playModeStateChanged += State; }
    static void State(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ActiveKey, false))
        { stage = 0; waitUntil = 0; deadline = EditorApplication.timeSinceStartup + 40; report.Clear(); events.Clear(); EditorApplication.update -= Tick; EditorApplication.update += Tick; }
        if (state == PlayModeStateChange.ExitingPlayMode) EditorApplication.update -= Tick;
    }
    static void Check(bool ok, string description) { if (!ok) throw new Exception(description); report.Add("PASS " + description); }
    static void Move(Vector3 position)
    {
        var origin = UnityEngine.Object.FindAnyObjectByType<XROrigin>();
        origin.transform.position += position + Vector3.up * 1.6f - Camera.main.transform.position;
        Physics.SyncTransforms();
    }
    static void Release(XRGrabInteractable item)
    {
        foreach (var selector in item.interactorsSelecting.ToArray())
            if (selector is XRBaseInteractor hand && hand.isPerformingManualInteraction) hand.EndManualInteraction();
            else item.interactionManager.SelectExit(selector, item);
    }
    static void Select(int index)
    {
        Release(ring); ring.transform.position = checkpoints[index].transform.position;
        var socket = checkpoints[index].GetComponent<RingSocketInteractor>();
        socket.interactionManager.SelectEnter((IXRSelectInteractor)socket, (IXRSelectInteractable)ring);
    }
    static int Count(string type, string subject) => events.Count(e => e.EventType == type && e.Subject == subject);
    static void Wait(double seconds, int next) { waitUntil = EditorApplication.timeSinceStartup + seconds; stage = next; }
    static void Finish()
    {
        report.Add("OUTPUT " + root); File.WriteAllLines(ReportPath, report);
        Debug.Log("SCENARIO JOURNAL CHECKS PASSED: " + root);
        SessionState.SetBool(ActiveKey, false); EditorApplication.update -= Tick; EditorApplication.isPlaying = false;
    }
    static void Tick()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused || Time.timeSinceLevelLoad < 4 || EditorApplication.timeSinceStartup < waitUntil) return;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Scenario checks timed out at stage " + stage);
            if (stage == 0)
            {
                course = UnityEngine.Object.FindAnyObjectByType<CourseSession>(); scenario = UnityEngine.Object.FindAnyObjectByType<ScenarioCoordinator>();
                journal = UnityEngine.Object.FindAnyObjectByType<ReactionJournal>(); fog = UnityEngine.Object.FindAnyObjectByType<FogManager>(); storm = UnityEngine.Object.FindAnyObjectByType<StormManager>();
                Check(course && course.IsReady && scenario && journal && fog && storm, "real scene has scenario, journal, weather and three playable checkpoints");
                root = SessionState.GetString("ScenarioJournalTestDirectory", ""); Directory.CreateDirectory(root); journal.OutputDirectoryOverride = root;
                journal.Recorded += record => events.Add(record);
                fog.intarzierePornireSecunde = .1f; scenario.minimumFogLeadSeconds = .8f;
                Check(course.State == CourseState.Preparing && scenario.Phase == ScenarioPhase.Preparing && !journal.IsRecording && Directory.GetFiles(root).Length == 0, "preparation creates no attempt file");
                Check(fog.ScenarioControlled && storm.ScenarioControlled, "coordinator owns weather triggers without duplicate legacy activation");
                checkpoints = UnityEngine.Object.FindObjectsByType<CheckpointObjective>().OrderBy(c => c.CheckpointId).ToArray();
                ring = UnityEngine.Object.FindAnyObjectByType<CheckpointRing>().GetComponent<XRGrabInteractable>();
                Move(course.StartPosition); Check(course.TryStartSession(), "start creates scenario attempt");
                Check(journal.IsRecording && File.Exists(journal.CurrentPath) && scenario.Phase == ScenarioPhase.ToCP1, "attempt begins in ToCP1 and writes CSV immediately");
                Check(Count("attempt_started", scenario.scenarioId) == 1, "exactly one start event");
                Move(scenario.PositionOnLeg(.6f)); Wait(.2, 10); return;
            }
            if (stage == 10)
            {
                Check(!storm.IsStormActive && !scenario.StormTriggerReached, "crossing trigger before CP1 validation does not start storm");
                Move(course.StartPosition);
                Check(!checkpoints[1].CanValidate(), "wrong checkpoint rejected"); checkpoints[1].CanValidate();
                Check(Count("validation_rejected", "CP2") == 1, "physics polling does not duplicate wrong-checkpoint events");
                Select(0); Check(scenario.Phase == ScenarioPhase.LeavingCP1 && Count("checkpoint_validated", "CP1") == 1, "real socket validation advances and logs CP1");
                Move(scenario.PositionOnLeg(.6f));
                Wait(.25, 1); return;
            }
            if (stage == 1)
            {
                if (!fog.IsFogActive) return;
                Check(Count("hazard_started", "fog") == 1 && !storm.IsStormActive, "fog onset is logged once before storm");
                Check(scenario.Phase == ScenarioPhase.ReducedVisibility, "scenario enters reduced visibility phase");
                Check(scenario.StormTriggerReached && Mathf.Abs(scenario.SegmentProgress - .6f) < .03f, "crossing real trail threshold arms storm");
                var inventory = UnityEngine.Object.FindAnyObjectByType<VRInventory>();
                var whistle = UnityEngine.Object.FindObjectsByType<XRGrabInteractable>().First(g => g.name == "Fluier");
                inventory.rightHandInteractor.StartManualInteraction((IXRSelectInteractable)whistle);
                ((IXRActivateInteractable)whistle).OnActivated(new ActivateEventArgs { interactableObject = whistle });
                Check(Count("first_response", "fog") == 1 && Count("item_activated", "Fluier") == 1, "grab and activation produce one first response per hazard");
                var water = UnityEngine.Object.FindAnyObjectByType<WaterBottle>();
                // Isolate trigger activation from automatic mouth sipping/cooldown during repositioning.
                var waterConfig = new SerializedObject(water); waterConfig.FindProperty("mouthDrinkDistance").floatValue = 0; waterConfig.ApplyModifiedPropertiesWithoutUndo();
                inventory.leftHandInteractor.StartManualInteraction((IXRSelectInteractable)water.GetComponent<XRGrabInteractable>());
                scenario.ReportDecision("choose,left", "trail,\"left\"", "linie 1\nlinie 2 — hartă");
                Move(scenario.PositionOnLeg(.2f));
                Wait(.9, 2); return;
            }
            if (stage == 2)
            {
                if (!storm.IsStormActive) return;
                Check(scenario.Phase == ScenarioPhase.StormToShelter && Count("hazard_started", "storm") == 1, "progress triggers one storm and shelter objective");
                Check(scenario.SegmentProgress < storm.procentTraseuPornire && scenario.StormTriggerReached, "backtracking during fog delay does not cancel storm activation");
                Check(Count("hazard_scheduled", "storm") == 1, "storm threshold is scheduled only once");
                var fogStart = events.Single(e => e.EventType == "hazard_started" && e.Subject == "fog");
                var stormStart = events.Single(e => e.EventType == "hazard_started" && e.Subject == "storm");
                Check(stormStart.ElapsedSeconds - fogStart.ElapsedSeconds >= scenario.minimumFogLeadSeconds - .05, "fog lead time is preserved before storm");
                Check(Count("first_response", "storm") == 0, "continuing movement or teleport is not manufactured into a reaction");
                var survival = UnityEngine.Object.FindAnyObjectByType<SurvivalManager>(); survival.SetThirst(1);
                var water = UnityEngine.Object.FindAnyObjectByType<WaterBottle>();
                ((IXRActivateInteractable)water.GetComponent<XRGrabInteractable>()).OnActivated(new ActivateEventArgs { interactableObject = water.GetComponent<XRGrabInteractable>() });
                Check(Count("water_drunk", water.name) == 1 && events.Last(e => e.EventType == "water_drunk").Value > 199, "successful water event records real consumed milliliters");
                Check(Count("first_response", "storm") == 1, "water use is linked as the first storm response");
                foreach (var hazard in new[] { fogStart, stormStart })
                {
                    var response = events.Single(e => e.EventType == "first_response" && e.CauseEventId == hazard.EventId);
                    Check(response.ReactionSeconds >= 0 && Math.Abs(response.ReactionSeconds.Value - (response.ElapsedSeconds - hazard.ElapsedSeconds)) < .001, "reaction latency uses hazard onset: " + hazard.Subject);
                }
                scenario.ReportHazard("obstacle:test", "future integration"); scenario.ReportHazard("obstacle:test", "duplicate"); scenario.ResolveHazard("obstacle:test", "resolved_without_action");
                Check(Count("hazard_started", "obstacle:test") == 1 && Count("reaction_unobserved", "obstacle:test") == 1, "external hazard API deduplicates onset and records no observed response");
                Check(events.Single(e => e.EventType == "reaction_unobserved" && e.Subject == "obstacle:test").ReactionSeconds == null, "unobserved response has blank latency rather than zero");
                scenario.ReportHazard("look:test"); UnityEngine.Object.FindAnyObjectByType<XROrigin>().transform.rotation *= Quaternion.Euler(0, 60, 0);
                Wait(.4, 3); return;
            }
            if (stage == 3)
            {
                Check(Count("look_turned", "head") >= 1 && Count("first_response", "look:test") == 1, "head turn is logged as an observable response");
                scenario.ResolveHazard("look:test", "observed");
                Move(checkpoints[1].transform.position); Select(1);
                Check(!fog.IsFogActive && !storm.IsStormActive && scenario.Phase == ScenarioPhase.ToCP3, "CP2 shelter resolves weather and advances toward CP3");
                Check(Count("shelter_reached", "CP2") == 1 && Count("hazard_ended", "fog") == 1 && Count("hazard_ended", "storm") == 1, "shelter position and both weather endings are logged once");
                Select(2); Check(scenario.Phase == ScenarioPhase.ToFinish, "CP3 enables final scenario leg");
                Move(course.FinishPosition); Check(course.TryFinish(), "actual finish ends scenario");
                Check(!journal.IsRecording && scenario.Phase == ScenarioPhase.Completed && Count("attempt_ended", "completed") == 1, "finish closes one completed attempt");
                Release(UnityEngine.Object.FindObjectsByType<XRGrabInteractable>().First(g => g.name == "Fluier")); Release(UnityEngine.Object.FindAnyObjectByType<WaterBottle>().GetComponent<XRGrabInteractable>());
                firstPath = journal.LastCompletedPath; firstContents = File.ReadAllText(firstPath);
                var rows = ReadCsv(firstContents);
                Check(rows[0].SequenceEqual(ReactionJournal.Header.Split(',')) && rows.All(row => row.Length == 21), "CSV has a stable 21-column schema including quoted newlines");
                Check(rows.Skip(1).All(row => row[1] == journal.AttemptId) && rows.Skip(1).Select(row => row[3]).Distinct().Count() == rows.Count - 1, "CSV has one attempt ID and unique event IDs");
                Check(rows.Skip(1).All(row => double.TryParse(row[5], NumberStyles.Float, CultureInfo.InvariantCulture, out _)), "CSV elapsed numbers use invariant culture");
                Check(rows.Any(row => row[7] == "trail,\"left\"" && row[20] == "choose,left:linie 1\nlinie 2 — hartă"), "CSV preserves commas, quotes, Unicode and line breaks");
                Check(rows.Any(row => row[6] == "position_sample") && rows.Any(row => row[6] == "checkpoint_validated" && row[7] == "CP3"), "CSV includes player samples and course progress");
                using (File.Open(firstPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                Check(true, "completed CSV is flushed and its handle is closed");
                beforeReset = events.Count; course.ResetSession();
                Check(!scenario.StormTriggerReached && scenario.SegmentProgress == 0, "restart clears storm trigger latch");
                Check(events.Count == beforeReset && !journal.IsRecording && scenario.Phase == ScenarioPhase.Preparing, "reset after completion writes no synthetic player actions");
                Wait(.3, 4); return;
            }
            if (stage == 4)
            {
                Check(course.TryStartSession() && journal.CurrentPath != firstPath, "next attempt creates a new CSV");
                Check(File.ReadAllText(firstPath) == firstContents, "new attempt leaves previous export unchanged");
                var inventory = UnityEngine.Object.FindAnyObjectByType<VRInventory>();
                inventory.rightHandInteractor.StartManualInteraction((IXRSelectInteractable)UnityEngine.Object.FindObjectsByType<XRGrabInteractable>().First(g => g.name == "Fluier"));
                scenario.ReportHazard("reset:test"); course.ResetSession();
                var rows = ReadCsv(File.ReadAllText(journal.LastCompletedPath));
                Check(rows.Last()[6] == "attempt_ended" && rows.Last()[7] == "reset" && rows.Any(row => row[6] == "reaction_unobserved" && row[7] == "reset:test" && row[10] == ""), "mid-attempt restart closes pending reaction without inventing latency");
                Check(rows.Count(row => row[6] == "attempt_ended") == 1 && !rows.Any(row => row[6] == "item_released"), "reset mechanics do not pollute player-action journal");
                Check(course.TryStartSession(), "third attempt starts after reset"); scenario.ReportHazard("failure:test");
                UnityEngine.Object.FindAnyObjectByType<SurvivalManager>().SetHealth(0);
                Check(scenario.Phase == ScenarioPhase.Failed && !journal.IsRecording && ReadCsv(File.ReadAllText(journal.LastCompletedPath)).Last()[7] == "failed", "death closes failed attempt and scenario");
                course.ResetSession(); string blocked = Path.Combine(root, "blocked-file"); File.WriteAllText(blocked, "fixture"); journal.OutputDirectoryOverride = blocked;
                Check(course.TryStartSession() && course.State == CourseState.Running && journal.LastError != null && journal.CurrentPath == null, "storage failure is visible and does not break course start");
                scenario.ReportDecision("continue", "CP1"); course.ResetSession(); journal.OutputDirectoryOverride = root;
                Check(course.TryStartSession() && journal.LastError == null, "next valid attempt recovers export after I/O failure");
                scenario.enabled = false;
                Check(!journal.IsRecording && !fog.ScenarioControlled && !storm.ScenarioControlled, "disabling scenario closes log and restores legacy weather ownership");
                scenario.enabled = true; course.ResetSession();
                Check(scenario.Phase == ScenarioPhase.Preparing && fog.ScenarioControlled && storm.ScenarioControlled, "reenabled scenario is ready for another clean attempt");
                Finish();
            }
        }
        catch (Exception ex)
        {
            journal?.EndAttempt("test_failed"); report.Add("FAIL " + ex); report.Add("OUTPUT " + root); File.WriteAllLines(ReportPath, report);
            Debug.LogException(ex); SessionState.SetBool(ActiveKey, false); EditorApplication.update -= Tick; EditorApplication.isPlaying = false;
        }
    }
    static List<string[]> ReadCsv(string text)
    {
        var rows = new List<string[]>(); var fields = new List<string>(); var cell = new StringBuilder(); bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch == '"') { if (quoted && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else quoted = !quoted; }
            else if (!quoted && (ch == ',' || ch == '\n')) { fields.Add(cell.ToString()); cell.Clear(); if (ch == '\n') { rows.Add(fields.ToArray()); fields.Clear(); } }
            else if (ch != '\r' || quoted) cell.Append(ch);
        }
        if (quoted) throw new Exception("Unclosed CSV quote");
        if (cell.Length > 0 || fields.Count > 0) { fields.Add(cell.ToString()); rows.Add(fields.ToArray()); }
        return rows;
    }
}
