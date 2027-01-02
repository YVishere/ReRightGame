using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using LLama;
using LLama.Common;
using LLama.Sampling;
using UnityEngine;

internal static class LLMAdmin
{
    private const string thinkingStart = "<think>";
    private const string thinkingEnd = "</think>";

    internal static LLamaWeights model;
    internal static ModelParams parameters;
    internal static LLMAdminModelSettings settings;
    private static Exception loadFailure;
    private static StatelessExecutor executor;
    private static readonly AdminJobQueue jobs = new AdminJobQueue();

    private static readonly Dictionary<string, AdminTool> tools = new AdminTool[]
    {
        new SummarizeConversationTool()
    }.ToDictionary(tool => tool.Name);

    internal static bool IsLoaded => model != null;
    internal static IEnumerable<string> ToolNames => tools.Keys;
    internal static int PendingJobCount => jobs.PendingCount;

    internal static void Load(LLMAdminModelSettings adminSettings, NativeBackendKind backend)
    {
        if (adminSettings == null)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Admin model settings are missing.");
        if (model != null)
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"Admin model is already loaded ({settings}); unload it before loading {adminSettings}.");

        loadFailure = null;
        try
        {
            string modelPath = Path.Combine(Application.streamingAssetsPath, adminSettings.ModelRelativePath);
            if (!File.Exists(modelPath))
                throw new LLMEngineException(LLMFailure.ModelNotLoaded, $"Admin model file not found at {modelPath}.");

            int gpuLayerCount = PlanGpuLayers(adminSettings.Placement, backend);
            parameters = BuildModelParams(modelPath, adminSettings, gpuLayerCount);
            model = LLamaWeights.LoadFromFile(parameters);
            settings = adminSettings;
            executor = null;
            Debug.Log($"LLMEngine admin: model loaded | {adminSettings} | GPU layers: {gpuLayerCount} | CPU threads: {parameters.Threads?.ToString() ?? "auto"} | tools: {string.Join(", ", ToolNames)}");
        }
        catch (Exception e)
        {
            loadFailure = e;
            throw;
        }
    }

    internal static void Unload()
    {
        executor = null;
        model?.Dispose();
        model = null;
        parameters = null;
        settings = null;
    }

    private static int PlanGpuLayers(LLMModelPlacement placement, NativeBackendKind backend)
    {
        if (placement == LLMModelPlacement.Cpu) return 0;
        if (backend == NativeBackendKind.Cuda) return LLMConstData._LLM_NUM_GPU_LAYERS;
        Debug.LogWarning("LLMEngine admin: the admin model is configured for the GPU but the native backend is CPU, so it runs from system RAM on the CPU.");
        return 0;
    }

    private static ModelParams BuildModelParams(string modelPath, LLMAdminModelSettings adminSettings, int gpuLayerCount)
    {
        var modelParams = new ModelParams(modelPath)
        {
            ContextSize = (uint)adminSettings.ContextSizeTokens,
            GpuLayerCount = gpuLayerCount
        };
        if (adminSettings.Placement == LLMModelPlacement.Cpu)
        {
            modelParams.Threads = adminSettings.CpuThreads;
            modelParams.BatchThreads = adminSettings.CpuThreads;
            modelParams.NoKqvOffload = true;
            modelParams.OpOffload = false;
        }
        return modelParams;
    }

    internal static async Task<AdminToolResult> Call(AdminToolCall call)
    {
        if (call == null)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Admin tool call is null.");
        if (!tools.TryGetValue(call.ToolName, out AdminTool tool))
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"The admin has no tool named '{call.ToolName}'. Known tools: {string.Join(", ", ToolNames)}.", call.NpcId);
        RequireLoaded(call.NpcId);
        return await jobs.Enqueue(() => RunTool(tool, call));
    }

    private static async Task<AdminToolResult> RunTool(AdminTool tool, AdminToolCall call)
    {
        AdminToolResult result = await tool.Run(call);
        if (result == null || result.ToolName != call.ToolName || result.NpcId != call.NpcId)
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"Admin tool '{call.ToolName}' answered with a result for '{result?.ToolName}' / NPC {result?.NpcId}.", call.NpcId);
        if (LLMConstData._llmDebug)
            Debug.Log($"LLMEngine admin result: {result.ToJson()}");
        return result;
    }

    internal static async Task<AdminCompletion> Complete(ChatHistory request, float temperature, AdminJsonGrammar outputGrammar, Guid npcId)
    {
        if (outputGrammar == null)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Admin completions must be given an output grammar; every admin command answers in JSON.", npcId);
        RequireLoaded(npcId);
        executor ??= new StatelessExecutor(model, parameters);
        string prompt = AdminPromptWriter.Write(model, request, settings.PromptFormat) + settings.AssistantPrefill;
        int maxTokens = outputGrammar.TokenBudget;
        var inferenceParams = new InferenceParams
        {
            MaxTokens = maxTokens,
            AntiPrompts = new List<string> { "<|eot_id|>", "<|im_end|>", AdminPromptWriter.SparkEnd },
            SamplingPipeline = new DefaultSamplingPipeline
            {
                Temperature = temperature,
                RepeatPenalty = LLMConstData._LLM_SUMMARY_REPEAT_PENALTY,
                Grammar = new Grammar(outputGrammar.Gbnf, AdminJsonGrammar.RootRule)
            }
        };

        var raw = new StringBuilder();
        int generatedTokenCount = 0;
        await foreach (string token in executor.InferAsync(prompt, inferenceParams))
        {
            raw.Append(token);
            generatedTokenCount++;
        }

        string json = WithoutThinking(raw.ToString(), npcId).Trim();
        if (generatedTokenCount >= maxTokens)
            throw new LLMEngineException(LLMFailure.InferenceFailed, $"Admin model ({settings}) used its whole budget of {maxTokens} tokens without closing its JSON answer. Output began: {json.Substring(0, Math.Min(json.Length, 300))}", npcId);
        return new AdminCompletion(json, generatedTokenCount);
    }

    private static string WithoutThinking(string text, Guid npcId)
    {
        int start = text.IndexOf(thinkingStart, StringComparison.Ordinal);
        if (start < 0) return text;
        int end = text.IndexOf(thinkingEnd, start, StringComparison.Ordinal);
        if (end < 0)
            throw new LLMEngineException(LLMFailure.InferenceFailed, $"Admin model ({settings}) opened a thinking block and never closed it within the token limit. Set its assistant prefill to skip thinking (LLMConstData._LLM_QWEN_SKIP_THINKING_PREFILL for Qwen). Output began: {text.Substring(0, Math.Min(text.Length, 300))}", npcId);
        return text.Remove(start, end + thinkingEnd.Length - start);
    }

    private static void RequireLoaded(Guid npcId)
    {
        if (model != null) return;
        string reason = loadFailure == null
            ? "The admin model has not been loaded; UnityLLM loads it in Awake."
            : "The admin model failed to load: " + loadFailure.Message;
        throw new LLMEngineException(LLMFailure.ModelNotLoaded, reason, npcId, loadFailure);
    }
}
