# Digital Roommate — Midpoint Prototype Presentation
Slide-by-slide content, written to match the proposal deck (dark background, cyan highlights). Aim for about 6 minutes plus a 3-minute demo.

---

## Slide 1 — Title
**DIGITAL ROOMMATE · Midpoint prototype**
Persistent embodied interaction in a shared home
Aarya Rajgor & Disha Patel · CS 6983 · Nov 10
*Visual:* screenshot of the apartment with the roommate holding the cup.

> Say: "Last time we proposed a roommate whose actions leave traces you find later. Today it works end to end."

---

## Slide 2 — Recap: the question
- Can a digital roommate keep a **persistent world state** and act on it reliably, even **while you are away**?
- Hypothesis: a **state-driven** roommate handles changes that break a **fixed, scripted** sequence.

> Keep this to 20 seconds. It's a reminder, not new content.

---

## Slide 3 — Current progress: what's built
| Proposed | Status |
|---|---|
| One roommate, one apartment, one cup loop | ✅ working end to end |
| Midpoint: you notice the cup, ask, it cleans up | ✅ (C key) |
| Cleans up **on its own while you're away** | ✅ (planned for final; done early) |
| World-state record updated after every action | ✅ live on screen + saved to JSON |
| Behavior-tree planner, acts out of view | ✅ |
| NavMesh walking, attach-point pickups | ✅ |
| Scripted baseline | ✅ (planned Nov 11–Dec 5; done early) |
| Evaluation harness, 30 randomized runs | ✅ (planned Nov 11–Dec 5; done early) |
| Two Bone IK reaching | 🟡 procedural arm stand-in for now |

*Visual:* the proposal's pipeline strip: **PLANNER → EXECUTION → WORLD STATE → UNITY SCENE**.

---

## Slide 4 — How it works (one slide, technical)
- **Planner:** behavior tree with priorities **Clean up › Have a drink › Relax**. Before every action it reads the world state, and it re-plans mid-walk if the record changes.
- **World state:** one record per object (`object, location, status, moved_by, seen`). It also tracks whether you're home and collects a "while you were away" summary.
- **`seen` is real perception.** It only flips to true when the cup is on your screen and nothing blocks the view.
- **Baseline:** a fixed action list planned at the start that never reads the state. It still writes the scripted effect of each step, so its record can drift from reality.

*Visual:* the JSON record from the HUD next to a small tree diagram.

---

## Slide 5 — Early results (30 randomized layouts × 2 controllers)
| Controller | Cup moved while away? | Success | Failed pickups | State match |
|---|---|---|---|---|
| Scripted baseline | no | **100%** | 0.00 | 100% |
| Scripted baseline | **yes** | **0%** | 1.00 | **0%** |
| State-driven | no | **100%** | 0.00 | 100% |
| State-driven | **yes** | **100%** | 0.00 | **100%** |

Time to finish is about 21 s for both, so being state-driven costs nothing in speed.

**This matches the expected result in our proposal:** both succeed on the standard layout, and only the state-driven roommate succeeds once the cup has moved.

The baseline also *believes* it cleaned up. Its record says `sink, clean` while the cup sits dirty on the desk. That's the persistence problem in one line.

Caveat: collisions are counted with a trigger that also counts brushing past furniture, so we'll tighten that metric before the final.

---

## Slide 6 — On track? Yes, slightly ahead
- Midpoint goal "one loop works end to end": **met**.
- Also done early: autonomous cleanup, the baseline, and the evaluation harness.
- **What we simplified:**
  - The arm is a procedural reach, not yet Two Bone IK on a rigged humanoid.
  - When someone moves the cup, the world model is told directly.

---

## Slide 7 — Next steps / what we'll add since we're ahead
1. **Perception-driven beliefs:** the roommate only learns the cup moved by *seeing* it, then searches likely surfaces. This makes the research question harder and more honest.
2. **Rigged humanoid with Two Bone IK** (Animation Rigging) instead of the capsule.
3. **A second object** (plate or book) to show the world state generalizes.
4. Final: polished demo + short paper (Dec 15). Stretch from the proposal: language-model dialogue for the "ask".

---

## Slide 8 — Live demo → switch to Unity
(See the script below.)

---

# Live demo script (~3 min)
**Setup before class:** open the project, Layout ▸ Default, Game tab, set the **Scale slider to 1×**, maximize the Game view, and press Play once to warm up.

1. **The ask (midpoint version).** Press Play. The roommate gets the cup from the counter, drinks at the table and leaves it. The marker turns red and the record reads `table, dirty`. Press **C** and it carries the cup to the sink and washes it: `sink, clean`.
   *"Every action updates this record. That's our world model."*
2. **While you're away.** Press **R**. After the drink, press **O** to step out. The view switches to the overhead camera, and it cleans up **on its own**. Press **O** to come home. The banner reads "While you were away: cup table → sink by roommate". Look at the sink and `seen` flips to true.
3. **The hypothesis.** Press **R**. After the drink, press **O**, then **P**: someone moves the cup to the desk. The log shows **"re-plan → cup is now @ desk"** and it still succeeds.
   Press **B** for the scripted baseline and repeat the same steps. It walks to the old spot, the pickup fails, and the HUD shows **"state record matches scene: NO"**.
4. **Show the harness.** Click **Run eval ×10**. It runs at 6× speed and the results table appears at the bottom.

**Tips:**
- Press **H** to hide the panels if you want to show the apartment clean, and **Tab** for the overhead camera at any time.
- If something goes wrong, press **R** to reset.
- Keep the 30-run CSV (`EvalResults/midpoint_eval_30layouts.csv`) open as a backup in case the live eval is slow.
