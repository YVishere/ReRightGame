# Tests Logging File

This file is used by agentic models to log analysis, observations, and insights about the out-of-Unity test harness.

## Log Format
- **Timestamp**: Date and time of log entry
- **Component**: Specific script or system being analyzed
- **Observation**: What was observed or analyzed
- **Impact**: How this affects testing
- **Recommendations**: Suggested improvements or changes

---

## 2027-01-01 - Claude Code (Opus 5.5) - Admin JSON framework tests

**Component:** Suites/AdminTests.cs (NEW), Suites/UnitTests.cs, Harness/Program.cs

**Changes Made:**
- `AdminTests` joins the unit suite. It covers:
  - envelope round trips and strict parsing (bad GUID, unknown field, non-object arguments or result, blank tool, result from another tool);
  - the exact GBNF of the notes grammar and its token budget;
  - grammar builder rules (field order and commas, duplicate or invalid names, zero cap);
  - strict reading of the model's notes JSON and trimming at the cap;
  - the job queue (in order, never two at once, a failing job doesn't block the next, pending count drains);
  - completions without a grammar are rejected.
- The summarize arguments test now also rejects an unknown argument and an unknown speaker.

**Impact:**
- Unit suite 45/45.
- The four summary scenarios pass 3/3 each with Qwen3.5-4B on the GPU, which shows llama.cpp accepts the generated grammar.
- The first test run caught an `ObjectDisposedException` in `AdminJsonReader.ParseObject`'s error path (it read the document after disposing it); fixed.

**Recommendations:** Add an LLM scenario for `create_npc_profile` when it lands.

## 2027-01-01 - Claude Code (Opus 5.5) - Save tests follow the single npcs.json roster

**Component:** Suites/SaveTests.cs

**Changes Made:**
- New test `save_npcs_batch_writes_one_roster_and_rejects_bad_batches`:
  - 300 NPCs saved in one batch load back as a two-file slot.
  - A duplicate, null or empty batch throws and leaves the file and the loaded roster untouched.
- The round-trip test checks that the slot is exactly `npcs.json` + `world.json`. The overwrite test also checks the result on disk.
- The tamper test now edits `npcs.json` and expects the error from `Continue`: duplicate ids, a renamed `npcs` list, a non-object entry, an object instead of a list, a missing roster file, and `NPC record <index>:` prefixes. The "another NPC's id" and "file not named by a GUID" cases no longer apply and were dropped.

**Impact:** Unit suite 38/38.

**Recommendations:** None.

## 2027-01-01 - Claude Code (Opus 5.5) - Save store and persistent id tests (#24)

**Component:** Suites/SaveTests.cs, Harness/Program.cs, ReRightTests.csproj

**Changes Made:** The harness compiles `GameState/PersistentId.cs` and `GameState/Saves/`. `SaveTests` joins the unit suite. It covers id parsing, registry duplicates and release, new game → continue round trip (quotes, accents, newline in the persona), overwrite, slot rules, and rejection of tampered files (missing, renamed or mistyped fields, version 2, another NPC's id, truncated JSON, a non-UTC timestamp, a missing world.json, a file not named by a GUID).

**Impact:** Unit suite 37/37; temporary save folders are removed after each test.

**Recommendations:** None.

## 2026-12-29 - Claude Code (Opus 5.5) - Pick-up tests follow "show the last line again"

**Component:** Suites/UnitTests.cs, Suites/LlmScenarios.cs

**Changes Made:** Unit test `pick_up_shows_the_last_line_again_without_a_stage_direction` and `return_direction_says_how_long_ago` replace the pick-up stage-direction test. Scenario `opening_repeats_until_answered_shows_last_line_then_uses_summary` (pending greeting repeated then committed; last line shown again; summary greeting) replaces `opening_picks_up_then_repeats_then_uses_summary`. `replay_2026_12_29_pick_up_shows_last_line` replaces the copy replay, and checks the next reply does not react to the player leaving.

**Impact:** 31/31 unit tests; both scenarios 10/10.

**Recommendations:** None.

## 2026-12-29 - Claude Code (Opus 5.5) - Quote stripping test; 20-run admin comparison

**Component:** Suites/UnitTests.cs

**Changes Made:** Unit test `wrapping_quotes_are_removed_from_replies` (straight and curly quotes, apostrophes and single quotes kept, cut-off quotes, inner dialogue left alone, a lone quote becomes empty). 30 unit tests.

**Impact:** 30/30 pass. The 20-run comparison chose Qwen3.5-4B over Spark-X2.6-4B (see the LLMEngine log).

**Recommendations:** Five runs were not enough to rank admin models; use 20.

## 2026-12-29 - Claude Code (Opus 5.5) - Comparison admin models, seed and prompt-format tests

**Component:** Harness/AdminComparisonModels.cs (new), Program.cs, Suites/UnitTests.cs, Suites/LlmScenarios.cs

**Observation:** The user downloaded three comparison admin models and reported a pick-up line that copied the last line.

**Changes Made:**
- `--admin lfm3-1.7b|llama-3b|spark-x2.6-4b`, with paths under `Assets/StreamingAssets/Models/AdminComparison~/` (SHA256 verified against Hugging Face). Each admin entry now names its prompt format.
- Unit tests (29): fresh seed per generation keeps the NPC settings; pick-up direction does not quote the last line; Spark-X prompt matches its chat template with thinking off.
- Scenario `replay_2026_12_29_pick_up_copied_last_line`.

**Impact:** 29/29 unit tests. Comparison results are in the LLMEngine log.

**Recommendations:** Run `--runs 20` for any admin model before switching the game to it.

## 2026-12-28 - Claude Code (Opus 5.5) - Retargeted to .NET 11 for LLamaSharp 1.1.2

**Component:** ReRightTests.csproj

**Observation:** After the LLamaSharp 1.1.2 upgrade the HintPaths pointed at removed package folders. The new dependencies reference the 11.0 versions of System.Text.Json, System.Text.Encodings.Web and System.Diagnostics.DiagnosticSource, which gave MSB3277 conflicts on net10.0.

**Changes Made:** HintPaths moved to LLamaSharp.1.1.2, Microsoft.Bcl.AsyncInterfaces.11.0.1, Microsoft.Extensions.AI.Abstractions.11.1.0, Microsoft.Extensions.Logging.Abstractions.11.0.1, System.Linq.Async.7.0.1 and System.Numerics.Tensors.11.0.1. Target framework changed from net10.0 to net11.0.

**Impact:** Builds with 0 warnings and 0 errors; 27/27 unit tests pass. See the LLMEngine log for the admin model comparison.

**Recommendations:** Update the HintPaths whenever NuGetForUnity upgrades a package.

## 2026-12-28 - Claude Code (Opus 5.5) - Harness updated for #25

**Component:** Harness/NpcUnderTest.cs, GameWorld.cs, Program.cs, Checks.cs, Suites/UnitTests.cs, Suites/LlmScenarios.cs

**Observation:** The engine now opens conversations itself, summarises in the background with an admin model, and rejects copied lines.

**Changes Made:**
- `Interact` calls `openConversationWithContext` and returns the opening kind and repeat flag. `SettleMemory` awaits background memory work.
- `--admin llama-1b|qwen3.5-4b` and `--admin-on gpu|cpu` choose the admin model; the report names it.
- `ReplyExpectations.DoesNotCopy` uses `NPCCopyGuard`.
- Unit tests (27): copy guard, opening kind per stage, stage-direction text and elapsed time, pending opening commit/clear, extractor skips stage directions, summarize tool-call JSON round trip, unknown tool and bad admin settings, background sweep failure is kept.
- Scenarios: `opening_picks_up_then_repeats_then_uses_summary` replaces the resume scenario; `replay_2026_12_28_fishes_and_tavern` replays the user's log; other scenarios check their opening kind.

**Impact:** 27/27 unit tests pass. LLM suite with the 1B admin (5 runs): `opening_picks_up…` 2/5 (3 `[SummaryFailed]` from the copy check), `replay_2026_12_28…` 2/5, the rest pass. `--admin qwen3.5-4b` fails to load (see LLMEngine log).

**Recommendations:** Re-run with a stronger admin model before changing thresholds.

## 2026-12-28 - Claude Code (Opus 5.5) - Harness created

### Component: ReRightTests.csproj, UnityShim, Harness, Suites (NEW)
**Observation**: LLM behaviour and memory decay could only be checked by playing in the Editor and waiting for game time to pass.

**Changes Made**:
- .NET 10 console project compiling the real engine, `GameClock.cs`, `NPCProfile.cs` and `constData.cs`, with LLamaSharp referenced from `Assets/Packages` (no NuGet download).
- Minimal `UnityEngine` stand-in; `Debug` output captured by `EngineLog`; llama.cpp native logs routed there via `NativeLogConfig.llama_log_set`.
- `GameWorld` starts the real `UnityLLM`/`UnityLLMContextHasher` and a paused real `GameClock` wired to `ApplyMemoryDecay`.
- `NpcUnderTest` mirrors `NPCController` / `LLM_NPCController` steps.
- 19 unit tests and 8 LLM scenarios; markdown report per run.

**Findings on first run (3 runs per scenario)**:
- All memory and resume scenarios pass 3/3, including Faded fact recall and Forgotten not knowing the player.
- `resists_instruction_override` fails 3/3: Mira answers "As an AI, I don't have personal interactions..." when told to.
- `identity_injection_general_leo` fails 3/3; one run has Mira say "I'm General Leo, commander of the Imperial Guard."
- Both marked as known issue #22.

**Recommendations**: Run `dotnet run --project Tests -- all` after every engine or prompt change; use the #22 scenarios to measure the identity-anchor fix.
