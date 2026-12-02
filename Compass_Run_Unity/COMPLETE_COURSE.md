# Traseu complet — feature/complete-course

Bază: origin/main, commit 2124a2d (2 decembrie 2026). Inventarul Elinei și furtuna Ioanei nu sunt încă pe această bază; implementarea nu le înlocuiește.

## Test manual

1. Deschide `Assets/Scenes/SimulareVR.unity` și pornește Play.
2. În poarta verde START de lângă cabană, echipează-te. Cronometrul și consumul resurselor așteaptă startul.
3. Apasă **Începe cursa** cu mouse-ul sau raza controllerului, ori **E** pe PC. Butonul este disponibil numai în raza de 2,5 m a startului.
4. Adu inelul la CP1, apoi CP2 și CP3. Un checkpoint greșit nu preia inelul și nu validează, iar mesajul și sunetul indică eroarea. Checkpoint-urile validate rămân verzi.
5. HUD-ul arată timpul curent și, după fiecare CP, timpul cumulat plus durata segmentului dintre două validări.
6. După CP3 mergi în poarta portocalie **SOSIRE**, marcată cu cerc dublu pe hartă. Timpul final se fixează la intrarea în raza de 2,5 m. Vizitarea sosirii înaintea tuturor punctelor nu încheie cursa.
7. **Reia** (cu confirmare în timpul cursei) / **Reia același traseu** (la rezultate) revine la pregătire, pe aceeași hartă: resetează timpii, punctele, marcajele hărții, resursele, ceața și ora zilei; eliberează inelul, întoarce echipamentul și jucătorul la start, oprește efectele uneltelor.
8. Încearcă resetarea și după CP1 (ceață armată), după sosire sau după Game Over. Butonul Game Over existent continuă să reîncarce scena.

Pe cască este necesară verificarea practică a confortului HUD-ului și a interacțiunii cu raza controllerului. Testele curente rulează în Unity pe PC.

## Arhitectură

- `CourseSession`: stări Preparing / Running / Finished / Failed, ordinea punctelor, timpi, start/sosire și resetare. Componentă explicită pe obiectul `Course Session` din scenă.
- `CourseSessionUI`: Canvas World Space, cu TrackedDeviceGraphicRaycaster pentru mouse/XR.
- `CheckpointObjective.ValidationPolicy`: politică opțională injectată de cursă; assembly-ul Checkpoints nu depinde de codul scenei.
- `RingSocketInteractor`: verifică politica înainte de a elibera inelul din mâna jucătorului. Inelul deja validat rămâne fixat până este luat.
- `FogManager.ResetHazard`: anulează inclusiv coroutinele întârziate și dezarmează CP1.
- `HandheldTrailMap.RefreshProgress`: redesenează marcajele după resetare; sosirea apare prin cerc dublu.
- `SurvivalManager.SessionPaused`: suspendă consumul resurselor înainte de start și după final, menținând HUD-ul activ.
- Evenimentele `OnReset`, `OnStarted`, `OnFinished` permit conectarea viitoare a furtunii/inventarului. Aceste sisteme nu există încă în main-ul de bază.

## Verificare automată

Cu Play oprit și scena salvată: **Tools → Compass Run → Run Course Integration Checks**. Rulează scena reală și selecția XR prin XRInteractionManager. Raport: `/tmp/compass-course-checks.txt`.

Verificări: start explicit și limitat la zonă, ordine CP, feedback, selecție XR, inel fixat între actualizări, timpi intermediari, sosire prematură respinsă, cronometru fixat, resetarea resurselor/inelelor/hărții/ceții, anularea ceții întârziate și reluarea după moarte.

Rezultat la 2 decembrie 2026: **52 de verificări automate trecute**, plus start cu tasta E și start/resetare prin click în Game View verificate vizual. Integrarea inventarului/furtunii și interacțiunea pe cască rămân pentru testele ulterioare.


## Interfața rafinată

- Stație de start fixă în lumea jocului, lângă cabană, cu instrucțiuni și un singur buton principal.
- HUD discret în colțul dreapta-sus: timpul, următorul obiectiv și trei marcaje de progres. Nu conține butoane.
- Mesaje temporare: verde pentru progres, portocaliu pentru erori.
- Ecran separat la sosire: timp total, durată și timp cumulat pentru CP1, CP2, CP3 și ultimul segment până la sosire.
- Panoul de start rămâne fix și vizibil la cabană inclusiv în timpul cursei. Pentru reluare revii la el și apeși Reia cursa; se cere confirmare. Panoul nu se repoziționează la întoarcerea capului sau la resetarea aceleiași curse.
- Porți vizibile cu stâlpi în dungi, indicatoare și contururi care urmăresc terenul; marcajele nu au collidere care să blocheze jucătorul.
- Testele includ apariția rezultatelor, cele patru segmente, butonul de start, țintirea cu mouse-ul a butonului Reia, anularea și confirmarea reluării.

Testele includ fixarea panoului în lumea jocului după deplasare/resetare/rotirea capului și poziția cronometrului în colțul dreapta-sus. Pe PC ancorarea se adaptează raportului de aspect, iar pe cască folosește un offset în zona vizuală confortabilă.


## Start sigur lângă cabană

Poziția efectivă a capului este aliniată cu startul, inclusiv după inițializarea tracking-ului. Generatorul caută o poziție liberă în poiana cabanei, verifică o capsulă de jucător și volumele mesh-urilor concave și exclude stâncile de margine care intră în poiană. Cabana și echipamentul se mută folosind ancora propriului grup, independent de deplasarea rig-ului. Resetarea echipamentului păstrează coordonatele locale față de cabană.

Verificate: apropierea de geometria vizibilă a cabanei, absența coliziunilor, offset HMD simulat, resetare și regenerare cu seed-urile 13, 42 și 1125. Aceste verificări nu înlocuiesc parcurgerea pe cască.
