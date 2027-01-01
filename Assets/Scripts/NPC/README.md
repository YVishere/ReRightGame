# NPC - Non-Player Character System

This directory contains the comprehensive NPC system that powers both traditional scripted NPCs and AI-enhanced characters with dynamic conversation capabilities. The system integrates movement patterns, interaction mechanics, and LLM-powered personality generation.

## Architecture Overview

The NPC system implements a modular character architecture where NPCs can operate in two modes: traditional scripted behavior or AI-enhanced dynamic personalities. AI NPCs create a per-NPC context through `UnityLLM.Instance.CreateNPCContext()` on startup (llama.cpp path, `LLMEngine` assembly), or establish individual TCP connections to the Python LLM server (legacy TCP path). The active path is controlled by `constData._tcp`.

## Core Components

### NPCController.cs
**Primary NPC behavior controller** managing state, movement, and interactions.
- **Purpose**: Central coordinator for all NPC behaviors and AI integration
- **State Management**:
  - `NPCState` enum: `Idle`, `Walking`, `Speaking`
  - State-driven behavior with smooth transitions
  - Timer-based pattern cycling for natural movement
- **Technical Details**:
  - `System.Guid npcID`, parsed in `Awake()` from the serialized `persistentId` and claimed in `PersistentIdRegistry`, so it is the same every run and can key save files. It is used for AI context and connection management.
    - **Editor:** an NPC in a scene with an empty id gets a new GUID on validation (undoable, marks the scene dirty; save the scene). Prefab assets and Prefab Mode are skipped so instances don't share one.
    - **Context menu "Regenerate persistent id":** for a duplicated NPC. It logs a warning, because old saves no longer recognise the NPC.
    - **Errors at Play:** an empty or malformed id, or two NPCs with the same id, throws in `Awake` naming the NPC(s).
    - **`AssignPersistentId(Guid)`:** for spawning from data (#19). Call it on an inactive instance before activating it; it throws once the NPC has woken up.
    - **`OnDestroy`** releases the id.
  - Event system for interaction notifications (`OnNPCInteractStart`, `OnNPCInteractEnd`)
  - Integration with `CharacterMove` for shared movement mechanics
  - Collision-aware interaction validation through `InteractManager` components
- **AI Integration**:
  - Automatic AI detection via Unity tags (`NPC_AI`)
  - `profile` (inspector, `NPCProfile` asset): required for AI NPCs; `Start()` throws `InvalidOperationException` naming the GameObject if it is empty. Exposed read-only as `Profile` for later systems (zones, spawning)
  - `npcPersonality` field captures the system prompt from `LLM_NPCController.generatePersonality(profile)`
  - **llama.cpp path** (`_tcp = false`): calls `UnityLLM.Instance.CreateNPCContext(npcID, profile.DisplayName, npcPersonality, NPCMemoryTrait.FromGameMinutes(profile.MemoryHalfLifeGameMinutes))` on `Start()` and `UnityLLM.Instance.CloseNPCContext(npcID)` on `OnDestroy()`; engine failures throw `LLMEngineException` instead of being skipped
  - `Interact()` on an AI NPC starts `DialogManager.OpenAIDialog`, which asks `LLM_NPCController.getOpeningLine` → `UnityLLM.Instance.openConversationWithContext(new NPCOpeningRequest(npcID, GameClock.Instance.Now))`. The NPC speaks first from a stage direction (no fake player "Hello"):
    - never talked → introduces itself
    - back within one half-life → the NPC's last line is shown again, no model call
    - a generated opening the player has not answered is shown again unchanged, no model call
    - back after one half-life → greets from the admin model's summary; later stages greet vaguely or as a stranger
    - the opening line does not reset the memory timer; only a player message does
  - On the TCP path `getOpeningLine` still sends `constData._NPC_CONVERSATION_OPENER` through `getDialog`
    - TCP path always greets
  - **TCP path** (`_tcp = true`): async TCP connection establishment via `ServerSocketC`; connection stored in `Hasher` by GUID
  - Dynamic dialog generation through `LLM_NPCController`
- **Movement Patterns**:
  - Configurable waypoint-based walking patterns
  - Timer-controlled movement intervals for natural behavior
  - Coroutine-based smooth movement execution
  - State preservation during interactions

### LLM_NPCController.cs
**AI integration controller** managing LLM communication and response generation.
- **Purpose**: Singleton service coordinating AI personality and conversation generation. It holds no per-NPC state; every call carries the `npcID`
- **Scene setup**: exactly **one** in the scene, on a shared object (for example GameController), not on each NPC
  - `Instance` throws `InvalidOperationException` if none has woken up
  - `Awake` throws if a second copy wakes up, naming both GameObjects
  - `OnDestroy` clears the singleton only if it is this copy
- **Technical Details**:
  - Dispatches on `constData._tcp` to select inference path
  - Async communication with correct backend
  - No local try/catch: exceptions propagate to `DialogManager`, which logs them and closes the dialog
  - Dialog history management for context-aware responses
- **Conversation Management**:
  - **llama.cpp path**: `getDialog(userSpeech, npcID, userMessage)` (userMessage required) builds `new NPCRequest(npcID, userMessage, GameClock.Instance.Now)` and returns `(await UnityLLM.Instance.talk2LLMWithContext(request)).Text`; history and memory live inside the engine
  - **TCP path**: formats request as `Invoke:::prompt:::Context:::history` via `reformatDialog()`; sends via `ServerSocketC.NPCRequest()` using the NPC's `TcpClient` from `Hasher`
  - `generatePersonality(NPCProfile profile)` returns `profile.BuildSystemPrompt()`; a null profile throws `ArgumentNullException`

### NPCProfile.cs
**ScriptableObject holding one character's authored data.** Create with *Assets > Create > ReRight > NPC Profile*; assets live in `Assets/Data/NPCProfiles/`.
- `displayName`, `persona` (multi-line), `memoryHalfLifeGameMinutes` (inspector minimum 1, no preset value)
- `Validate()` throws `InvalidOperationException` naming the asset when the name or persona is blank or the half-life is not positive
- `BuildSystemPrompt()` validates, then formats `constData._NPC_PROFILE_PROMPT_FORMAT` (`"Your name is {0}. {1}"`) with the name and persona
- One asset can be shared by several NPCs (same character type); each NPC still gets its own engine context and memory
- Current profiles: `NPCProfile_Mira` (static NPC `npc_1`, half-life 240 game minutes) and `NPCProfile_Tobin` (patrolling NPC `npc_2`, half-life 30)

### Interactable_intf.cs
**Interaction interface** defining the contract for interactive game objects.
- **Purpose**: Standard interface ensuring consistent interaction behavior across different object types
- **Method Signature**: `Interact(Transform initiator)` provides interaction context
- **Design Pattern**: Interface segregation for clean component interaction
- **Integration**: Implemented by NPCs, items, and other interactive elements

### NpcInit.cs
**Runtime component initialization** for dynamic NPC setup.
- **Purpose**: Programmatic component addition and configuration for NPCs
- **Technical Details**:
  - Rigidbody2D configuration for kinematic physics
  - Collider setup with appropriate dimensions and offsets
  - Interaction zone creation for player proximity detection
  - Multi-directional interaction support (4-directional boxes)
- **Physics Configuration**:
  - Kinematic rigidbody for controlled movement
  - Trigger colliders for interaction detection
  - CapsuleCollider2D for character representation
  - BoxCollider2D arrays for interaction zones
- **Interaction Mechanics**:
  - Child GameObject creation for interaction zones
  - Component attachment and configuration
  - Layer assignment for proper collision detection

## Technical Implementation

### AI NPC Lifecycle
1. **Initialization**: GUID generation and component setup in `Awake()`
2. **AI Detection**: Tag-based AI capability detection (`NPC_AI`)
3. **Personality Generation**: `LLM_NPCController.generatePersonality(profile)` builds the system prompt from the `NPCProfile`; stored in `npcPersonality`
4. **Context Registration**:
   - `_tcp = false`: `UnityLLM.CreateNPCContext(npcID, profile.DisplayName, npcPersonality, memory trait from the profile)` → `UnityLLMContextHasher.HashNPC()`
   - `_tcp = true`: async TCP connection → `Hasher.HashNPC()`
5. **Conversation Management**: Context-aware dialog generation via `LLM_NPCController.getDialog()`
6. **Cleanup**:
   - `_tcp = false`: `ctx.Close()` in `OnDestroy()`
   - `_tcp = true`: `stopRetrying = true` in `OnDestroy()`

### Interaction System
- **Proximity Detection**: InteractManager components detect player presence
- **Validation Logic**: Multiple interaction zones with logical OR validation
- **Position Adjustment**: Automatic character alignment for conversations
- **State Preservation**: Movement state restoration after interactions

### Movement Patterns
- **Waypoint System**: Vector2 array defining movement patterns
- **Cyclical Behavior**: Pattern repetition with index wrapping
- **Timer-Based Activation**: Configurable delays between movement phases
- **Collision Awareness**: Integration with physics system for obstacle avoidance

### Event-Driven Architecture
- **Interaction Events**: Notify other systems of conversation start/end
- **State Change Notifications**: Enable reactive behavior in other components
- **Loose Coupling**: Event-based communication reduces direct dependencies

## Integration Points

### Character System Integration
- Shares `CharacterMove` and `CharacterAnimator` components with player
- Common movement mechanics ensure consistent physics behavior
- Animation state synchronization during conversations

### Dialog System Integration
- Seamless handoff to `DialogManager` for conversation rendering
- Context preservation for AI conversation continuity
- State coordination between movement and conversation systems

### Network Architecture Integration
- Individual connections per AI NPC through `ServerSocketC`
- Connection pooling and management via `Hasher` system
- Async communication patterns for non-blocking AI responses

### Physics System Integration
- `InteractManager` components for interaction zone detection
- `CollisionDetector` integration for movement validation
- Unity layer system integration for proper collision filtering

## Design Patterns

### State Machine Pattern
NPCs implement explicit state machines with clear state transitions and state-specific behaviors.

### Observer Pattern
Event-driven communication enables reactive behavior without tight coupling between systems.

### Singleton Pattern
`LLM_NPCController` provides global access to AI services while ensuring single instance coordination.

### Component Pattern
Unity's component architecture enables modular NPC construction with shared systems.

### Factory Pattern
`NpcInit` acts as a factory for runtime component creation and configuration.

This NPC system provides a robust foundation for both traditional game characters and modern AI-enhanced NPCs, enabling rich interactive experiences while maintaining clean architecture and extensibility.
