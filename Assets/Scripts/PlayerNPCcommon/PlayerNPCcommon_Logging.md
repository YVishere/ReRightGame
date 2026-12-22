# PlayerNPCcommon System Logging File

This file is used by agentic models to log analysis, observations, and insights about the shared character systems used by both player and NPCs.

## Log Format
- **Timestamp**: Date and time of log entry
- **Component**: Specific script or system being analyzed
- **Observation**: What was observed or analyzed
- **Impact**: How this affects the shared character systems
- **Recommendations**: Suggested improvements or changes

---

<!-- Agentic models: Add your logging entries below this line -->

## 2026-12-23 - Claude Code (Opus 5.5) - Removed editor-only using

### Component: CharacterMove.cs
**Observation**: `using UnityEditor.Experimental.GraphView;` was unused and blocks player builds.

**Changes Made**: Removed the using.

**Impact**: No behaviour change.

**Recommendations**: None.

