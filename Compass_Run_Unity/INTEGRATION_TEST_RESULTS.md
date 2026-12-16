# Scenariu și jurnal — 15 decembrie 2026

Branch: `feature/scenario-session`, pornit din main `ad687c7`.

- 49 verificări Play Mode ale scenariului, inclusiv pragul real pe potecă, revenirea înainte de pornire și resetarea pragului; cu CSV-uri reale: scenariu, reacții legate de pericole, latențe, citare CSV și Unicode, fișiere separate, restart/moarte, eșec I/O și reactivare.
- 160 verificări existente ale jocului trecute. Intervalele testului meteo includ acum expunerea deliberată la ceață înaintea furtunii.
- Build macOS: Succeeded, 0 erori, 4 avertismente din shader-ele existente.
- Datele testelor sunt izolate în cache-ul temporar; nu se amestecă cu jurnalele implicite de joc. Rapoarte și exemplu sintetic: `Backups/ScenarioSession-Dec15/` (local, exclus din Git).

Documentație: `SCENARIO_JOURNAL.md`. Pe o cască fizică nu s-a făcut o verificare nouă.

---

# Verificare integrare — 7 decembrie 2026

## Rezultat actual

- **160 verificări Play Mode trecute, 0 eșecuri**, în scena reală `SimulareVR`.
- Build macOS de dezvoltare: **Succeeded, 0 erori, 4 avertismente**, 225.262.899 bytes. Avertismentele de build provin din shader-ele Nyxis/URP_Grass și TextMeshPro/Mobile/Distance Field (directive/keyword depreciate).
- Executabilul a fost pornit separat: scena corectă, panou de start, inventar, resurse și sticlă vizibile; clickul pe start pornește cronometrul; F4 consumă 200 ml (100% → 87%, 1,5 L → 1,3 L) și crește hidratarea.

## Acoperire

- Start explicit, CP1 → CP2 → CP3, respingerea punctelor greșite, timpi intermediari, sosire, rezultate, restart și recuperare după moarte.
- Spawn lângă cabană, offset HMD, coliziuni și regenerare cu seed-uri diferite.
- Inventar: tastă F1 prin Input System, depozitare/scoatere, slot eliberat la drop/socket, eliberare prin grip după echipare și resetare fără obiecte ascunse.
- **Toate cele șase obiecte × ambele mâini**: detecție prin collider, selecție automată la grip și eliberare automată. Aceste verificări nu apelează SelectEnter pentru apucare.
- Harta păstrează textura și progresul după inventar; se reconstruiește și la regenerarea terenului cât timp era depozitată.
- Apă: volum/hidratare, consum parțial, cooldown, sticlă goală, Activate XR, F4, fizică după eliberare, resetare când este depozitată, pauza resurselor și deshidratare în cursă.
- Vreme: declanșare după CP1, ploaie/cer/sunet, lumină stabilă, oprire la CP2 și repetare după resetare.
- Fluier, particule spray și sunetul checkpoint-ului.
- Input Enter/F1/F4; click pe panou și sloturi; comenzi separate de simulator.

## Reproducere

Cu Play oprit: Tools → Compass Run → Run Course Integration Checks. Raport complet: `/tmp/compass-course-checks.txt`.

Pentru testul de apucare separat: Tools → Compass Run → Run Grip Interaction Checks.

Build: Tools → Compass Run → Build macOS Integration Check. Raport: `/tmp/compass-build-check.txt`; executabilul și copia raportului sunt în `Backups/BuildValidation-Dec07` (excluse din Git).

## Limite

Validare pe calculator, cu XR Device Simulator și input XR simulat. Confortul și funcționarea pe o cască fizică necesită o sesiune pe dispozitiv. Logul executabilului semnalează și shader-ul URP `PaniniProjection` eliminat prin stripping; acesta nu este un test de gameplay eșuat.

---

## Raport anterior

# Integrare edi + elina1 — 23 noiembrie 2026

Main remote a fost actualizat de la 3c9aa71 la 856f85f. Integrarea edi (8b69c4e) a fost publicată în main prin be609b6. Conflictul scenei a fost rezolvat păstrând managerul de ceață, skybox-ul zi/noapte și ambele obiecte rădăcină.

Branch-ul local integration/elina1-test integrează origin/elina1 la e4d5b1c peste acel main. Nu a fost publicat. Merge-ul elina1 nu a produs conflicte textuale.

## Corecții de integrare

- Legat prefab-urile noi de copaci, tufe, stânci, apă și iarbă în SimulareVR; branch-ul elina1 aducea codul și asset-urile fără aceste referințe în scena principală.
- Corectat scala Terrain de la (100, 0, 100) la (1, 1, 1).
- Păstrat dependențele vechi de modele/texturi și GUID-urile lor: scenele/prefab-urile LocalReview și ferigile încă le folosesc. Scena principală utilizează copacii noi.
- Corectat shader-ul Nyxis: calculul ceții folosește adâncimea clip din vertex, nu adâncimea dispozitivului din fragment. Iarba respectă și culoarea/intensitatea luminii soarelui/lunii.

## Validare

Unity 6000.6.4f1, macOS Metal, scena SimulareVR, Play Mode. Două rulări ale verificărilor runtime, a doua după corecția shader-ului. Fără erori C# sau shader noi în logul verificat.

PASS: generated route and five keypoints
PASS: trees generated: 617
PASS: lake water generated
PASS: instanced grass generated: 15 batches
PASS: no missing scripts in active scene
PASS: whistle configured and idle
PASS: whistle Activate plays sound
PASS: spray Activate emits particles
PASS: spray Deactivate stops emission
PASS: compass needle exists
PASS: compass north yaw 0
PASS: compass north yaw 45
PASS: compass north yaw 90
PASS: compass north yaw 180
PASS: compass north yaw 270
PASS: day-night cycle retained
PASS: daytime sun
PASS: nighttime moon
PASS: three checkpoint sockets
PASS: CP1 validates ring
PASS: fog retained and linked to checkpoints
Runtime validation finished in 4.0 seconds


Verificat vizual: vegetația/stâncile noi sunt afișate, iar iarba este verde după corectarea ceții.

Limite: evenimentele Activate/Deactivate și validarea CP1 au fost invocate programatic. Aceste verificări nu înlocuiesc parcurgerea manuală cu XR Device Simulator sau testarea pe cască. Rămâne de verificat manual apucarea/eliberarea inelului în socket, mersul pe traseu, ceața CP1–CP2, lacurile și performanța pe calculatorul utilizatorului.

Scriptul temporar de validare a fost mutat în Backups/IntegrationValidation-2026-11-23, în afara Assets, pentru a nu porni automat în proiect. Schimbările locale de dinaintea integrării (teren, material spray, soluție) sunt păstrate în stash-ul „Preserve local Unity generated changes before branch integration 2026-11-23”; nu au fost reaplicate peste terenul nou.

## Configurația cerută în capturile utilizatorului (după validarea de mai sus)

Scena a fost actualizată cu SM_RockWall_01/02, scară 3–5; arbori SM_Tree_Color, SM_Tree_Green, SM_Tree_Color (inclusiv repetarea din captură), treeCount 3500; grassCount 17000 și grassYOffset 0; un singur SM_FoliageBush_01, bushCount 500 și bushYOffset 0; willowPrefab SM_Tree_Color_2. Celelalte valori vizibile în capturi corespund setărilor scenei. Referințele sunt către obiectele rădăcină ale prefab-urilor și GUID-urile existente. Această densitate nouă trebuie verificată în proba manuală; rezultatele runtime de mai sus au fost obținute înaintea creșterii densității.

## Integrare feature/survival-hud

Branch remote: 1f951d72ee7012ef16657c42e4498b1e4838f927

Conflictele au fost rezolvate păstrând TerrainData din integrarea elina1, împreună cu setările de vegetație cerute. Scena Unity a fost combinată după ID-urile obiectelor: SurvivalSystem, HUD, EventSystem și volumul critic coexistă cu luna, soarele și Manager_Ceata.

Verificări în Unity Play Mode:

PASS: single SurvivalManager
PASS: initial HP/hunger/stamina 5/3/3
PASS: HUD and XR references present
PASS: critical effects and Game Over present
PASS: hunger timer consumes one segment
PASS: starvation consumes HP
PASS: 1 HP triggers critical state
PASS: healing clears critical state
PASS: 0 HP triggers death
PASS: death disables locomotion
PASS: reset restores survival state
PASS: reset restores locomotion
PASS: requested environment settings retained
PASS: terrain route and checkpoints generated
PASS: day-night, fog, compass retained
PASS: no missing scripts

HUD-ul a fost confirmat vizual în Game View, cu viață/stamină/foame. Nu au apărut erori noi de compilare C#. Testele de logică au invocat API-urile de survival și timerele programatic. Sprint-ul prin tastatură/controller, butonul de restart și confortul efectelor pe cască rămân pentru verificarea manuală. Scriptul temporar a fost mutat în Backups/SurvivalMergeValidation-2026-11-23, în afara Assets. Integrarea rămâne locală.


## Stumble obstacle + score/results integration — 2026-12-16

Merged `feature/stumble-obstacle`, then SashaGutuleac's PR #3 (`feature/score-results`).
Preserved the grounded simulator, checkpoint flag feedback and scenario journal lifecycle.
The scene retains its existing object references and enables the log prefab on the trail.
A physical stumble now records one score incident and adds its configured time penalty;
reset clears both counters and restores the log, camera, effects and movement.

Actual-scene checks after integration: stumble 50; course/results 164; scenario/journal 49;
grounded movement 20; simulator keyboard/inventory/activation 24; physical socket 8.
Total: **315 passed**. Score formula checks also passed: clean 600, mixed 500, clamp 0,
partial 150, and mm:ss formatting. No package or sample simulator files were changed.
