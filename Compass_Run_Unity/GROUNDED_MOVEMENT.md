# Grounded desktop movement

The SimulareVR scene uses `Assets/Prefabs/Grounded XR Device Simulator.prefab`.
It preserves the lab 2 controller bindings and UI, and replaces the simulator
component with `CompassRun.Locomotion.GroundedXRDeviceSimulator`.
The original sample prefab and package files remain unchanged.

## Movement

WASD in body mode now supplies input to the existing ContinuousMoveProvider
through its left-hand input reader bypass. The original controller input is
still read. XRI applies movement through XRBodyTransformer and the rig's
CharacterController. GravityProvider handles falling and terrain contact.
The move provider retains its normal speed, sprint boost and survival enable state.

The simulator no longer translates the HMD and both hands directly in body mode.
Right-mouse head manipulation keeps rotation but cannot translate the HMD through
colliders. Q/E still move a selected hand, but cannot move the body vertically.
No alternate gravity loop or terrain-height clamp was added.

Fast Enter Play Mode can recreate the move provider's serialized input reader
while leaving a cached reader reference alive. The simulator checks the current
reader each frame and reconnects its input bypass when the reader is restored.

The scene's capsule defaults match the configured 1.65 m eye offset, with a
0.30 m radius, 0.03 m skin, 0.25 m step and 45 degree slope limit. At runtime,
XRI updates capsule height and center from the actual tracked camera height.

## Grab and activation in the desktop simulator

The simulator's grip/trigger actions now feed the matching interactor button
readers directly. Body mode uses the right hand; T/Y still choose the left/right
controller. This avoids depending on a simulated controller button state that
can stop propagating to the interactor after editor input restoration.
Original XR readers remain the fallback outside those modes, and manual input
used by integration checks remains available. Reader bypasses are detached on
disable and reconnected when Unity restores serialized readers.

G holds a target detected by the controller's near caster or ray; releasing G
drops it. F2 stores a held item, F1 equips the selected stored item, and F3 cycles
occupied slots. Press/release G also drops an inventory-equipped item. Mouse left
click activates the selected hand's object, including in body mode.

## Validation — 2026-12-16

Run checks outside Play mode with a saved scene:

- Tools > Compass Run > Run Simulator Keyboard Controls Checks: **24 passed**.
- Tools > Compass Run > Run Grounded Movement Checks: **20 passed**.
- Tools > Compass Run > Run Course Integration Checks: **160 passed**.
- Tools > Compass Run > Run Scenario Journal Checks: **49 passed**.
- Tools > Compass Run > Run Physical Socket Checks: **8 passed**.

Movement checks inject keyboard and mouse input into the actual scene. They cover
gravity, floor contact, Q/E in body and head modes, WASD wall collision and sliding,
selected-hand height control, disabled locomotion, re-enabling, teleporting and
course reset onto the generated terrain, and replacement of the serialized input
reader during play. The 20 movement checks also passed on two consecutive Play
sessions without reopening the scene (40 assertions total). Temporary floor/wall objects exist only
inside the test Play session. Reports are written to `/tmp/compass-*-checks.txt`.

Keyboard checks inject G, U, T/Y, F1/F2/F3 and mouse left button through the
simulator's real input actions. They verify physical grabs and releases with both
hands, storing and equipping, cycling occupied slots, equipped-item release,
whistle audio and spray particles. They do not force interactor selection or use
manual button-reader states. Report: `/tmp/compass-simulator-controls-checks.txt`.

## Manual check

1. Play SimulareVR and click Game.
2. Press U to select body mode, then walk with WASD.
3. Walk into terrain slopes, the cabin and solid rocks. The body stops at colliders.
4. Hold Q/E without a hand selected: the player does not fly or sink.
5. Select a controller with T/Y. Q/E can still position the hand for grabbing.
6. Start the race at the cabin and validate CP1 with the ring. Reset the race.
