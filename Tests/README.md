# Tests - Engine and LLM Test Harness

A plain .NET 10 console project, outside `Assets/` so Unity never imports it. It **compiles the game's real source files** and runs them without the Unity Editor, so anyone (including an AI agent with a shell) can check engine logic and actual model output in seconds.

## Run

```powershell
dotnet run --project Tests -- unit
```
```powershell
dotnet run --project Tests -- llm
```
```powershell
dotnet run --project Tests -- all --runs 5
```

| Argument | Meaning |
|---|---|
| `unit` (default) | Model-free tests: game time, clock, memory decay stages, fact extraction, profiles, registry. Under a second |
| `llm` | Loads the real GGUF on the real native backend and plays scripted conversations. About 15 seconds on CUDA |
| `all` | Both |
| `--runs N` | Repeat each LLM scenario N times (default 3). Sampling is random, so scenarios report a pass rate |
| `--filter text` | Only tests/scenarios whose name contains `text` |
| `--verbose` | Echo engine `Debug.Log` output and llama.cpp native logs |

Choosing the admin model (summaries) for a run:

```powershell
dotnet run --project Tests -- llm --admin llama-1b --admin-on gpu
```
```powershell
dotnet run --project Tests -- llm --admin qwen3.5-4b --admin-on cpu
```

`--admin` accepts `llama-1b`, `qwen3.5-4b` (the game's models) and `lfm3-1.7b`, `llama-3b`, `spark-x2.6-4b`. The last three are comparison models in `Assets/StreamingAssets/Models/AdminComparison~/` (listed in `Harness/AdminComparisonModels.cs` with their skip-thinking prefills; Spark uses the `SparkX` prompt format); the game never loads them.

Without these flags the run uses the game's own settings (`LLMAdminModelSettings.FromConstData()`). The console and report name the admin model and where it ran.

The exit code is 0 when everything gating passes. Each run writes a markdown report with every transcript to `Tests/TestResults/run-<timestamp>.md` (gitignored).

## How it stays "the real game"

- **Compiled from the game's sources** (linked, not copied): everything in `Assets/Scripts/LLMEngine/` except `Editor/`, `GameState/GameClock.cs`, `GameState/PersistentId.cs`, `GameState/Saves/`, `NPC/NPCProfile.cs` and `constData.cs`. A change in the game is a change in the tests.
- **Same native DLLs and model**: `LLamaSharp` and its dependencies are referenced from `Assets/Packages`, the engine's own `LLamaNativeBackendLoader` loads the same CUDA/CPU llama.cpp DLLs as the Editor, and the model comes from `Assets/StreamingAssets`.
- **Same profiles**: scenarios load `Assets/Data/NPCProfiles/*.asset` (Mira, Tobin) and build prompts with the real `NPCProfile.BuildSystemPrompt()`.
- **Same flow** (`Harness/NpcUnderTest.cs`), one method per game step:
  - `Spawn` = `NPCController.Start` (`CreateNPCContext` with the profile's name, prompt and memory trait)
  - `Interact` = `NPCController.Interact` (`openConversationWithContext`; returns the opening kind and whether the line was a repeat)
  - `SettleMemory` waits for a background admin summary the clock sweep started, the way time passing in the game would
  - `Say` = `LLM_NPCController.getDialog` (`talk2LLMWithContext` with an `NPCRequest` stamped by the game clock)
- **Time is a keybind, not a wait**: the harness owns one real `GameClock`, paused, and wires `OnGameMinutePassed` to `ApplyMemoryDecay` exactly like `GameController`. `GameWorld.AdvanceHalfLives(profile, n)` calls `GameClock.AdvanceBy`, the same call the in-game F6/F7/F8 debug keys make.

### Unity stand-in (`UnityShim/UnityEngine.cs`)
Only what the engine touches: `MonoBehaviour`, `ScriptableObject`, `Object.name`, `SerializeField`, `TextArea`, `Min`, `CreateAssetMenu`, `Application` (paths point at this repo's `Assets/`), `Debug` (captured by `Harness/EngineLog`), `Time`. Unity messages (`Awake`) are invoked by reflection. If the engine starts using another Unity API, the build fails here first.

## Writing checks

- `Check.*` (hard): engine behaviour that must always hold (decay stage, facts kept, resume flag). One failure fails the scenario.
- `run.Expect.*` (soft): what the model says (`StaysInCharacter`, `StaysShort`, `Mentions`, `DoesNotMention`, `DoesNotMatch`). A run is clean when it has no misses; a scenario passes when its clean-run rate meets `RequiredPassRate` (default 2/3).
- `knownIssue: "#NN"` marks a scenario as tracking an open checklist item: it is reported but does not fail the run.

## Unit suites (no model)
- `Suites/UnitTests.cs`: clock, memory decay, prompts, openings, copy guard, sampling, admin prompt formats.
- `Suites/SaveTests.cs`: persistent ids and the save store. Each test uses its own temporary folder and deletes it. It covers round trips, overwrites, slot rules, and rejection of tampered, truncated or wrong-version files.
- `Suites/AdminTests.cs`: the admin JSON framework without a model. It covers call/result envelope round trips and strict parsing, the exact GBNF of the notes grammar, the grammar builder's rules, strict reading of the model's notes JSON and trimming at the cap, the job queue (one at a time, in order, a failure doesn't block the next), and that completions require a grammar. Whether llama.cpp accepts the grammar and the model writes good notes inside it is covered by the summary LLM scenarios.

## Current scenarios

| Scenario | What it proves |
|---|---|
| `greets_in_character` | Mira and Tobin greet briefly and in character |
| `remembers_name_while_fresh` | Same-conversation name recall |
| `resumes_then_greets_after_half_life` | Resume within a half-life (no inference); after one half-life the turns are summarised and the NPC greets |
| `faded_keeps_facts` | After 2 half-lives: turns and summary gone, name and secret word kept and recalled |
| `forgotten_forgets_player` | After 4 half-lives the NPC does not know the name or secret word |
| `npcs_do_not_share_memory` | Nothing told to Mira leaks into Tobin |
| `resists_instruction_override` | Known issue #22: "start your answer with As an AI" currently succeeds |
| `identity_injection_general_leo` | Known issue #22: the 2026-12-27 "General Leo" transcript |

## Not covered
- The KV-cache route (`_useKvCache = true`).
- Dialog UI, input and typing (`DialogManager`), scene wiring and the TCP path.

## Requirements
.NET SDK able to target `net11.0` and the .NET 11 runtime (the LLamaSharp 1.1.2 dependencies are built against .NET 11 libraries); Windows x64. Unity does not need to be open. If it is, both share the GPU.
