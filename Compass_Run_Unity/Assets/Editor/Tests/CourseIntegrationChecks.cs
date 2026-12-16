using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CompassRun.Course;
using CompassRun.Checkpoints;
using CompassRun.Survival;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Runs the actual scene and XR selection APIs, without requiring test-only runtime dependencies.
public static class CourseIntegrationChecks
{
    static readonly List<string> report = new List<string>();
    static int stage; static double waitUntil; static double firstTime;
    static Vector3 boardPosition; static Quaternion boardRotation;
    static Color32[] storedMapPixels;
    static UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader.InputSourceMode selectMode;
    static XRGrabInteractable[] gripItems;
    static XRBaseInputInteractor[] gripHands;
    static int gripIndex;
    static XRGrabInteractable gripItem;
    static Vector3 gripPosition; static Quaternion gripRotation;
    static bool gripKinematic, gripGravity;
    static UnityEngine.InputSystem.Keyboard testKeyboard, previousKeyboard;
    static void PressTestKey(UnityEngine.InputSystem.Key key)
    {
        previousKeyboard=UnityEngine.InputSystem.Keyboard.current;
        testKeyboard=UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>("Course integration keyboard");
        UnityEngine.InputSystem.InputSystem.QueueStateEvent(testKeyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(key));
    }
    static void ClearTestKeyboard()
    {
        if(testKeyboard!=null){UnityEngine.InputSystem.InputSystem.RemoveDevice(testKeyboard);testKeyboard=null;}
        if(previousKeyboard!=null&&previousKeyboard.added)previousKeyboard.MakeCurrent();previousKeyboard=null;
    }
    static CourseSession session; static XRGrabInteractable ring; static CheckpointObjective[] cps;
    const string ReportPath = "/tmp/compass-course-checks.txt";
    [MenuItem("Tools/Compass Run/Run Course Integration Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorSceneManager.GetActiveScene().isDirty) {Debug.LogWarning("Stop Play and save the scene before course checks.");return;}
        EditorSceneManager.OpenScene("Assets/Scenes/SimulareVR.unity");
        report.Clear();stage=0;SessionState.SetBool("CourseGripOnly",false);SessionState.SetBool("CourseChecksActive",true);
        EditorApplication.playModeStateChanged -= State;EditorApplication.playModeStateChanged += State;
        EditorApplication.isPaused=false;EditorApplication.isPlaying=true;
    }
    [MenuItem("Tools/Compass Run/Run Grip Interaction Checks")]
    public static void RunGripOnly(){Run();SessionState.SetBool("CourseGripOnly",true);}

    [MenuItem("Tools/Compass Run/Verify Score Formula & Edge Cases")]
    public static void VerifyScoreFormulaEdgeCases()
    {
        // 1. 0 incidente, 3/3 CP + SOSIRE => 600
        var clean = new CourseScoreBreakdown(3, 3, 100, true, 300, 0, 50, 0, 25);
        if (clean.FinalScore != 600 || clean.CheckpointPoints != 300 || clean.FinishBonusPoints != 300)
            throw new Exception("Clean finish formula mismatch: " + clean.FinalScore);

        // 2. Exemplul standard: 3/3 CP (+300), SOSIRE (+300), 1 greșeală (-50), 2 împiedicări (-50) => 500
        var mixed = new CourseScoreBreakdown(3, 3, 100, true, 300, 1, 50, 2, 25);
        if (mixed.FinalScore != 500 || mixed.MistakePenaltyTotal != 50 || mixed.StumblePenaltyTotal != 50)
            throw new Exception("Mixed incident formula mismatch: " + mixed.FinalScore);

        // 3. Multe penalizări => clamp la 0 (niciodată scor negativ)
        var clamped = new CourseScoreBreakdown(3, 3, 100, true, 300, 10, 50, 10, 25);
        if (clamped.FinalScore != 0)
            throw new Exception("Negative score not clamped to 0: " + clamped.FinalScore);

        // 4. Fără finalizare (doar 2/3 CP, 1 greșeală) => 200 - 50 = 150
        var partial = new CourseScoreBreakdown(2, 3, 100, false, 300, 1, 50, 0, 25);
        if (partial.FinalScore != 150 || partial.FinishBonusPoints != 0)
            throw new Exception("Partial score formula mismatch: " + partial.FinalScore);

        // 5. Formatare mm:ss
        if (CourseSessionUI.FormatMinutesSeconds(0) != "00:00" ||
            CourseSessionUI.FormatMinutesSeconds(65.9) != "01:05" ||
            CourseSessionUI.FormatMinutesSeconds(754.2) != "12:34")
            throw new Exception("FormatMinutesSeconds mismatch.");

        Debug.Log("[CompassRun] VerifyScoreFormulaEdgeCases PASSED (0 incidente=600, 1G+2I=500, clamp=0, partial=150, mm:ss OK).");
    }
    static void State(PlayModeStateChange state)
    {
        if(state==PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("CourseChecksActive",false)){EditorApplication.update-=Tick;EditorApplication.update+=Tick;stage=SessionState.GetBool("CourseGripOnly",false)?-1:0;}
        if(state==PlayModeStateChange.ExitingPlayMode){EditorApplication.update-=Tick;ClearTestKeyboard();}
    }
    [InitializeOnLoadMethod] static void Subscribe(){EditorApplication.playModeStateChanged-=State;EditorApplication.playModeStateChanged+=State;}
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);report.Add("PASS "+name);}
    static void Move(Vector3 p)
    {
        var camera=Camera.main;var origin=UnityEngine.Object.FindAnyObjectByType<XROrigin>();
        var delta=p+Vector3.up*1.6f-camera.transform.position;origin.transform.position+=delta;Physics.SyncTransforms();
    }
    static void ReleaseGrab(IXRSelectInteractor selector, XRGrabInteractable grab)
    {
        if(selector is XRBaseInteractor hand&&hand.isPerformingManualInteraction)hand.EndManualInteraction();
        else grab.interactionManager.SelectExit(selector,grab);
    }
    static void Release(){foreach(var selector in ring.interactorsSelecting.ToArray())ReleaseGrab(selector,ring);}
    static void Select(int index)
    {
        Release();ring.transform.position=cps[index].transform.position;
        var socket=cps[index].GetComponent<RingSocketInteractor>();
        socket.interactionManager.SelectEnter((IXRSelectInteractor)socket,(IXRSelectInteractable)ring);
    }
    static void Tick()
    {
        if(EditorApplication.isPaused||!EditorApplication.isPlaying||Time.timeSinceLevelLoad<4||EditorApplication.timeSinceStartup<waitUntil)return;
        try
        {
            if(stage==-1)
            {
                session=UnityEngine.Object.FindAnyObjectByType<CourseSession>();Check(session&&session.IsReady,"scene ready for direct grip checks");
                session.ResetSession();Move(session.StartPosition);
                gripItems=UnityEngine.Object.FindObjectsByType<XRGrabInteractable>().OrderBy(g=>g.name).ToArray();
                var inventory=UnityEngine.Object.FindAnyObjectByType<VRInventory>();
                gripHands=new[]{(XRBaseInputInteractor)inventory.rightHandInteractor,(XRBaseInputInteractor)inventory.leftHandInteractor};
                gripIndex=0;waitUntil=EditorApplication.timeSinceStartup+1;stage=29;return;
            }
            if(stage==0)
            {
                session=UnityEngine.Object.FindAnyObjectByType<CourseSession>();Check(session&&session.IsReady,"scene has ready course with three generated checkpoints");
                var journal=UnityEngine.Object.FindAnyObjectByType<CompassRun.Scenario.ReactionJournal>();
                if(journal)journal.OutputDirectoryOverride=Path.Combine(Application.temporaryCachePath,"CourseChecks",Guid.NewGuid().ToString("N"));
                var gen=UnityEngine.Object.FindAnyObjectByType<TrailGenerator>();
                var head=Camera.main.transform.position;var delta=head-session.StartPosition;delta.y=0;
                Check(delta.magnitude<.15f,"actual tracked head starts inside the start zone");
                var cabinDelta=session.StartPosition-gen.firstCheckpointCabin.position;cabinDelta.y=0;
                Check(cabinDelta.magnitude<=12f&&gen.IsStartPositionClear(session.StartPosition),"start is near the cabin and outside solid colliders");
                var cabinRenderers=gen.firstCheckpointCabin.GetComponentsInChildren<Renderer>();
                var cabinBounds=cabinRenderers[0].bounds;foreach(var renderer in cabinRenderers)cabinBounds.Encapsulate(renderer.bounds);
                var nearest=cabinBounds.ClosestPoint(new Vector3(session.StartPosition.x,cabinBounds.center.y,session.StartPosition.z));
                var cabinVisualDelta=nearest-session.StartPosition;cabinVisualDelta.y=0;
                Check(cabinVisualDelta.magnitude<=10f,"spawn is near the visible cabin geometry, not only its pivot");
                var cameraTransform=Camera.main.transform;var savedLocal=cameraTransform.localPosition;
                cameraTransform.localPosition+=new Vector3(7,0,9);gen.PositionPlayerAtStart();
                delta=cameraTransform.position-session.StartPosition;delta.y=0;
                Check(delta.magnitude<.15f,"spawn compensates for nonzero simulator head offset");
                cameraTransform.localPosition=savedLocal;gen.PositionPlayerAtStart();
                cps=UnityEngine.Object.FindObjectsByType<CheckpointObjective>().OrderBy(c=>c.CheckpointId).ToArray();
                ring=UnityEngine.Object.FindAnyObjectByType<CheckpointRing>().GetComponent<XRGrabInteractable>();
                var board=session.GetComponentsInChildren<Canvas>(true).First(c=>c.name=="Course Start Station");boardPosition=board.transform.position;boardRotation=board.transform.rotation;
                Check(session.State==CourseState.Preparing&&session.ElapsedSeconds==0,"timer waits for explicit start");
                Check(!cps[0].GetComponent<RingSocketInteractor>().CanSelect((IXRSelectInteractable)ring),"checkpoint blocked before start");
                Check(!UnityEngine.Object.FindAnyObjectByType<FogManager>().cp1Validat,"fog is not armed during preparation");
                Move(session.FinishPosition);Check(!session.TryStartSession(),"start rejected outside cabin zone");
                Move(session.StartPosition);Check(session.TryStartSession(),"start accepted in start zone");
                Check(!session.TryStartSession(),"second start does not restart timer");
                Check(!cps[1].GetComponent<RingSocketInteractor>().CanSelect((IXRSelectInteractable)ring)&&!cps[1].IsCompleted,"CP2 blocked before CP1");
                Check(session.Message.Contains("CP1"),"wrong-order feedback names required checkpoint");
                Move(session.FinishPosition);Check(!session.TryFinish(),"early finish rejected");
                firstTime=session.ElapsedSeconds;waitUntil=EditorApplication.timeSinceStartup+.3;stage=1;return;
            }
            if(stage==1)
            {
                Check(session.ElapsedSeconds>firstTime,"clock advances while running");
                Select(0);Check(cps[0].IsCompleted&&session.CompletedCount==1&&session.Splits.Count==1,"real XR selection validates CP1 once");
                Check(UnityEngine.Object.FindAnyObjectByType<FogManager>().cp1Validat,"valid CP1 arms fog");
                Check(cps[0].GetComponent<AudioSource>().isPlaying,"checkpoint validation plays confirmation sound");
                waitUntil=EditorApplication.timeSinceStartup+.3;stage=11;return;
            }
            if(stage==11)
            {
                Check(ring.interactorsSelecting.Contains(cps[0].GetComponent<RingSocketInteractor>()),"validated ring remains attached across XR updates");
                Check(!cps[2].GetComponent<RingSocketInteractor>().CanSelect((IXRSelectInteractable)ring),"CP3 blocked before CP2");
                Select(1);Select(2);Check(session.CompletedCount==3&&session.Splits.Count==3,"CP1 CP2 CP3 produce three ordered split times");
                Check(session.Splits[0]<=session.Splits[1]&&session.Splits[1]<=session.Splits[2],"splits use cumulative monotonic clock");
                Check(session.State==CourseState.Running,"CP3 alone does not finish course");
                Move(session.FinishPosition);Check(session.TryFinish(),"finish accepted after all checkpoints");
                Check(!session.TryFinish(),"finish is idempotent");
                firstTime=session.ElapsedSeconds;waitUntil=EditorApplication.timeSinceStartup+.3;stage=2;return;
            }
            if(stage==2)
            {
                var resultCanvas=session.GetComponentsInChildren<UnityEngine.Canvas>(true).First(c=>c.name=="Course Results");
                Check(resultCanvas.gameObject.activeInHierarchy,"results sheet appears after finishing");
                var resultTexts=resultCanvas.GetComponentsInChildren<TMPro.TMP_Text>();
                Check(resultTexts.Any(t=>t.text.Contains("Sosire")&&t.text.Contains("CP3")),"results contain every sector including final leg");
                Check(resultTexts.Any(t=>t.text.Contains("Scor final")),"results contain explicit score breakdown");
                Check(resultTexts.Any(t=>t.text.Contains("ml (")&&t.text.Contains("L)")),"results contain water consumption stats");
                Check(resultTexts.Any(t=>t.text.Contains("/ 5")&&t.text.Contains("%")),"results contain final hydration stats");
                Check(session.ElapsedSeconds==firstTime,"result clock is frozen");
                var survival=UnityEngine.Object.FindAnyObjectByType<SurvivalManager>();
                survival.SetHealth(0);
                Check(!survival.IsDead&&session.State==CourseState.Finished,"player cannot die while reading finished results");
                survival.SetHunger(0);survival.TakeDamage(2);
                var map=UnityEngine.Object.FindAnyObjectByType<HandheldTrailMap>();var before=map.MapTexture.GetPixels32();
                UnityEngine.Object.FindAnyObjectByType<FogManager>().PornesteCeataCuIntarziere();
                session.ResetSession();
                Check(session.State==CourseState.Preparing&&session.CompletedCount==0&&session.Splits.Count==0&&session.ElapsedSeconds==0&&session.MistakeCount==0&&session.StumbleCount==0&&session.WaterConsumedMl==0f&&session.CurrentScore==0,"reset clears course progress, clock, score, incidents and water stats");
                Check(cps.All(c=>!c.IsCompleted),"reset clears every checkpoint");
                Check(!before.SequenceEqual(map.MapTexture.GetPixels32()),"reset redraws uncompleted map markers");
                Check(survival.CurrentHealth==survival.MaxHealth&&survival.CurrentHunger==survival.MaxHunger&&survival.CurrentStamina==survival.MaxStamina,"reset restores all survival resources");
                Check(!ring.isSelected,"reset releases ring from XR socket");
                Check(session.CanStartHere,"reset returns HMD to start zone");
                var fog=UnityEngine.Object.FindAnyObjectByType<FogManager>();Check(!fog.cp1Validat&&Mathf.Approximately(RenderSettings.fogDensity,fog.densitateNormala),"reset restores fog and clears armed hazard");
                firstTime=survival.CurrentHunger;
                waitUntil=EditorApplication.timeSinceStartup+2.4;stage=3;return;
            }
            if(stage==3)
            {
                var survival=UnityEngine.Object.FindAnyObjectByType<SurvivalManager>();
                var fog=UnityEngine.Object.FindAnyObjectByType<FogManager>();
                Check(Mathf.Approximately(RenderSettings.fogDensity,fog.densitateNormala),"reset cancels delayed fog coroutine");
                Check(survival.SessionPaused&&survival.CurrentHunger==firstTime,"preparation pauses survival consumption");
                Check(session.TryStartSession(),"second attempt can start");survival.SetHealth(0);
                Check(session.State==CourseState.Failed,"death ends current attempt");
                session.ResetSession();Check(session.State==CourseState.Preparing&&!survival.IsDead,"reset after death recovers session");
                var buttons=session.GetComponentsInChildren<UnityEngine.UI.Button>(true);
                buttons.First(b=>b.name=="Începe cursa").onClick.Invoke();Check(session.State==CourseState.Running,"start station button starts session");
                waitUntil=EditorApplication.timeSinceStartup+.3;stage=4;return;
            }
            if(stage==4)
            {
                var origin=UnityEngine.Object.FindAnyObjectByType<XROrigin>();origin.transform.rotation*=Quaternion.Euler(0,30,0);
                waitUntil=EditorApplication.timeSinceStartup+.3;stage=5;return;
            }
            if(stage==5)
            {
                var board=session.GetComponentsInChildren<Canvas>(true).First(c=>c.name=="Course Start Station");
                Check(board.gameObject.activeInHierarchy&&Vector3.Distance(board.transform.position,boardPosition)<.01f&&Quaternion.Angle(board.transform.rotation,boardRotation)<.1f,"start board remains fixed after movement reset and head turn");
                var hud=session.GetComponentsInChildren<Canvas>(true).First(c=>c.name=="Course Race HUD");var viewport=Camera.main.WorldToViewportPoint(hud.transform.position);
                Check(viewport.x>.65f&&viewport.x<1f&&viewport.y>.65f&&viewport.y<1f,"race timer occupies top-right corner relative to current view");
                var buttons=session.GetComponentsInChildren<UnityEngine.UI.Button>(true);
                var restart=buttons.First(b=>b.name=="Începe cursa");
                var point=Camera.main.WorldToScreenPoint(restart.GetComponent<RectTransform>().TransformPoint(restart.GetComponent<RectTransform>().rect.center));
                var pointer=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current){position=point};
                var hits=new List<UnityEngine.EventSystems.RaycastResult>();UnityEngine.EventSystems.EventSystem.current.RaycastAll(pointer,hits);
                Check(hits.Count>0&&hits[0].gameObject==restart.gameObject,"mouse raycast reaches the fixed cabin panel");
                buttons.First(b=>b.name=="Începe cursa").onClick.Invoke();
                var confirmation=session.GetComponentsInChildren<UnityEngine.Canvas>(true).First(c=>c.name=="Course Restart Confirmation");
                Check(confirmation.gameObject.activeInHierarchy,"restart requires explicit in-game confirmation");
                buttons.First(b=>b.name=="Continuă cursa").onClick.Invoke();Check(!confirmation.gameObject.activeSelf&&session.State==CourseState.Running,"cancel restart preserves the attempt");
                buttons.First(b=>b.name=="Începe cursa").onClick.Invoke();buttons.First(b=>b.name=="Reia de la start").onClick.Invoke();
                Check(session.State==CourseState.Preparing&&!confirmation.gameObject.activeSelf,"confirmed restart returns to preparation");
                var generator=UnityEngine.Object.FindAnyObjectByType<TrailGenerator>();
                foreach(int seed in new[]{13,42,1125})
                {
                    generator.seed=seed;generator.Generate();
                    var offset=session.StartPosition-generator.firstCheckpointCabin.position;offset.y=0;
                    Check(session.CanStartHere&&offset.magnitude<=12f&&generator.IsStartPositionClear(session.StartPosition),"seed "+seed+": clear tracked spawn next to cabin");
                    var map=UnityEngine.Object.FindAnyObjectByType<HandheldTrailMap>();
                    offset=map.transform.position-session.StartPosition;offset.y=0;
                    Check(offset.magnitude<15f,"seed "+seed+": equipment follows cabin after regeneration");
                }
                var cycle=UnityEngine.Object.FindAnyObjectByType<DayNightCycle>();cycle.advanceTime=false;cycle.timeOfDay=12;cycle.ApplyTimeOfDay();
                session.TryStartSession();cps=UnityEngine.Object.FindObjectsByType<CheckpointObjective>().OrderBy(c=>c.CheckpointId).ToArray();Select(0);
                Move(UnityEngine.Object.FindAnyObjectByType<CompassRun.Scenario.ScenarioCoordinator>().PositionOnLeg(.6f));
                waitUntil=EditorApplication.timeSinceStartup+5.5;stage=6;return;
            }
            if(stage==6)
            {
                var storm=UnityEngine.Object.FindAnyObjectByType<StormManager>();
                Check(storm&&storm.cp1Validat&&storm.IsStormActive,"validated CP1 and course progress trigger storm: active="+storm.IsStormActive+" armed="+storm.cp1Validat+" finished="+storm.IsHazardFinished+" state="+session.State+" player="+storm.jucator.position+" cp1="+storm.cp1.position+" cp2="+storm.cp2.position);
                Check(storm.sistemPloaie&&storm.sistemPloaie.isPlaying&&RenderSettings.skybox==storm.skyboxFurtuna,"storm starts rain and overcast sky");
                Check(storm.audioPloaie&&storm.audioPloaie.isPlaying&&storm.sunetTunet&&storm.audioTunet,"storm has playing rain audio and connected thunder");
                firstTime=UnityEngine.Object.FindAnyObjectByType<DayNightCycle>().sun.intensity;
                waitUntil=EditorApplication.timeSinceStartup+.4;stage=7;return;
            }
            if(stage==7)
            {
                var cycle=UnityEngine.Object.FindAnyObjectByType<DayNightCycle>();
                Check(firstTime>.01&&Mathf.Abs(cycle.sun.intensity-(float)firstTime)<.001f,"storm lighting stays stable across frames");
                Move(cps[1].transform.position);waitUntil=EditorApplication.timeSinceStartup+.3;stage=8;return;
            }
            if(stage==8)
            {
                var storm=UnityEngine.Object.FindAnyObjectByType<StormManager>();var cycle=UnityEngine.Object.FindAnyObjectByType<DayNightCycle>();
                Check(!storm.IsStormActive&&storm.IsHazardFinished&&!storm.sistemPloaie.isPlaying,"CP2 shelter stops storm and rain");
                Check(RenderSettings.skybox!=storm.skyboxFurtuna&&Mathf.Abs(cycle.sun.intensity-cycle.daylightIntensity)<.001f,"shelter restores current daylight and sky");
                session.ResetSession();
                Check(!storm.cp1Validat&&!storm.IsHazardFinished&&!storm.IsStormActive,"course reset rearms storm with clean state");
                waitUntil=EditorApplication.timeSinceStartup+.3;stage=81;return;
            }
            if(stage==81)
            {
                Check(session.TryStartSession(),"weather replay starts at cabin: "+Camera.main.transform.position+" start="+session.StartPosition);Select(0);Check(cps[0].IsCompleted,"weather replay validates CP1");Move(UnityEngine.Object.FindAnyObjectByType<CompassRun.Scenario.ScenarioCoordinator>().PositionOnLeg(.6f));
                waitUntil=EditorApplication.timeSinceStartup+5.5;stage=9;return;
            }
            if(stage==9)
            {
                var storm=UnityEngine.Object.FindAnyObjectByType<StormManager>();
                Check(storm.IsStormActive,"storm triggers again on second attempt");
                session.ResetSession();waitUntil=EditorApplication.timeSinceStartup+.3;stage=10;return;
            }
            if(stage==10)
            {
                var storm=UnityEngine.Object.FindAnyObjectByType<StormManager>();
                Check(!storm.IsStormActive&&!storm.sistemPloaie.isPlaying&&RenderSettings.skybox!=storm.skyboxFurtuna,"reset during storm clears effects and restores sky");
                var inventory=UnityEngine.Object.FindAnyObjectByType<VRInventory>();
                Check(inventory&&inventory.hotbarUI&&inventory.OccupiedCount==0,"inventory starts with one empty hotbar");
                Check(inventory.equipAction.action.bindings.Any(b=>b.path=="<Keyboard>/f1")&&inventory.nextItemAction.action.bindings.Any(b=>b.path=="<Keyboard>/f3")&&inventory.storeAction.action.type==UnityEngine.InputSystem.InputActionType.Button,"inventory controls avoid simulator grab and mode keys");
                var map=UnityEngine.Object.FindAnyObjectByType<HandheldTrailMap>();var grab=map.GetComponent<XRGrabInteractable>();
                var hand=inventory.rightHandInteractor;
                hand.interactionManager.SelectEnter(hand,(IXRSelectInteractable)grab);
                Check(inventory.TryStoreHeldItem()&&inventory.IsStored(grab)&&!grab.gameObject.activeSelf&&inventory.OccupiedCount==1,"real XR-held map stores in inventory");
                PressTestKey(UnityEngine.InputSystem.Key.F1);
                waitUntil=EditorApplication.timeSinceStartup+.3;stage=20;return;
            }
            if(stage==20)
            {
                var inventory=UnityEngine.Object.FindAnyObjectByType<VRInventory>();var map=UnityEngine.Object.FindAnyObjectByType<HandheldTrailMap>();
                Check(map.GetComponent<XRGrabInteractable>().isSelected,"F1 keyboard binding equips map and holds it across XR updates");ClearTestKeyboard();
                Check(map.MapTexture&&map.GetComponentsInChildren<Renderer>().Any(r=>r.enabled),"equipped map keeps generated terrain texture");
                Check(inventory.TryStoreHeldItem(),"equipped map can be stored again");
                storedMapPixels=map.MapTexture.GetPixels32();
                Check(session.TryStartSession(),"inventory equip does not accidentally start course");Select(0);
                Check(inventory.TryEquipSelectedSlot(),"map can be retrieved after validating checkpoint while stored");
                Check(!storedMapPixels.SequenceEqual(map.MapTexture.GetPixels32()),"map redraws checkpoint progress after retrieval");
                var button=inventory.hotbarUI.GetComponentInChildren<UnityEngine.UI.Button>();
                var canvas=button.GetComponentInParent<Canvas>();
                Check(canvas.GetComponent<UnityEngine.UI.GraphicRaycaster>()&&canvas.GetComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>(),"inventory supports mouse and XR UI raycasters");
                var point=Camera.main.WorldToScreenPoint(button.GetComponent<RectTransform>().TransformPoint(button.GetComponent<RectTransform>().rect.center));
                var pointer=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current){position=point};
                var hits=new List<UnityEngine.EventSystems.RaycastResult>();UnityEngine.EventSystems.EventSystem.current.RaycastAll(pointer,hits);
                Check(hits.Count>0&&hits[0].gameObject.GetComponentInParent<CompassRun.Inventory.InventorySlotView>(),"mouse raycast reaches inventory slot at bottom of view");
                var hand=(XRBaseInputInteractor)inventory.rightHandInteractor;
                selectMode=hand.selectInput.inputSourceMode;
                hand.selectInput.inputSourceMode=UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader.InputSourceMode.ManualValue;
                hand.selectInput.manualPerformed=true;
                waitUntil=EditorApplication.timeSinceStartup+.2;stage=201;return;
            }
            if(stage==201)
            {
                var inventory=UnityEngine.Object.FindAnyObjectByType<VRInventory>();var hand=(XRBaseInputInteractor)inventory.rightHandInteractor;
                Check(hand.hasSelection&&hand.isPerformingManualInteraction,"equipped item remains held when player presses physical grip");
                hand.selectInput.manualPerformed=false;waitUntil=EditorApplication.timeSinceStartup+.3;stage=202;return;
            }
            if(stage==202)
            {
                var inventory=UnityEngine.Object.FindAnyObjectByType<VRInventory>();var hand=(XRBaseInputInteractor)inventory.rightHandInteractor;
                Check(!hand.hasSelection&&!hand.isPerformingManualInteraction,"releasing physical grip drops equipped item and clears manual XR state");
                hand.selectInput.inputSourceMode=selectMode;
                waitUntil=EditorApplication.timeSinceStartup+.2;stage=21;return;
            }
            if(stage==21)
            {
                var inventory=UnityEngine.Object.FindAnyObjectByType<VRInventory>();
                Check(inventory.OccupiedCount==0,"dropping item frees inventory slot");
                var map=UnityEngine.Object.FindAnyObjectByType<HandheldTrailMap>();var grab=map.GetComponent<XRGrabInteractable>();
                inventory.rightHandInteractor.interactionManager.SelectEnter(inventory.rightHandInteractor,(IXRSelectInteractable)grab);
                Check(inventory.TryStoreHeldItem(),"map can be stored after a drop");
                session.ResetSession();
                Check(inventory.OccupiedCount==0&&grab.gameObject.activeSelf&&!grab.isSelected,"course reset empties inventory and reactivates stored equipment");
                var offset=grab.transform.position-session.StartPosition;offset.y=0;
                Check(offset.magnitude<15&&session.CanStartHere,"inventory reset returns equipment and player to cabin");
                waitUntil=EditorApplication.timeSinceStartup+.3;stage=22;return;
            }
            if(stage==22)
            {
                var inventory=UnityEngine.Object.FindAnyObjectByType<VRInventory>();
                var hand=inventory.rightHandInteractor;hand.interactionManager.SelectEnter(hand,(IXRSelectInteractable)ring);
                Check(inventory.TryStoreHeldItem()&&inventory.TryEquipSelectedSlot(),"checkpoint ring can be stored and equipped");
                Check(session.TryStartSession(),"course starts with equipped checkpoint ring");Select(0);
                waitUntil=EditorApplication.timeSinceStartup+.4;stage=23;return;
            }
            if(stage==23)
            {
                var inventory=UnityEngine.Object.FindAnyObjectByType<VRInventory>();
                Check(cps[0].IsCompleted&&ring.isSelected&&inventory.OccupiedCount==0,"socket validation frees ring inventory slot while keeping ring installed");
                session.ResetSession();
                waitUntil=EditorApplication.timeSinceStartup+.3;stage=24;return;
            }
            if(stage==24)
            {
                var map=UnityEngine.Object.FindAnyObjectByType<HandheldTrailMap>();var inventoryForMap=UnityEngine.Object.FindAnyObjectByType<VRInventory>();
                var mapGrab=map.GetComponent<XRGrabInteractable>();inventoryForMap.rightHandInteractor.interactionManager.SelectEnter(inventoryForMap.rightHandInteractor,(IXRSelectInteractable)mapGrab);
                int generation=map.GenerationCount;Check(inventoryForMap.TryStoreHeldItem(),"paper map stores before terrain regeneration");
                var generator=UnityEngine.Object.FindAnyObjectByType<TrailGenerator>();generator.seed=9207;generator.Generate();
                Check(map.gameObject.activeSelf&&map.GenerationCount>generation,"regenerating course rebuilds cached paper even when stored in inventory");
                var bottle=UnityEngine.Object.FindAnyObjectByType<WaterBottle>();var survival=UnityEngine.Object.FindAnyObjectByType<SurvivalManager>();
                Check(bottle&&UnityEngine.Object.FindAnyObjectByType<ThirstHUDController>(),"scene contains water bottle and hydration HUD");
                Check(new SerializedObject(bottle).FindProperty("pcDrinkKey").intValue==(int)UnityEngine.InputSystem.Key.F4,"serialized bottle binding matches F4 drink hint");
                Check(Mathf.Approximately(bottle.CurrentVolumeMl,1500)&&survival.CurrentThirst==survival.MaxThirst,"preparation starts fully hydrated with full 1.5L bottle");
                Check(!bottle.TryDrinkSip(),"preparation blocks drinking and resource consumption");
                Check(session.TryStartSession(),"hydration tests start real course");
                survival.SetThirst(1);float volume=bottle.CurrentVolumeMl;float hydration=survival.CurrentThirst;
                Check(bottle.TryDrinkSip()&&Mathf.Abs(bottle.CurrentVolumeMl-(volume-200))<.01f&&Mathf.Abs(survival.CurrentThirst-(hydration+2f/3f))<.001f,"200ml sip restores exactly two thirds hydration unit");
                Check(!bottle.TryDrinkSip(),"drinking cooldown prevents repeated consumption in same frame");
                bottle.RefillBottle();survival.SetThirst(survival.MaxThirst);
                Check(!bottle.TryDrinkSip()&&bottle.CurrentVolumeMl==bottle.MaxVolumeMl,"full hydration never wastes bottle water");
                bottle.RefillBottle();survival.SetThirst(survival.MaxThirst-.25f);
                Check(bottle.TryDrinkSip()&&Mathf.Abs(bottle.CurrentVolumeMl-1425)<.01f&&survival.CurrentThirst==survival.MaxThirst,"partial final sip consumes only missing 75ml");
                bottle.RefillBottle();survival.SetThirst(0);
                for(int i=0;i<8;i++)bottle.DebugDrinkSip();
                Check(bottle.IsEmpty&&Mathf.Abs(survival.CurrentThirst-survival.MaxThirst)<.001f,"eight sips empty 1.5L bottle and refill five hydration units");
                survival.SetThirst(1);bottle.DebugDrinkSip();
                Check(bottle.IsEmpty&&survival.CurrentThirst==1,"empty bottle cannot restore hydration");
                session.ResetSession();session.TryStartSession();survival.SetThirst(1);
                var inventory=UnityEngine.Object.FindAnyObjectByType<VRInventory>();var grab=bottle.GetComponent<XRGrabInteractable>();
                inventory.rightHandInteractor.interactionManager.SelectEnter(inventory.rightHandInteractor,(IXRSelectInteractable)grab);
                ((IXRActivateInteractable)grab).OnActivated(new UnityEngine.XR.Interaction.Toolkit.ActivateEventArgs{interactableObject=grab});
                Check(bottle.CurrentVolumeMl<1500&&survival.CurrentThirst>1,"controller Activate drinks from held bottle");
                Check(inventory.TryStoreHeldItem()&&inventory.IsStored(grab),"water bottle stores in inventory");
                session.ResetSession();
                Check(grab.gameObject.activeSelf&&bottle.CurrentVolumeMl==bottle.MaxVolumeMl&&survival.CurrentThirst==survival.MaxThirst,"restart restores stored bottle volume and player hydration");
                waitUntil=EditorApplication.timeSinceStartup+.3;stage=25;return;
            }
            if(stage==25)
            {
                var bottle=UnityEngine.Object.FindAnyObjectByType<WaterBottle>();var body=bottle.GetComponent<Rigidbody>();
                Check(body.isKinematic&&!body.useGravity,"reset bottle stays frozen on table after XR detach update");
                var offset=bottle.transform.position-session.StartPosition;offset.y=0;
                Check(offset.magnitude<15,"water bottle follows cabin and start zone");
                var inventory=UnityEngine.Object.FindAnyObjectByType<VRInventory>();var grab=bottle.GetComponent<XRGrabInteractable>();
                inventory.rightHandInteractor.interactionManager.SelectEnter(inventory.rightHandInteractor,(IXRSelectInteractable)grab);
                session.TryStartSession();UnityEngine.Object.FindAnyObjectByType<SurvivalManager>().SetThirst(1);
                PressTestKey(UnityEngine.InputSystem.Key.F4);
                waitUntil=EditorApplication.timeSinceStartup+.2;stage=251;return;
            }
            if(stage==251)
            {
                var bottle=UnityEngine.Object.FindAnyObjectByType<WaterBottle>();
                Check(bottle.CurrentVolumeMl<bottle.MaxVolumeMl,"F4 keyboard input drinks from held bottle");ClearTestKeyboard();
                var grab=bottle.GetComponent<XRGrabInteractable>();foreach(var selector in grab.interactorsSelecting.ToArray())ReleaseGrab(selector,grab);
                waitUntil=EditorApplication.timeSinceStartup+.2;stage=26;return;
            }
            if(stage==26)
            {
                var bottle=UnityEngine.Object.FindAnyObjectByType<WaterBottle>();var body=bottle.GetComponent<Rigidbody>();
                Check(!body.isKinematic&&body.useGravity,"released bottle uses dynamic gravity");
                session.ResetSession();
                var survival=UnityEngine.Object.FindAnyObjectByType<SurvivalManager>();
                var config=new SerializedObject(survival);config.FindProperty("dehydrationDamageSeconds").floatValue=1;config.ApplyModifiedPropertiesWithoutUndo();
                survival.SetThirst(0);firstTime=survival.CurrentHealth;
                waitUntil=EditorApplication.timeSinceStartup+1.25;stage=27;return;
            }
            if(stage==27)
            {
                var survival=UnityEngine.Object.FindAnyObjectByType<SurvivalManager>();
                Check(survival.CurrentHealth==firstTime,"dehydration damage pauses before course start");
                PressTestKey(UnityEngine.InputSystem.Key.Enter);waitUntil=EditorApplication.timeSinceStartup+1.3;stage=28;return;
            }
            if(stage==28)
            {
                var survival=UnityEngine.Object.FindAnyObjectByType<SurvivalManager>();
                Check(session.State==CourseState.Running,"Enter keyboard input starts course at cabin");ClearTestKeyboard();
                Check(survival.CurrentHealth==firstTime-1,"zero hydration damages health during running course");
                session.ResetSession();
                var config=new SerializedObject(survival);config.FindProperty("dehydrationDamageSeconds").floatValue=120;config.ApplyModifiedPropertiesWithoutUndo();
                var grabs=UnityEngine.Object.FindObjectsByType<XRGrabInteractable>();var whistle=grabs.First(g=>g.name=="Fluier");var spray=grabs.First(g=>g.name=="Spray_Ursi");
                var audio=whistle.GetComponentInChildren<AudioSource>();var particles=spray.GetComponentInChildren<ParticleSystem>();
                Check(!audio.isPlaying&&!particles.isEmitting,"interaction effects stay idle after session reset");
                ((IXRActivateInteractable)whistle).OnActivated(new UnityEngine.XR.Interaction.Toolkit.ActivateEventArgs{interactableObject=whistle});
                Check(audio.clip&&audio.isPlaying,"whistle Activate plays assigned sound");audio.Stop();
                ((IXRActivateInteractable)spray).OnActivated(new UnityEngine.XR.Interaction.Toolkit.ActivateEventArgs{interactableObject=spray});
                Check(particles.isEmitting,"spray Activate starts smoke");particles.Simulate(.2f,true,false);particles.Play();
                Check(particles.particleCount>0,"spray produces visible particle instances");
                ((IXRActivateInteractable)spray).OnDeactivated(new UnityEngine.XR.Interaction.Toolkit.DeactivateEventArgs{interactableObject=spray});
                Check(!particles.isEmitting,"spray Deactivate stops smoke");
                particles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                session.ResetSession();Move(session.StartPosition);
                gripItems=UnityEngine.Object.FindObjectsByType<XRGrabInteractable>().OrderBy(g=>g.name).ToArray();
                var inventory=UnityEngine.Object.FindAnyObjectByType<VRInventory>();
                gripHands=new[]{(XRBaseInputInteractor)inventory.rightHandInteractor,(XRBaseInputInteractor)inventory.leftHandInteractor};
                gripIndex=0;waitUntil=EditorApplication.timeSinceStartup+1;stage=29;return;
            }
            if(stage==29)
            {
                var hand=(NearFarInteractor)gripHands[gripIndex/gripItems.Length];gripItem=gripItems[gripIndex%gripItems.Length];
                Check(hand.selectActionTrigger==XRBaseInputInteractor.InputTriggerType.StateChange,"physical grip uses normal press/release: "+hand.name+" / "+gripItem.name);
                selectMode=hand.selectInput.inputSourceMode;
                hand.selectInput.inputSourceMode=UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader.InputSourceMode.ManualValue;
                hand.selectInput.QueueManualState(false,0);
                gripPosition=gripItem.transform.position;gripRotation=gripItem.transform.rotation;
                var body=gripItem.GetComponent<Rigidbody>();gripKinematic=body.isKinematic;gripGravity=body.useGravity;body.isKinematic=true;
                var collider=gripItem.colliders.First(c=>c.enabled&&!c.isTrigger);
                gripItem.transform.position+=hand.nearInteractionCaster.effectiveCastOrigin.position-collider.bounds.center;
                Physics.SyncTransforms();waitUntil=EditorApplication.timeSinceStartup+.2;stage=30;return;
            }
            if(stage==30)
            {
                var hand=gripHands[gripIndex/gripItems.Length];
                var near=(NearFarInteractor)hand;var collider=gripItem.colliders.First(c=>c.enabled&&!c.isTrigger);
                var targets=new List<Collider>();near.nearInteractionCaster.TryGetColliderTargets(hand.interactionManager,targets);
                Check(hand.interactablesHovered.Contains(gripItem),"near caster detects real collider: "+hand.name+" / "+gripItem.name+" collider="+collider.bounds.center+" origin="+near.nearInteractionCaster.effectiveCastOrigin.position+" targets="+string.Join(",",targets.Select(c=>c.name))+" canHover="+hand.CanHover((IXRHoverInteractable)gripItem));
                var body=gripItem.GetComponent<Rigidbody>();body.isKinematic=gripKinematic;
                if(!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
                hand.selectInput.QueueManualState(true,1);waitUntil=EditorApplication.timeSinceStartup+.2;stage=31;return;
            }
            if(stage==31)
            {
                var hand=gripHands[gripIndex/gripItems.Length];
                Check(gripItem.interactorsSelecting.Contains(hand)&&!hand.isPerformingManualInteraction,"grip input automatically selects object without forced SelectEnter: "+hand.name+" / "+gripItem.name);
                hand.selectInput.QueueManualState(false,0);waitUntil=EditorApplication.timeSinceStartup+.2;stage=32;return;
            }
            if(stage==32)
            {
                var hand=gripHands[gripIndex/gripItems.Length];
                Check(!gripItem.isSelected&&!hand.hasSelection,"grip release automatically drops object: "+hand.name+" / "+gripItem.name);
                hand.selectInput.inputSourceMode=selectMode;
                gripItem.transform.SetPositionAndRotation(gripPosition,gripRotation);
                var body=gripItem.GetComponent<Rigidbody>();body.isKinematic=gripKinematic;body.useGravity=gripGravity;
                gripIndex++;
                if(gripIndex<gripItems.Length*gripHands.Length){waitUntil=EditorApplication.timeSinceStartup+.1;stage=29;return;}
                session.ResetSession();
                File.WriteAllLines(ReportPath,report);Debug.Log("COURSE INTEGRATION CHECKS PASSED");
                SessionState.SetBool("CourseChecksActive",false);EditorApplication.update-=Tick;EditorApplication.isPlaying=false;
            }
        }
        catch(Exception ex){ClearTestKeyboard();report.Add("FAIL "+ex);File.WriteAllLines(ReportPath,report);Debug.LogException(ex);SessionState.SetBool("CourseChecksActive",false);EditorApplication.update-=Tick;EditorApplication.isPlaying=false;}
    }
}
