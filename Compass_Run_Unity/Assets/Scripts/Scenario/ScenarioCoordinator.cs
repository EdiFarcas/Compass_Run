using System;
using CompassRun.Checkpoints;
using CompassRun.Course;
using UnityEngine;

namespace CompassRun.Scenario
{
    public enum ScenarioPhase { Preparing, ToCP1, LeavingCP1, ReducedVisibility, StormToShelter, ShelterReached, ToCP3, ToFinish, Completed, Failed }

    /// <summary>Coordinates the existing course/weather. Optional obstacle systems can report hazards and decisions through the public API.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(CourseSession), typeof(ReactionJournal))]
    public sealed class ScenarioCoordinator : MonoBehaviour
    {
        public string scenarioId = "visibility-storm-v1";
        [TextArea] public string briefing = "Folosește harta și busola. După CP1, vremea se poate schimba.\nValidează CP1 → CP2 → CP3 și ajungi la sosire.";
        [Min(0)] public float minimumFogLeadSeconds = 3f;
        public ScenarioPhase Phase { get; private set; }
        public event Action<ScenarioPhase> PhaseChanged;
        public ReactionJournal Journal { get; private set; }
        CourseSession course;
        TrailGenerator generator;
        FogManager fog;
        StormManager storm;
        bool fogRequested, stormRequested, shelterReached;
        Transform firstCheckpoint, secondCheckpoint;
        double fogStartedAt;

        void Awake()
        {
            course = GetComponent<CourseSession>();
            Journal = GetComponent<ReactionJournal>();
            generator = FindAnyObjectByType<TrailGenerator>();
            fog = FindAnyObjectByType<FogManager>();
            storm = FindAnyObjectByType<StormManager>();
        }
        void OnEnable()
        {
            course.OnStarted += Started;
            course.OnCheckpointValidated += CheckpointValidated;
            course.OnValidationRejected += ValidationRejected;
            course.OnFinished += Finished;
            course.OnFailed += Failed;
            course.OnResetting += Resetting;
            course.OnReset += Reset;
            if (fog)
            {
                fog.ScenarioControlled = true;
                fog.FogStarted += FogStarted;
                fog.FogEnded += FogEnded;
            }
            if (storm)
            {
                storm.ScenarioControlled = true;
                storm.StormStarted += StormStarted;
                storm.StormEnded += StormEnded;
                storm.ExposureWarning += ExposureWarning;
            }
        }
        void OnDisable()
        {
            Journal.EndAttempt("scenario_disabled");
            course.OnStarted -= Started;
            course.OnCheckpointValidated -= CheckpointValidated;
            course.OnValidationRejected -= ValidationRejected;
            course.OnFinished -= Finished;
            course.OnFailed -= Failed;
            course.OnResetting -= Resetting;
            course.OnReset -= Reset;
            if (fog) { fog.ScenarioControlled = false; fog.FogStarted -= FogStarted; fog.FogEnded -= FogEnded; }
            if (storm) { storm.ScenarioControlled = false; storm.StormStarted -= StormStarted; storm.StormEnded -= StormEnded; storm.ExposureWarning -= ExposureWarning; }
        }
        void Started()
        {
            fogRequested = stormRequested = shelterReached = false;
            ResolveCheckpoints();
            Journal.Phase = ScenarioPhase.ToCP1.ToString();
            Journal.BeginAttempt(scenarioId, generator ? generator.seed : 0);
            SetPhase(ScenarioPhase.ToCP1);
        }
        void SetPhase(ScenarioPhase phase)
        {
            if (Phase == phase) return;
            Phase = phase;
            Journal.Phase = phase.ToString();
            Journal.Record("scenario_phase", phase.ToString());
            PhaseChanged?.Invoke(phase);
        }
        void CheckpointValidated(string id, double seconds)
        {
            Journal.RecordPlayerAction("checkpoint_validated", id, (float)seconds);
            switch (id)
            {
                case "CP1": SetPhase(ScenarioPhase.LeavingCP1); break;
                case "CP2":
                    ReachShelter(true);
                    SetPhase(ScenarioPhase.ToCP3);
                    break;
                case "CP3": SetPhase(ScenarioPhase.ToFinish); break;
            }
        }
        void ValidationRejected(string id, string reason) => Journal.RecordPlayerAction("validation_rejected", id, details: reason);
        void Update()
        {
            if (course.State != CourseState.Running || course.CompletedCount != 1 || shelterReached || !generator || !Camera.main) return;
            if (!firstCheckpoint || !secondCheckpoint) ResolveCheckpoints();
            if (!firstCheckpoint || !secondCheckpoint) return;
            Vector3 position = Camera.main.transform.position;
            if (Horizontal(position - secondCheckpoint.position).magnitude <= (storm ? storm.distantaAdapostCP2 : 6f))
            { ReachShelter(); return; }
            float fromFirst = Horizontal(position - firstCheckpoint.position).magnitude;
            if (!fogRequested && fog && fromFirst >= fog.distantaPlecareCP1)
            {
                fogRequested = true;
                Journal.Record("hazard_scheduled", "fog", "delay_s=" + fog.intarzierePornireSecunde.ToString(System.Globalization.CultureInfo.InvariantCulture));
                fog.PornesteCeataCuIntarziere();
            }
            Vector3 segment = Horizontal(secondCheckpoint.position - firstCheckpoint.position);
            float progress = segment.sqrMagnitude > 1f ? Vector3.Dot(Horizontal(position - firstCheckpoint.position), segment) / segment.sqrMagnitude : 0;
            // Fog becomes visible before storm onset, even if progress jumps across both thresholds in one frame.
            if (!stormRequested && storm && (!fog || (fog.IsFogActive && Time.timeAsDouble - fogStartedAt >= minimumFogLeadSeconds)) && progress >= storm.procentTraseuPornire)
            { stormRequested = true; storm.PornesteFurtuna(); }
        }
        void ResolveCheckpoints()
        {
            firstCheckpoint = secondCheckpoint = null;
            if (!generator) return;
            foreach (var cp in generator.GetComponentsInChildren<CheckpointObjective>())
            {
                if (cp.CheckpointId == "CP1") firstCheckpoint = cp.transform;
                if (cp.CheckpointId == "CP2") secondCheckpoint = cp.transform;
            }
        }
        static Vector3 Horizontal(Vector3 value) { value.y = 0; return value; }
        void FogStarted()
        {
            if (course.State != CourseState.Running) return;
            fogStartedAt = Time.timeAsDouble;
            SetPhase(ScenarioPhase.ReducedVisibility);
            Journal.BeginHazard("fog", "reduced_visibility");
            course.NotifyHazard("Vizibilitatea scade. Orientează-te cu harta și busola; continuă spre CP2.");
        }
        void FogEnded() => Journal.EndHazard("fog", "shelter_or_weather_stop");
        void StormStarted()
        {
            if (course.State != CourseState.Running) return;
            stormRequested = true;
            SetPhase(ScenarioPhase.StormToShelter);
            Journal.BeginHazard("storm", "rain_and_lightning");
        }
        void StormEnded() => Journal.EndHazard("storm", "shelter_or_weather_stop");
        void ExposureWarning()
        {
            if (course.State != CourseState.Running) return;
            Journal.Record("hazard_warning", "lightning_exposure");
        }
        void ReachShelter(bool validated = false)
        {
            if (shelterReached) return;
            shelterReached = true;
            bool nearby = Camera.main && secondCheckpoint && Horizontal(Camera.main.transform.position - secondCheckpoint.position).magnitude <= (storm ? storm.distantaAdapostCP2 : 6f);
            if (nearby) Journal.RecordPlayerAction("shelter_reached", "CP2");
            else Journal.Record("shelter_not_observed", "CP2", validated ? "checkpoint_validated_outside_shelter" : "player_position_unavailable");
            if (fog) { if (!fog.IsFogActive) Journal.Record("hazard_skipped", "fog", "shelter_reached_before_onset"); fog.OpresteCeataDefinitiv(); }
            if (storm) { if (!stormRequested) Journal.Record("hazard_skipped", "storm", "shelter_reached_before_onset"); storm.StopAtShelter(); }
            SetPhase(ScenarioPhase.ShelterReached);
        }
        void Finished() { SetPhase(ScenarioPhase.Completed); Journal.EndAttempt("completed"); StopWeather(); }
        void Failed() { SetPhase(ScenarioPhase.Failed); Journal.EndAttempt("failed"); StopWeather(); }
        void StopWeather() { if (fog) fog.OpresteCeataDefinitiv(); if (storm) storm.StopAtShelter(); }
        void Resetting() => Journal.EndAttempt("reset");
        void Reset() { fogRequested = stormRequested = shelterReached = false; ResolveCheckpoints(); SetPhase(ScenarioPhase.Preparing); }

        public void ReportHazard(string id, string details = "") { if (course.State == CourseState.Running) Journal.BeginHazard(id, details); }
        public void ReportDecision(string decision, string target, string details = "")
        { if (course.State == CourseState.Running) Journal.RecordPlayerAction("decision", target, details: decision + ":" + details); }
        public void ReportIncident(string incident, string target, float? value = null)
        { if (course.State == CourseState.Running) Journal.Record("incident", target, incident, value: value); }
        public void ResolveHazard(string id, string outcome) { if (course.State == CourseState.Running) Journal.EndHazard(id, outcome); }
    }
}
