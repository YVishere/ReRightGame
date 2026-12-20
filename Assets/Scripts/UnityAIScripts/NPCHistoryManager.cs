using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using LLama;
using LLama.Common;
using LLama.Abstractions;
using LLama.Transformers;

public static class NPCHistoryManager
{
    private static readonly List<string> outputStreamHeaders = new List<string>
    {
        "User:", "Player:", "Assistant:", "Server:", "<|eot_id|>", "<|start_header_id|>"
    };

    public static void Append(NPCContext_intf ctx, AuthorRole role, string text)
    {
        ctx.History.AddMessage(role, text);
    }

    public static string BuildPrompt(NPCContext_intf ctx)
    {
        IHistoryTransform transform = new PromptTemplateTransformer(UnityLLM.model, withAssistant: true);
        int budget = constData._LLM_CONTEXT_SIZE_TOKENS - constData._USER_LLM_OUTPUT_TOKEN_LIM;

        string prompt = transform.HistoryToText(ctx.History);
        while (ctx.History.Messages.Count > 1 && TokenCount(prompt) > budget)
        {
            ctx.History.Messages.RemoveAt(1);
            prompt = transform.HistoryToText(ctx.History);
        }

        return prompt;
    }

    private static int TokenCount(string text)
    {
        return UnityLLM.model.NativeHandle.Tokenize(text, true, true, Encoding.UTF8).Length;
    }

    public static string CleanOutput(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return raw;
        foreach (string header in outputStreamHeaders)
        {
            int idx = raw.IndexOf(header, StringComparison.Ordinal);
            if (idx >= 0) raw = raw.Substring(0, idx);
        }
        return raw.Trim();
    }

    public static async Task<string> Summarize(string conversationText, int maxWords)
    {
        var exec = new StatelessExecutor(UnityLLM.model, UnityLLM.parameters);
        string prompt = $"Compress this conversation to <= {maxWords} words. Keep facts about the player and the NPC's stance. Drop pleasantries.\n\n{conversationText}";
        string outp = "";
        await foreach (var t in exec.InferAsync(prompt, new InferenceParams { MaxTokens = 128 })) outp += t;
        return outp;
    }
}
