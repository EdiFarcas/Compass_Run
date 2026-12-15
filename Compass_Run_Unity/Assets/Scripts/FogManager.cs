using System.Collections;
using UnityEngine;
using CompassRun.Checkpoints;

public class FogManager : MonoBehaviour
{
    public bool ScenarioControlled { get; set; }
    public bool IsFogActive { get; private set; }
    public event System.Action FogStarted;
    public event System.Action FogEnded;
    [Header("Referinte din Scena (se gasesc automat)")]
    public Transform cp1;
    public Transform cp2;
    [Tooltip("Lasa gol ca sa foloseasca automat Main Camera")]
    public Transform jucator;

    [Header("Distante de Declansare (in metri)")]
    public float distantaPlecareCP1 = 10f;
    public float distantaOprireCP2 = 6f;

    [Header("Densitate Ceata (Exponential Squared)")]
    public float densitateNormala = 0.005f;
    public float densitateCeataDensa = 0.24f;

    [Header("Temporizare si Viteza")]
    public float intarzierePornireSecunde = 2f;
    public float vitezaInstalare = 0.25f;
    public float vitezaRidicare = 0.4f;

    [Header("Stare (bifat temporar pentru test)")]
    public bool cp1Validat = true;

    private float densitateTinta;
    private float vitezaCurenta;
    private bool aAjunsLaCP1 = false;
    private bool ceataPornita = false;
    private bool hazardFinalizat = false;

    void Start()
    {
        if (jucator == null && Camera.main != null)
            jucator = Camera.main.transform;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = densitateNormala;
        densitateTinta = densitateNormala;
        vitezaCurenta = vitezaInstalare;

        CautaCheckpointuri();
        Debug.Log("[FogManager] Pornit! Jucator urmarit: " + (jucator != null ? jucator.name : "NICIUNUL"));
    }

    void Update()
    {
        RenderSettings.fogDensity = Mathf.Lerp(
            RenderSettings.fogDensity,
            densitateTinta,
            Time.deltaTime * vitezaCurenta
        );

        // Daca TrailGenerator a recreat CP1/CP2, le gaseste automat pe cele noi
        if (cp1 == null || cp2 == null)
            CautaCheckpointuri();

        if (jucator == null || hazardFinalizat) return;

        // 1. Verifica daca a ajuns la CP1 si apoi a plecat mai departe
        if (!ScenarioControlled && cp1 != null && !ceataPornita)
        {
            float distCP1 = DistantaOrizontala(jucator.position, cp1.position);

            if (!aAjunsLaCP1 && distCP1 <= distantaPlecareCP1)
            {
                aAjunsLaCP1 = true;
                Debug.Log("[FogManager] Ai intrat in zona CP1.");
            }
            else if (aAjunsLaCP1 && cp1Validat && distCP1 > distantaPlecareCP1)
            {
                PornesteCeataCuIntarziere();
            }
        }

        // 2. Verifica daca a ajuns la CP2 ca sa opreasca ceata definitiv
        if (!ScenarioControlled && cp2 != null && ceataPornita)
        {
            float distCP2 = DistantaOrizontala(jucator.position, cp2.position);

            if (distCP2 <= distantaOprireCP2)
            {
                OpresteCeataDefinitiv();
            }
        }
    }

    private void CautaCheckpointuri()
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

    private float DistantaOrizontala(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    public void ResetHazard()
    {
        StopAllCoroutines();
        if (IsFogActive) { IsFogActive = false; FogEnded?.Invoke(); }
        cp1Validat = false;
        aAjunsLaCP1 = ceataPornita = hazardFinalizat = false;
        cp1 = cp2 = null;
        CautaCheckpointuri();
        densitateTinta = densitateNormala;
        vitezaCurenta = vitezaInstalare;
        RenderSettings.fogDensity = densitateNormala;
    }

    public void MarcheazaCP1Validat()
    {
        cp1Validat = true;
        aAjunsLaCP1 = true;
        Debug.Log("[FogManager] CP1 validat cu inelul -> ceata este armata!");
    }

    public void PornesteCeataCuIntarziere()
    {
        if (!cp1Validat || hazardFinalizat || ceataPornita) return;

        ceataPornita = true;
        Debug.Log("[FogManager] Ai plecat de la CP1 -> porneste numaratoarea pentru ceata.");
        StartCoroutine(AsteaptaSiPorneste());
    }

    private IEnumerator AsteaptaSiPorneste()
    {
        yield return new WaitForSeconds(intarzierePornireSecunde);

        if (!hazardFinalizat)
        {
            Debug.Log("[FogManager] SE ASTERNE CEATA!");
            vitezaCurenta = vitezaInstalare;
            densitateTinta = densitateCeataDensa;
            IsFogActive = true;
            FogStarted?.Invoke();
        }
    }

    public void OpresteCeataDefinitiv()
    {
        if (hazardFinalizat) return;

        Debug.Log("[FogManager] Ai ajuns la CP2 -> CEATA SE RIDICA DEFINITIV!");
        hazardFinalizat = true;
        if (IsFogActive) { IsFogActive = false; FogEnded?.Invoke(); }
        StopAllCoroutines();
        vitezaCurenta = vitezaRidicare;
        densitateTinta = densitateNormala;
    }
}