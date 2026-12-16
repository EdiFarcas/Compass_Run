using System.Collections;
using UnityEngine;
using CompassRun.Checkpoints;
using CompassRun.Course;

public class StormManager : MonoBehaviour
{
    public bool ScenarioControlled { get; set; }
    public event System.Action StormStarted;
    public event System.Action StormEnded;
    public event System.Action ExposureWarning;
    public void StopAtShelter() { if (furtunaActiva || !hazardFinalizat) OpresteFurtunaDefinitiv(); }
    [Header("Referinte din Scena (se gasesc automat)")]
    public Transform cp1;
    public Transform cp2;
    public Transform jucator;
    public Light luminaSolara;

    [Header("Declansare si Adapost")]
    [Range(0.2f, 0.8f)]
    [Tooltip("La ce procent din drumul CP1 -> CP2 porneste furtuna (0.45 = aproape de jumatate)")]
    public float procentTraseuPornire = 0.45f;
    public float distantaAdapostCP2 = 6f;

    [Header("Pericol de Trasnet (Copac / Creasta)")]
    [Tooltip("Optional: trage aici cel mai inalt copac izolat din zona")]
    public Transform copacInaltPericulos;
    public float razaPericolCopac = 10f;
    [Tooltip("Daca nu ai asignat un copac, orice pozitie peste aceasta altitudine (Y) e considerata creasta deschisa")]
    public float altitudineCreasta = 15f;
    public float timpPanaLaAvertisment = 10f;

    [Header("Efecte Vizuale si Audio (Optionale)")]
    public ParticleSystem sistemPloaie;
    public AudioSource audioPloaie;
    public AudioSource audioTunet;
    public AudioClip sunetTunet;
    public GameObject panouAvertismentTrasnet;

    [Header("Setari Fulger")]
    public float intervalMinimFulger = 5f;
    public float intervalMaximFulger = 12f;
    public float intensitateFulger = 3.5f;

    [Header("Stare (bifat temporar doar pentru test)")]
    public bool cp1Validat = false;

    private bool furtunaActiva = false;
    private bool hazardFinalizat = false;
    private bool avertismentAfisat = false;
    private float timerExpunere = 0f;
    private float intensitateNormalaLumina = 1f;
    private float ambientInitial = 1f;
    private Color culoareCeataInitiala;
    private Coroutine rutinaFulgere;
    private DayNightCycle cycle;
    private CourseSession course;
    private Light lightning;
    private float flashIntensity;
    public bool IsStormActive => furtunaActiva;
    public bool IsHazardFinished => hazardFinalizat;
    public event System.Action<string> OnLightningHazardTriggered;

    [Header("Cer Innorat")]
    public Material skyboxFurtuna;
    [Range(0.05f, 1f)]
    public float multiplicatorLuminaFurtuna = 0.25f;

    private Material skyboxOriginal;

    void Start()
    {
        cycle = FindAnyObjectByType<DayNightCycle>();
        course = FindAnyObjectByType<CourseSession>();
        var flash = new GameObject("Storm lightning");
        flash.transform.SetParent(transform, false);
        lightning = flash.AddComponent<Light>();
        lightning.type = LightType.Directional;
        lightning.transform.rotation = Quaternion.Euler(65, -30, 0);
        lightning.enabled = false;
        if (jucator == null && Camera.main != null)
            jucator = Camera.main.transform;

        if (luminaSolara == null)
            luminaSolara = RenderSettings.sun;

        if (luminaSolara != null)
            intensitateNormalaLumina = luminaSolara.intensity;

        if (sistemPloaie != null)
            sistemPloaie.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        if (panouAvertismentTrasnet != null)
            panouAvertismentTrasnet.SetActive(false);

        CautaCheckpointuri();

        ambientInitial = RenderSettings.ambientIntensity;
        culoareCeataInitiala = RenderSettings.fogColor;

        skyboxOriginal = RenderSettings.skybox;
    }

    void Update()
    {
        if (course && course.State != CourseState.Running)
        {
            if (furtunaActiva) OpresteFurtunaDefinitiv();
            return;
        }
        if (hazardFinalizat) return;

        if (jucator == null && Camera.main != null)
            jucator = Camera.main.transform;

        if (cp1 == null || cp2 == null)
        {
            CautaCheckpointuri();
            return;
        }

        if (jucator == null) return;

        // 1. Porneste furtuna in a doua jumatate a segmentului CP1 -> CP2
        if (!ScenarioControlled && cp1Validat && !furtunaActiva)
        {
            float distTotala = DistantaOrizontala(cp1.position, cp2.position);
            Vector3 segment = cp2.position - cp1.position; segment.y = 0;
            Vector3 offset = jucator.position - cp1.position; offset.y = 0;
            float distDeLaCP1 = Vector3.Dot(offset, segment.normalized);

            if (distTotala > 1f && (distDeLaCP1 / distTotala) >= procentTraseuPornire)
            {
                PornesteFurtuna();
            }
        }

        // 2. Cat timp furtuna este activa
        if (furtunaActiva)
        {
            // Muta ploaia deasupra jucatorului
            if (sistemPloaie != null)
            {
                sistemPloaie.transform.position = jucator.position + Vector3.up * 8f;
            }

            // Verifica daca jucatorul a ajuns la adapostul de la CP2
            float distCP2 = DistantaOrizontala(jucator.position, cp2.position);
            if (!ScenarioControlled && distCP2 <= distantaAdapostCP2)
            {
                OpresteFurtunaDefinitiv();
                return;
            }

            // Verifica expunerea la trasnet (langa copacul inalt sau pe creasta)
            VerificaPericolTrasnet();
        }
    }

    public void MarcheazaCP1Validat()
    {
        cp1Validat = true;
        Debug.Log("[StormManager] CP1 validat -> furtuna este armata pentru a doua jumatate spre CP2.");
    }

    [ContextMenu("Test: Porneste Furtuna Acum")]
    public void PornesteFurtuna()
    {
        if (furtunaActiva || hazardFinalizat) return;

        if (course && course.State != CourseState.Running) return;
        cycle = FindAnyObjectByType<DayNightCycle>();
        if (cycle) cycle.ApplyTimeOfDay();
        skyboxOriginal = RenderSettings.skybox;
        ambientInitial = RenderSettings.ambientIntensity;
        culoareCeataInitiala = RenderSettings.fogColor;
        if (luminaSolara) intensitateNormalaLumina = luminaSolara.intensity;
        furtunaActiva = true;
        if (course) course.NotifyHazard("Furtună în apropiere. Continuă spre adăpostul de la CP2.");
        Debug.Log("[StormManager] A INCEPUT FURTUNA! Cauta adapost spre CP2.");

        if (sistemPloaie != null)
            sistemPloaie.Play();

        if (audioPloaie != null && !audioPloaie.isPlaying)
            audioPloaie.Play();

        if (luminaSolara != null)
            luminaSolara.intensity = intensitateNormalaLumina * 0.25f;

        RenderSettings.ambientIntensity = ambientInitial * 0.35f;
        RenderSettings.fogColor = new Color(0.22f, 0.25f, 0.30f); // gri-albastrui de furtuna

        if (skyboxFurtuna != null)
            RenderSettings.skybox = skyboxFurtuna;

        rutinaFulgere = StartCoroutine(CicluFulgereSiTunete());
        StormStarted?.Invoke();
    }

    void VerificaPericolTrasnet()
    {
        bool esteExpus = false;

        if (copacInaltPericulos != null)
        {
            esteExpus = DistantaOrizontala(jucator.position, copacInaltPericulos.position) <= razaPericolCopac;
        }
        else
        {
            esteExpus = jucator.position.y >= altitudineCreasta;
        }

        if (esteExpus)
        {
            timerExpunere += Time.deltaTime;

            if (timerExpunere >= timpPanaLaAvertisment && !avertismentAfisat)
            {
                avertismentAfisat = true;
                ExposureWarning?.Invoke();
                const string warningMsg = "Risc de trăsnet: părăsește creasta sau copacul izolat. Caută adăpostul de la CP2.";
                if (course) course.NotifyHazard(warningMsg);
                OnLightningHazardTriggered?.Invoke(warningMsg);
                Debug.LogWarning("[StormManager] PERICOL DE TRASNET! Indeparteaza-te de zona inalta/copacul izolat si adaposteste-te la CP2!");

                if (panouAvertismentTrasnet != null)
                    panouAvertismentTrasnet.SetActive(true);

                // Declanseaza imediat un fulger de avertisment
                StartCoroutine(FlashFulger());
            }
        }
        else
        {
            timerExpunere = Mathf.Max(0f, timerExpunere - Time.deltaTime * 2f);
            if (avertismentAfisat && timerExpunere <= 0.1f)
            {
                avertismentAfisat = false;
                if (panouAvertismentTrasnet != null)
                    panouAvertismentTrasnet.SetActive(false);
            }
        }
    }

    void OpresteFurtunaDefinitiv()
    {
        bool wasActive = furtunaActiva;
        furtunaActiva = false;
        hazardFinalizat = true;

        StopAllCoroutines();
        rutinaFulgere = null;
        flashIntensity = 0;
        if (lightning) lightning.enabled = false;
        if (audioTunet) audioTunet.Stop();

        if (sistemPloaie != null)
            sistemPloaie.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        if (audioPloaie != null)
            audioPloaie.Stop();

        if (panouAvertismentTrasnet != null)
            panouAvertismentTrasnet.SetActive(false);

        if (luminaSolara != null)
            luminaSolara.intensity = intensitateNormalaLumina;

        RenderSettings.ambientIntensity = ambientInitial;
        RenderSettings.fogColor = culoareCeataInitiala;

        if (skyboxOriginal != null)
            RenderSettings.skybox = skyboxOriginal;

        if (cycle) cycle.ApplyTimeOfDay();
        if (wasActive) StormEnded?.Invoke();
        Debug.Log("[StormManager] Furtuna s-a oprit.");
    }

    IEnumerator CicluFulgereSiTunete()
    {
        while (furtunaActiva)
        {
            float asteptare = Random.Range(intervalMinimFulger, intervalMaximFulger);
            yield return new WaitForSeconds(asteptare);

            if (!furtunaActiva) yield break;

            yield return StartCoroutine(FlashFulger());
        }
    }

    IEnumerator FlashFulger()
    {

        flashIntensity = intensitateFulger;
        yield return new WaitForSeconds(0.1f);
        flashIntensity = 0;
        yield return new WaitForSeconds(0.08f);
        flashIntensity = intensitateFulger * 0.8f;
        yield return new WaitForSeconds(0.12f);
        flashIntensity = 0;


        yield return new WaitForSeconds(Random.Range(0.4f, 1.2f));
        if (audioTunet != null && sunetTunet != null && furtunaActiva)
        {
            audioTunet.PlayOneShot(sunetTunet);
        }
    }

    void CautaCheckpointuri()
    {
        var generator = FindAnyObjectByType<TrailGenerator>();
        if (!generator) return;
        // Imported models also contain CP1/CP2 names. Resolve the playable socket objectives.
        foreach (var objective in generator.GetComponentsInChildren<CheckpointObjective>())
        {
            if (objective.CheckpointId == "CP1") cp1 = objective.transform;
            if (objective.CheckpointId == "CP2") cp2 = objective.transform;
        }
    }

    float DistantaOrizontala(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    // Restarts, regenerated checkpoints and interrupted flashes must all return to a clean state.
    public void ResetHazard()
    {
        if (furtunaActiva) OpresteFurtunaDefinitiv();
        StopAllCoroutines();
        furtunaActiva = hazardFinalizat = avertismentAfisat = cp1Validat = false;
        timerExpunere = flashIntensity = 0;
        cp1 = cp2 = null;
        if (lightning) lightning.enabled = false;
        if (sistemPloaie) sistemPloaie.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (audioPloaie) audioPloaie.Stop();
        if (audioTunet) audioTunet.Stop();
        if (panouAvertismentTrasnet) panouAvertismentTrasnet.SetActive(false);
        CautaCheckpointuri();
    }

    void OnDisable()
    {
        if (furtunaActiva) OpresteFurtunaDefinitiv();
    }

    void LateUpdate()
    {
        if (!furtunaActiva) return;
        // Recompute the base once, then apply weather. Never multiply last frame's result.
        if (cycle)
        {
            cycle.ApplyTimeOfDay();
            cycle.sun.intensity *= multiplicatorLuminaFurtuna;
            cycle.moon.intensity *= multiplicatorLuminaFurtuna;
            RenderSettings.ambientSkyColor *= .35f;
            RenderSettings.ambientEquatorColor *= .35f;
            RenderSettings.ambientGroundColor *= .35f;
        }
        else if (luminaSolara)
            luminaSolara.intensity = intensitateNormalaLumina * multiplicatorLuminaFurtuna;
        if (lightning) { lightning.intensity = flashIntensity; lightning.enabled = flashIntensity > 0; }
        RenderSettings.ambientIntensity = ambientInitial * .35f;
        RenderSettings.fogColor = new Color(.22f, .25f, .30f);
    }
}
