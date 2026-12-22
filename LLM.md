# LLM Setup

## Model

Download `Llama-3.2-1B-Instruct-Q4_K_M.gguf` from HuggingFace (Unsloth):
`https://huggingface.co/unsloth/Llama-3.2-1B-Instruct-GGUF?show_file_info=Llama-3.2-1B-Instruct-Q4_K_M.gguf&library=llama-cpp-python`

After download the file will be at:
`C:\Users\<username>\.cache\huggingface\hub\models--unsloth--Llama-3.2-1B-Instruct-GGUF\snapshots\<hash>\`

Copy/move it into:
`Assets/StreamingAssets/Models/models--unsloth--Llama-3.2-1B-Instruct-GGUF/snapshots/<hash>/`

The exact path is configured in `UnityLLM.cs` → `modelPath`.

---

## Runtime Path (`constData._tcp = false`) — Default

Inference runs **in-process** inside Unity via the **LLamaSharp** plugin (llama.cpp bindings). No Python process is started.

### How per-NPC context works
The engine is its own assembly in `Assets/Scripts/LLMEngine` (see its README).
1. `UnityLLM.Awake()` preloads the native backend (CUDA 12 first, explicit logged fallback to the CPU backend that matches the processor) and loads the shared `LLamaWeights` once.
2. Each AI NPC calls `UnityLLM.Instance.CreateNPCContext(npcID, systemPrompt)` in `Start()`; the engine keeps the per-NPC context keyed by a `System.Guid`.
3. On each player message, `LLM_NPCController.getDialog()` sends `new NPCRequest(npcID, message)` to `UnityLLM.Instance.talk2LLMWithContext()` and gets an `NPCReply`, so conversation history is fully isolated per character.
4. Every failure is an `LLMEngineException` with an `LLMFailure` code; `DialogManager` logs it and closes the dialog.
5. On NPC destroy, `NPCController.OnDestroy()` calls `UnityLLM.Instance.CloseNPCContext(npcID)`.

---

## Legacy Path (`constData._tcp = true`)

Uses the Python TCP server (`ServerSocketPython.py`) with Ollama + LLaMA 3.2 via `langchain-ollama`.

### Python requirements
```
ollama
langchain
langchain-ollama
torch
```

Run `pip install -r requirements.txt` inside `Assets/Scripts/ServerFiles/`.

The Unity side spawns the Python process automatically on play. Authentication uses Windows Named Pipes (IPC) + HMAC-SHA256 request tokens.

---

## `constData._tcp` Flag

Location: `Assets/Scripts/constData.cs`

```csharp
public class constData
{
    public const bool _tcp = false;
    public const string _NPC_CONVERSATION_OPENER = "Hello";
}
```

Because `_tcp` is a **compile-time constant**, the compiler dead-code-eliminates the inactive branch with zero runtime overhead. Change the value and recompile to switch paths.