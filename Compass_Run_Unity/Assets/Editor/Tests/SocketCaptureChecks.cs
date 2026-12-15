using System;
using System.IO;
using System.Linq;
using CompassRun.Checkpoints;
using CompassRun.Course;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[InitializeOnLoad]
public static class SocketCaptureChecks
{
    const string Key = "SocketCaptureChecksDec15A";
    static int stage; static readonly System.Collections.Generic.List<string> report = new(); static double until; static CheckpointObjective cp; static XRGrabInteractable ring;
    static SocketCaptureChecks()
    {
        EditorApplication.playModeStateChanged += s => {
            if(s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key,false)) {
                report.Clear(); stage=0; until=EditorApplication.timeSinceStartup+5; EditorApplication.update+=Tick;
            }
        };
    }
    [MenuItem("Tools/Compass Run/Run Physical Socket Checks")]
    public static void Run() {
        if(EditorApplication.isPlayingOrWillChangePlaymode || UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().isDirty) {
            Debug.LogWarning("Stop Play and save the scene before socket checks."); return;
        }
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/SimulareVR.unity");
        SessionState.SetBool(Key,true); EditorApplication.isPlaying=true;
    }
    static void Check(bool ok,string message) { if(!ok)throw new Exception(message);report.Add("PASS "+message); }
    static void Tick()
    {
        if(!EditorApplication.isPlaying || EditorApplication.timeSinceStartup<until)return;
        try {
            var course=UnityEngine.Object.FindAnyObjectByType<CourseSession>();
            if(stage==0) {
                cp=UnityEngine.Object.FindObjectsByType<CheckpointObjective>().Single(c=>c.CheckpointId=="CP1");
                ring=UnityEngine.Object.FindAnyObjectByType<CheckpointRing>().GetComponent<XRGrabInteractable>();
                var origin=UnityEngine.Object.FindAnyObjectByType<XROrigin>();
                origin.transform.position+=course.StartPosition+Vector3.up*1.6f-Camera.main.transform.position;
                if(!course.TryStartSession())throw new Exception("Cannot start: "+course.Message);
                var hand=UnityEngine.Object.FindAnyObjectByType<VRInventory>().rightHandInteractor;
                ring.trackPosition=false; ring.trackRotation=false;
                hand.StartManualInteraction((IXRSelectInteractable)ring);
                ring.transform.position=cp.transform.position+Vector3.up*.3f;
                Physics.SyncTransforms(); stage=1;until=EditorApplication.timeSinceStartup+1;return;
            }
            var socket=cp.GetComponent<RingSocketInteractor>();
            string result="completed="+cp.IsCompleted+" hover="+socket.interactablesHovered.Count+" selected="+socket.hasSelection+" ringSelected="+ring.isSelected+" ringDistance="+Vector3.Distance(ring.transform.position,cp.transform.position)+" canValidate="+cp.CanValidate()+" colliders="+string.Join(";",ring.colliders.Select(c=>c.name+" "+c.bounds+" trigger="+c.isTrigger))+" state="+course.State;
            Check(cp.IsCompleted && socket.IsSelecting((IXRSelectInteractable)ring), "ring held by controller at 30 cm is physically captured without forcing socket selection");
            Check(!UnityEngine.Object.FindAnyObjectByType<VRInventory>().rightHandInteractor.isPerformingManualInteraction,"inventory grip ends during socket transfer");
            var indicator=cp.GetComponentsInChildren<Renderer>().Single(r=>r.name=="ValidationIndicator");
            var block=new MaterialPropertyBlock();indicator.GetPropertyBlock(block);
            Check(block.GetColor("_BaseColor").g>.9f && block.GetColor("_BaseColor").r<.2f,"indicator becomes green after validation");
            Check(course.CompletedCount==1,"course records exactly one validated checkpoint");
            report.Add(result);File.WriteAllLines("/tmp/compass-socket-checks.txt",report);
            Debug.Log("PHYSICAL SOCKET CHECK: "+result);
            SessionState.SetBool(Key,false);EditorApplication.update-=Tick;EditorApplication.isPlaying=false;
        } catch(Exception e){Debug.LogException(e);File.WriteAllText("/tmp/compass-socket-checks.txt",e.ToString());SessionState.SetBool(Key,false);EditorApplication.update-=Tick;EditorApplication.isPlaying=false;}
    }
}
