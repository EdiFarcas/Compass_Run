# Compass Run

Experiență VR de orientare: jucătorul parcurge un traseu cu trei checkpoint-uri, folosește harta și busola și își gestionează resursele când apar ceață și furtună.

## Pornire

1. Deschide proiectul `Compass_Run_Unity` în Unity 6000.6.4f1.
2. Deschide `Assets/Scenes/SimulareVR.unity` și apasă Play.
3. Echipează-te la cabană. Apasă **Începe cursa** sau **Enter** în zona START.
4. Validează obligatoriu **CP1 → CP2 → CP3**, apoi intră în poarta **SOSIRE**, marcată cu cerc dublu pe hartă.

Build-ul pornește direct din SimulareVR. Inventarul, furtuna și sistemul de hidratare sunt integrate în main.

## Test pe calculator

| Comandă | Acțiune |
| --- | --- |
| Enter | Pornește cursa lângă cabană |
| Shift / Space | Manipulează controllerul stâng / drept |
| T / Y | Menține selectat controllerul stâng / drept |
| WASD, Q/E, mouse | Deplasează dispozitivul selectat în simulator |
| G | Ține apăsat pentru apucare; eliberează pentru a da drumul |
| Click stânga | Trăgaci: fluier, spray sau sticlă ținută în mână |
| F1 | Scoate obiectul selectat din inventar în mâna liberă |
| F2 | Depozitează obiectul ținut în mână |
| F3 | Selectează următorul slot; sloturile pot fi selectate și prin click |
| F4 | Bea din sticlă când o ții în mână sau ești aproape de ea |
| Tab | Schimbă dispozitivul manipulat de simulator |
| Backslash | Blochează/deblochează cursorul |

Pe Mac, tastele funcționale pot necesita **Fn**. Tastele numerice rămân rezervate simulatorului XR.

## Apă și reluare

Sticla conține 1,5 L. O înghițitură obișnuită consumă 200 ml; când hidratarea este aproape plină se consumă doar cantitatea lipsă. La hidratare maximă nu se irosește apă. În VR poți folosi trăgaciul sau apropia sticla ținută în mână de gură.

După echiparea din inventar, obiectul rămâne în mână. Poți ține și elibera grip-ul pentru a-l lăsa jos sau folosi F2 pentru a-l depozita.

La reluare se resetează timpii, punctele, marcajele hărții, resursele, apa, vremea și ora zilei. Jucătorul și echipamentul revin lângă cabană. Reluarea în timpul cursei cere confirmare în joc.

## Verificări

- **Tools → Compass Run → Run Course Integration Checks**: testează scena reală, selecția XR, inputul de tastatură, obiectivele, inventarul, vremea și hidratarea. Raport: `/tmp/compass-course-checks.txt`.
- **Tools → Compass Run → Build macOS Integration Check**: generează un build de dezvoltare în `Compass_Run_Unity/Backups/BuildValidation-Dec07`. Raport: `/tmp/compass-build-check.txt`.

Validarea pe cască fizică rămâne distinctă de testarea cu simulatorul pe calculator.

## Scenariul și jurnalul reacțiilor

Scena include coordonarea vremii între CP1 și CP2 și câte un CSV local pentru fiecare încercare. Detalii, parametri și integrarea mecanicilor viitoare: [SCENARIO_JOURNAL.md](Compass_Run_Unity/SCENARIO_JOURNAL.md).
