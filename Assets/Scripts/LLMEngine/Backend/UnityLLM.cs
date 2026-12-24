using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;
using LLama.Transformers;
using UnityEngine;

public class UnityLLM : MonoBehaviour, LLMEngine_intf
{
    private static UnityLLM instance;
    public static LLMEngine_intf Instance => instance is not null
        ? instance
        : throw new LLMEngineException(LLMFailure.EngineNotInScene, "No UnityLLM component has woken up in the scene.");

    internal static ModelParams parameters;
    internal static LLamaWeights model;
    internal static NativeBackendKind activeBackend;
    private static Exception modelLoadFailure;
    private static StatelessExecutor sharedStateless;

    private async void Awake()
    {
        instance = this;
        try
        {
            LoadModel();
        }
        catch (Exception e)
        {
            modelLoadFailure = e;
            Debug.LogException(e);
            return;
        }

        if (LLMConstData._llmStartupSelfTest)
        {
#pragma warning disable CS0162
            await RunStartupSelfTest();
#pragma warning restore CS0162
        }
    }

    private static void LoadModel()
    {
        modelLoadFailure = null;
        if (model != null) return;

        activeBackend = LLamaNativeBackendLoader.PreloadBackendDlls();
        string modelPath = ResolveModelPath();
        int gpuLayerCount = activeBackend == NativeBackendKind.Cuda ? LLMConstData._LLM_NUM_GPU_LAYERS : 0;

        try
        {
            parameters = BuildModelParams(modelPath, gpuLayerCount);
            model = LLamaWeights.LoadFromFile(parameters);
        }
        catch (Exception gpuFailure) when (gpuLayerCount != 0)
        {
            Debug.LogError($"LLMEngine: loading weights with {gpuLayerCount} GPU layers failed, falling back to CPU layers. Reason: {gpuFailure.Message}");
            parameters = BuildModelParams(modelPath, 0);
            model = LLamaWeights.LoadFromFile(parameters);
        }

        LogActiveDevice();
    }

    private static ModelParams BuildModelParams(string modelPath, int gpuLayerCount)
    {
        return new ModelParams(modelPath)
        {
            ContextSize = LLMConstData._LLM_CONTEXT_SIZE_TOKENS,
            GpuLayerCount = gpuLayerCount
        };
    }

    private static string ResolveModelPath()
    {
        string modelPath = Path.Combine(Application.streamingAssetsPath, LLMConstData._LLM_MODEL_RELATIVE_PATH);
        if (!File.Exists(modelPath))
            throw new LLMEngineException(LLMFailure.ModelNotLoaded, $"Model file not found at {modelPath}.");
        return modelPath;
    }

    private static void LogActiveDevice()
    {
        bool offloadingToGpu = parameters.GpuLayerCount != 0 && NativeApi.llama_supports_gpu_offload();
        if (activeBackend == NativeBackendKind.Cuda && !offloadingToGpu)
            Debug.LogWarning("LLMEngine: CUDA DLLs are loaded but no layers are on the GPU; llama.cpp is computing on the CPU.");
        Debug.Log($"LLMEngine: model loaded | backend: {activeBackend} | GPU layers: {parameters.GpuLayerCount} | GPU offload active: {offloadingToGpu}");
    }

    private static void RequireModelLoaded()
    {
        if (model != null) return;
        string reason = modelLoadFailure == null
            ? "UnityLLM.Awake has not loaded the model yet."
            : "Model failed to load at startup: " + modelLoadFailure.Message;
        throw new LLMEngineException(LLMFailure.ModelNotLoaded, reason, modelLoadFailure);
    }

    private static async Task RunStartupSelfTest()
    {
        using var testContext = model.CreateContext(parameters);
        var testExec = new InteractiveExecutor(testContext);
        var testHistory = new ChatHistory();
        var testParams = new InferenceParams
        {
            MaxTokens = LLMConstData._LLM_MAX_TOKENS_GENERATED,
            AntiPrompts = new List<string> { "<|eot_id|>", "User:", "Player:" },
            SamplingPipeline = new DefaultSamplingPipeline
            {
                Temperature = LLMConstData._NPC_LLM_TEMPERATURE,
                RepeatPenalty = LLMConstData._NPC_LLM_REPEAT_PENALTY,
                TopP = LLMConstData._NPC_LLM_NUCLEAS_SAMPLING
            }
        };

        testHistory.AddMessage(AuthorRole.System, "Transcript of a dialog, where the User interacts with an Assistant named Bob. Bob is helpful, kind, honest, good at writing, and never fails to answer the User's requests immediately and with precision.");
        testHistory.AddMessage(AuthorRole.User, "Hello, Bob.");
        testHistory.AddMessage(AuthorRole.Assistant, "Hello. How may I help you today?");

        ChatSession session = new(testExec, testHistory);
        var resp = new StringBuilder();
        await foreach (string text in session.ChatAsync(new ChatHistory.Message(AuthorRole.User, "Can you write a poem about Unity?"), testParams))
        {
            resp.Append(text);
        }
        Debug.Log("LLMEngine startup self-test reply: " + resp);
    }

    public void CreateNPCContext(Guid npcId, string systemPrompt, NPCMemoryTrait memoryTrait)
    {
        RequireModelLoaded();
        if (npcId == Guid.Empty)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "NPC id is empty.");
        if (string.IsNullOrWhiteSpace(systemPrompt))
            throw new LLMEngineException(LLMFailure.InvalidRequest, "System prompt is blank.", npcId);
        if (memoryTrait == null)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Memory trait is missing.", npcId);

        NPCContext_intf npcContext = BuildNPCContext(npcId, systemPrompt, memoryTrait);
        try
        {
            UnityLLMContextHasher.Instance.HashNPC(npcId, npcContext);
        }
        catch
        {
            npcContext.Close();
            throw;
        }
    }

    public bool containsNPC(Guid npcId)
    {
        return UnityLLMContextHasher.Instance.containsNPC(npcId);
    }

    public void ApplyMemoryDecay(GameTimestamp now)
    {
        UnityLLMContextHasher.Instance.ApplyMemoryDecay(now);
    }

    public bool CanResumeConversation(Guid npcId, GameTimestamp now)
    {
        return NPCMemoryDecay.CanResume(UnityLLMContextHasher.Instance.getNPCContext(npcId), now);
    }

    public void CloseNPCContext(Guid npcId)
    {
        UnityLLMContextHasher hasher = UnityLLMContextHasher.Instance;
        if (hasher.contextsReleasedOnQuit) return;
        hasher.removeNPC(npcId).Close();
    }

    private static NPCContext_intf BuildNPCContext(Guid npcId, string systemPrompt, NPCMemoryTrait memoryTrait)
    {
        string styledSystemPrompt = NPCHistoryManager.WithReplyStyle(systemPrompt);
        var antiPrompts = new List<string> { "<|eot_id|>", "User:", "Player:" };
        int tokensKeep = model.NativeHandle.Tokenize(styledSystemPrompt, true, false, Encoding.UTF8).Length;
        var history = new ChatHistory();
        history.AddMessage(AuthorRole.System, styledSystemPrompt);

        var inferenceParams = new InferenceParams
        {
            MaxTokens = LLMConstData._USER_LLM_OUTPUT_TOKEN_LIM,
            TokensKeep = tokensKeep,
            AntiPrompts = antiPrompts,
            SamplingPipeline = new DefaultSamplingPipeline
            {
                Temperature = LLMConstData._NPC_LLM_TEMPERATURE,
                RepeatPenalty = LLMConstData._NPC_LLM_REPEAT_PENALTY,
                TopP = LLMConstData._NPC_LLM_NUCLEAS_SAMPLING
            }
        };

        var npcContext = new NPCContext(npcId, history, null, null, inferenceParams, styledSystemPrompt, memoryTrait);
#pragma warning disable CS0162
        if (LLMConstData._useKvCache) AttachKvSession(npcContext);
#pragma warning restore CS0162
        return npcContext;
    }

    internal static void RebuildKvSession(NPCContext_intf ctx)
    {
        ctx.Executor.Context.Dispose();
        AttachKvSession(ctx);
    }

    private static void AttachKvSession(NPCContext_intf ctx)
    {
        var outputStreamHeaders = new List<string> { "User:", "Player:", "Assistant:", "Server:", "<|eot_id|>", "<|start_header_id|>" };
        var executor = new InteractiveExecutor(model.CreateContext(parameters));
        var session = new ChatSession(executor, ctx.History);
        session.WithHistoryTransform(new PromptTemplateTransformer(model, withAssistant: true));
        session.WithOutputTransform(new LLamaTransforms.KeywordTextOutputStreamTransform(
            outputStreamHeaders, redundancyLength: LLMConstData._LLM_FILTER_BUFFER_NUM_CHARS
        ));
        ctx.Executor = executor;
        ctx.Session = session;
    }

    public async Task<NPCReply> talk2LLMWithContext(NPCRequest request)
    {
        if (request == null)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Request is null.");
        RequireModelLoaded();
        NPCContext_intf ctx = UnityLLMContextHasher.Instance.getNPCContext(request.NpcId);
        if (ctx.ConversationInFlight)
            throw new LLMEngineException(LLMFailure.ConversationInFlight, "A reply for this NPC is still being generated.", request.NpcId);

        ctx.ConversationInFlight = true;
        try
        {
            await NPCMemoryDecay.ApplyBeforeConversation(ctx, request.SentAt);
            NPCReply reply;
#pragma warning disable CS0162
            if (LLMConstData._useKvCache)
                reply = await talk2LLMWithKvCache(ctx, request);
            else
                reply = await talk2LLMStateless(ctx, request);
#pragma warning restore CS0162
            NPCMemoryDecay.MarkConversationHappened(ctx, request.SentAt);
            return reply;
        }
        catch (LLMEngineException)
        {
            throw;
        }
        catch (Exception e)
        {
            throw new LLMEngineException(LLMFailure.InferenceFailed, e.Message, request.NpcId, e);
        }
        finally
        {
            ctx.ConversationInFlight = false;
        }
    }

    private static async Task<NPCReply> talk2LLMStateless(NPCContext_intf ctx, NPCRequest request)
    {
        sharedStateless ??= new StatelessExecutor(model, parameters);
        NPCHistoryManager.Append(ctx, AuthorRole.User, request.PlayerMessage);
        try
        {
            string prompt = await NPCHistoryManager.BuildPrompt(ctx);
            var rawReply = new StringBuilder();
            int generatedTokenCount = 0;
            await foreach (string text in sharedStateless.InferAsync(prompt, ctx.InferenceParams))
            {
                rawReply.Append(text);
                generatedTokenCount++;
            }

            bool replyWasCutByTokenLimit = generatedTokenCount >= ctx.InferenceParams.MaxTokens;
            string replyText = NPCHistoryManager.CleanOutput(rawReply.ToString());
            if (replyWasCutByTokenLimit) replyText = NPCHistoryManager.TrimToLastCompleteSentence(replyText);

            var reply = new NPCReply(ctx.NpcId, replyText, replyWasCutByTokenLimit, generatedTokenCount);
            NPCHistoryManager.Append(ctx, AuthorRole.Assistant, reply.Text);
            return reply;
        }
        catch
        {
            NPCHistoryManager.RemoveLastMessage(ctx);
            throw;
        }
    }

    private static async Task<NPCReply> talk2LLMWithKvCache(NPCContext_intf ctx, NPCRequest request)
    {
        var rawReply = new StringBuilder();
        int generatedTokenCount = 0;
        await foreach (string text in ctx.Session.ChatAsync(new ChatHistory.Message(AuthorRole.User, request.PlayerMessage), ctx.InferenceParams))
        {
            rawReply.Append(text);
            generatedTokenCount++;
        }

        bool replyWasCutByTokenLimit = generatedTokenCount >= ctx.InferenceParams.MaxTokens;
        string replyText = rawReply.ToString().Trim();
        if (replyWasCutByTokenLimit) replyText = NPCHistoryManager.TrimToLastCompleteSentence(replyText);
        return new NPCReply(ctx.NpcId, replyText, replyWasCutByTokenLimit, generatedTokenCount);
    }
}
