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

    /// <summary>One attempt on the current terrain. Generated is the only terrain lifecycle dependency.</summary>
    [DisallowMultipleComponent]
    public sealed class CourseSession : MonoBehaviour
    {
        public CourseState State { get; private set; }
        public int CompletedCount { get; private set; }
        public double PenaltySeconds { get; private set; }
        public double ElapsedSeconds => State == CourseState.Running ? (Time.timeAsDouble - startedAt) + PenaltySeconds : stoppedAt;
        public IReadOnlyList<double> Splits => splits;
        public Vector3 StartPosition { get; private set; }
        public Vector3 FinishPosition { get; private set; }
        public string Message { get; private set; }
        public bool HasError { get; private set; }
        public bool IsReady => checkpoints.Count == 3;
        public bool CanStartHere => IsReady && InZone(StartPosition);
        public event Action OnReset;
        public event Action OnStarted;
        public event Action OnFinished;
        public event Action OnFailed;
        public event Action OnResetting;
        public event Action<string, double> OnCheckpointValidated;
        public event Action<string, string> OnValidationRejected;

        TrailGenerator generator;
        SurvivalManager survival;
        XROrigin origin;
        Camera playerCamera;
        DayNightCycle cycle;
        readonly List<CheckpointObjective> checkpoints = new List<CheckpointObjective>();
        readonly List<double> splits = new List<double>();
        readonly List<EquipmentPose> equipment = new List<EquipmentPose>();
        Vector3 spawnHead, spawnOrigin;
        Quaternion spawnRotation;
        float initialTimeOfDay;
        double startedAt, stoppedAt;
        bool initialized, resetting;
        string lastRejection;
        GameObject zones;
        Material zoneMaterial;
        AudioSource feedback;
        AudioClip startSound, errorSound, finishSound;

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
            cycle = FindAnyObjectByType<DayNightCycle>();
            if (cycle) initialTimeOfDay = cycle.timeOfDay;
            feedback = gameObject.AddComponent<AudioSource>();
            feedback.playOnAwake = false;
            feedback.spatialBlend = 0;
            feedback.volume = .35f;
            startSound = Tone(700, .12f); errorSound = Tone(180, .16f); finishSound = Tone(1000, .35f);
            if (survival)
            {
                survival.SessionPaused = true;
                survival.OnPlayerDied += HandleDeath;
                survival.OnStateReset += HandleSurvivalReset;
            }
        }
        void OnEnable() { if (generator) generator.Generated += BindCourse; }
        System.Collections.IEnumerator Start()
        {
            if (!initialized && generator && generator.GetComponentsInChildren<CheckpointObjective>().Length == 3) BindCourse();
            gameObject.AddComponent<CourseSessionUI>();
            // Device Simulator / HMD tracking initializes after scene Start callbacks.
            yield return null;
            yield return new WaitForEndOfFrame();
            if(initialized && State==CourseState.Preparing && generator)
            {
                generator.PositionPlayerAtStart();
                spawnHead=playerCamera?playerCamera.transform.position:spawnHead;
                spawnOrigin=origin?origin.transform.position:spawnOrigin;
            }
        }
        void OnDisable()
        {
            if (generator) generator.Generated -= BindCourse;
            foreach (var cp in checkpoints) if (cp) { cp.ValidationPolicy = null; cp.OnValidated.RemoveListener(CheckpointAccepted); }
        }
        void OnDestroy()
        {
            if (survival) { survival.OnPlayerDied -= HandleDeath; survival.OnStateReset -= HandleSurvivalReset; survival.SessionPaused = false; }
            if (zoneMaterial) Destroy(zoneMaterial);
            Destroy(startSound); Destroy(errorSound); Destroy(finishSound);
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
                    equipment.Add(new EquipmentPose { grab = grab, parent = grab.transform.parent, position = grab.transform.localPosition,
                        rotation = grab.transform.localRotation, kinematic = body && body.isKinematic });
                }
            }
            BuildZones();
            initialized = true;
            ResetSession();
        }
        bool AllowCheckpoint(CheckpointObjective objective)
        {
            if (State == CourseState.Running && CompletedCount < checkpoints.Count && checkpoints[CompletedCount] == objective) return true;
            string reason = State == CourseState.Preparing ? "Pornește cursa la START, lângă cabană." :
                State != CourseState.Running ? "Cursa s-a încheiat. Apasă Reia traseul." :
                CompletedCount < 3 ? "Ordine incorectă! Găsește întâi CP" + (CompletedCount + 1) + "." : "Ai toate punctele. Mergi la SOSIRE.";
            Reject(objective.CheckpointId + ":" + reason, reason);
            return false;
        }
        void Reject(string key, string reason)
        {
            Message = reason;
            HasError = true;
            if (lastRejection == key) return;
            lastRejection = key;
            feedback.PlayOneShot(errorSound);
            OnValidationRejected?.Invoke(key.Split(':')[0], reason);
        }
        public void NotifyHazard(string message)
        {
            if (State != CourseState.Running) return;
            Message = message; HasError = true;
        }
        public void AddTimePenalty(double seconds, string reason = null)
        {
            if (State != CourseState.Running || seconds <= 0) return;
            PenaltySeconds += seconds;
            if (!string.IsNullOrWhiteSpace(reason)) { Message = reason; HasError = true; }
        }
        void CheckpointAccepted()
        {
            if (State != CourseState.Running || CompletedCount >= 3 || !checkpoints[CompletedCount].IsCompleted) return;
            splits.Add(ElapsedSeconds);
            CompletedCount++;
            lastRejection = null;
            HasError = false;
            Message = CompletedCount < 3 ? "CP" + CompletedCount + " validat. Urmează CP" + (CompletedCount + 1) + "." :
                "CP3 validat. Mergi la SOSIRE (cercul dublu de pe hartă).";
            OnCheckpointValidated?.Invoke(checkpoints[CompletedCount - 1].CheckpointId, splits[splits.Count - 1]);
        }
        public bool TryStartSession()
        {
            if (State != CourseState.Preparing || !CanStartHere) return false;
            splits.Clear(); CompletedCount = 0; PenaltySeconds = 0; stoppedAt = 0; startedAt = Time.timeAsDouble;
            State = CourseState.Running;
            if (survival) survival.SessionPaused = false;
            foreach (var stumble in FindObjectsByType<PlayerStumbleController>(FindObjectsInactive.Include)) stumble.ResetStumbleState();
            foreach (var obstacle in FindObjectsByType<StumbleLogObstacle>(FindObjectsInactive.Include)) obstacle.ResetObstacle();
            Message = "Cursa a început. Găsește CP1.";
            lastRejection = null;
            HasError = false;
            feedback.PlayOneShot(startSound);
            OnStarted?.Invoke();
            return true;
        }
        public bool TryFinish()
        {
            if (State != CourseState.Running || !InZone(FinishPosition)) return false;
            if (CompletedCount != 3) { Reject("finish", "SOSIRE: găsește întâi CP" + (CompletedCount + 1) + "."); return false; }
            stoppedAt = ElapsedSeconds;
            State = CourseState.Finished;
            if (survival) survival.SessionPaused = true;
            HasError = false;
            Message = "Traseu încheiat! Poți consulta timpii sau relua aceeași cursă.";
            feedback.PlayOneShot(finishSound);
            OnFinished?.Invoke();
            return true;
        }
        void Update()
        {
            if (!initialized || !playerCamera) return;
            if (State == CourseState.Preparing && CanStartHere && Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame) TryStartSession();
            if (State == CourseState.Running && InZone(FinishPosition)) TryFinish();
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
            stoppedAt = ElapsedSeconds; State = CourseState.Failed;
            HasError = true;
            Message = "Încercare încheiată: ai rămas fără viață.";
            survival.SessionPaused = true;
            OnFailed?.Invoke();
        }
        void HandleSurvivalReset() { if (!resetting && initialized) ResetSession(); }
        public void ResetSession()
        {
            if (!initialized || resetting) return;
            resetting = true;
            OnResetting?.Invoke();
            State = CourseState.Preparing; CompletedCount = 0; PenaltySeconds = 0; splits.Clear(); startedAt = stoppedAt = 0;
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
                        if (selector is UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInteractor hand && hand.isPerformingManualInteraction) hand.EndManualInteraction();
                        else grab.interactionManager.SelectExit(selector, grab);
                grab.transform.SetParent(pose.parent, false);
                grab.transform.localPosition = pose.position;
                grab.transform.localRotation = pose.rotation;
                var body = grab.GetComponent<Rigidbody>();
                if (body) { body.isKinematic = false; body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.isKinematic = pose.kinematic; body.Sleep(); }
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
            if (survival) { survival.ResetSurvivalState(); survival.SessionPaused = true; }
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
            OnReset?.Invoke();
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
            Zone("START", StartPosition, new Color(.15f,.7f,.35f));
            Zone("SOSIRE", FinishPosition, new Color(1f,.5f,.05f));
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
                    Beam(label + " stâlp", foot + Vector3.up * (.25f + stripe * .5f), new Vector3(.12f,.5f,.12f),
                        stripe % 2 == 0 ? color : Color.white, Quaternion.identity);
            }
            Beam(label + " traversă", position + Vector3.up * 3f, new Vector3(5.05f,.12f,.12f), color, Quaternion.LookRotation(direction));
            var sign = new GameObject(label + " indicator"); sign.transform.SetParent(zones.transform);
            sign.transform.position = position + Vector3.up * 3.45f;
            sign.transform.rotation = Quaternion.LookRotation(direction);
            var text = sign.AddComponent<TMPro.TextMeshPro>(); text.text = label; text.fontSize = 9;
            text.fontStyle = TMPro.FontStyles.Bold; text.alignment = TMPro.TextAlignmentOptions.Center;
            text.color = Color.white; text.rectTransform.sizeDelta = new Vector2(6,1);
            var lineObject = new GameObject(label + " contur"); lineObject.transform.SetParent(zones.transform);
            var line = lineObject.AddComponent<LineRenderer>(); line.sharedMaterial = zoneMaterial;
            line.loop = true; line.positionCount = 64; line.widthMultiplier = .06f; line.generateLightingData = true;
            var properties = new MaterialPropertyBlock(); properties.SetColor("_BaseColor",color); line.SetPropertyBlock(properties);
            for (int i = 0; i < 64; i++)
            {
                float angle = i * Mathf.PI * 2 / 64;
                var point = position + new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*2.5f;
                if (generator.terrain) point.y = generator.terrain.SampleHeight(point) + generator.terrain.transform.position.y;
                line.SetPosition(i,point + Vector3.up*.08f);
            }
        }
        void Beam(string name, Vector3 position, Vector3 scale, Color color, Quaternion rotation)
        {
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cube); beam.name = name;
            beam.transform.SetParent(zones.transform); beam.transform.SetPositionAndRotation(position,rotation); beam.transform.localScale = scale;
            Destroy(beam.GetComponent<Collider>());
            var renderer = beam.GetComponent<Renderer>(); renderer.sharedMaterial = zoneMaterial;
            var properties = new MaterialPropertyBlock(); properties.SetColor("_BaseColor",color); renderer.SetPropertyBlock(properties);
        }
        AudioClip Tone(float hz, float duration)
        {
            int rate = 22050; var data = new float[(int)(rate * duration)];
            for (int i=0;i<data.Length;i++) data[i] = Mathf.Sin(2*Mathf.PI*hz*i/rate) * Mathf.Sin(Mathf.PI*i/data.Length) * .3f;
            var clip = AudioClip.Create("Course feedback", data.Length, 1, rate, false); clip.SetData(data,0); return clip;
        }
    }
}
