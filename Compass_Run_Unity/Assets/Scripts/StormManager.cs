using System.Collections;
using UnityEngine;

public class StormManager : MonoBehaviour
{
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
    private float expunereCerInitiala = 1f;
    private Color culoareCeataInitiala;
    private Material skyboxRuntime;
    private Coroutine rutinaFulgere;

    [Header("Cer Innorat")]
    public Material skyboxFurtuna;
    [Range(0.05f, 1f)]
    public float multiplicatorLuminaFurtuna = 0.25f;

    private Material skyboxOriginal;
    private bool inTimpulFulgerului = false;

    void Start()
    {
        if (jucator == null && Camera.main != null)
            jucator = Camera.main.transform;

        if (luminaSolara == null)
            luminaSolara = RenderSettings.sun;

        if (luminaSolara != null)
            intensitateNormalaLumina = luminaSolara.intensity;

        if (sistemPloaie != null)
            sistemPloaie.Stop();

        if (panouAvertismentTrasnet != null)
            panouAvertismentTrasnet.SetActive(false);

        CautaCheckpointuri();

        ambientInitial = RenderSettings.ambientIntensity;
        culoareCeataInitiala = RenderSettings.fogColor;

        skyboxOriginal = RenderSettings.skybox;
    }

    void Update()
    {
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
        if (cp1Validat && !furtunaActiva)
        {
            float distTotala = DistantaOrizontala(cp1.position, cp2.position);
            float distDeLaCP1 = DistantaOrizontala(jucator.position, cp1.position);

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
            if (distCP2 <= distantaAdapostCP2)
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

        furtunaActiva = true;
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
        furtunaActiva = false;
        hazardFinalizat = true;

        if (rutinaFulgere != null)
            StopCoroutine(rutinaFulgere);

        if (sistemPloaie != null)
            sistemPloaie.Stop();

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

        Debug.Log("[StormManager] Ai ajuns la adapostul CP2! Furtuna s-a oprit.");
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
        inTimpulFulgerului = true;

        if (luminaSolara != null)
        {
            float bazaFurtuna = intensitateNormalaLumina * multiplicatorLuminaFurtuna;

            luminaSolara.intensity = intensitateFulger;
            yield return new WaitForSeconds(0.1f);
            luminaSolara.intensity = bazaFurtuna;
            yield return new WaitForSeconds(0.08f);
            luminaSolara.intensity = intensitateFulger * 0.8f;
            yield return new WaitForSeconds(0.12f);
            luminaSolara.intensity = bazaFurtuna;
        }

        inTimpulFulgerului = false;

        yield return new WaitForSeconds(Random.Range(0.4f, 1.2f));
        if (audioTunet != null && sunetTunet != null && furtunaActiva)
        {
            audioTunet.PlayOneShot(sunetTunet);
        }
    }

    void CautaCheckpointuri()
    {
        if (cp1 == null)
        {
            GameObject obj1 = GameObject.Find("CP1");
            if (obj1 != null) cp1 = obj1.transform;
        }

        if (cp2 == null)
        {
            GameObject obj2 = GameObject.Find("CP2");
            if (obj2 != null) cp2 = obj2.transform;
        }
    }

    float DistantaOrizontala(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    void LateUpdate()
    {
        if (!furtunaActiva) return;

        if (luminaSolara != null && !inTimpulFulgerului)
        {
            luminaSolara.intensity *= multiplicatorLuminaFurtuna;
        }

        RenderSettings.ambientIntensity = Mathf.Min(RenderSettings.ambientIntensity, 0.35f);
        RenderSettings.fogColor = new Color(0.22f, 0.25f, 0.30f);
    }
}