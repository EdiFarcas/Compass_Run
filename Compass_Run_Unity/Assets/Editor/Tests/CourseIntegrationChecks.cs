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
    static CourseSession session; static XRGrabInteractable ring; static CheckpointObjective[] cps;
    const string ReportPath = "/tmp/compass-course-checks.txt";
    [MenuItem("Tools/Compass Run/Run Course Integration Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorSceneManager.GetActiveScene().isDirty) {Debug.LogWarning("Stop Play and save the scene before course checks.");return;}
        EditorSceneManager.OpenScene("Assets/Scenes/SimulareVR.unity");
        report.Clear();stage=0;SessionState.SetBool("CourseChecksActive",true);
        EditorApplication.playModeStateChanged -= State;EditorApplication.playModeStateChanged += State;
        EditorApplication.isPaused=false;EditorApplication.isPlaying=true;
    }
    static void State(PlayModeStateChange state)
    {
        if(state==PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("CourseChecksActive",false)){EditorApplication.update-=Tick;EditorApplication.update+=Tick;stage=0;}
        if(state==PlayModeStateChange.ExitingPlayMode)EditorApplication.update-=Tick;
    }
    [InitializeOnLoadMethod] static void Subscribe(){EditorApplication.playModeStateChanged-=State;EditorApplication.playModeStateChanged+=State;}
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);report.Add("PASS "+name);}
    static void Move(Vector3 p)
    {
        var camera=Camera.main;var origin=UnityEngine.Object.FindAnyObjectByType<XROrigin>();
        var delta=p+Vector3.up*1.6f-camera.transform.position;origin.transform.position+=delta;Physics.SyncTransforms();
    }
    static void Release(){foreach(var selector in ring.interactorsSelecting.ToArray())ring.interactionManager.SelectExit(selector,ring);}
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
            if(stage==0)
            {
                session=UnityEngine.Object.FindAnyObjectByType<CourseSession>();Check(session&&session.IsReady,"scene has ready course with three generated checkpoints");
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
                Check(resultCanvas.GetComponentsInChildren<TMPro.TMP_Text>().Any(t=>t.text.Contains("Sosire")&&t.text.Contains("CP3")),"results contain every sector including final leg");
                Check(session.ElapsedSeconds==firstTime,"result clock is frozen");
                var survival=UnityEngine.Object.FindAnyObjectByType<SurvivalManager>();survival.SetHunger(0);survival.TakeDamage(2);
                var map=UnityEngine.Object.FindAnyObjectByType<HandheldTrailMap>();var before=map.MapTexture.GetPixels32();
                UnityEngine.Object.FindAnyObjectByType<FogManager>().PornesteCeataCuIntarziere();
                session.ResetSession();
                Check(session.State==CourseState.Preparing&&session.CompletedCount==0&&session.Splits.Count==0&&session.ElapsedSeconds==0,"reset clears course progress and clock");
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
                Move(Vector3.Lerp(cps[0].transform.position,cps[1].transform.position,.6f));
                waitUntil=EditorApplication.timeSinceStartup+.4;stage=6;return;
            }
            if(stage==6)
            {
                var storm=UnityEngine.Object.FindAnyObjectByType<StormManager>();
                Check(storm&&storm.cp1Validat&&storm.IsStormActive,"validated CP1 and course progress trigger storm: active="+storm.IsStormActive+" armed="+storm.cp1Validat+" finished="+storm.IsHazardFinished+" state="+session.State+" player="+storm.jucator.position+" cp1="+storm.cp1.position+" cp2="+storm.cp2.position);
                Check(storm.sistemPloaie&&storm.sistemPloaie.isPlaying&&RenderSettings.skybox==storm.skyboxFurtuna,"storm starts rain and overcast sky");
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
                Check(session.TryStartSession(),"weather replay starts at cabin: "+Camera.main.transform.position+" start="+session.StartPosition);Select(0);Check(cps[0].IsCompleted,"weather replay validates CP1");Move(Vector3.Lerp(cps[0].transform.position,cps[1].transform.position,.6f));
                waitUntil=EditorApplication.timeSinceStartup+.3;stage=9;return;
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
                Check(inventory.equipAction.action.bindings.Any(b=>b.path=="<Keyboard>/g")&&inventory.nextItemAction.action.bindings.Any(b=>b.path=="<Keyboard>/n")&&inventory.storeAction.action.type==UnityEngine.InputSystem.InputActionType.Button,"inventory controls avoid course start and simulator Tab");
                var map=UnityEngine.Object.FindAnyObjectByType<HandheldTrailMap>();var grab=map.GetComponent<XRGrabInteractable>();
                var hand=inventory.rightHandInteractor;
                hand.interactionManager.SelectEnter(hand,(IXRSelectInteractable)grab);
                Check(inventory.TryStoreHeldItem()&&inventory.IsStored(grab)&&!grab.gameObject.activeSelf&&inventory.OccupiedCount==1,"real XR-held map stores in inventory");
                Check(inventory.TryEquipSelectedSlot()&&grab.isSelected&&grab.gameObject.activeSelf,"stored map equips into controller");
                waitUntil=EditorApplication.timeSinceStartup+.3;stage=20;return;
            }
            if(stage==20)
            {
                var inventory=UnityEngine.Object.FindAnyObjectByType<VRInventory>();var map=UnityEngine.Object.FindAnyObjectByType<HandheldTrailMap>();
                Check(map.GetComponent<XRGrabInteractable>().isSelected,"equipped item remains in hand across XR updates");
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
                var grab=map.GetComponent<XRGrabInteractable>();foreach(var selector in grab.interactorsSelecting.ToArray())grab.interactionManager.SelectExit(selector,grab);
                waitUntil=EditorApplication.timeSinceStartup+.4;stage=21;return;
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
                File.WriteAllLines(ReportPath,report);Debug.Log("COURSE INTEGRATION CHECKS PASSED");
                SessionState.SetBool("CourseChecksActive",false);EditorApplication.update-=Tick;EditorApplication.isPlaying=false;
            }
        }
        catch(Exception ex){report.Add("FAIL "+ex);File.WriteAllLines(ReportPath,report);Debug.LogException(ex);SessionState.SetBool("CourseChecksActive",false);EditorApplication.update-=Tick;EditorApplication.isPlaying=false;}
    }
}
