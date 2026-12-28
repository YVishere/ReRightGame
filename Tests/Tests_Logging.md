# Tests Logging File

This file is used by agentic models to log analysis, observations, and insights about the out-of-Unity test harness.

## Log Format
- **Timestamp**: Date and time of log entry
- **Component**: Specific script or system being analyzed
- **Observation**: What was observed or analyzed
- **Impact**: How this affects testing
- **Recommendations**: Suggested improvements or changes

---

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
