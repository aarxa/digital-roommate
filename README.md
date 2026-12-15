# Digital Roommate — midpoint prototype (Unity 6.3)

One roommate, one apartment, one cup loop: **use → leave on table → you step out → it cleans up → you return and find it.**
Architecture matches the proposal: **Planner (behavior tree) → Execution (NavMesh + arm reach + attach-point pickups) → World State (JSON record) → Unity scene.**

## Setup (5 min)
1. Open **Unity Hub** → sign in → *Preferences ▸ Licenses ▸ Add ▸ Get a free personal license*.
2. Hub → *Projects ▸ Add ▸ Add project from disk* → pick this `DigitalRoommate` folder → open with **6000.3.24f1**.
3. On first open the scene is built automatically (`Assets/Scenes/Apartment.unity`). If not: menu **Digital Roommate ▸ Build Demo Scene**.
4. Press **Play**. (Maximize the Game view; the HUD scales with screen height.)

## Controls
| Key | Action |
|---|---|
| WASD / hold right-mouse | walk / look (you) |
| **O** | step out / come home |
| **C** | ask: "clean up your cup" |
| **P** | someone else moves the cup (to desk / coffee table / counter) |
| **B** | switch state-driven ⇄ scripted baseline (resets) |
| **M** | autonomous cleanup while away ⇄ ask-only |
| **R** / **L** | reset / random layout |
| **Tab** | toggle overhead observer camera |
| HUD buttons | everything above + **Run eval ×10 / ×30** |

## Live demo script (~3 min)
1. **Play.** Roommate walks to the counter, picks up the cup, drinks at the table, leaves it (marker turns red, record → `table, dirty`).
2. *Midpoint version:* press **C** — roommate walks to the cup, carries it to the sink, washes it. Record → `sink, clean`.
3. **R**, let it drink again, then **O** (step out). View switches to the observer cam; "you: out of view". It cleans up **on its own**.
4. **O** (come home) → banner "While you were away: cup table → sink by roommate", `seen: false` flips to `true` when you look at the sink.
5. **The hypothesis:** **R**, after the drink press **O** then **P** (cup moved to the desk). State-driven roommate logs *re-plan → cup is now @ desk* and still succeeds.
   Press **B** (scripted baseline), repeat: it walks to the old table spot, **pickup fails**, "washes" nothing, and its record says `sink, clean` while the scene disagrees → **state record matches scene: NO**.
6. Click **Run eval ×10** to show the automated test harness (6× speed, CSV in `EvalResults/`).

## What's implemented
- `WorldState` — per-object record (`object, location, status, moved_by, seen`), updated after every action, persisted to `world_state.json`; tracks home/away and summarizes changes made while you were away.
- `StateDrivenBrain` — behavior tree (Selector/Sequence/Condition/Action) that reads the world state before each action and re-plans mid-walk if the record changes; retries failed pickups; works out of view.
- `ScriptedBrain` — baseline: a fixed action list planned at episode start, ignores the world state, logs the scripted effect of each step.
- `RoommateBody` — NavMeshAgent walking, one-arm reach (stand-in for Two Bone IK), attach-point pickups, collision counting.
- `PlayerPerception` — `seen` only becomes true when the cup is on screen and not occluded.
- `EvalRunner` — N randomized layouts (table position/rotation, cup start, roommate start) × both controllers, every other layout with the cup moved while you're away. Metrics: success, failed pickups, collisions, time, state match, re-plans.

## Not yet / next (Nov 11 – Dec 5)
- Rigged humanoid with Animation Rigging **Two Bone IK** (currently a stretched-cylinder arm).
- Perception-driven world-state updates (today the house model is told when someone moves the cup; next: roommate only learns it by seeing it).
- Full 30-layout eval + write-up; more objects only if time allows.
