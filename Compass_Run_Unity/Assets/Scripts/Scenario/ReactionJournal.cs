using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CompassRun.Course;
using CompassRun.Survival;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CompassRun.Scenario
{
    public sealed class ReactionRecord
    {
        public string AttemptId { get; internal set; }
        public string EventId { get; internal set; }
        public string EventType { get; internal set; }
        public string Subject { get; internal set; }
        public string Phase { get; internal set; }
        public string CauseEventId { get; internal set; }
        public string Details { get; internal set; }
        public DateTime UtcTime { get; internal set; }
        public double ElapsedSeconds { get; internal set; }
        public double? ReactionSeconds { get; internal set; }
        public float? Value { get; internal set; }
        public Vector3 Position { get; internal set; }
        public float HeadYaw { get; internal set; }
        public int Health { get; internal set; }
        public int Hunger { get; internal set; }
        public float Hydration { get; internal set; }
        public float Stamina { get; internal set; }
    }

    /// <summary>Local observable gameplay events. One CSV per attempt; no player names or network uploads.</summary>
    [DisallowMultipleComponent]
    public sealed class ReactionJournal : MonoBehaviour
    {
        [Min(.25f)] public float positionSampleSeconds = 1f;
        [Min(.1f)] public float movementDwellSeconds = .5f;
        [Range(15, 120)] public float lookTurnDegrees = 40f;
        public bool IsRecording { get; private set; }
        public string AttemptId { get; private set; }
        public string CurrentPath { get; private set; }
        public string LastCompletedPath { get; private set; }
        public string LastError { get; private set; }
        public string Phase { get; set; } = "Preparing";
        // Also allows research exports/tests to use an isolated directory before starting an attempt.
        public string OutputDirectoryOverride { get; set; }
        public string OutputDirectory => string.IsNullOrWhiteSpace(OutputDirectoryOverride)
            ? Path.Combine(Application.persistentDataPath, "ReactionLogs") : OutputDirectoryOverride;
        public event Action<ReactionRecord> Recorded;
        public const string Header = "schema_version,attempt_id,scenario_id,event_id,utc_time,elapsed_s,event_type,subject,phase,cause_event_id,reaction_s,x,y,z,head_yaw,health,hunger,hydration,stamina,value,details";

        sealed class HazardWindow
        {
            public string EventId;
            public double StartedAt;
            public Vector3 Forward;
            public bool Responded;
        }
        sealed class ItemBinding
        {
            public XRGrabInteractable Item;
            public UnityAction<SelectEnterEventArgs> Grabbed;
            public UnityAction<SelectExitEventArgs> Released;
            public UnityAction<ActivateEventArgs> Activated;
        }
        readonly Dictionary<string, HazardWindow> hazards = new Dictionary<string, HazardWindow>();
        readonly List<ItemBinding> items = new List<ItemBinding>();
        readonly List<WaterBottle> bottles = new List<WaterBottle>();
        readonly List<VRInventory> inventories = new List<VRInventory>();
        StreamWriter writer;
        Transform head;
        SurvivalManager survival;
        string scenarioId;
        long sequence;
        double startedAt, nextSampleAt, nextMotionAt, previousMotionAt, nextFlushAt, candidateSince;
        Vector3 previousPosition;
        bool moving, candidateMoving;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        double Now => Time.realtimeSinceStartupAsDouble - startedAt;

        public void BeginAttempt(string id, int seed)
        {
            if (!isActiveAndEnabled) return;
            if (IsRecording) EndAttempt("replaced");
            scenarioId = id;
            AttemptId = Guid.NewGuid().ToString("N");
            sequence = 0;
            LastError = null;
            CurrentPath = null;
            startedAt = Time.realtimeSinceStartupAsDouble;
            nextSampleAt = nextMotionAt = previousMotionAt = candidateSince = 0;
            nextFlushAt = 2;
            moving = candidateMoving = false;
            head = Camera.main ? Camera.main.transform : null;
            survival = FindAnyObjectByType<SurvivalManager>();
            previousPosition = head ? head.position : Vector3.zero;
            hazards.Clear();
            try
            {
                Directory.CreateDirectory(OutputDirectory);
                string path = Path.Combine(OutputDirectory, DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", Inv) + "_" + AttemptId + ".csv");
                // CreateNew protects existing attempts even if a filename is reused accidentally.
                writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(true));
                writer.WriteLine(Header);
                CurrentPath = path;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            { StorageFailed(ex); }
            IsRecording = true;
            BindItems();
            Record("attempt_started", id, "seed=" + seed);
            Flush();
        }

        void BindItems()
        {
            foreach (var item in FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Include))
            {
                var captured = item;
                var binding = new ItemBinding { Item = item };
                binding.Grabbed = args =>
                {
                    if (!(args.interactorObject is XRSocketInteractor)) RecordPlayerAction("item_grabbed", captured.name);
                };
                // A socket or inventory can release a hand automatically; release is an observation, not a reaction metric.
                binding.Released = args => Record("item_released", captured.name, args.isCanceled ? "cancelled" : "released");
                binding.Activated = args => RecordPlayerAction("item_activated", captured.name);
                item.selectEntered.AddListener(binding.Grabbed);
                item.selectExited.AddListener(binding.Released);
                item.activated.AddListener(binding.Activated);
                items.Add(binding);
            }
            foreach (var bottle in FindObjectsByType<WaterBottle>(FindObjectsInactive.Include))
            { bottle.Drank += HandleDrink; bottles.Add(bottle); }
            foreach (var inventory in FindObjectsByType<VRInventory>())
            { inventory.ItemStored += HandleStored; inventory.ItemEquipped += HandleEquipped; inventories.Add(inventory); }
        }
        void UnbindItems()
        {
            foreach (var binding in items)
                if (binding.Item)
                {
                    binding.Item.selectEntered.RemoveListener(binding.Grabbed);
                    binding.Item.selectExited.RemoveListener(binding.Released);
                    binding.Item.activated.RemoveListener(binding.Activated);
                }
            items.Clear();
            foreach (var bottle in bottles) if (bottle) bottle.Drank -= HandleDrink;
            bottles.Clear();
            foreach (var inventory in inventories)
                if (inventory) { inventory.ItemStored -= HandleStored; inventory.ItemEquipped -= HandleEquipped; }
            inventories.Clear();
        }
        void HandleDrink(WaterBottle bottle, float ml) => RecordPlayerAction("water_drunk", bottle.name, ml);
        void HandleStored(XRGrabInteractable item) => RecordPlayerAction("inventory_stored", item.name);
        void HandleEquipped(XRGrabInteractable item) => RecordPlayerAction("inventory_equipped", item.name);

        public void BeginHazard(string id, string details = "")
        {
            if (!IsRecording || string.IsNullOrWhiteSpace(id) || hazards.ContainsKey(id)) return;
            var record = Record("hazard_started", id, details);
            hazards.Add(id, new HazardWindow { EventId = record.EventId, StartedAt = record.ElapsedSeconds, Forward = head ? head.forward : Vector3.forward });
            Flush();
        }
        public void EndHazard(string id, string reason)
        {
            if (!IsRecording || !hazards.TryGetValue(id, out var hazard)) return;
            if (!hazard.Responded) Record("reaction_unobserved", id, reason, hazard.EventId);
            Record("hazard_ended", id, reason, hazard.EventId);
            hazards.Remove(id);
            Flush();
        }
        public ReactionRecord RecordPlayerAction(string type, string subject, float? value = null, string details = "")
        {
            if (!IsRecording) return null;
            var action = Record(type, subject, details, value: value);
            foreach (var pair in hazards.ToArray())
            {
                var hazard = pair.Value;
                if (hazard.Responded) continue;
                hazard.Responded = true;
                Record("first_response", pair.Key, "action=" + type + ";subject=" + subject + ";action_event_id=" + action.EventId,
                    hazard.EventId, Math.Max(0, action.ElapsedSeconds - hazard.StartedAt), elapsed: action.ElapsedSeconds);
            }
            return action;
        }
        public ReactionRecord Record(string type, string subject = "", string details = "", string cause = "", double? reaction = null, float? value = null, double? elapsed = null)
        {
            if (!IsRecording) return null;
            var record = new ReactionRecord {
                AttemptId = AttemptId, EventId = AttemptId + ":" + (++sequence).ToString(Inv), UtcTime = DateTime.UtcNow,
                ElapsedSeconds = elapsed ?? Now, EventType = type, Subject = subject, Details = details, CauseEventId = cause,
                ReactionSeconds = reaction, Value = value, Phase = Phase,
                Position = head ? head.position : Vector3.zero, HeadYaw = head ? head.eulerAngles.y : 0,
                Health = survival ? survival.CurrentHealth : 0, Hunger = survival ? survival.CurrentHunger : 0,
                Hydration = survival ? survival.CurrentThirst : 0, Stamina = survival ? survival.CurrentStamina : 0
            };
            if (writer != null)
            {
                try
                {
                    string[] cells = { "1", AttemptId, scenarioId, record.EventId, record.UtcTime.ToString("O", Inv), Number(record.ElapsedSeconds),
                        type, subject, Phase, cause, reaction.HasValue ? Number(reaction.Value) : "",
                        Number(record.Position.x), Number(record.Position.y), Number(record.Position.z), Number(record.HeadYaw),
                        record.Health.ToString(Inv), record.Hunger.ToString(Inv), Number(record.Hydration), Number(record.Stamina),
                        value.HasValue ? Number(value.Value) : "", details };
                    writer.WriteLine(string.Join(",", cells.Select(EscapeCsv)));
                    if (Now >= nextFlushAt) { Flush(); nextFlushAt = Now + 2; }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { StorageFailed(ex); }
            }
            Recorded?.Invoke(record);
            return record;
        }
        public static string EscapeCsv(string value)
        {
            value = value ?? "";
            return value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        static string Number(double value) => value.ToString("0.000", Inv);

        void Update()
        {
            if (!IsRecording || !head) return;
            double now = Now;
            if (now >= nextSampleAt) { Record("position_sample", "player"); nextSampleAt = now + positionSampleSeconds; }
            if (now < nextMotionAt) return;
            double dt = now - previousMotionAt;
            var delta = head.position - previousPosition; delta.y = 0;
            previousPosition = head.position; previousMotionAt = now; nextMotionAt = now + .1;
            if (dt <= .001) return;
            float speed = delta.magnitude / (float)dt;
            if (delta.magnitude > 2f && speed > 10f)
            {
                Record("position_jump", "player", "relocation_excluded_from_reaction", value: delta.magnitude);
                moving = candidateMoving = false; candidateSince = now;
                return;
            }
            bool detected = moving ? speed > .08f : speed > .2f;
            if (detected != candidateMoving) { candidateMoving = detected; candidateSince = now; }
            if (detected != moving && now - candidateSince >= movementDwellSeconds)
            { moving = detected; RecordPlayerAction(moving ? "movement_started" : "movement_stopped", "player", speed); }
            foreach (var hazard in hazards.Values.ToArray())
            {
                if (hazard.Responded || now - hazard.StartedAt < .25) continue;
                var before = Vector3.ProjectOnPlane(hazard.Forward, Vector3.up);
                var after = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (before.sqrMagnitude < .01f || after.sqrMagnitude < .01f) continue;
                float angle = Vector3.Angle(before, after);
                if (angle >= lookTurnDegrees) { RecordPlayerAction("look_turned", "head", angle); break; }
            }
        }
        public void EndAttempt(string reason)
        {
            if (!IsRecording) return;
            foreach (var id in hazards.Keys.ToArray()) EndHazard(id, reason);
            Record("attempt_ended", reason);
            Flush();
            IsRecording = false;
            UnbindItems();
            LastCompletedPath = CurrentPath;
            try { writer?.Dispose(); } catch (IOException ex) { StorageFailed(ex); }
            writer = null;
            if (CurrentPath != null) Debug.Log("[ReactionJournal] " + reason + ": " + CurrentPath, this);
        }
        public void Flush()
        {
            try { writer?.Flush(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { StorageFailed(ex); }
        }
        void StorageFailed(Exception ex)
        {
            if (LastError == null) Debug.LogWarning("[ReactionJournal] CSV storage unavailable: " + ex.Message, this);
            LastError = ex.Message;
            try { writer?.Dispose(); } catch (IOException) { }
            writer = null;
        }
        void OnApplicationPause(bool paused) { if (IsRecording) { Record(paused ? "application_paused" : "application_resumed"); Flush(); } }
        void OnApplicationQuit() => EndAttempt("application_quit");
        void OnDisable() => EndAttempt("journal_disabled");
    }
}
