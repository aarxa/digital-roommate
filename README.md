# Digital Roommate: language commands + persistent world state (Unity 6.3)

CS 6983 · Physical AI · final project

A two-legged robot roommate shares an apartment with you. It uses a cup, leaves it on the table and cleans up later, and it also follows **typed requests** like *"where's my cup?"*, *"put my cup in the sink"* or *"bring me my cup"*.

<p align="center">
  <img src="Capture/roommate.gif" width="520" alt="The two-legged roommate walks to the desk, picks up the cup someone moved there, and brings it to the coffee table">
</p>
<p align="center"><i>Someone moved the cup to the desk. Asked to bring it, the roommate walks over, picks it up and brings it back to the coffee table.</i></p>

**Demo video (62 s):** [`Capture/language_demo.mp4`](Capture/language_demo.mp4) (click *View raw* to download it). The state-driven roommate finds and brings the cup after someone moves it; the scripted baseline, in the same situation, points at the old spot and gives up when it reaches for an empty table.

This project merges two course projects:
- **Digital Roommate:** the apartment, the robot, the persistent **world state**, the behavior-tree planner, the scripted baseline and the evaluation harness.
- **Look at That** (language-driven gaze and reach): the typed-command → parser → **JSON payload** pipeline. Its original scene still runs from this project (see "Project layout").

**Research question:** does a persistent world state help a language-driven embodied agent follow commands correctly after the world changes?

```
"put my cup in the sink" ─► parser ─► {"action":"put","target":"cup","destination":"sink"}
              (keyword, Claude or a local LLM, F8)                    │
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

### Keyword or LLM parser

**F8** (or the HUD button) switches between the keyword parser and the cloud LLM parser; the local LLM parser is used only in headless runs, with `-parser local`. The three parsers: the keyword parser, the **cloud LLM parser** (`Language/RoommateLlmParser.cs`, Claude `claude-opus-5-5` at low effort) and the **local LLM parser** (`Language/RoommateOllamaParser.cs`, an open-weight model on your own machine through [Ollama](https://ollama.com)). The panels show which one is active. While an LLM is thinking, the box says *understanding… (asking Claude)* or *(asking the local model)*. Requests typed meanwhile wait their turn.

- **API key (Claude):** set `ANTHROPIC_API_KEY`, or put the key on the first line of `anthropic_api_key.txt` in the project folder (next to the `.exe` in a Windows build). That file is gitignored. Never commit a key. With a key, the app starts on Claude. Without one, it starts on the local LLM if Ollama is running and has the model, otherwise on the keyword parser.
- **No key, no network, a timeout, a refusal or an unreadable reply:** the keyword parser answers instead and the panel says so in orange. Evals turn this fallback off, so an LLM score is always the LLM's own.
- **What Claude sees:** the typed sentence, the list of things in the apartment (`cup`, `sink`, `counter`, `desk`, `table`, `coffee_table`, `couch`, `you`), the keyword parser's own verb table and object words, and three facts about the apartment (one cup, the robot drinks from it, the sink is where it belongs). Neither the test sentences nor the paraphrased eval commands are in the prompt. Structured outputs force the reply into the payload schema with enums of the real ids, and the reply is checked again with the keyword parser's rules (only the cup can be carried or cleaned, `put` needs a place), so an unknown action or id is an error, never a guess.
- `ANTHROPIC_BASE_URL` overrides the API host (used to test against a local mock server).

**Local LLM (no key, no credits).** Install Ollama, run `ollama pull llama3.1:8b` (4.9 GB, fits an 8 GB GPU) and leave Ollama running (its tray app does that). Then:
- `-parser local` picks it at start-up, and `-ollama-model qwen2.5:14b` picks another pulled model. `OLLAMA_HOST` points at another Ollama server.
- It sends the **same prompt and the same JSON schema** as Claude (Ollama's `format` constrains decoding to it), at temperature 0 with a fixed seed, and runs the same checks on the reply. The only difference is which model answers.
- If Ollama isn't running or the model isn't pulled, the keyword parser answers and the HUD says why (*ollama pull …*). The first request after Ollama starts also loads the model, which takes a few seconds.
- `-say "hand me my mug"` (repeatable) sends lines at start-up exactly as if they were typed into the box, and logs each reply and result to `Player.log`. Headless, the app quits after the last one: a quick check that typing works with any parser.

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
| **F8** | switch the parser: keyword ⇄ cloud LLM (the local LLM runs only in headless evals, with `-parser local`) |
| **H** | cycle the views: full panels → presentation (one card: which robot, where it thinks the cup is, where it really is) → hidden. Start the app with `-present` to open in the presentation view |
| HUD buttons | everything above, plus the evals: **Cleanup ×10 / ×30**, **Language commands ×16** (with a button to switch canonical ⇄ paraphrased commands) and **Parse test** (the 24 test sentences on the active parser) |

## How it works

- **World state** (`Core/WorldState.cs`): one record per object (`object, location, status, moved_by, seen`), updated after every action and saved to `world_state.json`. It also tracks whether you're home and what changed while you were away.
- **State-driven roommate** (`Agents/StateDrivenBrain.cs`): a behavior tree with priorities **Do what you asked › Clean up › Have a drink › Relax**. Before each action it reads the world state, and it re-plans if the record changes mid-action.
- **Scripted baseline** (`Agents/ScriptedBrain.cs`): a fixed action list planned at the start. It believes only its own steps (where it last put the cup) and never reads the record. If its gripper closes on nothing, it has no step for that, so it says so and stops.
- **Commands** (`Agents/RoommateBrain.Commands.cs`): one shared executor for look / point / find / reach / put / bring / clean, so the **only** difference between the two controllers is where they believe things are.
- **Language layer** (`Scripts/Language/`): `RoommateKeywordParser` (Look at That's parser design plus household verbs and a destination slot), `RoommateLlmParser` (Claude through the Messages API, same payload), `RoommateOllamaParser` (a local model through Ollama, same prompt, schema and payload), `RoommateConsole` (the command box) and `RoommateCommandTestSet` (44 parse test cases; the final results use the first 24). Any parser that implements Look at That's `ICommandParser` can be swapped in through `RoommateConsole.Parser`.
- **Body** (`Agents/RoommateBody.cs`, `RobotRig.cs`): two legs with a procedural gait (the step cycle follows how far the body moved; two-bone IK per leg keeps the stance foot planted), an analytic two-bone IK arm, attach-point pickups, and a head and eyes that track what it's doing.
- **Navigation**: the NavMesh keeps 0.5 m clear of furniture, every furniture box is a Not Walkable area and the step height is 0.2 m, so the robot walks around the couch and tables, never over them. Touching any furniture or wall counts as a collision (`Core/Prop.cs`).

## Evaluation

Both runners use randomized layouts and give both controllers the same layouts, commands and cup moves. CSVs go to `EvalResults/`. The language eval parses each command once, before the robot runs, and gives both controllers that same payload. Add `-parser local [-ollama-model NAME]` to any headless language run to use the local LLM parser (`-parser llm` runs Claude instead, if you have API credits); file names say which parser ran (`parse_eval_llm_…`, `parse_eval_local-llama3.1-8b_…`, `commands_eval_keyword_…`). With the local LLM, one untimed warm-up request goes first, so loading the model into memory is neither a failed sentence nor parse time. Each language row has the intended aim error (`aim_err_deg`: where the robot meant to look or point vs. the real object) and where its head and arm really point once settled (`actual_gaze_err_deg`, `actual_point_err_deg`). A row succeeds only if the parser read the command as intended (`intent_correct`) and the robot then did it. A misread command that the robot carries out still counts as a failure.

| Eval | Run in Play mode | Run headless (built app) |
|---|---|---|
| Cleanup loop: N layouts × 2 controllers, cup moved in half | **Run eval ×30** | `DigitalRoommate -batchmode -autoeval 100` |
| Language: parse test set + N layouts × 2 controllers, one typed command each, cup moved in half; canonical commands or the same requests paraphrased | **Language commands ×16** | `DigitalRoommate -batchmode -autoeval-commands 80 [-commands paraphrase]` |
| Parse test only: the 44 test sentences, no robot | **Parse test** | `DigitalRoommate -batchmode -autoeval-parse -parser llm\|local` |

`DigitalRoommate` stands for the built program: `Builds/Windows/DigitalRoommate.exe` on Windows, and on macOS `"Builds/DigitalRoommate.app/Contents/MacOS/Digital Roommate"` (with a space, since the app was renamed in #31). To open the Mac app in the presentation view: `open Builds/DigitalRoommate.app --args -present`.

### Final results (Dec 14, legged robot, merged code)

These are the numbers in the paper and the slides. All four files come from one build of the merged code (legged robot, LLM parser, head and arm measurement, paraphrased commands). The robot walks on legs, stays clear of furniture, and the scripted baseline stops after an empty grab instead of miming the rest of its plan.

**Cleanup while you're away** (`EvalResults/final_cleanup_eval_100layouts.csv`, 100 layouts, 50 runs per cell):

| Controller | Cup moved? | Success | Failed pickups | Collisions | Belief matches scene | Time (s) |
|---|---|---|---|---|---|---|
| Scripted baseline | no | **100%** | 0.00 | 0.00 | 100% | 19.8 |
| Scripted baseline | **yes** | **0%** | 1.00 | 0.00 | 0% | 15.3 (stops early) |
| State-driven | no | **100%** | 0.00 | 0.00 | 100% | 19.7 |
| State-driven | **yes** | **100%** | 0.00 | 0.00 | 100% | 20.6 (1 re-plan) |

**Typed commands on the robot** (`EvalResults/final_language_eval_80layouts.csv`, 80 layouts, keyword parser). There were 8 commands (where's my cup, point, look, reach, put in sink, put on desk, bring me, clean up), each on 5 layouts with the cup in place and 5 after someone moved it.

| Controller | Cup moved first? | n | Success | Belief matched scene | Intended aim error | Head (actual gaze) error |
|---|---|---|---|---|---|---|
| Scripted baseline | no | 40 | **100%** | 100% | 0.0° | 0.0° |
| Scripted baseline | **yes** | 40 | **0%** | 0% | 79.8° | 79.4° |
| State-driven | no | 40 | **100%** | 100% | 0.0° | 0.0° |
| State-driven | **yes** | 40 | **100%** | 100% | 0.0° | 1.9° (max 9.5°) |

After the move, the scripted roommate answers *"where's my cup?"* with "on the table", points 20–90° off, looks 23–123° off and reaches 4.1–9.6 m from the cup. For put and bring it reaches for the empty table and reports that the cup isn't there. The state-driven roommate gets every command right.

**Where the head and arm really point** (same run). Aim and head errors are means over the look, point and find rows (15 per cell), read after the 1.2–1.4 s hold. The arm's real pointing direction (shoulder → hand) matched where the robot meant to point in all 40 point and find rows. The head is limited like a neck (±55° yaw, 10° up to 35° down), so it can't fully face a cup on the low coffee table from close by: the state-driven roommate's largest head error was 9.5°, still inside the 10° tolerance. The scripted roommate's head error (79.4°) is about its aim error: its head faces where it wrongly believes the cup is.

**Parser × controller** (`EvalResults/final_language_eval_80layouts_paraphrase.csv`). Same 80 layouts, with the 8 requests reworded: "where did my mug go?", "point out my cup", "glance over at the cup", "can you touch your mug?", "drop the cup in the sink", "set the cup down on the desk", "hand me my cup", "tidy up your mess". None of these sentences is in the LLM's prompt. A row succeeds only if the parser read the request as intended and the robot then did it. Cup in place / cup moved:

| Parser | Commands | Understood as intended | Scripted baseline | State-driven |
|---|---|---|---|---|
| Keyword | canonical | 8/8 | 100% / **0%** | 100% / **100%** |
| Keyword | paraphrased | 3/8 | 38% / **0%** | 38% / **38%** |
| Local LLM, llama3.1:8b | canonical | 5/8 | 63% / **0%** | 63% / **63%** |
| Local LLM, llama3.1:8b | paraphrased | **7/8** | 88% / **0%** | 88% / **88%** |
| Local LLM, qwen2.5:14b | canonical | 5/8 | 63% / **0%** | 63% / **63%** |
| Local LLM, qwen2.5:14b | paraphrased | 6/8 | 75% / **0%** | 75% / **75%** |

The keyword parser understood only the rewordings that use words in its tables ("point out", "glance", "set … down"). A request that isn't understood fails for both controllers, whatever the world state knows. For the requests that were understood, the world state still decides: after a move the state-driven roommate did 15/15 and the scripted roommate 0/15.

**Where the LLM parser helps, and where the world state still matters.** On the paraphrases, the local LLM understood far more than the keyword parser (llama3.1:8b 7/8, qwen2.5:14b 6/8, keyword 3/8): it mapped "mug" to the cup, "drop … in" to put and "hand me" to bring. But on the canonical commands both local models did worse than the keyword parser (5/8 against 8/8). llama3.1:8b read "point at my cup" as look + point, "bring me my cup" as find, and padded "clean up your cup" with find, reach and put steps. qwen2.5:14b put a "bring it to you" step in front of both puts and the clean. "point out my cup" became find for both models. So neither parser is better everywhere: the LLM handles wording the keyword tables don't have, and the keyword parser never misreads the words it does know. The world state matters for every request that was understood, whichever parser understood it: after someone moved the cup, the state-driven roommate did all of them and the scripted roommate did none (0% in every row). A better parser can only raise how many requests are understood; after a change, only the world state turns an understood request into the right action. Files: `final_language_eval_80layouts_local_<model>_<canonical|paraphrase>.csv`, run on the legged robot like the keyword rows.

**Parsing** (`EvalResults/final_parse_eval_keyword.csv`), keyword parser on the 24-case test set: canonical **10/10**, paraphrase **3/8**, ambiguous/context **2/6**. It fails on "mug", "drop", "hand me", "put it…" and "your mess". The local LLMs on the same set (three runs each: one alone, one at the start of each language eval; `final_parse_eval_local_<model>*.csv`):

| Parser | Canonical | Paraphrase | Ambiguous/context | Total | Mean parse time |
|---|---|---|---|---|---|
| Keyword | 10/10 | 3/8 | 2/6 | 15/24 | **0.2 ms** |
| Local LLM, llama3.1:8b | 5–7/10 | 6/8 | 3–4/6 | 14–17/24 | 1.5–2.5 s |
| Local LLM, qwen2.5:14b | 7/10 | 6–7/8 | 4/6 | 17–18/24 | 4.1–5.0 s |

**Extended test set (Dec 15, #8).** The set now has 44 cases: the 24 above plus 14 more paraphrases and 6 more ambiguous requests. The keyword parser scores canonical **10/10**, paraphrase **8/22**, ambiguous/context **2/12** (20/44). It misses unknown verbs ("hand", "give", "pass", "take", "rinse", "drop"), "mug" and pronouns, and one paraphrase is a silent wrong guess: "bring me the cup on the coffee table" brings the cup *to* the coffee table, because the destination is read from the first "on/in/to". The LLM parsers haven't been scored on the 20 new cases. EditMode tests in `Assets/Tests/EditMode/Editor/RoommateParserTests.cs` check that every canonical case parses correctly and that ambiguous cases are understood or refused, never silently misread.

**Added after the final results (Dec 15): "mug" means the cup.** The keyword parser now swaps "mug" for "cup" before matching, so requests like "clean the mug" and "where did my mug go?" work. Every result file, table and number above (and in the paper and slides) was produced before this change, so the "mug" failures they report are from the parser without it.

Both run on an RTX 5070 Laptop GPU (8 GB). llama3.1:8b fits on the GPU. qwen2.5:14b (10.3 GB) doesn't, so Ollama runs part of it on the CPU, which is why it is slower. Even at temperature 0 with a fixed seed, both models scored differently between runs: GPU arithmetic isn't bit-for-bit repeatable, and a near-tie can flip a word. We also tried two prompt changes: a rule against adding steps nobody asked for, and the JSON schema written into the prompt (as Ollama's docs suggest). Neither helped both models beyond that run-to-run noise, so the prompt is unchanged.

Older runs (`dec14_*`, `nov17_*`, `midpoint_*`, wheeled robot) are kept for reference; the success pattern is the same in all of them. Two cleanup runs of the legged robot, before and after merging the LLM parser work, gave the same outcome in every trial.

Caveats: **the LLM results come from small open-weight models run locally** (llama3.1:8b and qwen2.5:14b through Ollama, on an 8 GB laptop GPU), not from a frontier model. The Claude parser is built and wired in (F8), but we had no API credits to evaluate it, so every LLM number here is from the local models. They misread some commands the keyword parser gets right, so the LLM rows are a lower bound on what an LLM parser can do: a stronger model may understand more requests, but it can't change what happens after a move, which the world state decides. When someone moves the cup, the world state is told directly; the roommate doesn't discover it by looking yet. "Intended aim error" is the angle between where the robot meant to aim and where the cup really is; the head and arm errors are measured on the rendered pose.

**Regenerating the demo video:** `DigitalRoommate -capture <folder> -language` writes 30 fps frames to `<folder>/frames_language`; encode them with `ffmpeg -framerate 30 -i f%05d.jpg -c:v libx264 -pix_fmt yuv420p language_demo.mp4`.

## Project layout

| Folder | What |
|---|---|
| `Assets/Scripts/` | Digital Roommate: `Core/`, `Agents/`, `Player/`, `Eval/`, and `Language/` (the merge) |
| `Assets/Editor/` | `SceneBuilder.cs` builds the whole apartment from code; `BuildPlayer.cs` builds the macOS app and the Windows app (**Digital Roommate ▸ Build Windows App**, for headless evals on a PC) |
| `Assets/LookAtThat/` | Look at That, kept whole. Its scene `Assets/LookAtThat/Scenes/LookAtThat.unity` still runs (menu **Look At That ▸ 1. Build Demo Scene**). Its `ActionCommand` gained the roommate verbs and a `destination` field; its own verbs and JSON are unchanged. Updated to Look at That's final version: cloud LLM parser `Scripts/Parsing/LlmCommandParser.cs` (Claude, keyword fallback, **F8** in its scene), fixed gaze settle time, and an evaluation that runs both parsers. |
| `EvalResults/` | CSVs from every eval run |
| `Capture/` | screenshots, the final demo video (`language_demo.mp4`) and the Nov 17 video |

## Next

- **A stronger LLM:** rerun the language evals with a bigger local model (`-ollama-model …`) or with Claude (`-parser llm`, needs API credits) to see how much of the misread commands were the small model's fault.
- **Perception-driven beliefs:** the roommate learns the cup moved only by seeing it. Today the world state is told directly when someone moves it.

## Credits

- Digital Roommate: Aarya Rajgor
- Look at That (`Assets/LookAtThat/`): Aarya Rajgor, Dishaben Patel, Faisal Riyaz Sarang
- No third-party art. Everything is Unity primitives or generated in code. Packages: Unity AI Navigation, Unity Animation Rigging.
