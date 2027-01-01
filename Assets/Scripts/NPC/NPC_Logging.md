# NPC System Logging File

This file is used by agentic models to log analysis, observations, and insights about the NPC system and AI integration components.

## Log Format
- **Timestamp**: Date and time of log entry
- **Component**: Specific script or system being analyzed
- **Observation**: What was observed or analyzed
- **Impact**: How this affects the NPC and AI systems
- **Recommendations**: Suggested improvements or changes

---

## 2027-01-01 - Claude Code (Opus 5.5) - Stable NPC ids (#24)

**Component:** NPCController

**Observation:** `npcID = Guid.NewGuid()` in `Awake` changed every run, so no save file could refer to an NPC.

**Changes Made:**
- Serialized `persistentId`, filled by the Editor when empty (skipped for prefab assets and Prefab Mode). `Awake` parses and claims it; `OnDestroy` releases it with the owner name recorded at claim time.
- Context menu "Regenerate persistent id" for duplicated NPCs.
- `AssignPersistentId(Guid)` for spawners (#19), allowed only before the NPC wakes.

**Impact:** The id is the same across runs. Duplicated NPCs throw at Play with both names. Existing scene NPCs get their ids when the scene is next opened in the Editor; save the scene afterwards.

**Recommendations:** When #19 spawns NPCs from data, instantiate inactive, call `AssignPersistentId` with the id from the save, then activate.

## 2026-12-28 - Claude Code (Opus 5.5) - NPC opens the conversation (#25)

**Component:** NPCController.cs, LLM_NPCController.cs

**Observation:** AI NPCs greeted by sending a fake player "Hello", and resumed by re-typing their last line.

**Changes Made:**
- `Interact()` always starts `DialogManager.OpenAIDialog` for AI NPCs; `canResumeLLMConversation` removed.
- New `LLM_NPCController.getOpeningLine(userSpeech, npcID)` calls `openConversationWithContext` and logs `Opening from LLM (<kind>[, repeated])`. The TCP path keeps `_NPC_CONVERSATION_OPENER`.
- `CreateNPCContext` now passes `profile.DisplayName`.

**Impact:** The NPC speaks first with a line that fits how long the player was away. Leaving without replying and coming back shows the same line.

**Recommendations:** Compile in Unity; these files are outside the test harness.

## 2026-12-24 - Claude Code (Opus 5.5) - NPCProfile ScriptableObject (#10 / #12)

### Component: NPCProfile.cs (NEW), NPCController.cs, LLM_NPCController.cs
**Observation**: Every AI NPC shared one hardcoded persona (`generatePersonality` picked between two strings via `ogAI`) and a half-life defaulted from a constant.

**Changes Made**:
- `NPCProfile` ScriptableObject: `displayName`, `persona`, `memoryHalfLifeGameMinutes`; `Validate()` and `BuildSystemPrompt()` throw on missing data.
- `NPCController`: `ogAI` and `memoryHalfLifeGameMinutes` replaced by a required `profile` field (read-only `Profile` property). AI NPCs without one throw in `Start()`.
- `generatePersonality(NPCProfile)` returns the profile's system prompt; the "To be implemented" stub and hardcoded personas are gone.
- `constData._NPC_DEFAULT_MEMORY_HALF_LIFE_GAME_MINUTES` removed; `_NPC_PROFILE_PROMPT_FORMAT` added.
- Assets `Assets/Data/NPCProfiles/NPCProfile_Mira.asset` (240 min) and `NPCProfile_Tobin.asset` (30 min) created and assigned to `npc_1`/`npc_2` in `SampleScene`; stale `ogAI`/half-life values removed from `npc_0`, `npc_1`, `npc_2`.

**Impact**: Personas and memory traits are per-character data assets, the base for zones (#8/#9), data-driven spawning (#19) and fine-tuning persona variety (#20).

**Recommendations**:
- `Assets/Data/` and `Assets/Scenes/` are not on the `.gitignore` allow-list, so profiles and the scene are not in git.
- Generating new profiles with the LLM (instead of authoring them) can build on `NPCProfile` later.

## 2026-12-23 - Claude Code (Opus 5.5) - Single LLM_NPCController + #3 greet vs resume

### Component: LLM_NPCController.cs
**Observation**: The component sat on every NPC; each `Awake` overwrote `Instance`.

**Changes Made**: Private static `instance`; `Instance` throws if none exists; `Awake` throws on a second copy naming both GameObjects; `OnDestroy` clears only its own registration. Stale template comment removed.

**Impact**: The scene must hold exactly one copy (remove it from `npc_1`/`npc_2`, add one to GameController). Until then Play throws on the second NPC, which pinpoints the duplicate.

### Component: NPCController.cs
**Changes Made**: `Interact` resumes (re-shows the last NPC line, no inference) when `UnityLLM.Instance.CanResumeConversation(npcID, GameClock.Instance.Now)` is true, otherwise greets with `_NPC_CONVERSATION_OPENER`. The close callback became a named `onConversationEnd` action.

**Impact**: Walking away and straight back no longer injects another "Hello" turn; after a half-life the NPC greets you using whatever memory it still has.

## 2026-12-23 - Claude Code (Opus 5.5) - NPC Memory trait and game-clock stamps

### Component: NPCController.cs, LLM_NPCController.cs
**Changes Made**:
- `NPCController` gains `[SerializeField] int memoryHalfLifeGameMinutes = 120` and passes `NPCMemoryTrait.FromGameMinutes(...)` to `CreateNPCContext`.
- `getDialog` stamps requests with `GameClock.Instance.Now`.

**Impact**: Each NPC's memory metadata (last conversation time) is in game time and its forgetting speed is a per-NPC inspector value.

**Recommendations**: Tune half-lives per character. The initial value is the named constant `constData._NPC_DEFAULT_MEMORY_HALF_LIFE_GAME_MINUTES` (120); the goal is for persona generation (#10) to produce each NPC's half-life alongside its personality.

## 2026-12-23 - Claude Code (Opus 5.5) - NPC call sites moved to the LLMEngine API

### Component: NPCController.cs
**Observation**: `npcID` was `UnityEditor.GUID` (editor-only, breaks player builds); `Start()` built and hashed engine internals directly; `OnDestroy()` used `?.Close()`, silently skipping a missing context.

**Changes Made**:
- `npcID` is `System.Guid` from `Guid.NewGuid()`; `using UnityEditor;` removed.
- `Start()` calls `UnityLLM.Instance.CreateNPCContext(npcID, npcPersonality)`; `OnDestroy()` calls `UnityLLM.Instance.CloseNPCContext(npcID)`.
- `Interact()` passes `constData._NPC_CONVERSATION_OPENER` as the first player line.

### Component: LLM_NPCController.cs
**Changes Made**:
- `getDialog(List<string>, Guid npcID, string userMessage)`, userMessage now required; the llama path sends `new NPCRequest(npcID, userMessage)` and returns `reply.Text`.
- Removed the "Hello" substitution and the `catch { throw e; }` that reset stack traces. TCP branch wrapped in `#pragma warning disable CS0162`.

**Impact**: Engine failures (`LLMEngineException`) propagate to `DialogManager` intact.

**Recommendations**: `generatePersonality` still returns one generic default persona for every NPC (checklist #10).

## 2026-07-17 - Claude Code (Opus 4.8) - getDialog takes an explicit user message (Fix A)
**Component**: LLM_NPCController.cs (getDialog)
**Observation**: `getDialog` derived the llama user turn from `userSpeech[^1]`, which after a closed session is the NPC's own last reply — see Dialogs_Logging for the full trace.
**Changes Made**:
- Added `string userMessage = null` parameter; llama path now sends `string.IsNullOrEmpty(userMessage) ? "Hello" : userMessage`.
- `userSpeech` retained for the legacy `_tcp` path (`reformatDialog`).
**Impact**: Player input is threaded explicitly from `DialogManager.TypeDialog` instead of being reverse-engineered from `dialog.Lines`, so re-opened NPCs get a clean turn and their `ctx.History` is no longer corrupted.
**Recommendations**: Supersedes the 2026 first-turn `userSpeech.Count == 1 ? "Hello"` heuristic; that logic is now redundant and was removed.

---

## [2025-08-06 15:45] - GitHub Copilot - AI NPC Dialog Input Validation
**Component**: DialogManager.cs (affects AI NPC conversations)
**Observation**: Implemented input validation to prevent AI NPCs from processing empty user input and making unnecessary LLM backend calls
**Impact**: 
- AI NPCs now properly terminate conversations when user submits empty input
- Prevents wasteful LLM API calls that would process empty conversation context
- Improves AI NPC conversation flow and user experience
- Reduces backend server load from invalid requests
**Recommendations**: 
- Test with various AI NPCs to ensure consistent behavior
- Consider adding conversation context preservation for accidental empty submissions
- Monitor LLM server logs to verify reduction in empty request calls

---

<!-- Agentic models: Add your logging entries below this line -->

## 2026-03-15 - GitHub Copilot (Claude Sonnet 4.6) - Per-NPC llama.cpp Context Wiring

### Component: NPCController.cs
**Observation**: `NPCController` was updated to support both the llama.cpp in-process path and the legacy TCP path, gated by `constData._tcp`.

**Changes Made**:
- Added `npcPersonality` field (`private string`) to capture the personality string generated by `LLM_NPCController.generatePersonality()` so it can be passed to the context factory
- `dialogBecomesContext()` now stores the personality string in `npcPersonality` before passing it to `dialog.initFirst()` — previously the string was discarded immediately
- `Start()` now branches on `constData._tcp`:
  - `_tcp = true` (legacy): `establishAndStoreConnection()` fires (fire-and-forget via discard `_ =`), registers `TcpClient` with `Hasher`
  - `_tcp = false` (default/llama.cpp): calls `UnityLLM.CreateNPCContext(npcID, npcPersonality)` and registers the resulting `NPCContext` with `UnityLLMContextHasher.Instance.HashNPC()`
- `OnDestroy()` now branches on `constData._tcp`:
  - `_tcp = true`: sets `stopRetrying = true`
  - `_tcp = false`: calls `UnityLLMContextHasher.Instance.getNPCContext(npcID)?.Close()` to release the `LLamaContext`
- Both deprecated branches wrapped with `#pragma warning disable CS0162` to suppress compiler dead-code warnings (expected when `_tcp` is a compile-time `const`)

**Impact**:
- Every `NPC_AI`-tagged NPC now owns and manages its own `LLamaContext` lifecycle
- Personality system prompts are correctly forwarded to the context factory, giving each NPC consistent persona across conversation turns
- Proper cleanup prevents `LLamaContext` objects from leaking after scene unload or NPC destroy

**Recommendations**:
- If NPCs are dynamically spawned and destroyed frequently, consider monitoring `UnityLLMContextHasher` dictionary size — contexts should be evicted when NPC is destroyed (now handled), but the dictionary entry itself persists until `OnApplicationQuit`

---

### Component: LLM_NPCController.cs
**Observation**: `getDialog()` previously hardcoded the `UnityLLM.talk2LLM()` call with no per-NPC context. Updated to dispatch on `constData._tcp`.

**Changes Made**:
- `_tcp = true` branch: restored the previously-commented-out TCP path — calls `Hasher.Instance.getNPCConnection(npcID)` to retrieve the NPC's `TcpClient` and `NetworkStream`, formats the request via `reformatDialog()` (produces `Invoke:::prompt:::Context:::history` wire format), sends via `ServerSocketC.Instance.NPCRequest()`
- `_tcp = false` branch: retrieves `NPCContext_intf ctx` from `UnityLLMContextHasher.Instance.getNPCContext(npcID)` by GUID, calls `UnityLLM.Instance.talk2LLMWithContext(ctx, userSpeech[^1])` — history is maintained natively in the NPC's `ChatSession`
- Removed direct call to `UnityLLM.Instance.talk2LLM()` from the main flow (it is now TCP-only and gated)
- `reformatDialog()` is only invoked in the TCP branch; its `Invoke:::` format is not needed for llama.cpp

**Impact**:
- Conversation history is now fully isolated per NPC on the llama.cpp path — `talk2LLMWithContext` appends to the NPC's own `ChatHistory` on every turn
- TCP path is fully restored and functional for legacy testing
- The TCP debug log `"Still connected to NPC: ..."` now only fires on the TCP branch, eliminating spurious connection-check errors on the llama.cpp path

**Recommendations**:
- `reformatDialog()` could be moved inside the TCP branch body or marked with a comment clarifying it is TCP-only, to avoid confusion for future contributors

---

## 2026-03-15 - GitHub Copilot (Claude Sonnet 4.6) - First-turn prompt bug fix + ChatSession lifetime fix

### Component: LLM_NPCController.cs
**Observation**: `getDialog()` was sending `userSpeech[^1]` unconditionally on every turn. On the first turn, `dialog.Lines` only contains the system prompt string, so `userSpeech[^1]` resolved to the personality description (e.g. `"You are the first npc in this game who is connected to an LLM"`). This was sent to the model as a *User* message, causing the LLM to respond as if the player had just said that text, producing off-character story-mode output.

**Impact**:
- First NPC response was completely wrong — model roleplayed the personality description as player input instead of adopting it as its own character
- Subsequent turns appeared to work but were building on a corrupted conversation start

**Changes Made**:
- Added first-turn detection: `string userMsg = userSpeech.Count == 1 ? "Hello" : userSpeech[^1];`
- On first turn (only the system prompt in Lines), a neutral `"Hello"` is sent so the NPC introduces itself naturally from its system prompt
- All subsequent turns send the actual player text as before

**Recommendations**:
- If NPCs need a custom opening line instead of a generic greeting, `generatePersonality()` could return a struct with both the system prompt and an optional opening user seed message

---

### Component: NPCContext.cs, NPCContext_intf.cs, UnityLLM.cs (talk2LLMWithContext)
**Observation**: `talk2LLMWithContext()` was calling `new ChatSession(ctx.Executor, ctx.History)` on every invocation. `LLamaSharp`'s `InteractiveExecutor` maintains a live KV cache after inference. Constructing a new `ChatSession` on top of an existing KV cache caused the full `ChatHistory` to be replayed against the already-advanced cache state. The model then immediately reached the `"User:"` anti-prompt mid-replay and returned `"User:"` as the complete response.

**Impact**:
- Every response after the first returned the literal string `"User:"` or empty string
- Conversation appeared to work (no exceptions thrown) but all NPC replies were silent/broken
- Bug would worsen over time as history grew longer, since each call replayed an ever-larger history over a more advanced cache

**Changes Made**:
- Added `ChatSession Session { get; set; }` to `NPCContext_intf` interface
- `NPCContext` constructor now creates `Session = new ChatSession(executor, history)` once at context creation time
- `talk2LLMWithContext()` updated to call `ctx.Session.ChatAsync(...)` directly — no `ChatSession` instantiation per call
- `NPCContext.Close()` sets `Session = null` alongside `Executor` and `History`

**Recommendations**:
- `ChatSession` is stateful and not thread-safe; if concurrent NPC inference is ever needed, each concurrent request would need its own executor/context pair rather than sharing one `NPCContext`

