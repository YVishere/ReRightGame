using System;
using UnityEngine;

[CreateAssetMenu(fileName = "NPCProfile", menuName = "ReRight/NPC Profile")]
public class NPCProfile : ScriptableObject
{
    [SerializeField] string displayName;
    [SerializeField, TextArea(4, 12)] string persona;
    [SerializeField, Min(1)] int memoryHalfLifeGameMinutes;

    public string DisplayName => displayName;
    public string Persona => persona;
    public int MemoryHalfLifeGameMinutes => memoryHalfLifeGameMinutes;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(displayName))
            throw new InvalidOperationException($"NPC profile '{name}' has no display name.");
        if (string.IsNullOrWhiteSpace(persona))
            throw new InvalidOperationException($"NPC profile '{name}' has no persona.");
        if (memoryHalfLifeGameMinutes <= 0)
            throw new InvalidOperationException($"NPC profile '{name}' needs a positive memory half-life, got {memoryHalfLifeGameMinutes} game minutes.");
    }

    public string BuildSystemPrompt()
    {
        Validate();
        return string.Format(constData._NPC_PROFILE_PROMPT_FORMAT, displayName, persona);
    }
}
