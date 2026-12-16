# Controlere ca în laboratorul 2

Scena: Assets/Scenes/SimulareVR.unity. Play, apoi click în Game.

- Ține Left Shift: manipulează controlerul stâng.
- Ține Space: manipulează controlerul drept.
- T / Y: activează persistent manipularea stânga / dreapta.
- Mouse + WASD, Q/E: deplasează controlerul selectat.
- R: comută mouse-ul între deplasare și rotație; Left Ctrl inversează temporar modul.
- Fara controler selectat: WASD deplaseaza jucatorul pe sol; mouse-ul roteste privirea.
- Q/E muta numai controlerul selectat. Jucatorul nu mai poate zbura sau cobori prin teren.
- Click dreapta permite rotirea capului. Deplasarea libera a castii este blocata pentru a respecta coliziunile.
- Ține G pentru apucare; eliberează G pentru a da drumul. După F1, ține și eliberează G ca să lași jos obiectul echipat.
- Click stânga: trigger.
- In modul corp (U), G si click stanga controleaza mana dreapta. Dupa T/Y controleaza mana selectata.
- Pentru grab, apropie controlerul de obiect sau indreapta raza lui spre obiect pana este evidentiat.
- Tab: schimbă dispozitivul selectat.
- U: revine direct la controlul corpului, pentru mers cu WASD.
- Backslash: blochează/deblochează cursorul.
- Escape: oprește manipularea dispozitivului.

Rig, modele de controlere, simulator și input actions copiate din Tema2_VR, XR Interaction Toolkit 3.6.1. Obiectele mici au XR Grab Interactable și fizică.

## Comenzi joc (separate de simulator)

- Enter: start la cabană.
- F1: echipează obiectul selectat din inventar.
- F2: depozitează obiectul ținut în mână.
- F3: următorul slot (sau click direct pe slot).
- F4: bea apă; trăgaciul funcționează și pe sticla ținută în mână.
- Pe Mac poate fi necesară tasta Fn pentru F1–F4.
- Numerele 1–9 rămân comenzile simulatorului, fără selectarea simultană a sloturilor.
