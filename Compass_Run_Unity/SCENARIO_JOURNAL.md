# Scenariu și jurnal de reacții

Implementare pe `feature/scenario-session`, pornită din `main` (`ad687c7`). Scena de joc este `Assets/Scenes/SimulareVR.unity`.

## Ce se întâmplă într-o încercare

1. La cabană este afișat briefingul. Pregătirea nu creează un CSV.
2. Startul explicit deschide un jurnal nou și obiectivul CP1.
3. După validarea CP1 și îndepărtarea de el se programează ceața.
4. Evenimentul `hazard_started/fog` apare când începe efectul, după întârzierea configurată.
5. La 45% din poteca CP1–CP2 se armează furtuna (prag modificabil). Aceasta pornește după timpul minim de expunere la ceață și rămâne programată chiar dacă jucătorul se întoarce puțin.
6. Apropierea de CP2 încheie vremea și este înregistrată ca `shelter_reached`. Validarea CP2 continuă scenariul spre CP3; după CP3 urmează sosirea.
7. Sosirea închide încercarea ca `completed`. Moartea o închide ca `failed`; restartul în timpul cursei ca `reset`.

Dacă jucătorul ajunge la adăpost înaintea declanșării vremii, jurnalul consemnează `hazard_skipped`. Validarea CP2 de la distanță nu este prezentată ca apropiere fizică: apare `shelter_not_observed`.

Nu este adăugată aici mecanica bușteanului sau animația de împiedicare. API-ul de integrare este pregătit pentru acea componentă.

## Unde modifici scenariul

În Hierarchy selectează **Course Session**:

- **Scenario Coordinator → Scenario Id**: versiunea scenariului, implicit `visibility-storm-v1`.
- **Briefing**: instrucțiunile afișate la start.
- **Minimum Fog Lead Seconds**: timpul minim dintre începutul ceții și furtună, implicit 3 secunde.
- **Reaction Journal → Position Sample Seconds**: intervalul mostrelor de poziție, implicit 1 secundă.
- **Movement Dwell Seconds**: durata minimă pentru confirmarea pornirii/opririi mișcării, implicit 0,5 secunde.
- **Look Turn Degrees**: întoarcerea orizontală înregistrată în timpul unui pericol, implicit 40°.

Pe **Manager_Ceata**, `distantaPlecareCP1` și `intarzierePornireSecunde` controlează depărtarea și întârzierea efectului. Pe **Manager_Furtuna**, `procentTraseuPornire` controlează progresul CP1–CP2, iar `distantaAdapostCP2` raza adăpostului. Progresul furtunii urmărește lungimea în plan orizontal a potecii principale generate, între pozițiile reale ale CP1 și CP2. Pragul este memorat la prima traversare: întoarcerea temporară spre CP1 nu anulează furtuna programată.

Coordonatorul preia declanșarea vremii cât timp este activ. Dezactivarea lui restabilește comportamentul autonom existent al managerelor.

## Fișiere și export

Jurnalele se salvează local în:

`Application.persistentDataPath/ReactionLogs/`

Pe configurația curentă macOS, directorul de bază este de regulă `~/Library/Application Support/DefaultCompany/Compass_Run_Unity`. La închiderea încercării, Console afișează calea completă către fișier.

Numele conține timpul UTC și un ID aleator unic. O nouă încercare nu suprascrie jurnalul anterior. CSV-ul este UTF-8 cu BOM, separator virgulă și numere cu punct zecimal. Câmpurile cu virgule, ghilimele sau linii noi sunt citate corect. În Excel poți folosi Date → Din text/CSV, cu separator virgulă și numere cu punct zecimal.

Coloane:

| Câmp | Semnificație |
| --- | --- |
| `schema_version` | Versiunea formatului CSV, acum 1 |
| `attempt_id`, `scenario_id` | Încercarea și scenariul |
| `event_id`, `utc_time`, `elapsed_s` | Eveniment unic, timp UTC, secunde reale de la start |
| `event_type`, `subject`, `phase` | Ce s-a observat, obiectul/pericolul și etapa |
| `cause_event_id`, `reaction_s` | Legătura către declanșarea pericolului și latența primei reacții |
| `x`, `y`, `z`, `head_yaw` | Poziția camerei în lumea jocului și orientarea |
| `health`, `hunger`, `hydration`, `stamina` | Resursele în momentul evenimentului |
| `value`, `details` | Cantitate numerică opțională și context |

`water_drunk.value` este cantitatea consumată efectiv, în ml. `checkpoint_validated.value` este timpul cumulat al cursei la validare.

## Ce înseamnă „reacție”

Se înregistrează apucarea, activarea și eliberarea obiectelor, echiparea/depozitarea în inventar, apa băută, validările și respingerile, apropierea de adăpost și deciziile raportate de alte mecanici. Mișcarea este înregistrată la schimbarea stării, iar poziția este eșantionată periodic.

`first_response` este prima acțiune eligibilă observată după `hazard_started`: apucare, activare, inventar, apă, validare, decizie, schimbarea stării mișcării sau întoarcerea capului. `cause_event_id` indică evenimentul de început al pericolului; `details.action_event_id` indică acțiunea observată. Latența folosește secunde reale, independente de `timeScale`.

O acțiune poate fi prima observație după două pericole suprapuse; fiecare primește propria legătură și latență. Această asociere temporală nu dovedește intenția sau stresul jucătorului.

- Mersul continuu nu produce repetat reacții noi.
- Salturile de poziție sunt consemnate ca `position_jump`, fără a fi folosite ca reacții.
- Eliberările automate provocate de socket/inventar sunt observații, fără latență de reacție.
- Resetarea închide jurnalul înainte de mutarea și eliberarea echipamentului.
- Dacă pericolul se încheie fără acțiune eligibilă, apare `reaction_unobserved`, cu latența goală.

## Integrare pentru Ioana și Sasha

Ioana poate raporta un obstacol fără a modifica jurnalul:

```csharp
var scenario = FindAnyObjectByType<CompassRun.Scenario.ScenarioCoordinator>();
scenario.ReportHazard("fallen_log_01", "log_blocks_trail");
// La impact: un incident automat, nu o decizie a jucătorului.
scenario.ReportIncident("stumble", "fallen_log_01");
// Când o mecanică observă alegerea unei ocoliri:
scenario.ReportDecision("take_detour", "fallen_log_01");
scenario.ResolveHazard("fallen_log_01", "passed");
```

Sasha poate asculta `ReactionJournal.Recorded`, care expune un `ReactionRecord` cu tipul evenimentului, obiectul, valoarea, faza și latența. Scorul poate fi calculat din aceste evenimente fără citirea CSV-ului în timpul jocului. API-ul nu scrie în afara unei încercări active.

## Verificare

- **Tools → Compass Run → Run Scenario Journal Checks**: scenariu complet, CSV real, legături între evenimente, citare CSV, încercări separate, restart/moarte și eroare de stocare. Raport: `/tmp/compass-scenario-checks.txt`.
- **Tools → Compass Run → Run Course Integration Checks**: suita existentă a jocului. Include timpul de expunere la ceață înaintea furtunii.

Testele folosesc directoare separate din cache-ul temporar al aplicației. Nu amestecă exporturile de verificare cu `ReactionLogs`.

## Rezultatul verificării acestei implementări

La 15 decembrie 2026: **49 verificări ale scenariului + 160 verificări de regresie trecute**, fără eșecuri. Build-ul macOS inițial al implementării a reușit, cu 0 erori și 4 avertismente din shader-ele existente. Verificarea pe cască fizică rămâne separată.

Un CSV generat de testul automat și rapoartele sunt păstrate local în `Backups/ScenarioSession-Dec15/`; sunt date sintetice de verificare, excluse din Git.

## Verificarea pragului furtunii

Validează CP1 cu inelul, apoi urmează poteca spre CP2. Furtuna se armează la pragul `procentTraseuPornire` (implicit 0,45) și pornește după expunerea minimă la ceață. Ajungerea în adăpostul CP2 încheie efectele.

În Play Mode, selectarea obiectului **Course Session** afișează în Scene un cerc portocaliu în dreptul pragului de furtună (Gizmos activate). API-ul `ScenarioCoordinator.StormTriggerPosition` indică aceeași poziție; `StormTriggerReached` arată dacă pragul a fost traversat, iar `SegmentProgress` progresul pe potecă. În jurnal apare `hazard_scheduled/storm` la traversare, urmat de `hazard_started/storm` când pornește efectul.
