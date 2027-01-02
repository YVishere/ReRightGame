# LLMEngine - Local LLM Engine Module

This directory is a self-contained Unity assembly (`LLMEngine.asmdef`) that runs a local Large Language Model through LLamaSharp 1.1.2 / llama.cpp for AI NPC conversations. It was previously `Assets/Scripts/UnityAIScripts`.

Game code talks to the engine only through the public API in `API/` (`LLMEngine_intf`, `NPCRequest`, `NPCReply`, `NPCOpeningRequest`, `NPCOpening`, `NPCMemoryTrait`, `LLMEngineException`) and reads limits from `Config/LLMConstData`. The engine references one other assembly, `GameState` (`Assets/Scripts/GameState`), for the `GameTimestamp` type; it never reads `GameClock` itself, the game passes time in. Everything else (`NPCContext`, `NPCHistoryManager`, `NPCMemoryExtractor`, `NPCOpeningDirector`, the admin model, the native loader) is `internal` and can change without touching game code.

The engine runs **two models**:
- the **conversation model** (`_LLM_MODEL_RELATIVE_PATH`) speaks as the NPCs;
- the **admin model** (`_LLM_ADMIN_MODEL_RELATIVE_PATH`) does background work through tool calls. Today its one tool is `summarize_conversation`; it is the first piece of the director/admin LLM (#16). It can live on the GPU or in system RAM (`_LLM_ADMIN_MODEL_PLACEMENT`).

## Directory Structure

```
LLMEngine/
├── LLMEngine.asmdef              Runtime assembly, auto-referenced by Assembly-CSharp; references GameState
├── API/
│   ├── LLMEngine_intf.cs         Engine contract used by game code
│   ├── NPCRequest.cs             Validated request DTO (NPC id + player message)
│   ├── NPCReply.cs               Validated reply DTO (text + truncation info)
│   ├── NPCOpeningRequest.cs      Validated "player walked up" request (NPC id + game time)
│   ├── NPCOpening.cs             Opening line + its NPCOpeningKind + whether it was repeated
│   ├── NPCOpeningKind.cs         FirstMeeting, PickUpWhereLeftOff, ReturnAfterSummary, ReturnAfterFading, StrangerAgain
│   ├── NPCMemoryTrait.cs         Per-NPC memory half-life in game seconds
│   └── LLMEngineException.cs     Single exception type + LLMFailure enum
├── Config/
│   ├── LLMConstData.cs           Every engine constant (model paths, limits, sampling, memory)
│   ├── LLMModelPlacement.cs      Gpu or Cpu (system RAM) for the admin model
│   └── LLMAdminPromptFormat.cs   ModelChatTemplate or SparkX (prompt layout for the admin model)
├── Admin/
│   ├── LLMAdmin.cs               Admin model: load with placement, tool registry, Call, Complete
│   ├── LLMAdminModelSettings.cs  Admin model path, placement, assistant prefill, prompt format, context, CPU threads
│   ├── AdminPromptWriter.cs      Builds the admin prompt: the model's own chat template, or Spark-X's layout
│   ├── AdminTool.cs              Tool contract: Name + Run(AdminToolCall) → AdminToolResult
│   ├── AdminToolCall.cs          Call envelope {tool, npc_id, arguments}: ToJson / Parse
│   ├── AdminToolResult.cs        Result envelope {tool, npc_id, result}: ToJson / Parse / Reader
│   ├── AdminJsonGrammar.cs       Builds the GBNF grammar that forces the admin's JSON answer (+ AdminJsonField)
│   ├── AdminJobQueue.cs          Runs admin jobs one at a time, first in first out
│   ├── AdminJsonReader.cs        Strict JSON reading that throws LLMEngineException
│   ├── AdminJsonWriter.cs        Writes one JSON object to a string
│   ├── AdminCompletion.cs        The admin model's JSON answer + token count
│   └── SummarizeConversationTool.cs  summarize_conversation: notes, copy check, one retry
├── Conversation/
│   ├── NPCOpeningDirector.cs     Chooses the opening kind, writes the stage direction, commits it
│   └── NPCPendingOpening.cs      Opening line shown but not yet answered
├── Backend/
│   ├── UnityLLM.cs               MonoBehaviour implementing LLMEngine_intf; owns model + inference
│   ├── NPCSampling.cs            Fresh sampling pipeline (new seed) for every NPC generation
│   └── LLamaNativeBackendLoader.cs  CUDA-first, CPU-fallback native DLL preload
├── Context/
│   ├── NPCContext_intf.cs        Per-NPC state contract (internal)
│   ├── NPCContext.cs             Per-NPC state implementation (internal)
│   └── UnityLLMContextHasher.cs  MonoBehaviour holding Guid -> NPCContext_intf
├── Memory/
│   ├── NPCHistoryManager.cs      Prompt building, L1/L2 memory fold, output cleaning
│   ├── NPCMemoryExtractor.cs     L3 regex facts + keyword ranking
│   ├── NPCMemoryDecay.cs         Game-time forgetting: Fresh → Summarized → Faded → Forgotten
│   └── NPCCopyGuard.cs           Longest run of words copied from earlier lines
└── Editor/
    ├── LLMEngine.Editor.asmdef   Editor-only assembly
    ├── LLamaBackendSetup.cs      Disables duplicate CPU backend plugins
    └── LLamaCpuBackendBuildCopier.cs  Ships CPU backend variants into Windows builds
```

## Public API

### LLMEngine_intf
```csharp
public interface LLMEngine_intf
{
    void CreateNPCContext(Guid npcId, string npcName, string systemPrompt, NPCMemoryTrait memoryTrait);
    bool containsNPC(Guid npcId);
    Task<NPCOpening> openConversationWithContext(NPCOpeningRequest request);
    Task<NPCReply> talk2LLMWithContext(NPCRequest request);
    void ApplyMemoryDecay(GameTimestamp now);
    bool CanResumeConversation(Guid npcId, GameTimestamp now);
    void CloseNPCContext(Guid npcId);
}
```
- Accessed through `UnityLLM.Instance`. The getter throws `[EngineNotInScene]` if no `UnityLLM` component has woken up.
- `CreateNPCContext` takes the NPC's display name (used in admin summaries and logs); a blank name throws `[InvalidRequest]`.
- `openConversationWithContext` is called when the player walks up to an NPC. It returns the NPC's opening line; see **Opening lines** below.
- `CanResumeConversation` is true only if the NPC has had a successful conversation and is still in the Fresh stage (less than one half-life idle). The game no longer needs it (the opening kind carries the same information); it stays for tests and tools. It throws `[ContextNotFound]` for an unknown NPC and `[InvalidRequest]` if `now` is earlier than the last conversation.
- New capabilities (streaming, NPC actions) are meant to arrive as additional interfaces implemented by `UnityLLM`, so existing callers never change.

### NPCRequest
- `NPCRequest(Guid npcId, string playerMessage, GameTimestamp sentAt)` validates in the constructor and throws `[InvalidRequest]` for an empty id, a blank message, or a message longer than `LLMConstData._USER_LLM_INPUT_CHAR_LIM`. `sentAt` is the game time of the turn (the game passes `GameClock.Instance.Now`).

### NPCOpeningRequest / NPCOpening
- `NPCOpeningRequest(Guid npcId, GameTimestamp at)` throws `[InvalidRequest]` for an empty id.
- `NPCOpening`: `NpcId`, `Kind` (`NPCOpeningKind`), `Line` (`NPCReply`), `Text`, `IsRepeat` (true when the same unanswered line was shown again without inference).

### NPCMemoryTrait
- `NPCMemoryTrait(long halfLifeGameSeconds)` or `NPCMemoryTrait.FromGameMinutes(int)`; throws `[InvalidRequest]` unless the half-life is positive. Built from the NPC's `NPCProfile.MemoryHalfLifeGameMinutes`.

### NPCReply
- `NpcId`, `Text`, `WasCutByTokenLimit`, `GeneratedTokenCount` (get-only).
- The constructor throws `[EmptyReply]` when the cleaned text is blank, so a reply object always has usable text.

### LLMEngineException and LLMFailure
Every engine failure is an `LLMEngineException` carrying an `LLMFailure` and, when relevant, the `NpcId`. The message format is `[Failure] NPC <id>: <detail>`.

| LLMFailure | Thrown when |
|---|---|
| `EngineNotInScene` | `UnityLLM` or `UnityLLMContextHasher` component missing from the scene |
| `ModelNotLoaded` | Model file missing, weights failed to load, or a call arrives before `Awake` loaded the model (inner exception = startup failure) |
| `NativeBackendMissing` | Neither the CUDA nor the CPU llama backend could be loaded |
| `ContextNotFound` | No context hashed for the NPC id |
| `ContextAlreadyExists` | `CreateNPCContext` called twice for one NPC |
| `EngineShuttingDown` | Context creation after `OnApplicationQuit` released all contexts |
| `InvalidRequest` | Bad id, blank prompt/message, message over the character limit |
| `InferenceFailed` | Any non-engine exception during inference (wrapped, original kept as inner exception) |
| `EmptyReply` | The model produced no usable text |
| `ContextOverflow` | Prompt still exceeds the token budget after folding memory down to the minimum verbatim turns |
| `SummaryFailed` | The admin summary threw, returned no text, or copied the conversation on both attempts (message quotes the last attempt) |
| `ConversationInFlight` | A second request arrives for an NPC whose reply is still being generated |
| `InvalidMemoryState` | An NPC that has talked and is Fresh has no line of its own to pick up from |

There are no silent fallbacks: no substituted greetings, no stale summaries, no null contexts. The only fallback is the explicit, logged CUDA to CPU backend switch described below.

## Core Components

### UnityLLM.cs (Backend)
- `public class UnityLLM : MonoBehaviour, LLMEngine_intf`.
- `Awake()` sets the instance and calls `LoadModel()`. A failure is stored and logged with `Debug.LogException`; later calls throw `[ModelNotLoaded]` with that failure as the inner exception.
- `LoadModel()`:
  1. `LLamaNativeBackendLoader.PreloadBackendDlls()` picks CUDA or CPU.
  2. Resolves the model at `Application.streamingAssetsPath + LLMConstData._LLM_MODEL_RELATIVE_PATH` and throws if it is missing.
  3. Builds `ModelParams` with `ContextSize = _LLM_CONTEXT_SIZE_TOKENS` and `GpuLayerCount = _LLM_NUM_GPU_LAYERS` on CUDA or `0` on CPU.
  4. If loading weights with GPU layers throws, it logs an error and retries with 0 GPU layers.
  5. Logs backend, GPU layer count and whether GPU offload is active.
- `_llmStartupSelfTest` runs the Bob poem conversation once on a disposable context.
- `talk2LLMWithContext(NPCRequest)` routes to `talk2LLMStateless` (default) or `talk2LLMWithKvCache` behind `LLMConstData._useKvCache`. Engine exceptions pass through; anything else becomes `[InferenceFailed]`.
- `LoadModel()` finishes by loading the admin model (`LLMAdmin.Load(LLMAdminModelSettings.FromConstData(), backend)`) unless one is already loaded (the test harness loads its own choice first).
- `openConversationWithContext(NPCOpeningRequest)`: applies due memory decay, returns the pending opening again if the player never answered it, shows the NPC's last line again when the memory is Fresh, otherwise generates a new line from a stage direction and stores it as pending. See **Opening lines**.
- `talk2LLMStateless` commits any pending opening (stage direction + line) to history, appends the player turn, builds the prompt, generates, then appends the assistant turn. On any failure the player turn is removed again so history stays consistent.
- **Fresh seed per generation** (`NPCSampling.FreshFor`): every reply and opening line gets a new `DefaultSamplingPipeline` with a new seed, built from the NPC's settings. Before 2026-12-29 each NPC kept one pipeline, so one seed, and the same prompt always produced the same reply; a retry was identical to the reply it replaced.
- **Copy guard on replies and opening lines**: if a reply repeats `_LLM_COPY_MAX_SHARED_WORDS` (6) or more words in a row from one of the NPC's earlier lines or its summary notes, it logs a warning and generates once more with a new seed, `_NPC_LLM_COPY_RETRY_TEMPERATURE` (0.95) and an extra system line (`NPCOpeningDirector.SayItInNewWordsDirection`) telling it to use new words. If the second reply also copies, it is kept as the model wrote it and a second warning is logged.
- `model` and `parameters` are `internal static` (read by `NPCHistoryManager`).

### LLMAdmin.cs (Admin)
- **JSON in, JSON out**: every admin job is an `AdminToolCall(toolName, npcId, argumentsJson)` and answers with an `AdminToolResult(toolName, npcId, resultJson)`. Both are envelopes that write and read as JSON:
  ```
  call:   {"tool": "summarize_conversation", "npc_id": "<guid>", "arguments": {...}}
  result: {"tool": "summarize_conversation", "npc_id": "<guid>", "result": {"notes": "..."}}
  ```
  The arguments and result must be JSON objects. `Parse` is strict: missing or unknown fields, a bad GUID or a non-object throw `[InvalidRequest]`. `result.Reader(expectedTool)` throws if the result came from a different tool. The envelopes are the shape the director model (#16) and an out-of-process admin (#17) will use.
- **`Call`**: looks the tool up by name (unknown names throw `[InvalidRequest]` listing the known tools) and checks the admin model is loaded. It then queues the job on `AdminJobQueue`, so admin jobs run **one at a time, first in first out**. A failed job's exception goes to its own caller and the next job still runs. `PendingJobCount` counts queued plus running jobs (for the new-game loading screen). A tool that answers for a different tool or NPC throws `[InvalidRequest]`. With `_llmDebug` the result envelope is logged.
- **Output grammar**: `Complete(request, temperature, outputGrammar, npcId)` requires an `AdminJsonGrammar`; there is no free-text admin completion. The grammar goes into the sampler (`DefaultSamplingPipeline.Grammar`), so the model can only write an object with exactly the declared fields.
  - `AdminJsonGrammar.Object(AdminJsonField.Text(name, maxChars), ...)` builds it. Each text field is one line (no control characters; only `\"` and `\\` escapes) of 1 to `maxChars` characters, which bounds the answer's length.
  - `TokenBudget` is the longest answer the grammar allows. It is the `MaxTokens`, so the JSON always closes before the limit. Using the whole budget anyway throws `[InferenceFailed]`.
  - Field names: lowercase letters, digits and `_`; duplicates throw.
- **Placement**: `Gpu` puts all layers on the GPU when the CUDA backend is active (on the CPU backend it logs a warning and runs on the CPU, the same explicit fallback as the conversation model). `Cpu` keeps the weights and KV cache in system RAM (`GpuLayerCount = 0`, `NoKqvOffload`, no op offload) and limits it to `_LLM_ADMIN_CPU_THREADS` so it does not starve Unity's main thread.
- **Complete**: formats the request with `AdminPromptWriter` (`ModelChatTemplate` = the GGUF's template through llama.cpp's built-in matcher; `SparkX` = Spark-X2.6's layout written out, because llama.cpp's matcher rejects its Jinja template), appends `AssistantPrefill` (Qwen3.5 uses `_LLM_QWEN_SKIP_THINKING_PREFILL` to skip its thinking block), strips a completed `<think>…</think>` block and throws `[InferenceFailed]` if the model opens one it never closes.
- Loading twice throws; a load failure is kept and reported by later calls as `[ModelNotLoaded]`.

### SummarizeConversationTool.cs (Admin)
- Arguments JSON: `npc_name`, `earlier_summary`, `lines[] { speaker: player|npc, text }`. Stage directions are left out. Unknown fields throw.
- **Result JSON: `{"notes": "..."}`**. The model's answer is forced by `NotesGrammar` (one `notes` field of at most `_LLM_SUMMARY_MAX_CHARS` characters), and the worked example's answer is written in the same JSON. `ReadModelNotes` reads the model's JSON strictly (`[SummaryFailed]` on blank notes or a wrong shape). `ReadNotes(result)` is what `NPCHistoryManager` uses to get the notes out of the result envelope.
- Prompt: an instruction to write third-person notes in its own words (player's name, likes and requests first; "the player" when no name was given, never an invented one; never the example's names), one worked example with names that exist nowhere in the game (Brannoc and Pell; using a real NPC's name leaked into notes), then the real transcript with name labels (`Mira:` / `Player:`).
- **Copy check**: if the notes repeat 6+ words in a row from any line, it logs a warning and retries at `_LLM_SUMMARY_RETRY_TEMPERATURE`. A second copy throws `[SummaryFailed]` quoting the attempt. Notes that reach the character cap (the grammar closed them mid-sentence) are trimmed to the last full sentence.

### NPCOpeningDirector.cs (Conversation)
- `ChooseKind`: never talked → `FirstMeeting`; Fresh → `PickUpWhereLeftOff`; Summarized → `ReturnAfterSummary`; Faded → `ReturnAfterFading`; Forgotten → `StrangerAgain`.
- `LastLineShownAgain` returns the NPC's last line from history for `PickUpWhereLeftOff` (no inference; throws `[InvalidMemoryState]` if there is none).
- `BuildStageDirection` writes the system-role instruction for the generated kinds, e.g. *"the player you talked with about 2 hours ago has come back. Greet them in one short line that shows you remember them."* Elapsed game time is phrased by `DescribeElapsed` ("a minute", "about 5 hours", "about 2 days"). `PickUpWhereLeftOff` has no stage direction and throws `[InvalidRequest]` if asked for one.
- `CommitPendingOpening` appends the stage direction (system message) and the line (assistant message) to history when the player replies.

### LLamaNativeBackendLoader.cs (Backend)
Preloads llama.cpp DLLs with `LoadLibraryEx(LOAD_WITH_ALTERED_SEARCH_PATH)` before LLamaSharp's `NativeApi` initialises, so its `DllImport("llama")` binds to the backend chosen here.

- **CPU variant**: picks `avx512`, `avx2`, `avx` or `noavx` with `IsProcessorFeaturePresent`.
- **CUDA first**: loads `ggml-base`, `ggml-cpu` (from the matching CPU variant folder), `ggml-cuda`, `ggml`, `llama`.
- **CPU fallback**: if the CUDA package/folder/DLL is missing or any load fails (for example Win32 error 126 when the CUDA 12 runtime is not installed), every handle from the partial attempt is freed and the loader logs a warning naming the reason. It then loads `ggml-base`, `ggml-cpu`, `ggml`, `llama` from the CPU variant folder.
- Throws `[NativeBackendMissing]` only if CPU also fails, quoting both reasons.
- Folder layout:

| | CUDA | CPU |
|---|---|---|
| Editor | `Assets/Packages/LLamaSharp.Backend.Cuda12.Windows.*/LLamaSharpRuntimes/win-x64/native/cuda12` | `Assets/Packages/LLamaSharp.Backend.Cpu.*/LLamaSharpRuntimes/win-x64/native/<variant>` |
| Windows build | `<Game>_Data/Plugins/x86_64` | `<Game>_Data/Plugins/x86_64/LLamaSharpCpu/<variant>` |

- Windows x64 only; other platforms throw `[NativeBackendMissing]`.

### UnityLLMContextHasher.cs (Context)
- `Dictionary<Guid, NPCContext_intf>`; all members are `internal`.
- `getNPCContext` throws `[ContextNotFound]`; `HashNPC` throws `[ContextAlreadyExists]` or `[EngineShuttingDown]`; `removeNPC` returns the removed context.
- `OnApplicationQuit()` closes every context and sets `contextsReleasedOnQuit`, so the `CloseNPCContext` calls from NPC `OnDestroy` that follow at quit are no-ops.

### NPCContext_intf.cs / NPCContext.cs (Context)
Internal per-NPC state: `Guid NpcId`, `ChatHistory History`, `InteractiveExecutor Executor` and `ChatSession Session` (null in stateless mode), `InferenceParams`, `SystemPrompt`, `LastAccessed`, `ConversationSummary` (L2), `RememberedFacts` (L3), `FadingKeywords` (L3), `Close()`.

### NPCHistoryManager.cs (Memory)
- `WithReplyStyle` appends the reply-length rule (`_NPC_REPLY_MAX_SENTENCES`, `_NPC_REPLY_MAX_WORDS`) to the persona.
- `BuildPrompt(ctx)` / `BuildPrompt(ctx, uncommittedMessages)` composes system prompt + memory + verbatim turns (+ an uncommitted stage direction for openings). Above `_LLM_FOLD_TRIGGER_FRACTION` of the budget it folds the oldest turns down to `_LLM_FOLD_TARGET_FRACTION`. If the prompt still exceeds the budget it throws `[ContextOverflow]`.
- The fold is atomic: it counts the messages to evict without mutating, asks the admin model's `summarize_conversation` tool for notes, and only then removes them and records L3 facts/keywords. A `[SummaryFailed]` leaves the history untouched. A fold that finishes after the NPC was closed discards its notes.
- The summary goes into the system prompt as *"Notes about your earlier talk with the player (written about you in the third person; use your own words and never repeat them word for word)"*.
- `LinesTheReplyMustNotCopy` = the NPC's own earlier lines + its notes (input to the copy guard).
- With `_llmDebugPrompts` every composed prompt is logged.
- `CleanOutput` cuts at role headers and removes double quotes that only wrap the line (`WithoutWrappingQuotes`: straight or curly; a lone opening or closing quote from a cut-off reply too). Lines with quotes inside them, such as `"Hi," she said. "Come in."`, are left as written, and single quotes are never touched because they double as apostrophes. The KV route applies the same rule; `TrimToLastCompleteSentence` trims replies that hit `MaxTokens`; `RemoveLastMessage` rolls back a failed turn.

### NPCMemoryExtractor.cs (Memory)
L3 memory without a model (stage directions are skipped): speaker-aware regex facts (name, nickname, secret word/code/password, origin), capped at `_LLM_REMEMBERED_FACTS_CAPACITY`; keyword ranking with stop words, minimum score `_LLM_KEYWORD_MIN_SCORE`, `_LLM_KEYWORDS_PER_FOLD` per fold, LRU-ordered and capped at `_LLM_FADING_KEYWORDS_CAPACITY`.

### NPCMemoryDecay.cs (Memory) — Memory trait (#6) and lifecycle sweep (#7)
Each context stores `LastConversationAt` (a `GameTimestamp`, set from `NPCRequest.SentAt` after a successful reply) and its current `DecayStage`. The stage is the number of half-lives since the last conversation:

| Half-lives idle | Stage | What the NPC keeps |
|---|---|---|
| < `_MEMORY_SUMMARIZE_AFTER_HALF_LIVES` (1) | Fresh | Everything |
| ≥ 1 | Summarized | Verbatim turns folded into the L2 summary (one summariser call); summary, facts, keywords |
| ≥ `_MEMORY_FADE_AFTER_HALF_LIVES` (2) | Faded | Verbatim turns dropped after L3 extraction, summary dropped, oldest keywords trimmed to `_MEMORY_FADED_KEYWORD_FRACTION`; facts stay |
| ≥ `_MEMORY_FORGET_AFTER_HALF_LIVES` (4) | Forgotten | Persona only; facts and keywords cleared |

- **Sweep path (#7)**: `ApplyMemoryDecay(now)` → `NPCMemoryDecay.ApplySweep` per context, on every `GameClock.OnGameMinutePassed` (wired in `GameController`). When the Summarized stage is due it starts the admin summary **in the background** and stores the task in `ctx.MemoryWork`; Faded and Forgotten apply directly. Contexts with `ConversationInFlight` or unfinished memory work are skipped. A failed summary is kept (and logged with `Debug.LogException`) so the next conversation reports it instead of the sweep retrying every minute.
- **Before a conversation**: `openConversationWithContext` and `talk2LLMWithContext` run `ApplyBeforeConversation`, which first awaits any background memory work (re-throwing its failure), then summarises synchronously if the stage became due without a sweep, then applies Faded/Forgotten.
- A stage is applied once; changing stage discards a pending opening line. `MarkConversationHappened` resets the context to Fresh; it runs only after a player message, so an unanswered opening line never resets the memory timer.
- The decay log prints the stage, facts, keywords and the full summary text.
- **KV-cache mode** (`_useKvCache = true`): the cache holds verbatim tokens that cannot be rewritten, so only Forgotten applies; it rebuilds a fresh executor and session (`UnityLLM.RebuildKvSession`).
- A timestamp earlier than `LastConversationAt` throws `[InvalidRequest]`.

### Editor/LLamaBackendSetup.cs
Runs on domain reload. Disables every `LLamaSharp.Backend.Cpu` DLL as a Unity plugin for the Editor, Any Platform and Standalone Win64, so duplicate `llama.dll` names never reach the plugin system or a build. The engine loads CPU DLLs itself by path. Also copies a `ggml-cpu.dll` next to the CUDA `llama.dll` (no longer needed by the loader, which loads the CPU-matched `ggml-cpu.dll` instead).

### Editor/LLamaCpuBackendBuildCopier.cs
`IPostprocessBuildWithReport`. After a Standalone Win64 build it copies every CPU variant folder into `<Game>_Data/Plugins/x86_64/LLamaSharpCpu/<variant>` so the CPU fallback works in players. It throws `BuildFailedException` if the CPU package or the player data folder is missing.

## Opening lines

When the player walks up, the NPC speaks first from a **stage direction**, not from a fake player "Hello":

| Situation | Kind | Inference |
|---|---|---|
| Never talked | `FirstMeeting` | yes |
| Back within one half-life | `PickUpWhereLeftOff`: the NPC's last line shown again, `IsRepeat = true` | **no** |
| Walks up again without having replied to a generated opening | same line, `IsRepeat = true` | **no** |
| Back after 1–2 half-lives | `ReturnAfterSummary` (greets from the admin notes) | yes |
| Back after 2–4 half-lives | `ReturnAfterFading` (vague recognition; facts still in memory) | yes |
| Back after 4+ half-lives | `StrangerAgain` | yes |

A generated pick-up line (2026-12-28 to 12-29) was replaced by showing the last line again: the 1B first copied its last line, then, told the player had walked away, reacted to it ("What's wrong? Did I say something you didn't like?") instead of carrying on.

A generated line is held as `ctx.PendingOpening` and is **not** in the history until the player replies; then the stage direction and the line are committed in front of the player's message. Walking away without replying commits nothing, so repeated visits do not fill the summary with greetings. In KV-cache mode the cached session cannot take the inserted lines, so the pending line is dropped with a warning when the player replies.

## Request Flow

1. `NPCController.Start()` calls `UnityLLM.Instance.CreateNPCContext(npcID, profile.DisplayName, persona, NPCMemoryTrait.FromGameMinutes(profile.MemoryHalfLifeGameMinutes))`, with the persona from `NPCProfile.BuildSystemPrompt()`.
2. The player interacts. `DialogManager.OpenAIDialog` calls `LLM_NPCController.getOpeningLine`, which awaits `openConversationWithContext(new NPCOpeningRequest(npcID, GameClock.Instance.Now))`.
3. Each typed message goes through `DialogManager.ShowDialog` → `LLM_NPCController.getDialog` → `talk2LLMWithContext(new NPCRequest(npcID, userMessage, GameClock.Instance.Now))`.
4. On success the text is typed out. On any exception `DialogManager` logs it with `Debug.LogException` and closes the dialog.
5. Every game minute the sweep may start a background admin summary or apply Faded/Forgotten.
6. `NPCController.OnDestroy()` calls `UnityLLM.Instance.CloseNPCContext(npcID)`.

## Configuration (Config/LLMConstData.cs)

| Constant | Purpose |
|---|---|
| `_llmDebug` | Memory-fold, decay-stage and opening-line debug logging |
| `_llmDebugPrompts` | Log every composed conversation prompt |
| `_llmStartupSelfTest` | Run the Bob self-test conversation on startup |
| `_useKvCache` | `false` = stateless prompt rebuild (default), `true` = per-NPC InteractiveExecutor + ChatSession |
| `_LLM_MODEL_RELATIVE_PATH` | Model path under StreamingAssets |
| `_LLM_*_PACKAGE_PATTERN`, `_LLM_*_SUBPATH`, `_LLM_PLAYER_*` | Native backend folder layout |
| `_USER_LLM_INPUT_CHAR_LIM` | Max player message length (also the dialog input field limit) |
| `_USER_LLM_OUTPUT_TOKEN_LIM` | `MaxTokens` per NPC reply |
| `_NPC_REPLY_MAX_SENTENCES`, `_NPC_REPLY_MAX_WORDS` | Reply-length rule in the system prompt |
| `_NPC_LLM_TEMPERATURE`, `_NPC_LLM_REPEAT_PENALTY`, `_NPC_LLM_NUCLEAS_SAMPLING` | NPC sampling |
| `_LLM_CONTEXT_SIZE_TOKENS`, `_LLM_NUM_GPU_LAYERS` | Model context size and GPU offload (`-1` = all layers on CUDA) |
| `_LLM_FOLD_TRIGGER_FRACTION`, `_LLM_FOLD_TARGET_FRACTION`, `_LLM_MIN_VERBATIM_MESSAGES` | Memory fold hysteresis |
| `_LLM_LLAMA_3_2_1B_PATH`, `_LLM_QWEN_3_5_4B_PATH` | Known model files under StreamingAssets |
| `_LLM_NO_PREFILL`, `_LLM_QWEN_SKIP_THINKING_PREFILL` | Assistant prefills (Qwen3.5 needs the empty thinking block) |
| `_LLM_ADMIN_MODEL_RELATIVE_PATH`, `_LLM_ADMIN_ASSISTANT_PREFILL`, `_LLM_ADMIN_PROMPT_FORMAT`, `_LLM_ADMIN_MODEL_PLACEMENT`, `_LLM_ADMIN_CONTEXT_SIZE_TOKENS`, `_LLM_ADMIN_CPU_THREADS` | Admin model choice and placement (currently Qwen3.5-4B on the GPU, with the skip-thinking prefill) |
| `_LLM_SUMMARY_*` | Admin summary length (words asked for in the prompt, `_LLM_SUMMARY_MAX_CHARS` enforced by the grammar), temperature, retry temperature, repeat penalty |
| `_LLM_COPY_MAX_SHARED_WORDS` | Words in a row that count as copying (summaries, replies, openings) |
| `_NPC_LLM_COPY_RETRY_TEMPERATURE` | Temperature for the one retry after a reply or opening line copied |
| `_LLM_ADMIN_PROMPT_FORMAT` | `ModelChatTemplate` for models llama.cpp recognises, `SparkX` for Spark-X2.6 |
| `_LLM_REMEMBERED_FACTS_CAPACITY`, `_LLM_FADING_KEYWORDS_CAPACITY`, `_LLM_KEYWORDS_PER_FOLD`, `_LLM_KEYWORD_MIN_SCORE` | L3 memory sizes |
| `_MEMORY_SUMMARIZE_AFTER_HALF_LIVES`, `_MEMORY_FADE_AFTER_HALF_LIVES`, `_MEMORY_FORGET_AFTER_HALF_LIVES` | Decay stage thresholds, in multiples of each NPC's half-life |
| `_MEMORY_FADED_KEYWORD_FRACTION` | Share of keywords kept when a memory fades |

## Dependencies
- **LLamaSharp 1.1.2** with `LLamaSharp.Backend.Cuda12` (Windows) and `LLamaSharp.Backend.Cpu`, installed by NuGetForUnity into `Assets/Packages`. Precompiled DLLs are auto-referenced by `LLMEngine.asmdef`.
- **Models** under `Assets/StreamingAssets/Models/` (not in git):
  - Llama-3.2-1B-Instruct Q4_K_M (Unsloth), ~0.8 GB: conversation model.
  - Qwen3.5-4B Q4_K_M (bartowski, converted 2026-05-19), ~3.0 GB: the admin model since 2026-12-28, loaded with `_LLM_QWEN_SKIP_THINKING_PREFILL`. It needs LLamaSharp 1.1.x; 0.27 failed with `missing tensor 'blk.32.ssm_conv1d.weight'`.
  - `Models/AdminComparison~/`: LFM3-1.7B, Llama-3.2-3B-Instruct and Spark-X2.6-4B (Q4_K_M), used only by the test harness to compare admin models. Unity ignores folders ending in `~`, so it does not import them or create `.meta` files for them, and they are not meant to ship.
- **LLamaSharp versions**: upgraded from 0.27.0 to 1.1.2 on 2026-12-28. 0.30.0 bundled llama.cpp b10221 (Aug 2026), which has neither Spark-X2.6 nor LFM3 support; 1.1.2 is newer and appears to include both (not tested).
- **CUDA path** needs an NVIDIA GPU, driver and the CUDA 12 runtime on the machine; without them the engine runs on the CPU backend.
- The engine assembly does not reference any game script.

## Troubleshooting
- **`[ModelNotLoaded] Model file not found`**: check `_LLM_MODEL_RELATIVE_PATH` against `Assets/StreamingAssets`.
- **Warning `CUDA backend unavailable, falling back to CPU backend`**: read the reason. Win32 error 126 on `ggml-cuda.dll` means the CUDA 12 runtime or NVIDIA driver is missing.
- **Warning `CUDA DLLs are loaded but no layers are on the GPU`**: CUDA loaded but no device is usable or the GPU weight load failed; see the preceding error.
- **`[NativeBackendMissing] ... both failed`**: verify both backend packages exist in `Assets/Packages` (editor) or that the build contains `Plugins/x86_64/LLamaSharpCpu` (player).
- **`[ContextOverflow]`**: the persona plus the last verbatim turns exceed the budget; shorten the persona or lower `_USER_LLM_OUTPUT_TOKEN_LIM`.
- **`[SummaryFailed]`**: the admin summary returned nothing or copied the conversation twice (the message quotes it). The turn is rolled back and the next conversation retries the fold. If it keeps copying, try a stronger admin model.
- **`LoadWeightsFailedException` / `missing tensor` for the admin model**: the GGUF was converted by a newer llama.cpp than LLamaSharp bundles; use an older conversion or upgrade LLamaSharp.
- **Multiple plugins with the same name**: run **Tools/Fix LLamaSharp Backend Plugins**.
