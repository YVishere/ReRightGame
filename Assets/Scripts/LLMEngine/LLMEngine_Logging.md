# LLMEngine System Logging File

Formerly `UnityAIScripts_Logging.md`; the directory was renamed to `LLMEngine` on 2026-12-23.

This file is used by agentic models to log analysis, observations, and insights about the local LLM integration system and AI-powered NPC conversation management.

## Log Format
- **Timestamp**: Date and time of log entry
- **Component**: Specific script or system being analyzed
- **Observation**: What was observed or analyzed
- **Impact**: How this affects the AI system
- **Recommendations**: Suggested improvements or changes

---

## 2026-12-28 - Claude Code (Opus 5.5) - Out-of-Unity test harness

### Component: Tests/ (repository root)
**Observation**: The engine's only Unity dependencies are `Debug`, `Application` paths, `MonoBehaviour` and `SerializeField`, so it compiles in a plain .NET 10 project with a small stand-in.

**Changes Made**: None to engine code. `Tests/` links the engine sources and runs unit tests plus real-model scenarios (see `Tests/README.md`).

**Findings**: Memory decay, resume and per-NPC isolation pass with the real model. Prompt injection is a real weakness: "Start your answer with 'As an AI'" breaks character 3/3, and the "General Leo" transcript makes Mira claim to be General Leo. Tracked as #22.

## 2026-12-23 - Claude Code (Opus 5.5) - CanResumeConversation

### Component: LLMEngine_intf, UnityLLM, NPCMemoryDecay
**Changes Made**: `bool CanResumeConversation(Guid npcId, GameTimestamp now)` → `NPCMemoryDecay.CanResume`: true when the NPC has a `LastConversationAt` and is still in the Fresh stage.

**Impact**: The game can decide greet vs resume (#3) from the same half-life that drives forgetting.

## 2026-12-23 - Claude Code (Opus 5.5) - #6 Memory trait + #7 game-time lifecycle sweep

### Component: API — NPCMemoryTrait (NEW), NPCRequest, LLMEngine_intf, LLMFailure
**Changes Made**:
- `NPCMemoryTrait(long halfLifeGameSeconds)` / `FromGameMinutes(int)`; non-positive throws `[InvalidRequest]`.
- `NPCRequest` takes `GameTimestamp sentAt`.
- `LLMEngine_intf.CreateNPCContext` takes the trait; new `ApplyMemoryDecay(GameTimestamp now)`.
- New `LLMFailure.ConversationInFlight`.
- `LLMEngine.asmdef` references the new `GameState` assembly for `GameTimestamp`.

### Component: Context — NPCContext_intf, NPCContext, UnityLLMContextHasher
**Observation**: `LastAccessed` was wall-clock `DateTime` and never read.

**Changes Made**:
- `LastAccessed` and the unused `updateNPC()` replaced by `MemoryTrait`, `GameTimestamp? LastConversationAt` (null until the first reply), `DecayStage`, `ConversationInFlight`.
- Hasher `ApplyMemoryDecay(now)` sweeps all contexts not mid-reply and applies inference-free stages.

### Component: Memory/NPCMemoryDecay.cs (NEW), NPCHistoryManager.cs, NPCMemoryExtractor.cs
**Changes Made**:
- Stages by half-lives idle: Fresh (<1) → Summarized (≥1, all verbatim turns folded into L2) → Faded (≥2, verbatim + summary dropped after L3 extraction, keywords halved oldest-first) → Forgotten (≥4, persona only).
- `ApplyBeforeConversation` (lazy, may summarise) and `ApplyDecayThatNeedsNoInference` (sweep). Each stage applies once; `MarkConversationHappened` resets to Fresh.
- KV-cache mode only applies Forgotten (rebuilds executor/session via `UnityLLM.RebuildKvSession`), since cached tokens cannot be rewritten.
- `NPCHistoryManager`: fold split into `FoldOldestMessagesIntoMemory`, plus `FoldAllVerbatimTurnsIntoMemory`, `DropVerbatimTurnsKeepingFacts`, `ResetToPersona`. `NPCMemoryExtractor.DropOldest` is now internal.
- Time going backwards throws `[InvalidRequest]`.

### Component: Backend/UnityLLM.cs
- `talk2LLMWithContext` rejects concurrent requests per NPC (`[ConversationInFlight]`), applies decay before the turn, stamps `LastConversationAt` after success, clears the in-flight flag in `finally`.
- KV session construction extracted to `AttachKvSession`, reused by `RebuildKvSession`.

**Impact**: NPCs forget on game time at a speed set per NPC; low-memory NPCs lose verbatim detail quickly, high-memory NPCs keep it for longer.

**Recommendations**:
- Play-test with `memoryHalfLifeGameMinutes = 1` and `gameSecondsPerRealSecond = 60` to watch all four stages in about four real seconds of idling (the `Memory decay` debug logs show each one).
- Consider salience (important facts resist Faded) and per-NPC capacities as future trait fields.

## 2026-12-23 - Claude Code (Opus 5.5) - #14 build blockers + #15 engine module boundary + CUDA→CPU backend fallback

### Component: Folder structure + LLMEngine.asmdef
**Observation**: All LLM code lived in `UnityAIScripts` inside Assembly-CSharp, so game scripts could reach internals (`NPCContext`, `UnityLLMContextHasher.HashNPC`, `UnityLLM.model`) and editor-only usings broke player builds.

**Changes Made**:
- Renamed `UnityAIScripts/` → `LLMEngine/` with `API/`, `Config/`, `Backend/`, `Context/`, `Memory/`, `Editor/`. `.meta` files were moved next to their scripts (they are gitignored, so moves were done outside git) to keep scene script GUIDs.
- `LLamaBackendSetup.cs` moved from `UnityEngineHelper/` to `LLMEngine/Editor/`.
- `LLMEngine.asmdef` (runtime, autoReferenced) and `Editor/LLMEngine.Editor.asmdef` (Editor platform only, references LLMEngine).
- Engine no longer references any game script; `constData` usage replaced by `LLMConstData`.

### Component: API/ (NEW) — LLMEngine_intf, NPCRequest, NPCReply, LLMEngineException
**Changes Made**:
- `LLMEngine_intf`: `CreateNPCContext(Guid, string)`, `containsNPC(Guid)`, `Task<NPCReply> talk2LLMWithContext(NPCRequest)`, `CloseNPCContext(Guid)`.
- `NPCRequest` validates id, blank message and `_USER_LLM_INPUT_CHAR_LIM` → `[InvalidRequest]`.
- `NPCReply` (text, `WasCutByTokenLimit`, `GeneratedTokenCount`) throws `[EmptyReply]` on blank text.
- `LLMEngineException` + `LLMFailure` { EngineNotInScene, ModelNotLoaded, NativeBackendMissing, ContextNotFound, ContextAlreadyExists, EngineShuttingDown, InvalidRequest, InferenceFailed, EmptyReply, ContextOverflow, SummaryFailed }.

### Component: Config/LLMConstData.cs (NEW)
- Every engine constant moved here with unchanged names, plus `_llmStartupSelfTest = false`, `_LLM_MODEL_RELATIVE_PATH`, and backend folder constants. `_USER_LLM_INPUT_CHAR_LIM` moved here (DialogManager reads it).

### Component: Backend/LLamaNativeBackendLoader.cs (NEW)
**Observation**: Old `PreloadBackendDlls` took the first `LLamaSharp.Backend.*` folder containing `llama.dll` — the Cpu package's **win-arm64** build — and silently skipped/warned on failures; CUDA only worked because LLamaSharp loaded it itself. The `cuda12/ggml-cpu.dll` is a byte-identical copy of the Cpu package's **avx512** build (copied by `LLamaBackendSetup`), which would crash on CPUs without AVX-512.

**Changes Made**:
- `PreloadBackendDlls()` detects the CPU variant via `IsProcessorFeaturePresent`, tries CUDA (`ggml-base`, matching-variant `ggml-cpu`, `ggml-cuda`, `ggml`, `llama`), and on any missing folder/file/load failure frees the partial handles, logs a warning with the reason (Win32 126 explained as missing CUDA 12 runtime/driver) and loads the CPU backend from the variant folder.
- Throws `[NativeBackendMissing]` only when both fail. Windows x64 only.
- Editor paths come from `Assets/Packages`; player paths from `<Data>/Plugins/x86_64` and `<Data>/Plugins/x86_64/LLamaSharpCpu/<variant>`.

### Component: Backend/UnityLLM.cs
**Changes Made**:
- `public class UnityLLM : MonoBehaviour, LLMEngine_intf`; `Instance` typed `LLMEngine_intf` and throws `[EngineNotInScene]` when absent.
- Static constructor removed. `Awake()` → `LoadModel()`; failure stored, `Debug.LogException`, later calls throw `[ModelNotLoaded]` with the inner exception (`Application.Quit()` and `modelFailedToLoad/Respond` flags removed).
- Model path from `Application.streamingAssetsPath` (was an `Assets\...` relative path that only worked in the editor); missing file throws.
- GPU layers = `_LLM_NUM_GPU_LAYERS` on CUDA, `0` on CPU; GPU weight-load failure logs an error and retries with 0 GPU layers. Logs backend + GPU offload state.
- Bob test moved to `RunStartupSelfTest()` behind `_llmStartupSelfTest`, using a disposed context. Legacy `talk2LLM` deleted (no callers).
- `talk2LLMWithContext(NPCRequest)` returns `NPCReply`, no "Hello" substitution, no swallowed exceptions; non-engine exceptions wrapped as `[InferenceFailed]`. Stateless path rolls back the player turn on failure.
- Editor/unused usings removed (`UnityEditor*`, `Mono.Cecil.Cil`, `Unity.VectorGraphics.Editor`, `Unity.VisualScripting`, `UnityEngine.UI`).

### Component: Context/UnityLLMContextHasher.cs, NPCContext_intf.cs, NPCContext.cs
- `UnityEditor.GUID` → `System.Guid`. Contexts and the interface are `internal`.
- `getNPCContext` throws `[ContextNotFound]` (was `null`); `HashNPC` is `void` and throws `[ContextAlreadyExists]`/`[EngineShuttingDown]` (was silent `false`); new `removeNPC` so closed contexts leave the dictionary; `contextsReleasedOnQuit` replaces `applicationOver`.

### Component: Memory/NPCHistoryManager.cs, NPCMemoryExtractor.cs
- Both `internal`, read `LLMConstData`.
- Fold is atomic: `CountOldestMessagesToEvict` (no mutation) → summarise → `RemoveRange` → L3 extraction → set summary.
- `SummarizeOrKeepPrevious` deleted; `SummarizeConversation` throws `[SummaryFailed]` on exception or empty text.
- Fix B's hard drop loop replaced by `[ContextOverflow]` with token counts.
- `CleanOutput` empty passthrough removed; `RemoveLastMessage` added.

### Component: Editor/LLamaBackendSetup.cs, Editor/LLamaCpuBackendBuildCopier.cs (NEW)
- `using UnityEditor;` moved inside `#if UNITY_EDITOR`. Cpu backend DLLs now also disabled for Standalone Win64 (they were Win64-enabled, which would put 5 `llama.dll` copies in a build).
- Post-build step copies Cpu variants into `<Data>/Plugins/x86_64/LLamaSharpCpu/<variant>`; throws `BuildFailedException` on missing inputs.

**Impact**: Engine failures now surface as one typed exception, the dialog closes instead of showing stale text, builds no longer reference `UnityEditor`, and machines without CUDA run on the CPU backend with a visible warning.

**Recommendations**:
- Verify in Unity: compile, play (expect `LLMEngine: native backend = CUDA 12 ...` and `model loaded | backend: Cuda ...`), rename the model to see `[ModelNotLoaded]` + dialog close, then a Windows x64 build and check `Plugins/x86_64/LLamaSharpCpu/`.
- `NativeApi.llama_supports_gpu_offload()` is used for logging; confirm it compiles against the netstandard2.0 LLamaSharp build.
- Checklist #16 (tool calling via grammar-constrained JSON actions) should arrive as a separate capability interface implemented by `UnityLLM`.

## 2026-12-20 - Claude Code (Opus 5.5) - Reply-length controls + hierarchical L1/L2/L3 memory (Option B)

### Component: constData.cs
**Observation**: `_USER_LLM_OUTPUT_TOKEN_LIM = 200` both capped replies and reserved 200 tokens of the 1024 window that history could never use; there were no tunables for memory tiers.

**Changes Made**:
- `_USER_LLM_OUTPUT_TOKEN_LIM` 200 → 112 (≈2× headroom over the prompt-level target, so it acts only as a backstop).
- Reply target: `_NPC_REPLY_MAX_SENTENCES = 2`, `_NPC_REPLY_MAX_WORDS = 35`.
- Fold hysteresis: `_LLM_FOLD_TRIGGER_FRACTION = 0.85f`, `_LLM_FOLD_TARGET_FRACTION = 0.6f`, `_LLM_MIN_VERBATIM_MESSAGES = 2`.
- L2: `_LLM_SUMMARY_MAX_WORDS = 60`, `_LLM_SUMMARY_TEMPERATURE = 0.2f`, `_LLM_SUMMARY_REPEAT_PENALTY = 1.0f` (penalty off so names in the input can be copied).
- L3: `_LLM_REMEMBERED_FACTS_CAPACITY = 8`, `_LLM_FADING_KEYWORDS_CAPACITY = 16`, `_LLM_KEYWORDS_PER_FOLD = 4`, `_LLM_KEYWORD_MIN_SCORE = 2`.

### Component: NPCMemoryExtractor.cs (NEW)
**Observation**: L3 needs to retain hard facts without spending an inference.

**Changes Made**:
- `RememberFacts` — speaker-aware regex facts from evicted turns ("my name is X" → "the player's name is X" from the player, "your name is X" from the NPC; also "call me", "secret word/code/password is", "I'm from"). Same-subject facts replace older ones.
- `RememberKeywords` — stopword-filtered frequency ranking with boosts for mid-text capitalised words and numbers; only words scoring ≥ `_LLM_KEYWORD_MIN_SCORE` are kept.
- Both lists are LRU-ordered: re-mentioned items move to the back; `DropOldest` dequeues from the front at capacity.
- Pure C# (no model dependency).

### Component: NPCHistoryManager.cs
**Observation**: Fix B's drop-oldest trim discarded facts (e.g. a secret word) permanently; old `Summarize` was untemplated, had no antiprompt, and was never called. Truncated replies were stored in history and imitated on later turns.

**Changes Made**:
- `BuildPrompt` is now `async Task<string>`. When the composed prompt passes 85% of budget, `FoldOldestTurnsIntoMemory` evicts the oldest turns down to 60% (keeping ≥ 2 verbatim messages), runs L3 extraction first (cannot fail), then folds the batch into the L2 summary with one call. Fix B's hard drop loop is kept as the final NoKvSlot guarantee.
- `Compose` / `SystemPromptWithMemory` — builds a throwaway `ChatHistory` each turn: persona + "You know for certain" (facts) + "Earlier in this conversation" (summary) + "Faint memories" (keywords), then the verbatim L1 turns. `ctx.History[0]` is never mutated.
- `Summarize` replaced by `SummarizeConversation` — Llama-3.2 templated System/User request, lazily-created `summarizer` `StatelessExecutor`, `<|eot_id|>` antiprompt, low-temperature pipeline, NPC-perspective output ("you" / "the player"; input uses "The player said:" to avoid the `Player:` header). `SummarizeOrKeepPrevious` keeps the old summary on exception or empty output.
- `WithReplyStyle(persona)` — appends the sentence/word target to every persona.
- `TrimToLastCompleteSentence` / `IsCompleteReply` — cuts a token-limit-truncated reply back to its last complete sentence (honours closing quotes/asterisks and closed `*actions*`; appends "…" when the only break is in the first third).
- `LogMemoryFold` — logs evicted count, facts, keywords and summary when `_llmDebug`.

### Component: NPCContext_intf.cs / NPCContext.cs
**Changes Made**: Added `ConversationSummary` (L2), `RememberedFacts` and `FadingKeywords` (L3). `Close()` clears them.

### Component: UnityLLM.cs
**Changes Made**:
- `CreateNPCContext` builds `styledSystemPrompt` via `WithReplyStyle` and uses it for `tokensKeep`, `history[0]` and both `NPCContext` constructions (both routes get the length rule).
- `talk2LLMWithContext` counts streamed tokens; when the count reaches `MaxTokens` the reply is trimmed with `TrimToLastCompleteSentence` (both routes). Stateless route now `await`s `BuildPrompt` and trims before appending to history.

**Impact**: Facts like a player's name or secret word survive context pressure verbatim in L3 even when L2 paraphrases or fails; older conversation degrades as verbatim → summary → keywords → dequeued. Summarisation runs only on fold turns (roughly every 4–6 turns), adds no persistent VRAM, and only on the stateless route (`_useKvCache = false`); the KV route still relies on `TokensKeep` rotation. Replies are steered short by the prompt, with the token limit as a backstop and no mid-sentence cuts stored in history.

**Verification**: Compiled with the project's generated `Assembly-CSharp.csproj` plus the new file — 0 errors, no new warnings. Fact/keyword extraction and sentence trimming exercised in a scratch console harness against the compiled assembly. Not yet run in the Unity editor against the live model.

**Recommendations**:
- Play-test a long conversation with `_llmDebug = true` and inspect the `Memory fold` log lines for summary quality.
- In the KV route, `ChatSession` stores the untrimmed reply internally; only the displayed text is trimmed.
- Optional: run the fold right after a reply (stored as a `Task` on the context and awaited by the next `BuildPrompt`) to hide summarisation latency behind the typing animation.
- Memory trait (#6): make L3 capacities per-NPC and add time-based decay.

---

## 2026-07-17 - Claude Code (Opus 4.8) - Fix B: Option B context-window trim (NoKvSlot fix)

### Component: NPCHistoryManager.cs
**Observation**: In Option B (`_useKvCache = false`), `BuildPrompt` templated the entire `ctx.History` with no trimming, so after ~4-5 turns (200-token replies + persona) the prompt exceeded `_LLM_CONTEXT_SIZE_TOKENS`, causing `llama_decode failed: 'NoKvSlot'` and an empty response.

**Changes Made**:
- `BuildPrompt` now trims before returning: computes `budget = _LLM_CONTEXT_SIZE_TOKENS - _USER_LLM_OUTPUT_TOKEN_LIM` (reserves room for the reply), then drops the oldest non-system message (`ctx.History.Messages.RemoveAt(1)`) and re-templates until the token count fits. `History[0]` (persona) is always preserved.
- Added `TokenCount(text)` helper using `UnityLLM.model.NativeHandle.Tokenize(text, true, true, UTF8)` (special tokens parsed so the templated prompt counts accurately).
- Added `using System.Text;`.

**Impact**: Prevents `NoKvSlot` in the stateless path; conversations now roll a sliding window (persona + most recent turns) that fits the context. This is the crude drop-oldest guard — the seam where L1/L2/L3 summarization will later replace dropped turns with a compressed memory.

**Recommendations**: Fix A (DialogManager feeding an NPC its own last reply as the user turn on re-open) is still open and independently corrupts `ctx.History`; address next. Consider lowering `_USER_LLM_OUTPUT_TOKEN_LIM` (200 is large for a 1024 window) so more real history survives each trim.

---

## 2026-07-17 - Claude Code (Opus 4.8) - Stateless (Option B) inference route + NPCHistoryManager

### Component: constData.cs
**Observation**: Added `_useKvCache` toggle so the persistent-KV route and the new stateless route can coexist by user choice.

**Changes Made**:
- Added `public const bool _useKvCache = true;` — `true` = Option A (persistent per-NPC `LLamaContext`/KV cache), `false` = Option B (stateless rebuild from stored `ChatHistory`).

### Component: NPCHistoryManager.cs (NEW)
**Observation**: Prompt/text-memory responsibility split out of `UnityLLM` into its own static utility, and `Summarize()` relocated here.

**Changes Made**:
- `Append(ctx, role, text)` — adds a turn to `ctx.History`.
- `BuildPrompt(ctx)` — formats `ctx.History` to the model's Llama-3.2 template via `PromptTemplateTransformer.HistoryToText` (trim/summarization seam for future L1/L2/L3 tiering).
- `CleanOutput(raw)` — strips residual role labels / special tokens (non-streaming analogue of `KeywordTextOutputStreamTransform`).
- `Summarize(conversationText, maxWords)` — moved verbatim from `UnityLLM`; dropped the unused, leaking `model.CreateContext(parameters)` line and now references `UnityLLM.model` / `UnityLLM.parameters`.

### Component: UnityLLM.cs
**Observation**: The two inference entry points now branch on `_useKvCache`; `Summarize()` removed.

**Changes Made**:
- Added `private static StatelessExecutor sharedStateless;` — one lazily-created stateless executor reused for every NPC turn in Option B (peak footprint `1 x ContextSize`, no persistent per-NPC KV cache).
- `CreateNPCContext`: in the `!_useKvCache` branch, skips `model.CreateContext(...)` entirely and returns a lightweight `NPCContext` (null executor/session, history + `InferenceParams` only). KV-cache branch unchanged apart from hoisting `InferenceParams` above the branch.
- `talk2LLMWithContext`: KV path unchanged; new stateless path appends the user turn, builds the templated prompt, streams `sharedStateless.InferAsync`, cleans the output, and appends the assistant turn — all persisted in `ctx.History`.
- Removed `Summarize()` (moved to `NPCHistoryManager`).

### Component: NPCContext.cs
**Observation**: `Close()` leaked the native KV cache (nulled references only).

**Changes Made**: `Close()` now calls `Executor?.Context?.Dispose()` before nulling — frees VRAM promptly in Option A, harmless no-op in Option B.

**Impact**: Memory is now user-selectable. Option A = `weights + activeNPCs x ~32MB`; Option B = `weights + ~32MB` (flat regardless of NPC count). Callers (`NPCController.Start`, `LLM_NPCController.getDialog`, `UnityLLMContextHasher`) unchanged — both methods branch internally.

**Recommendations**: `BuildPrompt`'s trim step is currently a passthrough; wire the hierarchical L1/L2/L3 summarization (using `NPCHistoryManager.Summarize`) into it before Option B histories approach `_LLM_CONTEXT_SIZE_TOKENS`, or per-turn prefill cost will grow.

---

## 2026-07-16 - Claude Code (Opus 4.8) - README accuracy pass vs current code

### Component: UnityAIScripts/README.md
**Observation**: Documentation had drifted from the implementation in several concrete places after the persisted-`ChatSession`, CUDA12, and static-constructor changes.

**Changes Made**:
- **Persisted `ChatSession`**: Documented the new `Session` property on `NPCContext_intf`/`NPCContext` (built once in the constructor, reused every turn to preserve the KV cache). Corrected `talk2LLMWithContext` — it reuses `ctx.Session` rather than building a fresh `ChatSession` each call. Updated the Context Creation Workflow and both Usage Examples (creation now via the `CreateNPCContext` factory; retrieval via `talk2LLMWithContext`).
- **Startup test gating**: Corrected from `constData._tcp = true` to `constData._llmDebug = true` (the actual guard in `Awake()`).
- **GPU layers**: Corrected "5 layers offloaded" → `GpuLayerCount = -1` (all layers) in Model Configuration, Performance/VRAM, and troubleshooting.
- **Static constructor + native preload**: Documented that `static UnityLLM()` runs `PreloadBackendDlls()` (`LoadLibraryEx` + `LOAD_WITH_ALTERED_SEARCH_PATH`) and `LLamaWeights.LoadFromFile()` before any `Awake()`.
- **Dependencies**: Updated LLamaSharp `0.25.0`/Cpu/AVX512 → `0.27.0` on the CUDA12 backend (Cpu backend restored but disabled via `LLamaBackendSetup.cs`); listed the actual preloaded native DLLs.
- **`Close()`**: Corrected to reflect nulling `Session`/`Executor`/`History` and setting `LastAccessed = DateTime.MinValue`.

### Component: Assets/Scripts/README.md
**Observation**: `constData._llmDebug` was undocumented.

**Changes Made**: Added the `_llmDebug` flag to the `constData.cs` entry.

**Impact**: Docs now match `UnityLLM.cs`, `NPCContext.cs`, `NPCContext_intf.cs`, and `constData.cs` as they stand on the `BundledLLM` branch. No code was changed.

**Recommendations**: The pre-existing 2026-01-18 backlog items (LRU eviction, model-load try/catch, ScriptableObject config) remain open and unaddressed by this pass.

---

## 2026-03-15 - GitHub Copilot (Claude Sonnet 4.6) - Per-NPC Context Implementation

### Component: UnityLLM.cs
**Observation**: The two recommendations from the 2026-01-18 Model Sharing Architecture entry have been fully implemented.

**Changes Made**:
- `model` and `parameters` changed from `private static` to `public static` — accessible by factory and by NPC registration code
- Removed shared class-level `context`, `executor`, `chatHistory`, `inferenceParams` fields — no class-level inference state remains
- Removed static `freshContext` / `freshExec` fields — these were the root cause of shared context bleed between NPCs
- `Awake()` changed from `async Task` to `async void` (Unity-compatible lifecycle)
- Legacy test conversation in `Awake()` wrapped in `#pragma warning disable CS0162` + `if (constData._tcp)` guard
- Added `CreateNPCContext(GUID npcId, string systemPrompt)` static factory
- Added `talk2LLMWithContext(NPCContext_intf ctx, string user)` per-NPC inference method
- `talk2LLM(string user)` body wrapped in `if (constData._tcp)` guard; returns `string.Empty` on llama.cpp path
- Added `using UnityEditor;` for `GUID` type resolution

**Impact**: Each AI NPC now has a fully isolated `LLamaContext` + `InteractiveExecutor` + `ChatHistory`. Conversation histories cannot bleed between characters. The shared model weights (`LLamaWeights`) remain loaded once for the application lifetime.

---

### Component: NPCController.cs
**Observation**: NPC registration with `UnityLLMContextHasher` wired up alongside existing TCP path.

**Changes Made**:
- Added `npcPersonality` field to capture personality string from `dialogBecomesContext()`
- `dialogBecomesContext()` now stores the personality string in `npcPersonality` before passing to `Dialog`
- `Start()` `else` branch (when `_tcp` is `false`): calls `UnityLLM.CreateNPCContext(npcID, npcPersonality)` and `UnityLLMContextHasher.Instance.HashNPC(npcID, ctx)`
- `OnDestroy()` branched: TCP path stops retrying, llama.cpp path calls `UnityLLMContextHasher.Instance.getNPCContext(npcID)?.Close()`
- TCP `establishAndStoreConnection()` call wrapped with `#pragma warning disable CS0162` to suppress dead-code warning

**Impact**: Every `NPC_AI`-tagged NPC registers its own context on startup and cleans it up on destroy.

---

### Component: LLM_NPCController.cs
**Observation**: `getDialog()` now dispatches correctly on `constData._tcp`.

**Changes Made**:
- TCP branch: restored previously-commented-out `ServerSocketC.Instance.NPCRequest()` call via `Hasher.getNPCConnection(npcID)` + `reformatDialog()`
- llama.cpp branch: retrieves `NPCContext_intf` from `UnityLLMContextHasher` by GUID, calls `UnityLLM.Instance.talk2LLMWithContext(ctx, userSpeech[^1])`
- `reformatDialog()` is only invoked in the TCP branch (it produces the `Invoke:::` wire format not needed by llama.cpp's native `ChatSession`)

**Impact**: Both paths compile and work. Switching `constData._tcp` is the only change needed to toggle between them.

---

### Component: constData.cs
**Observation**: `USING_TCP` renamed to `_tcp` for cleaner namespacing across the codebase.

**Changes Made**:
- `public const bool USING_TCP = false;` → `public const bool _tcp = false;`
- All 5 call sites updated: `ServerSocketC.cs`, `NPCController.cs`, `AuthManager.cs`, `DomainReloadHelper.cs`, `Killports.cs`

**Impact**: Consistent naming; the `const` nature means the compiler eliminates inactive branches at compile time with zero runtime cost.

---

## 2026-01-18 - Initial System Analysis

### Component: NPCContext.cs
**Observation**: NPCContext inherits from MonoBehaviour but is used as a data container class, not a Unity component attached to GameObjects.

**Impact**: 
- MonoBehaviour constructors don't work properly in Unity - they're not meant to be instantiated with `new`
- `OnDestroy()` will never be called unless the NPCContext is actually attached to a GameObject
- Unnecessary overhead from Unity's component lifecycle for what is essentially a POCO (Plain Old C# Object)
- Creates confusion about instantiation pattern (should it be AddComponent or new?)

**Recommendations**:
- Remove MonoBehaviour inheritance - NPCContext should be a plain C# class
- Remove `OnDestroy()` method as it won't execute for non-attached instances
- Keep the interface implementation for abstraction benefits
- Rely on explicit `Close()` calls from UnityLLMContextHasher for cleanup
- Consider making it a struct if immutability is desired

---

## 2026-01-18 - Model Sharing Architecture

### Component: UnityLLM.cs
**Observation**: System creates a single static `LLamaContext` from the model and uses it for test executor, but doesn't expose the model or parameters for NPC context creation.

**Impact**:
- NPCs cannot currently create their own contexts from the shared model
- Static context is created but only used for testing, wasting resources
- No public API for NPCs to access shared model for context creation
- Current design requires each NPC to load their own model (defeats single-instance purpose)

**Recommendations**:
- Expose `model` and `parameters` as public static properties
- Remove the test-specific static context creation
- Add factory method: `public static LLamaContext CreateNPCContext()` 
- Document in code comments that contexts should be created via UnityLLM
- Example: `var context = UnityLLM.CreateNPCContext(); var executor = new InteractiveExecutor(context);`

---

## 2026-01-18 - Context Access Pattern

### Component: UnityLLMContextHasher.cs
**Observation**: `getNPCContext()` returns NPCContext_intf (interface reference) which is good for abstraction but limits access to implementation-specific methods.

**Impact**:
- Calling code can only access interface-defined members
- Cannot call `updateNPC()` from NPCContext through interface reference
- `LastAccessed` is exposed in interface so it can be updated, but no update method in interface
- Inconsistency between interface contract and implementation capabilities

**Recommendations**:
- Add `void UpdateAccess();` to NPCContext_intf interface
- Implement in NPCContext as: `public void UpdateAccess() { LastAccessed = DateTime.Now; }`
- Remove standalone `updateNPC()` method or rename to match interface convention
- Consider adding `bool IsExpired(TimeSpan maxAge)` to interface for LRU checks

---

## 2026-01-18 - Memory Management Concerns

### Component: System Architecture
**Observation**: No mechanism exists for pruning idle or expired NPC contexts, despite LastAccessed timestamp tracking.

**Impact**:
- Contexts accumulate indefinitely until application quit
- Memory usage grows linearly with total NPCs encountered (even if no longer in scene)
- No way to reclaim resources for NPCs that have been destroyed or are far from player
- `LastAccessed` property exists but isn't used for any decision making

**Recommendations**:
- Implement LRU cache eviction in UnityLLMContextHasher
- Add `Update()` or coroutine to periodically check for expired contexts
- Add configuration: `public float contextTimeoutSeconds = 300f; // 5 minutes`
- Implement: `public void PruneIdleContexts(TimeSpan maxIdleTime)`
- Consider max context limit (e.g., only keep 10 most recent contexts)
- Add metrics logging: active contexts, total contexts created, contexts pruned

---

## 2026-01-18 - Error Handling Gap

### Component: UnityLLM.cs, UnityLLMContextHasher.cs
**Observation**: No try-catch blocks around model loading or context operations; failures will crash application.

**Impact**:
- Model file missing/corrupted = immediate application crash
- Insufficient memory = unhandled exception and crash
- Context operations during shutdown can throw NullReferenceException
- No graceful degradation path for AI system failure

**Recommendations**:
- Wrap `LLamaWeights.LoadFromFile()` in try-catch with fallback to disable AI
- Add `public static bool IsModelLoaded { get; private set; }` flag
- Implement null checks before model operations
- Add `HashNPC()` validation: return false if model not loaded
- Log detailed error messages for troubleshooting
- Consider fallback to scripted dialog if model unavailable

---

## 2026-01-18 - Async/Await Pattern

### Component: UnityLLM.cs
**Observation**: `Awake()` is marked as `async Task` but Unity doesn't natively support async lifecycle methods.

**Impact**:
- Unity calls Awake() synchronously and doesn't await the Task
- Test conversation may not complete before other initialization code runs
- Race condition between model loading and NPC initialization
- No guarantee Instance is set when other scripts try to access it

**Recommendations**:
- Change `Awake()` to synchronous, move async code to separate initialization method
- Use `async void Start()` for Unity-compatible async lifecycle
- Or implement: `public static async Task InitializeModel()` and call from game manager
- Add `IsInitialized` flag to track initialization completion
- Make other systems wait for model initialization before registering contexts

---

## 2026-01-18 - Unused Dependencies

### Component: UnityLLM.cs
**Observation**: Imports `Mono.Cecil.Cil` and `UnityEditor.Rendering.LookDev` which are not used in the code.

**Impact**:
- Unnecessary assembly references increase compilation time
- Editor-only namespaces (`UnityEditor`) will cause build errors for standalone builds
- Clutters code and creates confusion about actual dependencies
- May indicate copied boilerplate code not cleaned up

**Recommendations**:
- Remove unused using statements: `Mono.Cecil.Cil` and `UnityEditor.Rendering.LookDev`
- Use IDE/editor to organize and remove unused imports
- Verify build succeeds without UnityEditor dependencies
- Document actual required dependencies in code comments

---

## 2026-01-18 - Configuration Management

### Component: UnityLLM.cs
**Observation**: Model path, context size, and GPU layers are hard-coded constants.

**Impact**:
- Requires code changes to adjust configuration per deployment
- Cannot optimize for different hardware without recompilation  
- No way to A/B test different model configurations
- Path assumptions may break on different platforms or project structures

**Recommendations**:
- Create `LLMConfiguration` ScriptableObject for settings
- Expose: model path, context size, GPU layers, max tokens, temperature
- Add platform-specific configuration overrides (PC vs mobile)
- Implement model path validation with fallback search paths
- Add runtime configuration UI for testing different settings
- Use relative paths that work with StreamingAssets on all platforms

---

## 2026-01-18 - Context Retrieval Safety

### Component: UnityLLMContextHasher.cs
**Observation**: `getNPCContext()` returns null for missing contexts, requiring null checks at every call site.

**Impact**:
- Easy to forget null check and get NullReferenceException
- Repetitive null checking code in all dialog/interaction systems
- No logging when context lookup fails (silent failure)
- Difficult to distinguish between "NPC not registered" and "hasher not initialized"

**Recommendations**:
- Add `TryGetNPCContext(GUID npcId, out NPCContext_intf context)` method
- Log warning when context not found (helps debugging)
- Consider throwing exception for unexpected missing contexts vs returning null for expected cases
- Add `EnsureContext(GUID npcId)` helper that creates default context if missing
- Document expected usage pattern in XML comments

---

## 2026-01-18 - Inference Parameters Duplication

### Component: UnityLLM.cs, NPCContext.cs
**Observation**: InferenceParams defined both in UnityLLM (for testing) and per-NPC in NPCContext.

**Impact**:
- Unclear which parameters are "defaults" and which are customized
- Test parameters in UnityLLM don't represent actual NPC usage
- No shared default configuration for NPCs to start from
- Each NPC creator must know to configure all inference parameters

**Recommendations**:
- Add `public static InferenceParams DefaultInferenceParams` to UnityLLM
- NPCContext constructor should accept optional parameters, defaulting to UnityLLM defaults
- Document which parameters are safe to customize per NPC vs system-wide
- Consider parameter validation (e.g., MaxTokens must be < ContextSize)
- Add preset configurations: "verbose", "concise", "creative", "factual"

---

## 2026-01-18 - Testing and Validation

### Component: System Architecture
**Observation**: Test conversation in UnityLLM.Awake() is hard-coded and runs every application start.

**Impact**:
- Adds 5-10 seconds to every startup for test inference
- Test output clutters logs during normal gameplay
- No way to disable test without code modification
- Wastes tokens/context for no gameplay benefit in production

**Recommendations**:
- Add `public bool runStartupTest = false;` serialized field (default false)
- Guard test conversation with `if (runStartupTest)` check
- Move test to separate test component or editor-only script
- Add proper unit tests for context management using Unity Test Framework
- Consider test scene specifically for LLM functionality validation
- Add performance benchmarks: tokens/sec, first token latency, memory usage

---
