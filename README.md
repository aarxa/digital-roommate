# Digital Roommate: language commands + persistent world state (Unity 6.3)

CS 6983 · Physical AI · final project

A two-legged robot roommate shares an apartment with you. It uses a cup, leaves it on the table and cleans up later, and it also follows **typed requests** like *"where's my cup?"*, *"put my cup in the sink"* or *"bring me my cup"*.

**Demo video (62 s):** [`Capture/language_demo.mp4`](Capture/language_demo.mp4). The state-driven roommate finds and brings the cup after someone moves it; the scripted baseline, in the same situation, points at the old spot and gives up when it reaches for an empty table.

This project merges two course projects:
- **Digital Roommate:** the apartment, the robot, the persistent **world state**, the behavior-tree planner, the scripted baseline and the evaluation harness.
- **Look at That** (language-driven gaze and reach): the typed-command → parser → **JSON payload** pipeline. Its original scene still runs from this project (see "Project layout").

**Research question:** does a persistent world state help a language-driven embodied agent follow commands correctly after the world changes?

```
"put my cup in the sink" ─► parser ─► {"action":"put","target":"cup","destination":"sink"}
                           (keyword now, LLM next)                    │
                                                                      ▼
            world state resolves "my cup" (where it actually is, even if someone moved it)
                                                                      │
              behavior tree plans it ─► walk (NavMesh) ─► look / point / reach / grab / carry (two-bone IK arm)
```

## Setup (5 min)

> **Unity version is mandatory: 6000.3.24f1 only** (course rule). Never accept an "upgrade project" prompt.

1. **Unity Hub** ▸ *Projects ▸ Add ▸ Add project from disk* ▸ pick this folder ▸ open with **6000.3.24f1**.
2. Packages install on first open (AI Navigation, Animation Rigging 1.4.1).
3. The apartment scene is built automatically (`Assets/Scenes/Apartment.unity`). To rebuild it: **Digital Roommate ▸ Build Demo Scene**.
4. Press **Play** and maximize the Game view.

## Talking to the roommate

Press **Enter**, type, press **Enter** again (**Esc** cancels, **Up/Down** recalls). While you type, the letter hotkeys are off.

| You type | Payload | What it does |
|---|---|---|
| `where's my cup?` | `{"action":"find","target":"cup"}` | points at where it believes the cup is and tells you |
| `look at the cup` / `look at me` | `{"action":"look","target":"cup"}` | turns and looks |
| `point at my cup` | `{"action":"point","target":"cup"}` | turns and points with its arm |
| `reach for the cup` | `{"action":"reach","target":"cup"}` | walks over and reaches |
| `put my cup in the sink` | `{"action":"put","target":"cup","destination":"sink"}` | picks it up and carries it |
| `move the cup to the coffee table` | `…"destination":"coffee_table"}` | same, any surface: sink, counter, desk, table, coffee table |
| `bring me my cup` | `{"action":"bring","target":"cup","destination":"you"}` | carries it to the surface nearest you |
| `clean up your cup` | `{"action":"clean","target":"cup"}` | takes it to the sink and washes it |
| `look at the cup then point at the desk` | two commands | runs them in order |
| `stop` | `{"action":"reset"}` | cancels |

The panel above the box shows what it understood (in words, plus the JSON payload in the full view) and the result (✓/✗ with the aim or reach error). A request typed while the robot is busy shows as **Queued** until it starts. The robot also answers in a speech bubble above its head.

The **keyword parser** is the baseline. Like Look at That's, it has no synonyms and no pronouns, so *"wash my mug"* or *"put it away"* fail. That's the gap the LLM parser is meant to close.

## Other controls

| Key | Action |
|---|---|
| WASD / hold right-mouse | walk / look (you) |
| **O** | step out / come home |
| **C** | ask "clean up your cup" (same as typing it) |
| **P** | someone else moves the cup (desk / coffee table / counter) |
| **B** | switch state-driven ⇄ scripted baseline (resets) |
| **M** | autonomous cleanup while away ⇄ ask-only |
| **R** / **L** | reset / random layout |
| **Tab** | overhead observer camera |
| **H** | cycle the views: full panels → presentation (one card: which robot, where it thinks the cup is, where it really is) → hidden. Start the app with `-present` to open in the presentation view |
| HUD buttons | everything above, plus the evals: **Cleanup ×10 / ×30** and **Language commands ×16** |

## How it works

- **World state** (`Core/WorldState.cs`): one record per object (`object, location, status, moved_by, seen`), updated after every action and saved to `world_state.json`. It also tracks whether you're home and what changed while you were away.
- **State-driven roommate** (`Agents/StateDrivenBrain.cs`): a behavior tree with priorities **Do what you asked › Clean up › Have a drink › Relax**. Before each action it reads the world state, and it re-plans if the record changes mid-action.
- **Scripted baseline** (`Agents/ScriptedBrain.cs`): a fixed action list planned at the start. It believes only its own steps (where it last put the cup) and never reads the record. If its gripper closes on nothing, it has no step for that, so it says so and stops.
- **Commands** (`Agents/RoommateBrain.Commands.cs`): one shared executor for look / point / find / reach / put / bring / clean, so the **only** difference between the two controllers is where they believe things are.
- **Language layer** (`Scripts/Language/`): `RoommateKeywordParser` (Look at That's parser design plus household verbs and a destination slot), `RoommateConsole` (the command box) and `RoommateCommandTestSet` (24 parse test cases). Any parser that implements Look at That's `ICommandParser` can be swapped in through `RoommateConsole.Parser`.
- **Body** (`Agents/RoommateBody.cs`, `RobotRig.cs`): two legs with a procedural gait (the step cycle follows how far the body moved; two-bone IK per leg keeps the stance foot planted), an analytic two-bone IK arm, attach-point pickups, and a head and eyes that track what it's doing.
- **Navigation**: the NavMesh keeps 0.5 m clear of furniture, every furniture box is a Not Walkable area and the step height is 0.2 m, so the robot walks around the couch and tables, never over them. Touching any furniture or wall counts as a collision (`Core/Prop.cs`).

## Evaluation

Both runners use randomized layouts and give both controllers the same layouts, commands and cup moves. CSVs go to `EvalResults/`.

| Eval | Run in Play mode | Run headless (built app) |
|---|---|---|
| Cleanup loop: N layouts × 2 controllers, cup moved in half | **Run eval ×30** | `DigitalRoommate -batchmode -autoeval 100` |
| Language: parse test set + N layouts × 2 controllers, one typed command each, cup moved in half | **Run language eval ×16** | `DigitalRoommate -batchmode -autoeval-commands 80` |

### Final results (Dec 14, legged robot)

These are the numbers in the paper and the slides. Same layouts and seeds as before; the robot now walks on legs, stays clear of furniture, and the scripted baseline stops after an empty grab instead of miming the rest of its plan.

**Cleanup while you're away** (`EvalResults/final_cleanup_eval_100layouts.csv`, 100 layouts, 50 runs per cell):

| Controller | Cup moved? | Success | Failed pickups | Collisions | Belief matches scene | Time (s) |
|---|---|---|---|---|---|---|
| Scripted baseline | no | **100%** | 0.00 | 0.00 | 100% | 19.8 |
| Scripted baseline | **yes** | **0%** | 1.00 | 0.00 | 0% | 15.3 (stops early) |
| State-driven | no | **100%** | 0.00 | 0.00 | 100% | 19.7 |
| State-driven | **yes** | **100%** | 0.00 | 0.00 | 100% | 20.6 (1 re-plan) |

**Typed commands on the robot** (`EvalResults/final_language_eval_80layouts.csv`, 80 layouts). There were 8 commands (where's my cup, point, look, reach, put in sink, put on desk, bring me, clean up), each on 5 layouts with the cup in place and 5 after someone moved it.

| Controller | Cup moved first? | n | Success | Belief matched scene | Mean aim error |
|---|---|---|---|---|---|
| Scripted baseline | no | 40 | **100%** | 100% | 0.0° |
| Scripted baseline | **yes** | 40 | **0%** | 0% | 79.8° |
| State-driven | no | 40 | **100%** | 100% | 0.0° |
| State-driven | **yes** | 40 | **100%** | 100% | 0.0° |

After the move, the scripted roommate answers *"where's my cup?"* with "on the table", points 20–90° off, looks 23–123° off and reaches 4.1–9.6 m from the cup. For put and bring it reaches for the empty table and reports that the cup isn't there. The state-driven roommate gets every command right.

**Parsing** (`EvalResults/final_parse_eval_keyword.csv`), keyword parser on the 24-case test set: canonical **10/10**, paraphrase **3/8**, ambiguous/context **2/6**. It fails on "mug", "drop", "hand me", "put it…" and "your mess". The LLM parser is meant to close that gap.

Older runs (`dec14_*`, `nov17_*`, `midpoint_*`, wheeled robot) are kept for reference; the success pattern is the same in all of them.

Caveats: when someone moves the cup, the world state is told directly; the roommate doesn't discover it by looking yet. "Aim error" is the angle between where the robot aimed and where the cup really is.

**Regenerating the demo video:** `DigitalRoommate -capture <folder> -language` writes 30 fps frames to `<folder>/frames_language`; encode them with `ffmpeg -framerate 30 -i f%05d.jpg -c:v libx264 -pix_fmt yuv420p language_demo.mp4`.

## Project layout

| Folder | What |
|---|---|
| `Assets/Scripts/` | Digital Roommate: `Core/`, `Agents/`, `Player/`, `Eval/`, and `Language/` (the merge) |
| `Assets/Editor/` | `SceneBuilder.cs` builds the whole apartment from code; `BuildPlayer.cs` builds the macOS app |
| `Assets/LookAtThat/` | Look at That, kept whole. Its scene `Assets/LookAtThat/Scenes/LookAtThat.unity` still runs (menu **Look At That ▸ 1. Build Demo Scene**). Its `ActionCommand` gained the roommate verbs and a `destination` field; its own verbs and JSON are unchanged. |
| `EvalResults/` | CSVs from every eval run |
| `Capture/` | screenshots, the final demo video (`language_demo.mp4`) and the Nov 17 video |

## Next

- **LLM parser:** an `ICommandParser` that calls a cloud LLM and returns the same payload. Score it on `RoommateCommandTestSet` against the keyword parser, then run the language eval with it to fill the 2×2 (keyword vs LLM parser × scripted vs world state).
- **Perception-driven beliefs:** the roommate learns the cup moved only by seeing it. Today the world state is told directly when someone moves it.

## Credits

- Digital Roommate: Aarya Rajgor
- Look at That (`Assets/LookAtThat/`): Aarya Rajgor, Dishaben Patel, Faisal Riyaz Sarang
- No third-party art. Everything is Unity primitives or generated in code. Packages: Unity AI Navigation, Unity Animation Rigging.
