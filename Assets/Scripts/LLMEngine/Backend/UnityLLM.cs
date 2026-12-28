using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        if (!LLMAdmin.IsLoaded) LLMAdmin.Load(LLMAdminModelSettings.FromConstData(), activeBackend);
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

    public void CreateNPCContext(Guid npcId, string npcName, string systemPrompt, NPCMemoryTrait memoryTrait)
    {
        RequireModelLoaded();
        if (npcId == Guid.Empty)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "NPC id is empty.");
        if (string.IsNullOrWhiteSpace(npcName))
            throw new LLMEngineException(LLMFailure.InvalidRequest, "NPC name is blank.", npcId);
        if (string.IsNullOrWhiteSpace(systemPrompt))
            throw new LLMEngineException(LLMFailure.InvalidRequest, "System prompt is blank.", npcId);
        if (memoryTrait == null)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Memory trait is missing.", npcId);

        NPCContext_intf npcContext = BuildNPCContext(npcId, npcName, systemPrompt, memoryTrait);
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

    private static NPCContext_intf BuildNPCContext(Guid npcId, string npcName, string systemPrompt, NPCMemoryTrait memoryTrait)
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

        var npcContext = new NPCContext(npcId, npcName, history, null, null, inferenceParams, styledSystemPrompt, memoryTrait);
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

    public async Task<NPCOpening> openConversationWithContext(NPCOpeningRequest request)
    {
        if (request == null)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Opening request is null.");
        RequireModelLoaded();
        NPCContext_intf ctx = UnityLLMContextHasher.Instance.getNPCContext(request.NpcId);
        if (ctx.ConversationInFlight)
            throw new LLMEngineException(LLMFailure.ConversationInFlight, "A reply for this NPC is still being generated.", request.NpcId);

        ctx.ConversationInFlight = true;
        try
        {
            await NPCMemoryDecay.ApplyBeforeConversation(ctx, request.At);
            if (ctx.PendingOpening != null)
            {
                LogOpening(ctx, ctx.PendingOpening, true);
                return new NPCOpening(ctx.PendingOpening.Kind, ctx.PendingOpening.Line, true);
            }

            NPCOpeningKind kind = NPCOpeningDirector.ChooseKind(ctx);
            if (kind == NPCOpeningKind.PickUpWhereLeftOff)
            {
                NPCReply lastLine = NPCOpeningDirector.LastLineShownAgain(ctx);
                LogLastLineShownAgain(ctx, lastLine);
                return new NPCOpening(kind, lastLine, true);
            }

            string stageDirection = NPCOpeningDirector.BuildStageDirection(ctx, kind, request.At);
            var uncommitted = new List<ChatHistory.Message> { new ChatHistory.Message(AuthorRole.System, stageDirection) };
            NPCReply line = await GenerateReplyAvoidingCopies(ctx, uncommitted);

            ctx.PendingOpening = new NPCPendingOpening(kind, stageDirection, line);
            LogOpening(ctx, ctx.PendingOpening, false);
            return new NPCOpening(kind, line, false);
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

    private static void LogLastLineShownAgain(NPCContext_intf ctx, NPCReply lastLine)
    {
        if (LLMConstData._llmDebug)
            Debug.Log($"Opening {ctx.NpcName} ({ctx.NpcId}): {NPCOpeningKind.PickUpWhereLeftOff} (last line shown again, no inference)\nline: {lastLine.Text}");
    }

    private static void LogOpening(NPCContext_intf ctx, NPCPendingOpening opening, bool repeated)
    {
        if (LLMConstData._llmDebug)
        {
            string how = repeated ? "repeated, no inference" : "generated";
            Debug.Log($"Opening {ctx.NpcName} ({ctx.NpcId}): {opening.Kind} ({how})\n{opening.StageDirection}\nline: {opening.Line.Text}");
        }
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
        NPCOpeningDirector.CommitPendingOpening(ctx);
        NPCHistoryManager.Append(ctx, AuthorRole.User, request.PlayerMessage);
        try
        {
            NPCReply reply = await GenerateReplyAvoidingCopies(ctx, new List<ChatHistory.Message>());
            NPCHistoryManager.Append(ctx, AuthorRole.Assistant, reply.Text);
            return reply;
        }
        catch
        {
            NPCHistoryManager.RemoveLastMessage(ctx);
            throw;
        }
    }

    private static async Task<NPCReply> GenerateReplyAvoidingCopies(NPCContext_intf ctx, List<ChatHistory.Message> uncommitted)
    {
        List<string> linesNotToCopy = NPCHistoryManager.LinesTheReplyMustNotCopy(ctx).ToList();
        string prompt = await NPCHistoryManager.BuildPrompt(ctx, uncommitted);
        NPCReply reply = await GenerateReply(ctx, prompt, NPCSampling.TemperatureOf(ctx.InferenceParams, ctx.NpcId));
        int copiedRun = NPCCopyGuard.LongestSharedRun(reply.Text, linesNotToCopy);
        if (copiedRun < LLMConstData._LLM_COPY_MAX_SHARED_WORDS) return reply;

        Debug.LogWarning($"LLMEngine: {ctx.NpcName} copied {copiedRun} words in a row from an earlier line or its notes; generating once more with a new seed, temperature {LLMConstData._NPC_LLM_COPY_RETRY_TEMPERATURE} and a direction to use new words. Copied reply: {reply.Text}");
        var uncommittedWithCorrection = new List<ChatHistory.Message>(uncommitted)
        {
            new ChatHistory.Message(AuthorRole.System, NPCOpeningDirector.SayItInNewWordsDirection)
        };
        string retryPrompt = await NPCHistoryManager.BuildPrompt(ctx, uncommittedWithCorrection);
        NPCReply retry = await GenerateReply(ctx, retryPrompt, LLMConstData._NPC_LLM_COPY_RETRY_TEMPERATURE);
        int retryCopiedRun = NPCCopyGuard.LongestSharedRun(retry.Text, linesNotToCopy);
        if (retryCopiedRun >= LLMConstData._LLM_COPY_MAX_SHARED_WORDS)
            Debug.LogWarning($"LLMEngine: {ctx.NpcName} copied {retryCopiedRun} words in a row again; keeping the second reply as the model wrote it: {retry.Text}");
        return retry;
    }

    private static async Task<NPCReply> GenerateReply(NPCContext_intf ctx, string prompt, float temperature)
    {
        sharedStateless ??= new StatelessExecutor(model, parameters);
        var rawReply = new StringBuilder();
        int generatedTokenCount = 0;
        InferenceParams thisGeneration = NPCSampling.FreshFor(ctx.InferenceParams, temperature, ctx.NpcId);
        await foreach (string text in sharedStateless.InferAsync(prompt, thisGeneration))
        {
            rawReply.Append(text);
            generatedTokenCount++;
        }

        bool replyWasCutByTokenLimit = generatedTokenCount >= ctx.InferenceParams.MaxTokens;
        string replyText = NPCHistoryManager.CleanOutput(rawReply.ToString());
        if (replyWasCutByTokenLimit) replyText = NPCHistoryManager.TrimToLastCompleteSentence(replyText);
        return new NPCReply(ctx.NpcId, replyText, replyWasCutByTokenLimit, generatedTokenCount);
    }

    private static async Task<NPCReply> talk2LLMWithKvCache(NPCContext_intf ctx, NPCRequest request)
    {
        if (ctx.PendingOpening != null)
        {
            Debug.LogWarning($"LLMEngine: the KV-cache route cannot insert {ctx.NpcName}'s opening line into its cached session, so the model will not see it: {ctx.PendingOpening.Line.Text}");
            ctx.PendingOpening = null;
        }
        var rawReply = new StringBuilder();
        int generatedTokenCount = 0;
        InferenceParams thisGeneration = NPCSampling.FreshFor(ctx.InferenceParams, NPCSampling.TemperatureOf(ctx.InferenceParams, ctx.NpcId), ctx.NpcId);
        await foreach (string text in ctx.Session.ChatAsync(new ChatHistory.Message(AuthorRole.User, request.PlayerMessage), thisGeneration))
        {
            rawReply.Append(text);
            generatedTokenCount++;
        }

        bool replyWasCutByTokenLimit = generatedTokenCount >= ctx.InferenceParams.MaxTokens;
        string replyText = NPCHistoryManager.WithoutWrappingQuotes(rawReply.ToString().Trim());
        if (replyWasCutByTokenLimit) replyText = NPCHistoryManager.TrimToLastCompleteSentence(replyText);
        return new NPCReply(ctx.NpcId, replyText, replyWasCutByTokenLimit, generatedTokenCount);
    }
}
