using System;
using System.Collections.Generic;
using System.Linq;
using CompassRun.Checkpoints;
using CompassRun.Obstacles;
using CompassRun.Survival;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CompassRun.Course
{
    public enum CourseState { Preparing, Running, Finished, Failed }

    /// <summary>Transparent, reproducible breakdown of the course score formula.</summary>
    public readonly struct CourseScoreBreakdown
    {
        public readonly int CheckpointsReached;
        public readonly int TotalCheckpoints;
        public readonly int PointsPerCheckpoint;
        public readonly int CheckpointPoints;

        public readonly bool CourseCompleted;
        public readonly int FinishBonusPoints;

        public readonly int MistakeCount;
        public readonly int PenaltyPerMistake;
        public readonly int MistakePenaltyTotal;

        public readonly int StumbleCount;
        public readonly int PenaltyPerStumble;
        public readonly int StumblePenaltyTotal;

        public readonly int FinalScore;

        public CourseScoreBreakdown(
            int checkpointsReached,
            int totalCheckpoints,
            int pointsPerCheckpoint,
            bool courseCompleted,
            int finishBonusPoints,
            int mistakeCount,
            int penaltyPerMistake,
            int stumbleCount,
            int penaltyPerStumble)
        {
            CheckpointsReached = Mathf.Max(0, checkpointsReached);
            TotalCheckpoints = Mathf.Max(1, totalCheckpoints);
            PointsPerCheckpoint = Mathf.Max(0, pointsPerCheckpoint);
            CheckpointPoints = CheckpointsReached * PointsPerCheckpoint;

            CourseCompleted = courseCompleted;
            FinishBonusPoints = courseCompleted ? Mathf.Max(0, finishBonusPoints) : 0;

            MistakeCount = Mathf.Max(0, mistakeCount);
            PenaltyPerMistake = Mathf.Max(0, penaltyPerMistake);
            MistakePenaltyTotal = MistakeCount * PenaltyPerMistake;

            StumbleCount = Mathf.Max(0, stumbleCount);
            PenaltyPerStumble = Mathf.Max(0, penaltyPerStumble);
            StumblePenaltyTotal = StumbleCount * PenaltyPerStumble;

            FinalScore = Mathf.Max(0, CheckpointPoints + FinishBonusPoints - MistakePenaltyTotal - StumblePenaltyTotal);
        }
    }

    /// <summary>Frozen snapshot of all course results captured at finish so nothing drifts while reading the screen.</summary>
    public readonly struct CourseResultsSnapshot
    {
        public readonly CourseScoreBreakdown Score;
        public readonly double TotalSeconds;
        public readonly double[] Splits;
        public readonly float WaterConsumedMl;
        public readonly float WaterCapacityMl;
        public readonly float FinalHydration;
        public readonly float MaxHydration;

        public CourseResultsSnapshot(
            CourseScoreBreakdown score,
            double totalSeconds,
            double[] splits,
            float waterConsumedMl,
            float waterCapacityMl,
            float finalHydration,
            float maxHydration)
        {
            Score = score;
            TotalSeconds = Math.Max(0, totalSeconds);
            Splits = splits ?? Array.Empty<double>();
            WaterConsumedMl = Mathf.Max(0f, waterConsumedMl);
            WaterCapacityMl = Mathf.Max(1f, waterCapacityMl);
            FinalHydration = Mathf.Max(0f, finalHydration);
            MaxHydration = Mathf.Max(1f, maxHydration);
        }
    }

    /// <summary>One attempt on the current terrain. Generated is the only terrain lifecycle dependency.</summary>
    [DisallowMultipleComponent]
    public sealed class CourseSession : MonoBehaviour
    {
        [Header("Scor & Penalizări (configurabil din Inspector)")]
        [Tooltip("Puncte acordate pentru fiecare checkpoint atins (CP1, CP2, CP3).")]
        [Min(0)]
        [SerializeField] int pointsPerCheckpoint = 100;

        [Tooltip("Bonus acordat la trecerea prin poarta de SOSIRE.")]
        [Min(0)]
        [SerializeField] int finishBonusPoints = 300;

        [Tooltip("Penalizare scăzută pentru fiecare greșeală înregistrată în cursă.")]
        [Min(0)]
        [SerializeField] int mistakePenaltyPoints = 50;

        [Tooltip("Penalizare scăzută pentru fiecare împiedicare înregistrată în cursă.")]
        [Min(0)]
        [SerializeField] int stumblePenaltyPoints = 25;

        [Header("Detecție Incidente (Greșeli & Împiedicări)")]
        [Tooltip("Pauză minimă (secunde) între două greșeli identice pentru a preveni dublările.")]
        [Min(0.25f)]
        [SerializeField] float mistakeCooldownSeconds = 2.5f;

        [Tooltip("Pauză minimă (secunde) între două împiedicări consecutive.")]
        [Min(0.5f)]
        [SerializeField] float stumbleCooldownSeconds = 3.5f;

        [Tooltip("Înregistrează o greșeală (o singură dată per ramură) când jucătorul intră într-un capăt de ramificație DeadEnd / Danger.")]
        [SerializeField] bool detectWrongBranchMistakes = true;

        [Tooltip("Înregistrează o împiedicare dacă jucătorul aleargă (sprint) pe o pantă foarte abruptă în pădure.")]
        [SerializeField] bool detectSprintStumbles = true;

        [Tooltip("Unghiul minim al pantei (grade) la care sprintul pe teren accidentat produce o împiedicare.")]
        [Range(20f, 65f)]
        [SerializeField] float steepSlopeStumbleAngle = 38f;

        [Header("Debug & Testare Rapidă Scor / Rezultate")]
        [Tooltip("Activează tastele de debug pentru simularea checkpoint-urilor, greșelilor, împiedicărilor și sosirii.")]
        [SerializeField] bool enableDebugKeys = true;

        [Tooltip("Tastă debug: validează următorul checkpoint (CP1 -> CP2 -> CP3).")]
        [SerializeField] Key debugCheckpointKey = Key.F5;

        [Tooltip("Tastă debug: înregistrează o greșeală (-50 pct).")]
        [SerializeField] Key debugMistakeKey = Key.F6;

        [Tooltip("Tastă debug: înregistrează o împiedicare (-25 pct).")]
        [SerializeField] Key debugStumbleKey = Key.F7;

        [Tooltip("Tastă debug: simulează trecerea prin SOSIRE și deschide ecranul de Rezultate.")]
        [SerializeField] Key debugFinishKey = Key.F8;

        public CourseState State { get; private set; }
        public int CompletedCount { get; private set; }
        public double PenaltySeconds { get; private set; }
        public double ElapsedSeconds => State == CourseState.Running ? (Time.timeAsDouble - startedAt) + PenaltySeconds : stoppedAt;
        public int TotalCheckpoints => checkpoints.Count > 0 ? checkpoints.Count : 3;
        public IReadOnlyList<double> Splits => splits;
        public Vector3 StartPosition { get; private set; }
        public Vector3 FinishPosition { get; private set; }
        public string Message { get; private set; }
        public bool HasError { get; private set; }
        public bool IsReady => checkpoints.Count == 3;
        public bool CanStartHere => IsReady && InZone(StartPosition);

        public int MistakeCount { get; private set; }
        public int StumbleCount { get; private set; }
        public float WaterConsumedMl => waterConsumedMl;
        public float WaterCapacityMl => waterCapacityMl;
        public int CurrentScore => GetScoreBreakdown().FinalScore;
        public bool HasResultsSnapshot => hasFinishedSnapshot;
        public CourseResultsSnapshot ResultsSnapshot => hasFinishedSnapshot ? finishedSnapshot : BuildLiveSnapshot();

        public int PointsPerCheckpoint => pointsPerCheckpoint;
        public int FinishBonusPoints => finishBonusPoints;
        public int MistakePenaltyPoints => mistakePenaltyPoints;
        public int StumblePenaltyPoints => stumblePenaltyPoints;

        public event Action OnReset;
        public event Action OnStarted;
        public event Action OnFinished;
        public event Action OnFailed;
        public event Action OnResetting;
        public event Action<string, double> OnCheckpointValidated;
        public event Action<string, string> OnValidationRejected;
        public event Action<int, string, double> OnCheckpointReached;
        public event Action<int, string> OnMistakeRecorded;
        public event Action<int, string> OnStumbleRecorded;
        public event Action<int> OnScoreChanged;

        TrailGenerator generator;
        SurvivalManager survival;
        SurvivalCriticalEffects criticalEffects;
        SurvivalGameOverUI gameOverUI;
        XROrigin origin;
        Camera playerCamera;
        DayNightCycle cycle;
        readonly List<CheckpointObjective> checkpoints = new List<CheckpointObjective>();
        readonly HashSet<string> completedCheckpointIds = new HashSet<string>();
        readonly List<double> splits = new List<double>();
        readonly List<EquipmentPose> equipment = new List<EquipmentPose>();
        readonly HashSet<WaterBottle> trackedBottles = new HashSet<WaterBottle>();
        readonly HashSet<StormManager> trackedStorms = new HashSet<StormManager>();
        readonly HashSet<int> triggeredWrongBranches = new HashSet<int>();
        readonly Dictionary<string, float> lastMistakeTimeByKey = new Dictionary<string, float>();

        Vector3 spawnHead, spawnOrigin;
        Quaternion spawnRotation;
        float initialTimeOfDay;
        double startedAt, stoppedAt;
        float stateChangedAtUnscaledTime;
        float lastStumbleTime = -999f;
        float waterConsumedMl;
        float waterCapacityMl = 1500f;
        bool hasFinishedSnapshot;
        CourseResultsSnapshot finishedSnapshot;
        bool initialized, resetting;
        string lastRejection;
        GameObject zones;
        Material zoneMaterial;
        AudioSource feedback;
        AudioClip startSound, errorSound, finishSound, stumbleSound;

        struct EquipmentPose
        {
            public XRGrabInteractable grab;
            public Transform parent;
            public Vector3 position;
            public Quaternion rotation;
            public bool kinematic;
        }

        void Awake()
        {
            generator = FindAnyObjectByType<TrailGenerator>();
            origin = FindAnyObjectByType<XROrigin>();
            playerCamera = origin && origin.Camera ? origin.Camera : Camera.main;
            survival = FindAnyObjectByType<SurvivalManager>();
            criticalEffects = FindAnyObjectByType<SurvivalCriticalEffects>();
            gameOverUI = FindAnyObjectByType<SurvivalGameOverUI>();
            cycle = FindAnyObjectByType<DayNightCycle>();
            if (cycle) initialTimeOfDay = cycle.timeOfDay;
            feedback = gameObject.AddComponent<AudioSource>();
            feedback.playOnAwake = false;
            feedback.spatialBlend = 0;
            feedback.volume = .35f;
            startSound = Tone(700, .12f);
            errorSound = Tone(180, .16f);
            finishSound = Tone(1000, .35f);
            stumbleSound = Tone(135, .14f);
            if (survival)
            {
                survival.SessionPaused = true;
                survival.PreventDeath = false;
                survival.OnPlayerDied += HandleDeath;
                survival.OnStateReset += HandleSurvivalReset;
            }
            BindExternalIncidentSources();
        }

        void OnEnable()
        {
            if (generator) generator.Generated += BindCourse;
            BindExternalIncidentSources();
        }

        System.Collections.IEnumerator Start()
        {
            if (!initialized && generator && generator.GetComponentsInChildren<CheckpointObjective>().Length == 3) BindCourse();
            if (!GetComponent<CourseSessionUI>())
                gameObject.AddComponent<CourseSessionUI>();

            if (enableDebugKeys)
            {
                Debug.Log(
                    $"[CourseSession] Debug activ — [{debugCheckpointKey}]: Checkpoint următor | [{debugMistakeKey}]: +1 Greșeală (-{mistakePenaltyPoints} pct) | " +
                    $"[{debugStumbleKey}]: +1 Împiedicare (-{stumblePenaltyPoints} pct) | [{debugFinishKey}]: Sosire & Rezultate | [Enter]: Start / Reia jocul.",
                    this);
            }

            // Device Simulator / HMD tracking initializes after scene Start callbacks.
            yield return null;
            yield return new WaitForEndOfFrame();
            if (initialized && State == CourseState.Preparing && generator)
            {
                generator.PositionPlayerAtStart();
                spawnHead = playerCamera ? playerCamera.transform.position : spawnHead;
                spawnOrigin = origin ? origin.transform.position : spawnOrigin;
            }
        }

        void OnDisable()
        {
            if (generator) generator.Generated -= BindCourse;
            foreach (var cp in checkpoints) if (cp) { cp.ValidationPolicy = null; cp.OnValidated.RemoveListener(CheckpointAccepted); }
            UnbindExternalIncidentSources();
        }

        void OnDestroy()
        {
            if (survival)
            {
                survival.OnPlayerDied -= HandleDeath;
                survival.OnStateReset -= HandleSurvivalReset;
                survival.SessionPaused = false;
                survival.PreventDeath = false;
            }
            UnbindExternalIncidentSources();
            if (zoneMaterial) Destroy(zoneMaterial);
            Destroy(startSound); Destroy(errorSound); Destroy(finishSound); Destroy(stumbleSound);
        }

        void BindExternalIncidentSources()
        {
            float detectedCapacity = 0f;
            foreach (var bottle in FindObjectsByType<WaterBottle>(FindObjectsInactive.Include))
            {
                if (!bottle) continue;
                detectedCapacity += bottle.MaxVolumeMl;
                if (trackedBottles.Add(bottle))
                    bottle.OnWaterConsumed += HandleWaterConsumed;
            }
            if (detectedCapacity > 1f)
                waterCapacityMl = detectedCapacity;

            foreach (var storm in FindObjectsByType<StormManager>(FindObjectsInactive.Include))
            {
                if (!storm) continue;
                if (trackedStorms.Add(storm))
                    storm.OnLightningHazardTriggered += HandleStormLightningMistake;
            }
        }

        void UnbindExternalIncidentSources()
        {
            foreach (var bottle in trackedBottles)
                if (bottle) bottle.OnWaterConsumed -= HandleWaterConsumed;
            trackedBottles.Clear();

            foreach (var storm in trackedStorms)
                if (storm) storm.OnLightningHazardTriggered -= HandleStormLightningMistake;
            trackedStorms.Clear();
        }

        void HandleWaterConsumed(float consumedMl, float remainingMl)
        {
            if (State != CourseState.Running || consumedMl <= 0.01f)
                return;

            waterConsumedMl = Mathf.Clamp(waterConsumedMl + consumedMl, 0f, Mathf.Max(waterCapacityMl, waterConsumedMl + consumedMl));
        }

        void HandleStormLightningMistake(string warningMessage)
        {
            if (State != CourseState.Running)
                return;

            RecordMistake("Expunere la trăsnet pe creastă / copac izolat", "storm_lightning");
        }

        void BindCourse()
        {
            foreach (var cp in checkpoints) if (cp) { cp.ValidationPolicy = null; cp.OnValidated.RemoveListener(CheckpointAccepted); }
            checkpoints.Clear();
            checkpoints.AddRange(generator.GetComponentsInChildren<CheckpointObjective>().OrderBy(c => c.CheckpointId));
            if (!IsReady || checkpoints.Select(c => c.CheckpointId).Distinct().Count() != 3 ||
                !checkpoints.Select(c => c.CheckpointId).SequenceEqual(new[] { "CP1", "CP2", "CP3" }))
            { checkpoints.Clear(); Message = "Traseu indisponibil: sunt necesare CP1, CP2 și CP3."; return; }
            foreach (var cp in checkpoints) { cp.ValidationPolicy = AllowCheckpoint; cp.OnValidated.AddListener(CheckpointAccepted); }
            StartPosition = Ground(generator.keyPoints[0]);
            FinishPosition = Ground(generator.keyPoints[4]);
            spawnHead = playerCamera ? playerCamera.transform.position : StartPosition + Vector3.up * 1.6f;
            spawnOrigin = origin ? origin.transform.position : StartPosition;
            spawnRotation = origin ? origin.transform.rotation : Quaternion.identity;
            if (!initialized)
            {
                foreach (var grab in FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Include))
                {
                    var body = grab.GetComponent<Rigidbody>();
                    equipment.Add(new EquipmentPose
                    {
                        grab = grab,
                        parent = grab.transform.parent,
                        position = grab.transform.localPosition,
                        rotation = grab.transform.localRotation,
                        kinematic = body && body.isKinematic
                    });
                }
            }
            BindExternalIncidentSources();
            BuildZones();
            initialized = true;
            ResetSession();
        }

        public CourseScoreBreakdown GetScoreBreakdown()
        {
            return new CourseScoreBreakdown(
                CompletedCount,
                TotalCheckpoints,
                pointsPerCheckpoint,
                State == CourseState.Finished,
                finishBonusPoints,
                MistakeCount,
                mistakePenaltyPoints,
                StumbleCount,
                stumblePenaltyPoints);
        }

        CourseResultsSnapshot BuildLiveSnapshot()
        {
            float currentHydration = survival ? survival.CurrentThirst : 5f;
            float maxHydration = survival ? survival.MaxThirst : 5f;
            return new CourseResultsSnapshot(
                GetScoreBreakdown(),
                ElapsedSeconds,
                splits.ToArray(),
                waterConsumedMl,
                waterCapacityMl,
                currentHydration,
                maxHydration);
        }

        bool AllowCheckpoint(CheckpointObjective objective)
        {
            if (State == CourseState.Running && CompletedCount < checkpoints.Count && checkpoints[CompletedCount] == objective)
                return true;

            string reason = State == CourseState.Preparing ? "Pornește cursa la START, lângă cabană." :
                State != CourseState.Running ? "Cursa s-a încheiat. Apasă Reia jocul." :
                CompletedCount < 3 ? "Ordine incorectă! Găsește întâi CP" + (CompletedCount + 1) + "." : "Ai toate punctele. Mergi la SOSIRE.";

            string key = objective.CheckpointId + ":" + reason;
            bool isNewRejection = Reject(key, reason);
            if (isNewRejection && State == CourseState.Running)
                RecordMistake(reason, "wrong_cp_" + objective.CheckpointId, overrideMessage: false);

            return false;
        }

        bool Reject(string key, string reason)
        {
            Message = reason;
            HasError = true;
            if (lastRejection == key) return false;
            lastRejection = key;
            feedback.PlayOneShot(errorSound);
            OnValidationRejected?.Invoke(key.Split(':')[0], reason);
            return true;
        }

        public void NotifyHazard(string message)
        {
            if (State != CourseState.Running) return;
            Message = message;
            HasError = true;
        }
        public void AddTimePenalty(double seconds, string reason = null)
        {
            if (State != CourseState.Running || seconds <= 0) return;
            PenaltySeconds += seconds;
            if (!string.IsNullOrWhiteSpace(reason)) { Message = reason; HasError = true; }
        }

        /// <summary>Înregistrează o greșeală în cursă (ex. ordine greșită, ramură greșită, expunere hazard).</summary>
        public bool RecordMistake(string reason, string dedupeKey = null, bool bypassCooldown = false, bool overrideMessage = true)
        {
            if (State != CourseState.Running)
                return false;

            float now = Time.unscaledTime;
            string key = string.IsNullOrEmpty(dedupeKey) ? "mistake_generic" : dedupeKey;
            if (!bypassCooldown && lastMistakeTimeByKey.TryGetValue(key, out float prevTime) && (now - prevTime) < mistakeCooldownSeconds)
                return false;

            lastMistakeTimeByKey[key] = now;
            MistakeCount++;

            if (overrideMessage)
            {
                string label = string.IsNullOrWhiteSpace(reason) ? "Greșeală pe traseu" : reason;
                Message = $"{label} (-{mistakePenaltyPoints} pct)";
                HasError = true;
                feedback.PlayOneShot(errorSound);
            }

            OnMistakeRecorded?.Invoke(MistakeCount, reason);
            OnScoreChanged?.Invoke(CurrentScore);
            return true;
        }

        /// <summary>Înregistrează o împiedicare pe traseu (cu protecție de cooldown anti-dublare).</summary>
        public bool RecordStumble(string reason = "Împiedicare pe traseu", string dedupeKey = null, bool bypassCooldown = false)
        {
            if (State != CourseState.Running)
                return false;

            float now = Time.unscaledTime;
            if (!bypassCooldown && (now - lastStumbleTime) < stumbleCooldownSeconds)
                return false;

            lastStumbleTime = now;
            StumbleCount++;

            string label = string.IsNullOrWhiteSpace(reason) ? "Împiedicare pe traseu" : reason;
            Message = $"{label} (-{stumblePenaltyPoints} pct)";
            HasError = true;
            feedback.PlayOneShot(stumbleSound ? stumbleSound : errorSound);

            OnStumbleRecorded?.Invoke(StumbleCount, reason);
            OnScoreChanged?.Invoke(CurrentScore);
            return true;
        }

        void CheckpointAccepted()
        {
            if (State != CourseState.Running || CompletedCount >= checkpoints.Count) return;
            var cp = checkpoints[CompletedCount];
            if (!cp || !cp.IsCompleted) return;
            if (!completedCheckpointIds.Add(cp.CheckpointId)) return;

            double splitSeconds = ElapsedSeconds;
            splits.Add(splitSeconds);
            CompletedCount++;
            lastRejection = null;
            HasError = false;
            Message = CompletedCount < checkpoints.Count
                ? $"CP{CompletedCount} validat (+{pointsPerCheckpoint} pct). Urmează CP{CompletedCount + 1}."
                : $"CP{CompletedCount} validat (+{pointsPerCheckpoint} pct). Mergi la SOSIRE (cercul dublu de pe hartă).";

            OnCheckpointReached?.Invoke(CompletedCount, cp.CheckpointId, splitSeconds);
            OnScoreChanged?.Invoke(CurrentScore);
            OnCheckpointValidated?.Invoke(cp.CheckpointId, splitSeconds);
        }

        public bool TryStartSession()
        {
            if (State != CourseState.Preparing || !CanStartHere) return false;
            if (survival && survival.IsDead) return false;

            BindExternalIncidentSources();
            splits.Clear();
            completedCheckpointIds.Clear();
            triggeredWrongBranches.Clear();
            lastMistakeTimeByKey.Clear();
            lastStumbleTime = -999f;
            CompletedCount = 0;
            MistakeCount = 0;
            StumbleCount = 0;
            waterConsumedMl = 0f;
            hasFinishedSnapshot = false;
            finishedSnapshot = default;
            stoppedAt = 0;
            startedAt = Time.timeAsDouble;
            State = CourseState.Running;
            stateChangedAtUnscaledTime = Time.unscaledTime;

            if (survival)
            {
                survival.PreventDeath = false;
                survival.SessionPaused = false;
            }
            if (gameOverUI) gameOverUI.HideImmediate();

            PenaltySeconds = 0;
            foreach (var stumble in FindObjectsByType<PlayerStumbleController>(FindObjectsInactive.Include)) stumble.ResetStumbleState();
            foreach (var obstacle in FindObjectsByType<StumbleLogObstacle>(FindObjectsInactive.Include)) obstacle.ResetObstacle();
            Message = "Cursa a început. Găsește CP1.";
            lastRejection = null;
            HasError = false;
            feedback.PlayOneShot(startSound);
            OnScoreChanged?.Invoke(CurrentScore);
            OnStarted?.Invoke();
            return true;
        }

        public bool TryFinish()
        {
            if (State != CourseState.Running || !InZone(FinishPosition)) return false;
            if (survival && survival.IsDead) return false;
            if (CompletedCount != checkpoints.Count)
            {
                string reason = "SOSIRE: găsește întâi CP" + (CompletedCount + 1) + ".";
                if (Reject("finish", reason))
                    RecordMistake(reason, "early_finish", overrideMessage: false);
                return false;
            }

            return CompleteFinishInternal();
        }

        bool CompleteFinishInternal()
        {
            if (State != CourseState.Running) return false;
            if (survival && survival.IsDead) return false;

            stoppedAt = ElapsedSeconds;
            State = CourseState.Finished;
            stateChangedAtUnscaledTime = Time.unscaledTime;

            if (survival)
            {
                survival.SessionPaused = true;
                survival.PreventDeath = true;
            }
            if (gameOverUI) gameOverUI.HideImmediate();

            // Înghețăm snapshot-ul complet la momentul sosirii (scor, timpi, apă, hidratare)
            finishedSnapshot = BuildLiveSnapshot();
            hasFinishedSnapshot = true;

            HasError = false;
            Message = $"Traseu încheiat! Scor final: {finishedSnapshot.Score.FinalScore} pct.";
            feedback.PlayOneShot(finishSound);
            OnScoreChanged?.Invoke(finishedSnapshot.Score.FinalScore);
            OnFinished?.Invoke();
            return true;
        }

        void Update()
        {
            if (!initialized || !playerCamera) return;

            var kb = Keyboard.current;
            if (enableDebugKeys && kb != null)
                HandleDebugKeys(kb);

            bool enterPressed = kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
            if (State == CourseState.Preparing)
            {
                if (enterPressed && CanStartHere && Time.unscaledTime - stateChangedAtUnscaledTime >= 0.2f)
                    TryStartSession();
            }
            else if (State == CourseState.Running)
            {
                if (InZone(FinishPosition))
                    TryFinish();
                else
                {
                    CheckWrongBranchHazards();
                    CheckSprintTerrainStumble();
                }
            }
            else if (State == CourseState.Finished)
            {
                if (enterPressed && Time.unscaledTime - stateChangedAtUnscaledTime >= 0.35f)
                    ResetSession();
            }
        }

        void HandleDebugKeys(Keyboard kb)
        {
            if (debugCheckpointKey != Key.None && kb[debugCheckpointKey].wasPressedThisFrame)
                DebugCompleteNextCheckpoint();

            if (debugMistakeKey != Key.None && kb[debugMistakeKey].wasPressedThisFrame)
                DebugRecordMistake();

            if (debugStumbleKey != Key.None && kb[debugStumbleKey].wasPressedThisFrame)
                DebugRecordStumble();

            if (debugFinishKey != Key.None && kb[debugFinishKey].wasPressedThisFrame)
                DebugForceFinish();
        }

        void CheckWrongBranchHazards()
        {
            if (!detectWrongBranchMistakes || !generator || generator.trails == null || generator.trails.Count == 0)
                return;

            Vector3 playerPos = playerCamera.transform.position;
            for (int i = 0; i < generator.trails.Count; i++)
            {
                if (triggeredWrongBranches.Contains(i)) continue;
                var trail = generator.trails[i];
                if (trail == null || (trail.kind != TrailKind.DeadEnd && trail.kind != TrailKind.Danger) || trail.pts == null || trail.pts.Count == 0)
                    continue;

                Vector3 branchEnd = Ground(trail.pts[trail.pts.Count - 1]);
                if (HorizontalSqrDist(playerPos, branchEnd) > 3.5f * 3.5f)
                    continue;

                // Nu declanșăm niciodată în apropierea zonelor legitime (Start, CP1-3, Sosire)
                if (IsNearObjective(branchEnd, 10f))
                    continue;

                triggeredWrongBranches.Add(i);
                string reason = trail.kind == TrailKind.Danger
                    ? "Ai intrat într-o zonă periculoasă de pe o ramură greșită"
                    : "Ai intrat pe o ramură înfundată (abatere de la traseu)";
                RecordMistake(reason, "wrong_branch_" + i);
                break;
            }
        }

        void CheckSprintTerrainStumble()
        {
            if (!detectSprintStumbles || !survival || !survival.IsSprinting || !generator || !generator.terrain)
                return;

            if (Time.unscaledTime - lastStumbleTime < stumbleCooldownSeconds)
                return;

            Vector3 playerPos = playerCamera.transform.position;
            if (IsNearObjective(playerPos, 6f))
                return;

            Terrain terrain = generator.terrain;
            TerrainData data = terrain.terrainData;
            if (!data) return;

            Vector3 rel = playerPos - terrain.transform.position;
            float normX = Mathf.Clamp01(rel.x / Mathf.Max(0.01f, data.size.x));
            float normZ = Mathf.Clamp01(rel.z / Mathf.Max(0.01f, data.size.z));
            float slopeAngle = data.GetSteepness(normX, normZ);

            if (slopeAngle >= steepSlopeStumbleAngle)
            {
                RecordStumble("Te-ai împiedicat alergând pe pantă abruptă", "terrain_stumble");
            }
        }

        bool IsNearObjective(Vector3 pos, float radius)
        {
            float r2 = radius * radius;
            if (HorizontalSqrDist(pos, StartPosition) <= r2 || HorizontalSqrDist(pos, FinishPosition) <= r2)
                return true;

            foreach (var cp in checkpoints)
                if (cp && HorizontalSqrDist(pos, cp.transform.position) <= r2)
                    return true;

            return false;
        }

        static float HorizontalSqrDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        bool InZone(Vector3 point)
        {
            if (!playerCamera) return false;
            var delta = playerCamera.transform.position - point;
            return new Vector2(delta.x, delta.z).sqrMagnitude <= 2.5f * 2.5f && delta.y > -.5f && delta.y < 4f;
        }

        void HandleDeath()
        {
            if (State != CourseState.Running) return;
            stoppedAt = ElapsedSeconds;
            State = CourseState.Failed;
            stateChangedAtUnscaledTime = Time.unscaledTime;
            HasError = true;
            Message = "Încercare încheiată: ai rămas fără viață.";
            if (survival) survival.SessionPaused = true;
            OnFailed?.Invoke();
        }

        void HandleSurvivalReset() { if (!resetting && initialized) ResetSession(); }

        public void ResetSession()
        {
            if (!initialized || resetting) return;
            resetting = true;
            OnResetting?.Invoke();
            PenaltySeconds = 0;

            State = CourseState.Preparing;
            stateChangedAtUnscaledTime = Time.unscaledTime;
            CompletedCount = 0;
            MistakeCount = 0;
            StumbleCount = 0;
            waterConsumedMl = 0f;
            hasFinishedSnapshot = false;
            finishedSnapshot = default;
            splits.Clear();
            completedCheckpointIds.Clear();
            triggeredWrongBranches.Clear();
            lastMistakeTimeByKey.Clear();
            lastStumbleTime = -999f;
            startedAt = stoppedAt = 0;
            lastRejection = null;
            HasError = false;

            foreach (var cp in checkpoints) if (cp) { cp.ResetObjective(); var source = cp.GetComponent<AudioSource>(); if (source) source.Stop(); }
            foreach (var inventory in FindObjectsByType<VRInventory>()) inventory.ResetInventory();
            foreach (var pose in equipment)
            {
                if (!pose.grab) continue;
                var grab = pose.grab;
                if (grab.interactionManager)
                    foreach (var selector in grab.interactorsSelecting.ToArray())
                        if (selector is XRBaseInteractor hand && hand.isPerformingManualInteraction) hand.EndManualInteraction();
                        else grab.interactionManager.SelectExit(selector, grab);
                grab.transform.SetParent(pose.parent, false);
                grab.transform.localPosition = pose.position;
                grab.transform.localRotation = pose.rotation;
                var body = grab.GetComponent<Rigidbody>();
                if (body)
                {
                    body.isKinematic = false;
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.isKinematic = pose.kinematic;
                    body.Sleep();
                }
                foreach (var audio in grab.GetComponentsInChildren<AudioSource>()) audio.Stop();
                foreach (var particles in grab.GetComponentsInChildren<ParticleSystem>()) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            if (origin && playerCamera)
            {
                var controller = origin.GetComponent<CharacterController>();
                bool enabledBefore = controller && controller.enabled;
                if (controller) controller.enabled = false;
                origin.transform.SetPositionAndRotation(spawnOrigin, spawnRotation);
                // Move the origin, never the tracked camera. Works with desktop HMD offsets and room-scale VR.
                origin.transform.position += new Vector3(spawnHead.x - playerCamera.transform.position.x, 0, spawnHead.z - playerCamera.transform.position.z);
                if (controller) controller.enabled = enabledBefore;
            }
            if (survival)
            {
                survival.PreventDeath = false;
                survival.ResetSurvivalState();
                survival.SessionPaused = true;
            }
            if (!criticalEffects) criticalEffects = FindAnyObjectByType<SurvivalCriticalEffects>();
            if (criticalEffects) criticalEffects.ResetEffects();
            if (!gameOverUI) gameOverUI = FindAnyObjectByType<SurvivalGameOverUI>();
            if (gameOverUI) gameOverUI.HideImmediate();

            BindExternalIncidentSources();
            foreach (var bottle in FindObjectsByType<WaterBottle>(FindObjectsInactive.Include)) bottle.ResetForSession();
            foreach (var storm in FindObjectsByType<StormManager>()) storm.ResetHazard();
            foreach (var fog in FindObjectsByType<FogManager>()) fog.ResetHazard();
            foreach (var stumble in FindObjectsByType<PlayerStumbleController>(FindObjectsInactive.Include)) stumble.ResetStumbleState();
            foreach (var obstacle in FindObjectsByType<StumbleLogObstacle>(FindObjectsInactive.Include)) obstacle.ResetObstacle();
            if (cycle) { cycle.timeOfDay = initialTimeOfDay; cycle.ApplyTimeOfDay(); }
            foreach (var map in FindObjectsByType<HandheldTrailMap>()) map.RefreshProgress();
            feedback.Stop();
            Message = "Echipează-te. În zona START apasă Începe cursa sau Enter.";
            Physics.SyncTransforms();
            resetting = false;
            OnScoreChanged?.Invoke(CurrentScore);
            OnReset?.Invoke();
        }

        // ======================== DEBUG & CONTEXT MENU ========================

        [ContextMenu("Debug: Validează următorul Checkpoint (F5)")]
        public bool DebugCompleteNextCheckpoint()
        {
            if (State != CourseState.Running)
            {
                Debug.Log("[Course Debug] Pornește mai întâi cursa (butonul Începe cursa sau tasta Enter).", this);
                return false;
            }

            if (CompletedCount >= checkpoints.Count)
            {
                Debug.Log("[Course Debug] Toate checkpoint-urile (CP1-CP3) sunt deja validate. Apasă F8 pentru SOSIRE.", this);
                return false;
            }

            var targetCp = checkpoints[CompletedCount];
            if (targetCp && targetCp.TryDebugValidate())
            {
                Debug.Log($"[Course Debug] {targetCp.CheckpointId} validat! Scor curent: {CurrentScore} pct.", this);
                return true;
            }

            return false;
        }

        [ContextMenu("Debug: +1 Greșeală (F6)")]
        public bool DebugRecordMistake()
        {
            if (State != CourseState.Running)
            {
                Debug.Log("[Course Debug] Pornește mai întâi cursa pentru a testa greșelile.", this);
                return false;
            }

            bool ok = RecordMistake("Greșeală simulată (debug)", "debug_mistake", bypassCooldown: true);
            if (ok) Debug.Log($"[Course Debug] Greșeli: {MistakeCount} (-{MistakeCount * mistakePenaltyPoints} pct) | Scor curent: {CurrentScore} pct.", this);
            return ok;
        }

        [ContextMenu("Debug: +1 Împiedicare (F7)")]
        public bool DebugRecordStumble()
        {
            if (State != CourseState.Running)
            {
                Debug.Log("[Course Debug] Pornește mai întâi cursa pentru a testa împiedicările.", this);
                return false;
            }

            bool ok = RecordStumble("Împiedicare simulată (debug)", "debug_stumble", bypassCooldown: true);
            if (ok) Debug.Log($"[Course Debug] Împiedicări: {StumbleCount} (-{StumbleCount * stumblePenaltyPoints} pct) | Scor curent: {CurrentScore} pct.", this);
            return ok;
        }

        [ContextMenu("Debug: Simulează SOSIRE & Rezultate (F8)")]
        public bool DebugForceFinish()
        {
            if (State != CourseState.Running)
            {
                Debug.Log("[Course Debug] Pornește mai întâi cursa înainte de a simula sosirea.", this);
                return false;
            }

            bool ok = CompleteFinishInternal();
            if (ok)
                Debug.Log($"[Course Debug] Sosire simulată — Scor final: {finishedSnapshot.Score.FinalScore} pct | Apă: {Mathf.RoundToInt(finishedSnapshot.WaterConsumedMl)} ml.", this);
            return ok;
        }

        Vector3 Ground(Vector3 local)
        {
            var world = generator.transform.TransformPoint(local);
            if (generator.terrain) world.y = generator.terrain.SampleHeight(world) + generator.terrain.transform.position.y;
            return world;
        }

        void BuildZones()
        {
            if (zones) Destroy(zones);
            zones = new GameObject("Course zones"); zones.transform.SetParent(transform);
            if (!zoneMaterial) zoneMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            Zone("START", StartPosition, new Color(.15f, .7f, .35f));
            Zone("SOSIRE", FinishPosition, new Color(1f, .5f, .05f));
        }

        void Zone(string label, Vector3 position, Color color)
        {
            var direction = label == "START" && playerCamera
                ? Vector3.ProjectOnPlane(playerCamera.transform.forward, Vector3.up)
                : generator.transform.TransformVector(generator.keyPoints[4] - generator.keyPoints[3]);
            direction.y = 0;
            if (direction.sqrMagnitude < .01f) direction = Vector3.forward;
            direction.Normalize();
            var right = Vector3.Cross(Vector3.up, direction);
            foreach (float side in new[] { -1f, 1f })
            {
                var foot = position + right * 2.45f * side;
                if (generator.terrain) foot.y = generator.terrain.SampleHeight(foot) + generator.terrain.transform.position.y;
                for (int stripe = 0; stripe < 6; stripe++)
                    Beam(label + " stâlp", foot + Vector3.up * (.25f + stripe * .5f), new Vector3(.12f, .5f, .12f),
                        stripe % 2 == 0 ? color : Color.white, Quaternion.identity);
            }
            Beam(label + " traversă", position + Vector3.up * 3f, new Vector3(5.05f, .12f, .12f), color, Quaternion.LookRotation(direction));
            var sign = new GameObject(label + " indicator"); sign.transform.SetParent(zones.transform);
            sign.transform.position = position + Vector3.up * 3.45f;
            sign.transform.rotation = Quaternion.LookRotation(direction);
            var text = sign.AddComponent<TMPro.TextMeshPro>(); text.text = label; text.fontSize = 9;
            text.fontStyle = TMPro.FontStyles.Bold; text.alignment = TMPro.TextAlignmentOptions.Center;
            text.color = Color.white; text.rectTransform.sizeDelta = new Vector2(6, 1);
            var lineObject = new GameObject(label + " contur"); lineObject.transform.SetParent(zones.transform);
            var line = lineObject.AddComponent<LineRenderer>(); line.sharedMaterial = zoneMaterial;
            line.loop = true; line.positionCount = 64; line.widthMultiplier = .06f; line.generateLightingData = true;
            var properties = new MaterialPropertyBlock(); properties.SetColor("_BaseColor", color); line.SetPropertyBlock(properties);
            for (int i = 0; i < 64; i++)
            {
                float angle = i * Mathf.PI * 2 / 64;
                var point = position + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 2.5f;
                if (generator.terrain) point.y = generator.terrain.SampleHeight(point) + generator.terrain.transform.position.y;
                line.SetPosition(i, point + Vector3.up * .08f);
            }
        }

        void Beam(string name, Vector3 position, Vector3 scale, Color color, Quaternion rotation)
        {
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cube); beam.name = name;
            beam.transform.SetParent(zones.transform); beam.transform.SetPositionAndRotation(position, rotation); beam.transform.localScale = scale;
            Destroy(beam.GetComponent<Collider>());
            var renderer = beam.GetComponent<Renderer>(); renderer.sharedMaterial = zoneMaterial;
            var properties = new MaterialPropertyBlock(); properties.SetColor("_BaseColor", color); renderer.SetPropertyBlock(properties);
        }

        AudioClip Tone(float hz, float duration)
        {
            int rate = 22050; var data = new float[(int)(rate * duration)];
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Sin(2 * Mathf.PI * hz * i / rate) * Mathf.Sin(Mathf.PI * i / data.Length) * .3f;
            var clip = AudioClip.Create("Course feedback", data.Length, 1, rate, false); clip.SetData(data, 0); return clip;
        }
    }
}
