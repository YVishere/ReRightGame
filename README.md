# LLM-Powered Game Development

A Unity-based game that leverages a local LLM (LLaMA 3.2 via llama.cpp / LLamaSharp) for NPC decision-making and dialogue. The primary inference path runs fully in-process via the LLamaSharp Unity plugin (no Python server required). A legacy TCP communication layer (Unity C# ↔ Python) is preserved behind the `constData._tcp` compile-time flag for reference and fallback.

## Important NOTE:
If the compile time/reloading domain time/enter play mode time are too long, then the issue is in your script, not in Unity. If certain scripts need to act in a certain way but are also causing these issues, the DomanReloadHelper.cs is an example of how you could build helper files for Unity.

---

## Table of Contents

1. [Features](#features)
2. [Current Progress](#current-progress)
3. [To-Do](#to-do)
4. [Future Improvements](#future-improvements)
5. [Security Considerations](#security-considerations)
6. [Setup](#setup)
7. [Notes & Pitfalls](#notes--pitfalls)

---

## Features

- **In-Process LLM Inference (llama.cpp / LLamaSharp)**: Model runs directly inside Unity — no Python server or network hop required.
- **Legacy TCP + IPC Authentication (preserved)**: Persistent TCP connections with Windows Named Pipe handshake and HMAC-SHA256 token auth — kept fully functional behind `_tcp = true`.
- **LLM-Driven NPC Dialogue**: NPC conversations are generated dynamically by the LLM with per-NPC personality system prompts.
- **Custom Game Mechanics**: Collision physics and movement systems built from scratch.
- **Dynamic NPC Generation**: Easily add new NPCs via scripting.
- **Debug HTTP API (FastAPI)**: Alternative debugging interface (higher overhead).

---

## Current Progress

- ✅ **llama.cpp in-process inference** via LLamaSharp — no Python dependency at runtime.
- ✅ **Per-NPC independent conversation contexts** — each AI NPC creates its own context on `Start()` via `UnityLLM.Instance.CreateNPCContext()`.
- ✅ **`constData._tcp` flag** — single constant toggles entire TCP vs llama.cpp code paths (dead-code-eliminated by the compiler when `false`).
- ✅ **`LLMEngine` assembly** — engine isolated behind `LLMEngine_intf` with typed `LLMEngineException` errors and a CUDA → CPU native backend fallback.
- ✅ Using pipes for in-memory handshake before establishing TCP communication (legacy path).
- ✅ Reliable connection management with delays and retry logic (legacy path).
- ✅ TCP server implementation for Python ↔ Unity communication (legacy path).
- ✅ NPC dialog integration with the LLM.
- ✅ Ports cleanly closed on application shutdown.
- ✅ Dynamic component injection for NPC prefabs.
- ✅ Custom movement and collision physics groundwork.

---

## To-Do

1. **Chunkify Data**
   - Split large payloads into configurable-size chunks instead of fixed 1024 bytes.

2. **Graceful Connection Handling**
   - Avoid forcefully killing terminal connections.
   - Evaluate overhead of opening/closing vs. persistent sockets.
   - Consider storing client address globally and closing all on shutdown.

3. **Secure TCP Layer**
   - Encrypt payloads (TLS or custom crypto).

4. **Protocol Refinement**
   - Standardize request/response formats for LLM ↔ NPC communications.
   - Document message types and error codes.

5. **Connection Reliability**
   - Investigate startup race conditions causing first-connect failures.
   - Ensure `sys.path` and dependencies fully loaded before listening.

6. **Embedded Python**
   - The current implementation of invoking python process relies heavily on the user having python on their path and having the needed modules.
   - Embed python to privatise this a lot more.
   - Embedded python with python.Net increased compile time by a lot so investigate if it would still happen in this implementation.
---

## Future Improvements

- Maintain active connections in a managed loop to avoid garbage collection.
- Auto-parse larger-than-buffer payloads reliably.
- Abstract connection setup inside request functions if client addresses must refresh per request.
- Improve FastAPI debug server while balancing throughput vs. overhead.
- Use a certificate for better authentication.

---

## Security Considerations

- Ports exposed over local network are potential vulnerabilities.
- Forceful termination of sockets may lead to resource leaks.
- Conda environment quirks can break socket handling; prefer minimal environments.

---

## Setup

1. **Clone Repository**:
   ```bash
   git clone <repo-url>
   cd <repo-folder>

## Testing

`Tests/` is a .NET 10 console harness that compiles the real LLM engine outside Unity and runs model-free unit tests plus scripted conversations against the real model. Run `dotnet run --project Tests -- all` from the repository root; details in `Tests/README.md`.

## Notes & Pitfalls
 - Migrating to TLS/SSL might be a lot more challenging since the certificate generation only makes sense if they are dynamic and generated on a per-session basis. The current cryptography library for .NET in the Unity Engine I am using does not support this. My own approach through powershell did not work out either. Might need to find out if I even need this certificate.
 - At the time of writing, do not have CONDA on your system. The system relies on python on Path but the code you write and interact with uses CONDA so basically CONDA ends up becoming a blanket that chokes you.
