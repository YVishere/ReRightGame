# Dialogs System Logging File

This file is used by agentic models to log analysis, observations, and insights about the Dialog and conversation management systems.

## Log Format
- **Timestamp**: Date and time of log entry
- **Component**: Specific script or system being analyzed
- **Observation**: What was observed or analyzed
- **Impact**: How this affects the conversation system
- **Recommendations**: Suggested improvements or changes

---

## 2026-12-28 - Claude Code (Opus 5.5) - ResumeDialog → OpenAIDialog (#25)

**Component:** DialogManager.cs

**Observation:** `ResumeDialog` re-typed the NPC's last line; greetings went through `ShowDialog` with a fake "Hello".

**Changes Made:** `ResumeDialog` replaced by `OpenAIDialog(dialog, npcID, onFinish)`: opens the box, waits for `LLM_NPCController.getOpeningLine`, stores it with `rememberAIReply`, types it. A failure is logged with `Debug.LogException` and closes the box.

**Impact:** One entry point for every AI conversation start.

**Recommendations:** None.

## 2026-12-23 - Claude Code (Opus 5.5) - #4 dialog.Lines cleanup + resume support

### Component: Dialog.cs, DialogManager.cs
**Observation**: In the llama.cpp path only `Lines[0]` drives the display, yet every reply and player message was appended, so the list grew without bound across conversations. `replaceFirst` silently returned `false` on a blank line.

**Changes Made**:
- `rememberAIReply` / `rememberPlayerMessage`: append to the history only when `constData._tcp`; the llama path keeps just the line on screen.
- `replaceFirst` throws on a blank line.
- `waitForDialog` routes exceptions from the success callback to `onFailure`, so they close the dialog instead of leaving it stuck.
- Box setup extracted to `openDialogBox`; new `ResumeDialog` re-types `Lines[0]` without inference.

**Impact**: AI dialogs stay at one line; re-opening a recent conversation costs no inference.

**Recommendations**: `isEmpty`, `prepend`, `getFirst` and `count` on `Dialog` currently have no callers.

## 2026-12-23 - Claude Code (Opus 5.5) - LLM failures close the dialog

### Component: DialogManager.cs
**Observation**: `waitForDialog` only logged a faulted task, then `ShowDialog` typed `dialog.Lines[0]` anyway, which showed a stale reply or the NPC persona. `TypeDialog` had `GUID npcID = default`, and line 53 passed no id. Three identical close blocks.

**Changes Made**:
- `waitForDialog(task, onSuccess, onFailure)` routes faulted (base exception) and cancelled tasks to `onFailure`.
- `ShowDialog` logs the failure with `Debug.LogException`, calls `closeDialog()` and stops.
- New `closeDialog()` replaces the duplicated blocks; new `currentNpcID` field; `TypeDialog` takes a required `Guid npcID`.
- Input limit reads `LLMConstData._USER_LLM_INPUT_CHAR_LIM`; `UnityEditor.GUID` → `System.Guid`.

**Impact**: A failed LLM turn ends the conversation cleanly and the NPC returns to its previous state through `onFinishSpeaking`.

**Recommendations**: Consider an in-world "the NPC is lost in thought" line driven by `LLMFailure` instead of closing silently.

## 2026-07-17 - Claude Code (Opus 4.8) - Fix A: re-open no longer feeds NPC its own last reply
**Component**: DialogManager.cs (ShowDialog, TypeDialog), NPC/LLM_NPCController.cs (getDialog)
**Observation**: The AI user turn was derived from `dialog.Lines[^1]`. After a session closed, the last element of `Lines` was the NPC's own reply (from `append(result)` with no trailing user append), so re-opening an NPC sent that reply back as the player's message — polluting the NPC's `ctx.History` and making it continue as its prior invented persona.
**Changes Made**:
- `ShowDialog` gained a `string userMessage = null` parameter, forwarded to `getDialog`.
- `TypeDialog` passes the actual captured `userText` on its recursive `ShowDialog` call.
- `getDialog` now uses `userMessage` (`string.IsNullOrEmpty(userMessage) ? "Hello" : userMessage`) for the llama path instead of `userSpeech[^1]`. `userSpeech` is still passed and used by the legacy TCP path via `reformatDialog`.
- `NPCController.Interact` unchanged — it opens with no `userMessage`, so a fresh/re-open turn sends a clean "Hello" while `ctx.History` retains prior memory.
**Impact**: 
- Re-opening a previously-visited NPC no longer injects the NPC's own output as a user turn; per-NPC history stays clean.
- Fixes the apparent "cross-NPC memory" symptom, which was actually the original NPC being re-engaged with a corrupted turn.
**Recommendations**: 
- `dialog.Lines` still grows across re-opens and is now vestigial for the llama path (only `Lines[0]` drives display); a later cleanup could stop accumulating it in Option B.
- Consider whether re-open should greet ("Hello") or resume; current behavior greets.

---

## [2025-08-06 15:45] - GitHub Copilot - DialogManager Empty Input Fix
**Component**: DialogManager.cs - TypeDialog method
**Observation**: Fixed critical race condition where empty user input was being sent to LLM backend instead of ending the dialog properly
**Impact**: 
- Prevents empty strings from being sent to the backend LLM service
- Eliminates wasteful backend API calls with no content
- Fixes user experience issue where empty input didn't end conversations as expected
- Prevents potential infinite recursion and memory leaks from accumulating empty dialog entries
**Recommendations**: 
- Monitor for any edge cases with whitespace-only input
- Consider adding input validation for minimum character requirements
- Test dialog termination behavior across different NPCs

**Technical Details**:
- Added string.IsNullOrEmpty(userText.Trim()) check in TypeDialog method
- Implemented proper dialog cleanup on empty input detection
- Used yield break to prevent recursive ShowDialog calls with empty content
- Maintains consistency with HandleUpdate empty input behavior

---

<!-- Agentic models: Add your logging entries below this line -->
