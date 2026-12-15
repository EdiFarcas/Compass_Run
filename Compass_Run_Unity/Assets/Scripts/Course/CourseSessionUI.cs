using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CompassRun.Course
{
    /// <summary>Start station, compact racing HUD, and a separate results sheet. All controls support mouse and XR rays.</summary>
    public sealed class CourseSessionUI : MonoBehaviour
    {
        static readonly Color Ink = new Color(.035f,.09f,.08f,.97f);
        static readonly Color Muted = new Color(.67f,.77f,.72f);
        static readonly Color Accent = new Color(.32f,.88f,.63f);
        static readonly Color Orange = new Color(1f,.62f,.3f);
        CourseSession session;
        RectTransform startPanel, hud, results, confirm;
        Canvas[] canvases;
        TMP_Text clock, goal, toast, startHint, startTitle, startInstructions, startActionLabel, total, resultRows;
        bool stationPlaced;
        Vector3 stationGround;
        Image toastBackground;
        readonly Image[] progress = new Image[3];
        Button startButton;
        CourseState displayedState = (CourseState)(-1);
        string displayedMessage;
        float toastUntil, nextClockRefresh;
        bool confirming;

        void Start()
        {
            session = GetComponent<CourseSession>();
            startPanel = Panel("Course Start Station",840,440);
            Label(startPanel,"COMPASS RUN   /   TRASEU DE ORIENTARE",32,25,776,30,19,Accent);
            startTitle = Label(startPanel,"Pregătit de plecare?",32,74,776,64,46,Color.white,FontStyles.Bold);
            startInstructions = Label(startPanel,"Ia harta, busola și inelul de validare.\nParcurge CP1, CP2 și CP3, apoi treci prin poarta de sosire.",32,156,776,90,25,Muted);
            Label(startPanel,"CP1     —     CP2     —     CP3     —     SOSIRE",32,269,776,35,23,Accent);
            startButton = Button(startPanel,"Începe cursa",32,333,360,62,()=>
            {
                if(session.State==CourseState.Running)ShowConfirmation();
                else if(session.State==CourseState.Preparing)session.TryStartSession();
                else session.ResetSession();
            });
            startActionLabel = startButton.GetComponentInChildren<TMP_Text>();
            startHint = Label(startPanel,"",420,339,382,56,21,Muted);

            hud = Panel("Course Race HUD",360,128);
            Label(hud,"TIMP CURSĂ",20,10,320,22,15,Muted);
            clock = Label(hud,"",20,32,320,48,41,Color.white,FontStyles.Bold);
            goal = Label(hud,"",20,85,320,28,21,Color.white);
            for(int i=0;i<3;i++) progress[i] = Fill(hud,"CP"+(i+1),20+i*110,117,99,4,new Color(.2f,.29f,.25f));
            toastBackground = Fill(hud,"Course feedback",0,142,360,104,Ink);
            toast = Label(toastBackground.rectTransform,"",16,12,328,80,20,Color.white);
            toastBackground.gameObject.SetActive(false);

            results = Panel("Course Results",840,640);
            Label(results,"COMPASS RUN   /   REZULTATE",32,26,776,30,19,Accent);
            Label(results,"Traseu încheiat",32,75,776,61,44,Color.white,FontStyles.Bold);
            Label(results,"TIMP TOTAL",32,159,776,27,19,Muted);
            total = Label(results,"",32,193,776,72,61,Accent,FontStyles.Bold);
            Label(results,"<pos=0>SEGMENT<pos=38%>DURATĂ<pos=72%>CUMULAT",32,298,776,28,18,Muted);
            Fill(results,"Table rule",32,338,776,1,new Color(.25f,.36f,.3f));
            resultRows = Label(results,"",32,355,776,176,25,Color.white);
            Button(results,"Reia același traseu",32,551,776,58,()=>session.ResetSession());

            confirm = Panel("Course Restart Confirmation",760,320);
            Label(confirm,"Reiei cursa?",32,32,696,60,39,Color.white,FontStyles.Bold);
            Label(confirm,"Timpul și punctele acestei încercări se resetează.\nVei reveni la cabană, pe același teren.",32,112,696,85,25,Muted);
            Button(confirm,"Continuă cursa",32,231,334,57,()=>HideConfirmation());
            Button(confirm,"Reia de la start",394,231,334,57,()=>session.ResetSession(),true);
            confirm.gameObject.SetActive(false);
            canvases=GetComponentsInChildren<Canvas>(true);
            if(!FindAnyObjectByType<EventSystem>())
            {
                var es=new GameObject("Course EventSystem",typeof(EventSystem),typeof(XRUIInputModule));
                var input=es.GetComponent<XRUIInputModule>();input.enableXRInput=input.enableMouseInput=input.enableBuiltinActionsAsFallback=true;
            }
            session.OnReset += PositionStartStation;
            PositionStartStation();
        }
        void OnDestroy() { if(session)session.OnReset-=PositionStartStation; }
        RectTransform Panel(string name,float width,float height)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster),typeof(TrackedDeviceGraphicRaycaster),typeof(Image));
            go.transform.SetParent(transform,false);
            var rt=go.GetComponent<RectTransform>();rt.sizeDelta=new Vector2(width,height);rt.localScale=Vector3.one*.0013f;
            var canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.sortingOrder=30;
            go.GetComponent<Image>().color=Ink;go.GetComponent<Image>().raycastTarget=false;
            Fill(rt,"Accent",0,0,width,4,Accent);
            return rt;
        }
        static RectTransform Rect(GameObject go,Transform parent,float x,float y,float width,float height)
        {
            var rt=go.GetComponent<RectTransform>();rt.SetParent(parent,false);rt.anchorMin=rt.anchorMax=rt.pivot=new Vector2(0,1);
            rt.anchoredPosition=new Vector2(x,-y);rt.sizeDelta=new Vector2(width,height);return rt;
        }
        static Image Fill(RectTransform parent,string name,float x,float y,float width,float height,Color color)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(Image));Rect(go,parent,x,y,width,height);
            var image=go.GetComponent<Image>();image.color=color;image.raycastTarget=false;return image;
        }
        static TMP_Text Label(RectTransform parent,string content,float x,float y,float width,float height,float size,Color color,FontStyles style=FontStyles.Normal)
        {
            var go=new GameObject("Label: "+content,typeof(RectTransform));Rect(go,parent,x,y,width,height);
            var text=go.AddComponent<TextMeshProUGUI>();text.font=TMP_Settings.defaultFontAsset;text.text=content;
            text.fontSize=size;text.color=color;text.fontStyle=style;text.raycastTarget=false;
            text.overflowMode=TextOverflowModes.Truncate;
            return text;
        }
        static Button Button(RectTransform parent,string label,float x,float y,float width,float height,Action action,bool secondary=false)
        {
            var image=Fill(parent,label,x,y,width,height,secondary?new Color(.31f,.18f,.12f):new Color(.12f,.37f,.25f));image.raycastTarget=true;
            var button=image.gameObject.AddComponent<Button>();button.targetGraphic=image;
            var colors=button.colors;colors.highlightedColor=new Color(1.25f,1.25f,1.25f);colors.pressedColor=new Color(.7f,.7f,.7f);colors.disabledColor=new Color(.45f,.45f,.45f);button.colors=colors;
            var text=Label(image.rectTransform,label,12,8,width-24,height-16,Mathf.Min(25,height-22),Color.white,FontStyles.Bold);text.alignment=TextAlignmentOptions.Center;
            button.onClick.AddListener(()=>action());return button;
        }
        void PositionStartStation()
        {
            HideConfirmation();
            var camera=Camera.main;if(!camera)return;
            if(stationPlaced && (stationGround-session.StartPosition).sqrMagnitude<.01f)return;
            stationPlaced=true;stationGround=session.StartPosition;
            var forward=Vector3.ProjectOnPlane(camera.transform.forward,Vector3.up).normalized;
            if(forward.sqrMagnitude<.1f)forward=Vector3.forward;
            startPanel.position=session.StartPosition+Vector3.up*1.65f+forward*2f;
            startPanel.rotation=Quaternion.LookRotation(forward);
            displayedMessage=null;
        }
        static void PlaceInView(RectTransform panel,Camera camera,float distance)
        {
            panel.position=camera.transform.position+camera.transform.forward*distance;
            panel.rotation=camera.transform.rotation;
        }
        void ShowConfirmation()
        {
            if(session.State!=CourseState.Running)return;
            confirming=true;confirm.gameObject.SetActive(true);
            var camera=Camera.main;if(camera)PlaceInView(confirm,camera,1.8f);
        }
        void HideConfirmation(){confirming=false;if(confirm)confirm.gameObject.SetActive(false);}
        void LateUpdate()
        {
            if(!startPanel||!session)return;
            var camera=Camera.main;
            if(camera)
            {
                foreach(var canvas in canvases)canvas.worldCamera=camera;
                PlaceCornerHUD(camera);
            }
            var state=session.State;
            if(displayedState!=state)
            {
                displayedState=state;HideConfirmation();
                // This board stays at the cabin throughout the attempt; it never follows the head.
                startPanel.gameObject.SetActive(true);
                startTitle.text=state==CourseState.Preparing?"Pregătit de plecare?":state==CourseState.Running?"Cursă în desfășurare":"O nouă încercare?";
                var scenario = session.GetComponent<CompassRun.Scenario.ScenarioCoordinator>();
                startInstructions.text=state==CourseState.Preparing?
                    (scenario ? scenario.briefing : "Ia harta, busola și inelul de validare.\nParcurge CP1, CP2 și CP3, apoi treci prin poarta de sosire."):
                    "Acest panou rămâne la cabană.\nRevino aici dacă vrei să reiei același traseu.";
                startActionLabel.text=state==CourseState.Preparing?"Începe cursa":state==CourseState.Running?"Reia cursa":"Reia traseul";
                hud.gameObject.SetActive(state==CourseState.Running);
                results.gameObject.SetActive(state==CourseState.Finished);
                if(state==CourseState.Finished)
                {
                    if(camera)PlaceInView(results,camera,1.9f);
                    total.text=Format(session.ElapsedSeconds);
                    string rows="";double previous=0;
                    for(int i=0;i<session.Splits.Count;i++)
                    {
                        double cumulative=session.Splits[i];
                        rows+=$"<pos=0>CP{i+1}<pos=38%>{Format(cumulative-previous)}<pos=72%>{Format(cumulative)}\n";
                        previous=cumulative;
                    }
                    rows+=$"<pos=0>Sosire<pos=38%>{Format(session.ElapsedSeconds-previous)}<pos=72%>{Format(session.ElapsedSeconds)}";
                    resultRows.text=rows;
                }
            }
            startButton.interactable=session.CanStartHere&&session.IsReady;
            startHint.text=!session.IsReady?"Traseul nu este disponibil.":!session.CanStartHere?"Apropie-te de zona START.":state==CourseState.Preparing?"Poți folosi și tasta Enter pe PC.":"Reluarea te întoarce la start.";
            if(state!=CourseState.Running)return;
            if(Time.unscaledTime>=nextClockRefresh){clock.text=Format(session.ElapsedSeconds);nextClockRefresh=Time.unscaledTime+.1f;}
            goal.text=session.CompletedCount<3?"Următorul: CP"+(session.CompletedCount+1):"Spre poarta de sosire";
            for(int i=0;i<3;i++)progress[i].color=i<session.CompletedCount?Accent:new Color(.2f,.29f,.25f);
            if(displayedMessage!=session.Message)
            {
                displayedMessage=session.Message;toast.text=session.Message;toast.color=session.HasError?Orange:Accent;toastUntil=Time.unscaledTime+4.5f;
            }
            toastBackground.gameObject.SetActive(!confirming&&Time.unscaledTime<toastUntil);
        }
        void PlaceCornerHUD(Camera camera)
        {
            Vector3 local;
            if(UnityEngine.XR.XRSettings.isDeviceActive)
            {
                // Keep the timer inside the comfortable stereo area, rather than at the display edge.
                local=new Vector3(.3f,.25f,1.35f);
                hud.localScale=Vector3.one*.0009f;
            }
            else
            {
                const float distance=1.4f;
                float height=2f*distance*Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad);
                float width=height*camera.aspect;
                float scale=Mathf.Min(width*.20f/360f,height*.15f/128f);
                hud.localScale=Vector3.one*scale;
                local=new Vector3(width*.475f-360*scale*.5f,height*.465f-128*scale*.5f,distance);
            }
            hud.SetPositionAndRotation(camera.transform.TransformPoint(local),camera.transform.rotation);
        }
        public static string Format(double value)
        {
            value=Math.Max(0,value);int minutes=(int)(value/60);return minutes.ToString("00")+":"+(value%60).ToString("00.00",System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
