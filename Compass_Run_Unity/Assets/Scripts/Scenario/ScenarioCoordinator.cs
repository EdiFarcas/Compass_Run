using System;
using System.Collections.Generic;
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
        public bool StormTriggerReached { get; private set; }
        public float SegmentProgress { get; private set; }
        public Vector3 StormTriggerPosition => PositionOnLeg(storm ? storm.procentTraseuPornire : .45f);
        public event Action<ScenarioPhase> PhaseChanged;
        public ReactionJournal Journal { get; private set; }
        CourseSession course;
        TrailGenerator generator;
        FogManager fog;
        StormManager storm;
        bool fogRequested, stormRequested, shelterReached;
        Transform firstCheckpoint, secondCheckpoint;
        double fogStartedAt;
        readonly List<Vector3> legPoints = new List<Vector3>();
        readonly List<float> legDistances = new List<float>();
        float legStart, legEnd;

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
            StormTriggerReached = false; SegmentProgress = 0;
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
            SegmentProgress = legEnd > legStart ? Mathf.Clamp01((ProjectOntoLeg(position) - legStart) / (legEnd - legStart)) : 0;
            if (!StormTriggerReached && storm && SegmentProgress + .0001f >= storm.procentTraseuPornire)
            {
                StormTriggerReached = true;
                Journal.Record("hazard_scheduled", "storm", "route_progress_threshold_reached", value: SegmentProgress);
            }
            // Crossing is latched: a later turn/backtrack cannot cancel a scheduled storm.
            if (!stormRequested && storm && StormTriggerReached && (!fog || (fog.IsFogActive && Time.timeAsDouble - fogStartedAt >= minimumFogLeadSeconds)))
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
            BuildLeg();
        }
        void BuildLeg()
        {
            legPoints.Clear(); legDistances.Clear(); legStart = legEnd = 0;
            if (!firstCheckpoint || !secondCheckpoint) return;
            // CP1 is placed at the cabin rather than keyPoints[1]. Join the first two
            // main trails, then trim their arc to the actual playable CP1/CP2 sockets.
            int mainCount = 0;
            foreach (var trail in generator.trails)
            {
                if (trail.kind != TrailKind.Main) continue;
                if (mainCount++ >= 2) break;
                foreach (var point in trail.pts) AddLegPoint(generator.transform.TransformPoint(point));
            }
            if (legPoints.Count >= 2)
            { legStart = ProjectOntoLeg(firstCheckpoint.position); legEnd = ProjectOntoLeg(secondCheckpoint.position); }
            if (legEnd - legStart <= 1f)
            {
                legPoints.Clear(); legDistances.Clear();
                AddLegPoint(firstCheckpoint.position); AddLegPoint(secondCheckpoint.position);
                legStart = 0; legEnd = legDistances.Count > 0 ? legDistances[legDistances.Count - 1] : 0;
            }
        }
        void AddLegPoint(Vector3 point)
        {
            float distance = legPoints.Count == 0 ? 0 : Horizontal(point - legPoints[legPoints.Count - 1]).magnitude;
            if (legPoints.Count > 0 && distance < .001f) return;
            legDistances.Add((legDistances.Count == 0 ? 0 : legDistances[legDistances.Count - 1]) + distance);
            legPoints.Add(point);
        }
        float ProjectOntoLeg(Vector3 point)
        {
            float closest = float.PositiveInfinity, arc = 0;
            for (int i = 1; i < legPoints.Count; i++)
            {
                Vector3 edge = Horizontal(legPoints[i] - legPoints[i - 1]);
                float fraction = edge.sqrMagnitude > .000001f ? Mathf.Clamp01(Vector3.Dot(Horizontal(point - legPoints[i - 1]), edge) / edge.sqrMagnitude) : 0;
                float distance = Horizontal(point - Vector3.Lerp(legPoints[i - 1], legPoints[i], fraction)).sqrMagnitude;
                if (distance >= closest) continue;
                closest = distance; arc = Mathf.Lerp(legDistances[i - 1], legDistances[i], fraction);
            }
            return arc;
        }
        public Vector3 PositionOnLeg(float progress)
        {
            if (legPoints.Count == 0) return firstCheckpoint ? firstCheckpoint.position : transform.position;
            float arc = Mathf.Lerp(legStart, legEnd, Mathf.Clamp01(progress));
            Vector3 point = legPoints[legPoints.Count - 1];
            for (int i = 1; i < legPoints.Count; i++)
            {
                if (arc > legDistances[i]) continue;
                point = Vector3.Lerp(legPoints[i - 1], legPoints[i], Mathf.InverseLerp(legDistances[i - 1], legDistances[i], arc));
                break;
            }
            if (generator && generator.terrain) point.y = generator.terrain.SampleHeight(point) + generator.terrain.transform.position.y;
            return point;
        }
        void OnDrawGizmosSelected()
        {
            if (!Application.isPlaying || legPoints.Count < 2) return;
            Gizmos.color = new Color(1f, .65f, .1f);
            Gizmos.DrawWireSphere(StormTriggerPosition + Vector3.up, .7f);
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
        void Reset() { fogRequested = stormRequested = shelterReached = false; StormTriggerReached = false; SegmentProgress = 0; ResolveCheckpoints(); SetPhase(ScenarioPhase.Preparing); }

        public void ReportHazard(string id, string details = "") { if (course.State == CourseState.Running) Journal.BeginHazard(id, details); }
        public void ReportDecision(string decision, string target, string details = "")
        { if (course.State == CourseState.Running) Journal.RecordPlayerAction("decision", target, details: decision + ":" + details); }
        public void ReportIncident(string incident, string target, float? value = null)
        { if (course.State == CourseState.Running) Journal.Record("incident", target, incident, value: value); }
        public void ResolveHazard(string id, string outcome) { if (course.State == CourseState.Running) Journal.EndHazard(id, outcome); }
    }
}
