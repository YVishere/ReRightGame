using System;
using System.Text;
using LLama;
using LLama.Common;
using LLama.Transformers;

internal static class AdminPromptWriter
{
    private const string sparkBegin = "<｜start▁of▁sentence｜>";
    internal const string SparkEnd = "<｜end▁of▁sentence｜>";
    private const string sparkDefaultSystem = "you are a helpful assistant.";

    internal static string Write(LLamaWeights model, ChatHistory request, LLMAdminPromptFormat format)
    {
        switch (format)
        {
            case LLMAdminPromptFormat.ModelChatTemplate:
                return new PromptTemplateTransformer(model, withAssistant: true).HistoryToText(request);
            case LLMAdminPromptFormat.SparkX:
                return WriteSparkX(request);
            default:
                throw new LLMEngineException(LLMFailure.InvalidRequest, $"No admin prompt writer for format {format}.");
        }
    }

    internal static string WriteSparkX(ChatHistory request)
    {
        var prompt = new StringBuilder();
        int firstTurn = 0;
        prompt.Append(sparkBegin).Append("<|System|>\n").Append(sparkDefaultSystem);
        if (request.Messages.Count > 0 && request.Messages[0].AuthorRole == AuthorRole.System)
        {
            prompt.Append("\n\n").Append(request.Messages[0].Content);
            firstTurn = 1;
        }
        prompt.Append(SparkEnd);

        for (int i = firstTurn; i < request.Messages.Count; i++)
        {
            ChatHistory.Message message = request.Messages[i];
            prompt.Append(sparkBegin).Append(SparkRoleTag(message.AuthorRole));
            if (message.AuthorRole == AuthorRole.System) prompt.Append('\n');
            if (message.AuthorRole == AuthorRole.Assistant) prompt.Append("</think>");
            prompt.Append(message.Content).Append(SparkEnd);
        }
        return prompt.Append(sparkBegin).Append("<|Bot|>").ToString();
    }

    private static string SparkRoleTag(AuthorRole role)
    {
        switch (role)
        {
            case AuthorRole.System: return "<|System|>";
            case AuthorRole.User: return "<|User|>";
            case AuthorRole.Assistant: return "<|Bot|>";
            default: throw new LLMEngineException(LLMFailure.InvalidRequest, $"The Spark-X prompt format has no tag for role {role}.");
        }
    }
}
