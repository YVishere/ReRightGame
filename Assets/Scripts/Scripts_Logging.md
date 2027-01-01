# Scripts Logging File

This file is used by agentic models to log analysis, observations, and insights about the core game systems in the Scripts directory.

## Log Format
- **Timestamp**: Date and time of log entry
- **Component**: Specific script or system being analyzed
- **Observation**: What was observed or analyzed
- **Impact**: How this affects the overall system
- **Recommendations**: Suggested improvements or changes

---

## [2025-08-06 15:45] - GitHub Copilot - AI Dialog System Race Condition Fix
**Component**: DialogManager.cs (Core Dialog System)
**Observation**: Resolved race condition between HandleUpdate() and TypeDialog() methods that was causing empty user input to be sent to LLM backend
**Impact**: 
- Improved system reliability by preventing unnecessary backend API calls
- Enhanced user experience with proper dialog termination on empty input
- Reduced potential for memory leaks and infinite recursion scenarios
- Maintained consistency across AI dialog interaction patterns
**Recommendations**: 
- Continue monitoring dialog system performance and user interaction patterns
- Consider implementing input validation standards across all user input systems
- Review other potential race conditions in coroutine-based systems

---

---

## [2025-08-07 16:30] - GitHub Copilot - IPC Authentication System Implementation
**Component**: Authentication/AuthManager.cs (NEW), ServerFiles/ServerSocketC.cs, ServerFiles/ServerSocketPython.py
**Observation**: Implemented mandatory IPC-based authentication system for Unity-Python LLM communication
**Impact**: 
- **Security Enhancement**: All AI communications now secured with dynamic session-based authentication
- **Architecture Change**: AuthManager component MUST be attached to GameController for AI functionality
- **Eliminated File Dependencies**: Replaced file-based credential exchange with in-memory named pipes
- **Enhanced Error Handling**: Improved authentication failure detection and response concatenation fixes
- **Mandatory Implementation**: No fallback mode - authentication required for all AI operations
**Recommendations**: 
- **Critical Setup**: Ensure AuthManager is attached to GameController before testing AI features
- **Documentation Review**: All setup guides updated to reflect authentication requirements
- **Testing Protocol**: Verify authentication handshake success before reporting AI communication issues
- **Future Enhancement**: Consider implementing token expiration policies for enhanced security

---

## [2025-08-08 13:20] - GitHub Copilot - Console Persistence Analysis and UnityEngineHelper Creation
**Component**: Multiple systems - Post-shutdown logging analysis and editor utility creation
**Observation**: Analyzed persistent console outputs after game termination and created UnityEngineHelper utilities to address Unity Editor domain reload issues
**Impact**: 
- **Issue Identification**: Console outputs continuing after game stop indicate background processes/tasks still running
- **Root Cause Analysis**: Multiple potential sources including Python processes, background tasks, async operations, and Unity logging buffer delays
- **Solution Implementation**: Created UnityEngineHelper/DomainReloadHelper to manage domain reload cleanup
- **Documentation Enhancement**: Added comprehensive logging and README for UnityEngineHelper system
- **System Integration**: Enhanced cleanup coordination across Authentication, ServerFiles, and core game systems
**Recommendations**: 
- **Immediate Monitoring**: Track console output timing relative to game stop events
- **Process Verification**: Implement explicit Python process termination confirmation
- **Aggressive Cleanup**: Consider shorter timeouts and more immediate cancellation for shutdown scenarios
- **Logging Guards**: Implement conditional logging based on application/game state
- **Testing Protocol**: Verify cleanup effectiveness across different Unity Editor scenarios (play mode stop vs domain reload)

**Technical Implementation**:
- Created /UnityEngineHelper directory with README.md and logging documentation
- Enhanced Authentication and ServerFiles logging with console persistence analysis
- Updated main Scripts README to include UnityEngineHelper system documentation
- Identified 6 primary causes: background tasks, Python processes, async operations, logging buffers, cleanup timing, event handlers

---

<!-- Agentic models: Add your logging entries below this line -->

## 2026-07-16 - GitHub Copilot (Claude Sonnet 4.6) - LLamaSharp Backend Plugin Conflict Fix
**Component**: UnityEngineHelper/LLamaBackendSetup.cs (NEW)
**Observation**: NuGetForUnity installs `LLamaSharp.Backend.Cpu` as a transitive dependency of `LLamaSharp.Backend.Cuda12`, causing "Multiple plugins with same name" errors across four AVX subdirectories. Created `LLamaBackendSetup.cs` to automate the fix on every domain reload.
**Impact**:
- Eliminates all duplicate-plugin errors from the LLamaSharp multi-AVX Cpu backend
- Copies missing `ggml-cpu.dll` into the active CUDA12 backend's native folder automatically
- No manual folder deletion or DLL copying required after NuGet restores
- Fix is persistent in version control via committed `.meta` files
**Recommendations**:
- Commit `.meta` files from `Assets/Packages/LLamaSharp.Backend.Cpu*/` to lock in the disabled-plugin state
- Run **Tools/Fix LLamaSharp Backend Plugins** after any NuGet restore that regenerates `.meta` files

---

```

## 2026-12-23 - Claude Code (Opus 5.5) - LLMEngine module + build blockers (#14/#15)

### Component: constData.cs, Hasher.cs, folder layout
**Changes Made**:
- `UnityAIScripts/` renamed to `LLMEngine/` (own `LLMEngine.asmdef`, subfolders API/Config/Backend/Context/Memory/Editor). `UnityEngineHelper/LLamaBackendSetup.cs` moved to `LLMEngine/Editor/`. Untracked `.meta` files moved alongside to preserve script GUIDs.
- `constData` reduced to `_tcp` and `_NPC_CONVERSATION_OPENER`; every engine constant moved to `LLMEngine/Config/LLMConstData.cs` with unchanged names.
- `Hasher.cs`: `UnityEditor.GUID` → `System.Guid`, `using UnityEditor;` removed.

**Impact**: Assembly-CSharp no longer depends on `UnityEditor` outside `#if UNITY_EDITOR`; the engine compiles as a separate assembly that game code reaches only through its public API.

**Recommendations**: Compile in Unity and run a Windows x64 build to confirm #14 is closed.

## 2026-12-23 - Claude Code (Opus 5.5) - GameState folder + GameController memory sweep

### Component: GameState/ (NEW), GameController.cs
**Changes Made**:
- New `Assets/Scripts/GameState/` assembly with `GameClock.cs` (`GameClock` + `GameTimestamp`), README and logging file.
- `GameController` subscribes to `GameClock.OnGameMinutePassed` (llama path only) and calls `UnityLLM.Instance.ApplyMemoryDecay(now)`; unsubscribes in `OnDestroy`.

**Impact**: The LLM engine's #7 lifecycle sweep runs once per game minute.

**Recommendations**: A `GameClock` component must be added to the scene; `GameClock.Instance` throws otherwise.

## 2026-12-24 - Claude Code (Opus 5.5) - constData profile prompt format

### Component: constData.cs
**Changes Made**: Removed `_NPC_DEFAULT_MEMORY_HALF_LIFE_GAME_MINUTES` (half-life now lives in each `NPCProfile`); added `_NPC_PROFILE_PROMPT_FORMAT`.
