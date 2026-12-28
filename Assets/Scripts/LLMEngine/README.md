# LLMEngine - Local LLM Engine Module

This directory is a self-contained Unity assembly (`LLMEngine.asmdef`) that runs a local Large Language Model through LLamaSharp 0.27.0 / llama.cpp for AI NPC conversations. It was previously `Assets/Scripts/UnityAIScripts`.

Game code talks to the engine only through the public API in `API/` (`LLMEngine_intf`, `NPCRequest`, `NPCReply`, `NPCMemoryTrait`, `LLMEngineException`) and reads limits from `Config/LLMConstData`. The engine references one other assembly, `GameState` (`Assets/Scripts/GameState`), for the `GameTimestamp` type; it never reads `GameClock` itself, the game passes time in. Everything else (`NPCContext`, `NPCHistoryManager`, `NPCMemoryExtractor`, the native loader) is `internal` and can change without touching game code.

## Directory Structure

```
LLMEngine/
├── LLMEngine.asmdef              Runtime assembly, auto-referenced by Assembly-CSharp; references GameState
├── API/
│   ├── LLMEngine_intf.cs         Engine contract used by game code
│   ├── NPCRequest.cs             Validated request DTO (NPC id + player message)
│   ├── NPCReply.cs               Validated reply DTO (text + truncation info)
│   ├── NPCMemoryTrait.cs         Per-NPC memory half-life in game seconds
│   └── LLMEngineException.cs     Single exception type + LLMFailure enum
├── Config/
│   └── LLMConstData.cs           Every engine constant (model path, limits, sampling, memory)
├── Backend/
│   ├── UnityLLM.cs               MonoBehaviour implementing LLMEngine_intf; owns model + inference
│   └── LLamaNativeBackendLoader.cs  CUDA-first, CPU-fallback native DLL preload
├── Context/
│   ├── NPCContext_intf.cs        Per-NPC state contract (internal)
│   ├── NPCContext.cs             Per-NPC state implementation (internal)
│   └── UnityLLMContextHasher.cs  MonoBehaviour holding Guid -> NPCContext_intf
├── Memory/
│   ├── NPCHistoryManager.cs      Prompt building, L1/L2 memory fold, output cleaning
│   ├── NPCMemoryExtractor.cs     L3 regex facts + keyword ranking
│   └── NPCMemoryDecay.cs         Game-time forgetting: Fresh → Summarized → Faded → Forgotten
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
    void CreateNPCContext(Guid npcId, string systemPrompt, NPCMemoryTrait memoryTrait);
    bool containsNPC(Guid npcId);
    Task<NPCReply> talk2LLMWithContext(NPCRequest request);
    void ApplyMemoryDecay(GameTimestamp now);
    bool CanResumeConversation(Guid npcId, GameTimestamp now);
    void CloseNPCContext(Guid npcId);
}
```
- Accessed through `UnityLLM.Instance`. The getter throws `[EngineNotInScene]` if no `UnityLLM` component has woken up.
- `CanResumeConversation` is true only if the NPC has had a successful conversation and is still in the Fresh stage (less than one half-life idle). The game uses it to re-show the last line instead of greeting; it throws `[ContextNotFound]` for an unknown NPC and `[InvalidRequest]` if `now` is earlier than the last conversation.
- New capabilities (streaming, NPC actions) are meant to arrive as additional interfaces implemented by `UnityLLM`, so existing callers never change.

### NPCRequest
- `NPCRequest(Guid npcId, string playerMessage, GameTimestamp sentAt)` validates in the constructor and throws `[InvalidRequest]` for an empty id, a blank message, or a message longer than `LLMConstData._USER_LLM_INPUT_CHAR_LIM`. `sentAt` is the game time of the turn (the game passes `GameClock.Instance.Now`).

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
| `SummaryFailed` | The L2 summariser threw or returned no text |
| `ConversationInFlight` | A second request arrives for an NPC whose reply is still being generated |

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
- `talk2LLMStateless` appends the player turn, builds the prompt, streams from one shared `StatelessExecutor`, cleans and trims the reply, then appends the assistant turn. On any failure the player turn is removed again so history stays consistent.
- `model` and `parameters` are `internal static` (read by `NPCHistoryManager`).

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
- `BuildPrompt` composes system prompt + memory + verbatim turns. Above `_LLM_FOLD_TRIGGER_FRACTION` of the budget it folds the oldest turns down to `_LLM_FOLD_TARGET_FRACTION`. If the prompt still exceeds the budget it throws `[ContextOverflow]`.
- The fold is atomic: it counts the messages to evict without mutating, summarises them, and only then removes them and records L3 facts/keywords. A `[SummaryFailed]` leaves the history untouched.
- `CleanOutput` cuts at role headers; `TrimToLastCompleteSentence` trims replies that hit `MaxTokens`; `RemoveLastMessage` rolls back a failed turn.

### NPCMemoryExtractor.cs (Memory)
L3 memory without a model: speaker-aware regex facts (name, nickname, secret word/code/password, origin), capped at `_LLM_REMEMBERED_FACTS_CAPACITY`; keyword ranking with stop words, minimum score `_LLM_KEYWORD_MIN_SCORE`, `_LLM_KEYWORDS_PER_FOLD` per fold, LRU-ordered and capped at `_LLM_FADING_KEYWORDS_CAPACITY`.

### NPCMemoryDecay.cs (Memory) — Memory trait (#6) and lifecycle sweep (#7)
Each context stores `LastConversationAt` (a `GameTimestamp`, set from `NPCRequest.SentAt` after a successful reply) and its current `DecayStage`. The stage is the number of half-lives since the last conversation:

| Half-lives idle | Stage | What the NPC keeps |
|---|---|---|
| < `_MEMORY_SUMMARIZE_AFTER_HALF_LIVES` (1) | Fresh | Everything |
| ≥ 1 | Summarized | Verbatim turns folded into the L2 summary (one summariser call); summary, facts, keywords |
| ≥ `_MEMORY_FADE_AFTER_HALF_LIVES` (2) | Faded | Verbatim turns dropped after L3 extraction, summary dropped, oldest keywords trimmed to `_MEMORY_FADED_KEYWORD_FRACTION`; facts stay |
| ≥ `_MEMORY_FORGET_AFTER_HALF_LIVES` (4) | Forgotten | Persona only; facts and keywords cleared |

- **Lazy path**: `talk2LLMWithContext` runs `ApplyBeforeConversation` before the player's turn, so the Summarized stage (which needs an inference) runs only when the player actually comes back.
- **Sweep path (#7)**: `ApplyMemoryDecay(now)` → `UnityLLMContextHasher.ApplyMemoryDecay` walks every context and applies the stages that need no inference (Faded, Forgotten). `GameController` calls it on `GameClock.OnGameMinutePassed`. Contexts with `ConversationInFlight` are skipped.
- A stage is applied once; `MarkConversationHappened` resets the context to Fresh.
- **KV-cache mode** (`_useKvCache = true`): the cache holds verbatim tokens that cannot be rewritten, so only Forgotten applies; it rebuilds a fresh executor and session (`UnityLLM.RebuildKvSession`).
- A timestamp earlier than `LastConversationAt` throws `[InvalidRequest]`.

### Editor/LLamaBackendSetup.cs
Runs on domain reload. Disables every `LLamaSharp.Backend.Cpu` DLL as a Unity plugin for the Editor, Any Platform and Standalone Win64, so duplicate `llama.dll` names never reach the plugin system or a build. The engine loads CPU DLLs itself by path. Also copies a `ggml-cpu.dll` next to the CUDA `llama.dll` (no longer needed by the loader, which loads the CPU-matched `ggml-cpu.dll` instead).

### Editor/LLamaCpuBackendBuildCopier.cs
`IPostprocessBuildWithReport`. After a Standalone Win64 build it copies every CPU variant folder into `<Game>_Data/Plugins/x86_64/LLamaSharpCpu/<variant>` so the CPU fallback works in players. It throws `BuildFailedException` if the CPU package or the player data folder is missing.

## Request Flow

1. `NPCController.Start()` calls `UnityLLM.Instance.CreateNPCContext(npcID, persona, NPCMemoryTrait.FromGameMinutes(profile.MemoryHalfLifeGameMinutes))`, with the persona from `NPCProfile.BuildSystemPrompt()`.
2. The player interacts. If `CanResumeConversation` is true, `DialogManager.ResumeDialog` re-shows the last line with no inference. Otherwise `DialogManager.ShowDialog` calls `LLM_NPCController.getDialog(..., userMessage)` with `constData._NPC_CONVERSATION_OPENER` for the first turn and the typed text afterwards.
3. `getDialog` builds `new NPCRequest(npcID, userMessage, GameClock.Instance.Now)` and awaits `UnityLLM.Instance.talk2LLMWithContext(request)`, which first applies any memory decay due since the last conversation.
4. On success the reply text is typed out. On any exception `DialogManager` logs it with `Debug.LogException` and closes the dialog.
5. `NPCController.OnDestroy()` calls `UnityLLM.Instance.CloseNPCContext(npcID)`.

## Configuration (Config/LLMConstData.cs)

| Constant | Purpose |
|---|---|
| `_llmDebug` | Memory-fold debug logging |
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
| `_LLM_SUMMARY_*` | L2 summariser length and sampling |
| `_LLM_REMEMBERED_FACTS_CAPACITY`, `_LLM_FADING_KEYWORDS_CAPACITY`, `_LLM_KEYWORDS_PER_FOLD`, `_LLM_KEYWORD_MIN_SCORE` | L3 memory sizes |
| `_MEMORY_SUMMARIZE_AFTER_HALF_LIVES`, `_MEMORY_FADE_AFTER_HALF_LIVES`, `_MEMORY_FORGET_AFTER_HALF_LIVES` | Decay stage thresholds, in multiples of each NPC's half-life |
| `_MEMORY_FADED_KEYWORD_FRACTION` | Share of keywords kept when a memory fades |

## Dependencies
- **LLamaSharp 0.27.0** with `LLamaSharp.Backend.Cuda12` (Windows) and `LLamaSharp.Backend.Cpu`, installed by NuGetForUnity into `Assets/Packages`. Precompiled DLLs are auto-referenced by `LLMEngine.asmdef`.
- **Model**: Llama-3.2-1B-Instruct Q4_K_M GGUF (Unsloth), ~1.2GB, under `Assets/StreamingAssets/Models/`.
- **CUDA path** needs an NVIDIA GPU, driver and the CUDA 12 runtime on the machine; without them the engine runs on the CPU backend.
- The engine assembly does not reference any game script.

## Troubleshooting
- **`[ModelNotLoaded] Model file not found`**: check `_LLM_MODEL_RELATIVE_PATH` against `Assets/StreamingAssets`.
- **Warning `CUDA backend unavailable, falling back to CPU backend`**: read the reason. Win32 error 126 on `ggml-cuda.dll` means the CUDA 12 runtime or NVIDIA driver is missing.
- **Warning `CUDA DLLs are loaded but no layers are on the GPU`**: CUDA loaded but no device is usable or the GPU weight load failed; see the preceding error.
- **`[NativeBackendMissing] ... both failed`**: verify both backend packages exist in `Assets/Packages` (editor) or that the build contains `Plugins/x86_64/LLamaSharpCpu` (player).
- **`[ContextOverflow]`**: the persona plus the last verbatim turns exceed the budget; shorten the persona or lower `_USER_LLM_OUTPUT_TOKEN_LIM`.
- **`[SummaryFailed]`**: the summariser returned nothing; the turn is rolled back and the next message retries the fold.
- **Multiple plugins with the same name**: run **Tools/Fix LLamaSharp Backend Plugins**.
