using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CompassRun.Course
{
    /// <summary>World-space controls for controller rays and mouse. E is a nearby desktop start shortcut.</summary>
    public sealed class CourseSessionUI : MonoBehaviour
    {
        CourseSession session;
        RectTransform panel;
        Canvas canvas;
        TMP_Text status, message, times;
        Button startButton;
        string lastText;
        void Start()
        {
            session = GetComponent<CourseSession>();
            var go = new GameObject("Course HUD", typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster),typeof(TrackedDeviceGraphicRaycaster));
            go.transform.SetParent(transform);
            panel = go.GetComponent<RectTransform>(); panel.sizeDelta = new Vector2(740,260);
            panel.localScale = Vector3.one * .0011f;
            canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 20;
            var image = go.AddComponent<Image>(); image.color = new Color(.025f,.075f,.065f,.94f);
            status = Text("Course time",new Vector2(18,-12),new Vector2(704,43),32);
            message = Text("Course message",new Vector2(18,-59),new Vector2(704,51),23);
            times = Text("Course splits",new Vector2(18,-117),new Vector2(704,65),21);
            startButton = Button("Începe cursa",18,session.TryStartSession);
            Button("Reia traseul",389,()=>{session.ResetSession();return true;});
            if (!FindAnyObjectByType<EventSystem>())
            {
                var es = new GameObject("Course EventSystem",typeof(EventSystem),typeof(XRUIInputModule));
                var input = es.GetComponent<XRUIInputModule>(); input.enableXRInput = input.enableMouseInput = input.enableBuiltinActionsAsFallback = true;
            }
        }
        TMP_Text Text(string name,Vector2 position,Vector2 size,int fontSize)
        {
            var go = new GameObject(name,typeof(RectTransform));go.transform.SetParent(panel,false);
            var rt = go.GetComponent<RectTransform>();rt.anchorMin=rt.anchorMax=rt.pivot=new Vector2(0,1);rt.anchoredPosition=position;rt.sizeDelta=size;
            var t=go.AddComponent<TextMeshProUGUI>();t.font=TMP_Settings.defaultFontAsset;t.fontSize=fontSize;t.color=Color.white;t.raycastTarget=false;
            return t;
        }
        Button Button(string label,float x,Func<bool> action)
        {
            var bg=new GameObject(label+" button",typeof(RectTransform),typeof(Image),typeof(Button));bg.transform.SetParent(panel,false);
            var rt=bg.GetComponent<RectTransform>();rt.anchorMin=rt.anchorMax=rt.pivot=new Vector2(0,1);rt.anchoredPosition=new Vector2(x,-198);rt.sizeDelta=new Vector2(334,44);
            bg.GetComponent<Image>().color=new Color(.13f,.38f,.28f);
            var labelObject=new GameObject("Label",typeof(RectTransform));labelObject.transform.SetParent(bg.transform,false);
            var labelRect=labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin=Vector2.zero;labelRect.anchorMax=Vector2.one;
            labelRect.offsetMin=Vector2.zero;labelRect.offsetMax=Vector2.zero;
            var text=labelObject.AddComponent<TextMeshProUGUI>();text.font=TMP_Settings.defaultFontAsset;
            text.text=label;text.fontSize=24;text.color=Color.white;text.raycastTarget=false;
            text.alignment=TextAlignmentOptions.Center;
            var button=bg.GetComponent<Button>();button.onClick.AddListener(()=>action());return button;
        }
        void LateUpdate()
        {
            if (!panel || !session) return;
            var camera=Camera.main;
            if (camera)
            {
                panel.position=camera.transform.TransformPoint(new Vector3(0,.34f,1.3f));panel.rotation=camera.transform.rotation;canvas.worldCamera=camera;
            }
            startButton.gameObject.SetActive(session.State==CourseState.Preparing);
            startButton.interactable=session.CanStartHere;
            string next=session.State==CourseState.Preparing?"PREGĂTIRE":session.State==CourseState.Running?
                (session.CompletedCount<3?"URMEAZĂ CP"+(session.CompletedCount+1):"SPRE SOSIRE"):session.State==CourseState.Finished?"CURSĂ ÎNCHEIATĂ":"ÎNCERCARE ÎNCHEIATĂ";
            status.text=next+"    "+Format(session.ElapsedSeconds);
            if(lastText!=session.Message){lastText=session.Message;message.text=lastText;}
            var b=new StringBuilder();double previous=0;
            for(int i=0;i<session.Splits.Count;i++){double split=session.Splits[i];b.Append("CP").Append(i+1).Append(": ").Append(Format(split)).Append(" (+").Append(Format(split-previous)).Append(")   ");previous=split;}
            times.text=b.ToString();
        }
        public static string Format(double value)=>TimeSpan.FromSeconds(Math.Max(0,value)).ToString(@"mm\:ss\.ff");
    }
}
