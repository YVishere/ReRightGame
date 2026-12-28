public sealed class LLMAdminModelSettings
{
    public string ModelRelativePath { get; }
    public LLMModelPlacement Placement { get; }
    public string AssistantPrefill { get; }
    public LLMAdminPromptFormat PromptFormat { get; }
    public int ContextSizeTokens { get; }
    public int CpuThreads { get; }

    public LLMAdminModelSettings(string modelRelativePath, LLMModelPlacement placement, string assistantPrefill, LLMAdminPromptFormat promptFormat, int contextSizeTokens, int cpuThreads)
    {
        if (string.IsNullOrWhiteSpace(modelRelativePath))
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Admin model path is blank.");
        if (assistantPrefill == null)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Admin assistant prefill is null; use LLMConstData._LLM_NO_PREFILL for none.");
        if (contextSizeTokens <= 0)
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"Admin context size must be positive, got {contextSizeTokens}.");
        if (cpuThreads <= 0)
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"Admin CPU thread count must be positive, got {cpuThreads}.");

        ModelRelativePath = modelRelativePath;
        Placement = placement;
        AssistantPrefill = assistantPrefill;
        PromptFormat = promptFormat;
        ContextSizeTokens = contextSizeTokens;
        CpuThreads = cpuThreads;
    }

    public static LLMAdminModelSettings FromConstData()
    {
        return new LLMAdminModelSettings(
            LLMConstData._LLM_ADMIN_MODEL_RELATIVE_PATH,
            LLMConstData._LLM_ADMIN_MODEL_PLACEMENT,
            LLMConstData._LLM_ADMIN_ASSISTANT_PREFILL,
            LLMConstData._LLM_ADMIN_PROMPT_FORMAT,
            LLMConstData._LLM_ADMIN_CONTEXT_SIZE_TOKENS,
            LLMConstData._LLM_ADMIN_CPU_THREADS);
    }

    public override string ToString()
    {
        return $"{System.IO.Path.GetFileName(ModelRelativePath)} on {Placement}";
    }
}
