using System;
using System.Globalization;
using CompassRun.Survival;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CompassRun.Course
{
    /// <summary>Start station, compact racing HUD, and an extended results sheet. All controls support mouse, Enter, and XR rays.</summary>
    public sealed class CourseSessionUI : MonoBehaviour
    {
        static readonly CultureInfo RoCulture = CultureInfo.GetCultureInfo("ro-RO");
        static readonly Color Ink = new Color(.035f, .09f, .08f, .97f);
        static readonly Color CardBg = new Color(.058f, .135f, .12f, .96f);
        static readonly Color RuleColor = new Color(.25f, .36f, .31f, .75f);
        static readonly Color Muted = new Color(.67f, .77f, .72f);
        static readonly Color Accent = new Color(.32f, .88f, .63f);
        static readonly Color Orange = new Color(1f, .62f, .3f);
        static readonly Color WaterColor = new Color(.25f, .78f, .98f);

        CourseSession session;
        SurvivalManager survival;
        RectTransform startPanel, hud, results, confirm;
        Canvas[] canvases;
        TMP_Text clock, goal, toast, startHint, startTitle, startInstructions, startActionLabel;
        TMP_Text total, resultRows, scoreTotalText, incidentsSummaryText, checkpointsSummaryText;
        TMP_Text scoreBreakdownText, waterStatsText, hydrationStatsText;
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
            survival = FindAnyObjectByType<SurvivalManager>();

            // 1. Panoul fix de Start (păstrat intact)
            startPanel = Panel("Course Start Station", 840, 440);
            Label(startPanel, "COMPASS RUN   /   TRASEU DE ORIENTARE", 32, 25, 776, 30, 19, Accent);
            startTitle = Label(startPanel, "Pregătit de plecare?", 32, 74, 776, 64, 46, Color.white, FontStyles.Bold);
            startInstructions = Label(startPanel, "Ia harta, busola și inelul de validare.\nParcurge CP1, CP2 și CP3, apoi treci prin poarta de sosire.", 32, 156, 776, 90, 25, Muted);
            Label(startPanel, "CP1     —     CP2     —     CP3     —     SOSIRE", 32, 269, 776, 35, 23, Accent);
            startButton = Button(startPanel, "Începe cursa", 32, 333, 360, 62, () =>
            {
                if (session.State == CourseState.Running) ShowConfirmation();
                else if (session.State == CourseState.Preparing) session.TryStartSession();
                else session.ResetSession();
            });
            startActionLabel = startButton.GetComponentInChildren<TMP_Text>();
            startHint = Label(startPanel, "", 420, 339, 382, 56, 21, Muted);

            // 2. HUD-ul compact din colțul dreapta-sus în timpul cursei (păstrat intact)
            hud = Panel("Course Race HUD", 360, 128);
            Label(hud, "TIMP CURSĂ", 20, 10, 320, 22, 15, Muted);
            clock = Label(hud, "", 20, 32, 320, 48, 41, Color.white, FontStyles.Bold);
            goal = Label(hud, "", 20, 85, 320, 28, 21, Color.white);
            for (int i = 0; i < 3; i++) progress[i] = Fill(hud, "CP" + (i + 1), 20 + i * 110, 117, 99, 4, new Color(.2f, .29f, .25f));
            toastBackground = Fill(hud, "Course feedback", 0, 142, 360, 104, Ink);
            toast = Label(toastBackground.rectTransform, "", 16, 12, 328, 80, 20, Color.white);
            toastBackground.gameObject.SetActive(false);

            // 3. Ecranul extins de Rezultate (la SOSIRE) — același stil dark modern ca "Pregătit de plecare?"
            BuildResultsPanel();

            // 4. Confirmare reluare cursă (păstrat intact)
            confirm = Panel("Course Restart Confirmation", 760, 320);
            Label(confirm, "Reiei cursa?", 32, 32, 696, 60, 39, Color.white, FontStyles.Bold);
            Label(confirm, "Timpul și punctele acestei încercări se resetează.\nVei reveni la cabană, pe același teren.", 32, 112, 696, 85, 25, Muted);
            Button(confirm, "Continuă cursa", 32, 231, 334, 57, () => HideConfirmation());
            Button(confirm, "Reia de la start", 394, 231, 334, 57, () => session.ResetSession(), true);
            confirm.gameObject.SetActive(false);

            canvases = GetComponentsInChildren<Canvas>(true);
            if (!FindAnyObjectByType<EventSystem>())
            {
                var es = new GameObject("Course EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
                var input = es.GetComponent<XRUIInputModule>();
                input.enableXRInput = input.enableMouseInput = input.enableBuiltinActionsAsFallback = true;
            }
            session.OnReset += PositionStartStation;
            PositionStartStation();
        }

        void BuildResultsPanel()
        {
            results = Panel("Course Results", 960, 760, 0.0012f);
            Label(results, "COMPASS RUN   /   REZULTATE", 36, 22, 888, 26, 18, Accent);
            Label(results, "Traseu încheiat", 36, 54, 888, 52, 40, Color.white, FontStyles.Bold);

            // Rând KPI (Scor Final + Timp Total)
            var scoreCard = Fill(results, "ScoreCard", 36, 120, 432, 114, CardBg).rectTransform;
            Fill(scoreCard, "AccentBar", 0, 0, 4, 114, Accent);
            Label(scoreCard, "SCOR FINAL", 20, 12, 392, 22, 16, Muted);
            scoreTotalText = Label(scoreCard, "0 pct", 20, 36, 392, 48, 40, Accent, FontStyles.Bold);
            incidentsSummaryText = Label(scoreCard, "Fără incidente", 20, 86, 392, 22, 16, Muted);

            var timeCard = Fill(results, "TimeCard", 492, 120, 432, 114, CardBg).rectTransform;
            Fill(timeCard, "AccentBar", 0, 0, 4, 114, new Color(1f, 1f, 1f, .45f));
            Label(timeCard, "TIMP TOTAL", 20, 12, 392, 22, 16, Muted);
            total = Label(timeCard, "00:00", 20, 36, 392, 48, 40, Color.white, FontStyles.Bold);
            checkpointsSummaryText = Label(timeCard, "Checkpoint-uri atinse: 0 / 3", 20, 86, 392, 22, 16, Muted);

            // Coloana stângă: Desfășurător Scor & Incidente
            var breakdownCard = Fill(results, "BreakdownCard", 36, 252, 432, 264, CardBg).rectTransform;
            Label(breakdownCard, "DESFĂȘURĂTOR SCOR & INCIDENTE", 20, 14, 392, 24, 16, Accent, FontStyles.Bold);
            Fill(breakdownCard, "BreakdownRule", 20, 42, 392, 1, RuleColor);
            scoreBreakdownText = Label(breakdownCard, "", 20, 52, 392, 202, 20, Color.white);
            scoreBreakdownText.lineSpacing = 12f;

            // Coloana dreaptă: Timpi Intermediari (Splits)
            var splitsCard = Fill(results, "SplitsCard", 492, 252, 432, 264, CardBg).rectTransform;
            Label(splitsCard, "TIMPI INTERMEDIARI (SPLITS)", 20, 14, 392, 24, 16, Accent, FontStyles.Bold);
            Label(splitsCard, "<pos=0>ETAPĂ<pos=39%>SEGMENT<pos=73%>CUMULAT", 20, 44, 392, 22, 15, Muted);
            Fill(splitsCard, "Table rule", 20, 68, 392, 1, RuleColor);
            resultRows = Label(splitsCard, "", 20, 78, 392, 174, 21, Color.white);
            resultRows.lineSpacing = 14f;

            // Card inferior: Statistici Resurse (Apă consumată & Hidratare la final)
            var resourcesCard = Fill(results, "ResourcesCard", 36, 534, 888, 110, CardBg).rectTransform;
            Fill(resourcesCard, "WaterBar", 0, 0, 4, 110, WaterColor);
            Label(resourcesCard, "STATISTICI RESURSE", 20, 12, 848, 22, 15, WaterColor, FontStyles.Bold);
            Fill(resourcesCard, "ResourcesRule", 20, 38, 848, 1, RuleColor);

            Label(resourcesCard, "APĂ CONSUMATĂ ÎN CURSĂ", 20, 46, 420, 20, 14, Muted);
            waterStatsText = Label(resourcesCard, "0 ml (0,0 L) din 1,5 L", 20, 68, 420, 32, 22, Color.white, FontStyles.Bold);

            Fill(resourcesCard, "ResourcesDivider", 454, 46, 1, 52, RuleColor);

            Label(resourcesCard, "HIDRATARE LA FINAL", 474, 46, 394, 20, 14, Muted);
            hydrationStatsText = Label(resourcesCard, "5,0 / 5  (100%)", 474, 68, 394, 32, 22, WaterColor, FontStyles.Bold);

            // Buton Reia jocul + indicație control
            Button(results, "Reia jocul", 36, 666, 360, 62, () => session.ResetSession());
            Label(results, "Click cu mouse-ul, rază VR sau tasta Enter pe PC.", 416, 682, 508, 36, 19, Muted);

            results.gameObject.SetActive(false);
        }

        void OnDestroy() { if (session) session.OnReset -= PositionStartStation; }

        RectTransform Panel(string name, float width, float height, float worldScale = .0013f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(TrackedDeviceGraphicRaycaster), typeof(Image));
            go.transform.SetParent(transform, false);
            var rt = go.GetComponent<RectTransform>(); rt.sizeDelta = new Vector2(width, height); rt.localScale = Vector3.one * worldScale;
            var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 30;
            go.GetComponent<Image>().color = Ink; go.GetComponent<Image>().raycastTarget = false;
            Fill(rt, "Accent", 0, 0, width, 4, Accent);
            return rt;
        }

        static RectTransform Rect(GameObject go, Transform parent, float x, float y, float width, float height)
        {
            var rt = go.GetComponent<RectTransform>(); rt.SetParent(parent, false); rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y); rt.sizeDelta = new Vector2(width, height); return rt;
        }

        static Image Fill(RectTransform parent, string name, float x, float y, float width, float height, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image)); Rect(go, parent, x, y, width, height);
            var image = go.GetComponent<Image>(); image.color = color; image.raycastTarget = false; return image;
        }

        static TMP_Text Label(RectTransform parent, string content, float x, float y, float width, float height, float size, Color color, FontStyles style = FontStyles.Normal)
        {
            var go = new GameObject("Label: " + content, typeof(RectTransform)); Rect(go, parent, x, y, width, height);
            var text = go.AddComponent<TextMeshProUGUI>(); text.font = TMP_Settings.defaultFontAsset; text.text = content;
            text.fontSize = size; text.color = color; text.fontStyle = style; text.raycastTarget = false;
            text.overflowMode = TextOverflowModes.Truncate;
            return text;
        }

        static Button Button(RectTransform parent, string label, float x, float y, float width, float height, Action action, bool secondary = false)
        {
            var image = Fill(parent, label, x, y, width, height, secondary ? new Color(.31f, .18f, .12f) : new Color(.12f, .37f, .25f)); image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            var colors = button.colors; colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f); colors.pressedColor = new Color(.7f, .7f, .7f); colors.disabledColor = new Color(.45f, .45f, .45f); button.colors = colors;
            var text = Label(image.rectTransform, label, 12, 8, width - 24, height - 16, Math.Min(25, height - 22), Color.white, FontStyles.Bold); text.alignment = TextAlignmentOptions.Center;
            button.onClick.AddListener(() => action()); return button;
        }

        void PositionStartStation()
        {
            HideConfirmation();
            var camera = Camera.main; if (!camera) return;
            if (stationPlaced && (stationGround - session.StartPosition).sqrMagnitude < .01f) return;
            stationPlaced = true; stationGround = session.StartPosition;
            var forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
            startPanel.position = session.StartPosition + Vector3.up * 1.65f + forward * 2f;
            startPanel.rotation = Quaternion.LookRotation(forward);
            displayedMessage = null;
        }

        static void PlaceInView(RectTransform panel, Camera camera, float distance)
        {
            var forwardFlat = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
            if (forwardFlat.sqrMagnitude < .001f) forwardFlat = camera.transform.forward;
            forwardFlat.Normalize();
            panel.position = camera.transform.position + forwardFlat * distance;
            panel.rotation = Quaternion.LookRotation(forwardFlat, Vector3.up);
        }

        void ShowConfirmation()
        {
            if (session.State != CourseState.Running) return;
            confirming = true; confirm.gameObject.SetActive(true);
            var camera = Camera.main; if (camera) PlaceInView(confirm, camera, 1.8f);
        }

        void HideConfirmation() { confirming = false; if (confirm) confirm.gameObject.SetActive(false); }

        void PopulateResultsPanel()
        {
            var snapshot = session.ResultsSnapshot;
            var score = snapshot.Score;

            // 1. KPI Scor & Incidente
            scoreTotalText.text = $"{score.FinalScore} pct";
            if (score.MistakeCount == 0 && score.StumbleCount == 0)
            {
                incidentsSummaryText.text = "Fără incidente pe traseu";
                incidentsSummaryText.color = Accent;
            }
            else
            {
                string mistakeLabel = score.MistakeCount == 1 ? "1 greșeală" : $"{score.MistakeCount} greșeli";
                string stumbleLabel = score.StumbleCount == 1 ? "1 împiedicare" : $"{score.StumbleCount} împiedicări";
                incidentsSummaryText.text = $"{mistakeLabel}  ·  {stumbleLabel}";
                incidentsSummaryText.color = Orange;
            }

            // 2. KPI Timp Total (mm:ss) & Checkpoint-uri
            total.text = FormatMinutesSeconds(snapshot.TotalSeconds);
            checkpointsSummaryText.text = $"Checkpoint-uri atinse: {score.CheckpointsReached} / {score.TotalCheckpoints}";

            // 3. Desfășurător explicit al formulei de scor
            string cpVal = score.CheckpointPoints > 0 ? $"<color=#52E0A1>+{score.CheckpointPoints}</color>" : "<color=#A9C4B8>0</color>";
            string finishVal = score.FinishBonusPoints > 0 ? $"<color=#52E0A1>+{score.FinishBonusPoints}</color>" : "<color=#A9C4B8>0</color>";
            string mistakeVal = score.MistakePenaltyTotal > 0 ? $"<color=#FF9E4D>-{score.MistakePenaltyTotal}</color>" : "<color=#A9C4B8>0</color>";
            string stumbleVal = score.StumblePenaltyTotal > 0 ? $"<color=#FF9E4D>-{score.StumblePenaltyTotal}</color>" : "<color=#A9C4B8>0</color>";

            scoreBreakdownText.text =
                $"Checkpoint-uri ({score.CheckpointsReached}/{score.TotalCheckpoints})<pos=74%>{cpVal}\n" +
                $"Finalizare traseu<pos=74%>{finishVal}\n" +
                $"Greșeli ({score.MistakeCount})<pos=74%>{mistakeVal}\n" +
                $"Împiedicări ({score.StumbleCount})<pos=74%>{stumbleVal}\n" +
                $"<color=#405C4D>──────────────────────────</color>\n" +
                $"<b>Scor final<pos=74%><color=#52E0A1>{score.FinalScore} pct</color></b>";

            // 4. Timpi intermediari (splits) pentru CP1, CP2, CP3 și Sosire (segment + cumulat, format mm:ss)
            string rows = "";
            double previous = 0;
            for (int i = 0; i < score.TotalCheckpoints; i++)
            {
                if (i < snapshot.Splits.Length)
                {
                    double cumulative = snapshot.Splits[i];
                    rows += $"<pos=0>CP{i + 1}<pos=39%>{FormatMinutesSeconds(cumulative - previous)}<pos=73%>{FormatMinutesSeconds(cumulative)}\n";
                    previous = cumulative;
                }
                else
                {
                    rows += $"<pos=0>CP{i + 1}<pos=39%><color=#A9C4B8>—</color><pos=73%><color=#A9C4B8>—</color>\n";
                }
            }
            double finalLeg = Math.Max(0, snapshot.TotalSeconds - previous);
            rows += $"<pos=0><color=#52E0A1><b>Sosire</b></color><pos=39%><b>{FormatMinutesSeconds(finalLeg)}</b><pos=73%><color=#52E0A1><b>{FormatMinutesSeconds(snapshot.TotalSeconds)}</b></color>";
            resultRows.text = rows;

            // 5. Statistici resurse (Apă consumată + Hidratare la final)
            int consumedMlRounded = Mathf.RoundToInt(snapshot.WaterConsumedMl);
            float consumedLiters = snapshot.WaterConsumedMl / 1000f;
            float capacityLiters = snapshot.WaterCapacityMl / 1000f;
            waterStatsText.text = $"{consumedMlRounded} ml ({consumedLiters.ToString("0.0", RoCulture)} L) din {capacityLiters.ToString("0.0", RoCulture)} L";

            float hydrationPct = snapshot.MaxHydration > 0.01f
                ? Mathf.Clamp01(snapshot.FinalHydration / snapshot.MaxHydration) * 100f
                : 0f;
            string hydrationStr = snapshot.FinalHydration.ToString("0.0", RoCulture);
            string maxHydrationStr = snapshot.MaxHydration.ToString("0", RoCulture);
            hydrationStatsText.text = $"{hydrationStr} / {maxHydrationStr}  ({Mathf.RoundToInt(hydrationPct)}%)";
            hydrationStatsText.color = hydrationPct <= 25f ? Orange : WaterColor;
        }

        void LateUpdate()
        {
            if (!startPanel || !session) return;
            if (!survival) survival = FindAnyObjectByType<SurvivalManager>();

            var camera = Camera.main;
            if (camera)
            {
                foreach (var canvas in canvases) canvas.worldCamera = camera;
                PlaceCornerHUD(camera);
            }

            var state = session.State;
            bool playerDead = survival && survival.IsDead;

            // Asigurăm că Rezultate și Ai pierdut nu apar niciodată simultan
            if (playerDead && results.gameObject.activeSelf)
                results.gameObject.SetActive(false);

            if (displayedState != state)
            {
                displayedState = state;
                HideConfirmation();
                // This board stays at the cabin throughout the attempt; it never follows the head.
                startPanel.gameObject.SetActive(true);
                startTitle.text = state == CourseState.Preparing ? "Pregătit de plecare?" : state == CourseState.Running ? "Cursă în desfășurare" : "O nouă încercare?";
                startInstructions.text = state == CourseState.Preparing
                    ? "Ia harta, busola și inelul de validare.\nParcurge CP1, CP2 și CP3, apoi treci prin poarta de sosire."
                    : "Acest panou rămâne la cabană.\nRevino aici dacă vrei să reiei același traseu.";
                startActionLabel.text = state == CourseState.Preparing ? "Începe cursa" : state == CourseState.Running ? "Reia cursa" : "Reia traseul";
                hud.gameObject.SetActive(state == CourseState.Running);

                bool showResults = state == CourseState.Finished && !playerDead;
                results.gameObject.SetActive(showResults);
                if (showResults)
                {
                    if (camera) PlaceInView(results, camera, 1.85f);
                    PopulateResultsPanel();
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
            }

            if (state == CourseState.Finished && results.gameObject.activeSelf)
            {
                // Cursor vizibil pe PC pentru click direct pe "Reia jocul"
                if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
                if (!Cursor.visible) Cursor.visible = true;
            }

            startButton.interactable = session.CanStartHere && session.IsReady;
            startHint.text = !session.IsReady ? "Traseul nu este disponibil." : !session.CanStartHere ? "Apropie-te de zona START." : state == CourseState.Preparing ? "Poți folosi și tasta Enter pe PC." : "Reluarea te întoarce la start.";
            if (state != CourseState.Running) return;

            if (Time.unscaledTime >= nextClockRefresh) { clock.text = Format(session.ElapsedSeconds); nextClockRefresh = Time.unscaledTime + .1f; }
            goal.text = session.CompletedCount < 3 ? "Următorul: CP" + (session.CompletedCount + 1) : "Spre poarta de sosire";
            for (int i = 0; i < 3; i++) progress[i].color = i < session.CompletedCount ? Accent : new Color(.2f, .29f, .25f);
            if (displayedMessage != session.Message)
            {
                displayedMessage = session.Message; toast.text = session.Message; toast.color = session.HasError ? Orange : Accent; toastUntil = Time.unscaledTime + 4.5f;
            }
            toastBackground.gameObject.SetActive(!confirming && Time.unscaledTime < toastUntil);
        }

        void PlaceCornerHUD(Camera camera)
        {
            Vector3 local;
            if (UnityEngine.XR.XRSettings.isDeviceActive)
            {
                // Keep the timer inside the comfortable stereo area, rather than at the display edge.
                local = new Vector3(.3f, .25f, 1.35f);
                hud.localScale = Vector3.one * .0009f;
            }
            else
            {
                const float distance = 1.4f;
                float height = 2f * distance * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
                float width = height * camera.aspect;
                float scale = Mathf.Min(width * .20f / 360f, height * .15f / 128f);
                hud.localScale = Vector3.one * scale;
                local = new Vector3(width * .475f - 360 * scale * .5f, height * .465f - 128 * scale * .5f, distance);
            }
            hud.SetPositionAndRotation(camera.transform.TransformPoint(local), camera.transform.rotation);
        }

        public static string Format(double value)
        {
            value = Math.Max(0, value);
            int minutes = (int)(value / 60);
            return minutes.ToString("00") + ":" + (value % 60).ToString("00.00", CultureInfo.InvariantCulture);
        }

        public static string FormatMinutesSeconds(double value)
        {
            value = Math.Max(0, value);
            int totalSeconds = (int)Math.Floor(value);
            int minutes = totalSeconds / 60;
            int seconds = totalSeconds % 60;
            return $"{minutes:00}:{seconds:00}";
        }
    }
}
