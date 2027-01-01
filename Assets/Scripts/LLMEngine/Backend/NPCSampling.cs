using System;
using System.Collections.Generic;
using LLama.Common;
using LLama.Sampling;

internal static class NPCSampling
{
    private static readonly Random seedSource = new Random();
    private static readonly object seedLock = new object();

    internal static float TemperatureOf(InferenceParams template, Guid npcId)
    {
        return SamplingOf(template, npcId).Temperature;
    }

    internal static InferenceParams FreshFor(InferenceParams template, float temperature, Guid npcId)
    {
        DefaultSamplingPipeline sampling = SamplingOf(template, npcId);
        return new InferenceParams
        {
            MaxTokens = template.MaxTokens,
            TokensKeep = template.TokensKeep,
            AntiPrompts = new List<string>(template.AntiPrompts),
            SamplingPipeline = new DefaultSamplingPipeline
            {
                Temperature = temperature,
                RepeatPenalty = sampling.RepeatPenalty,
                TopP = sampling.TopP,
                Seed = NextSeed()
            }
        };
    }

    private static DefaultSamplingPipeline SamplingOf(InferenceParams template, Guid npcId)
    {
        if (template.SamplingPipeline is DefaultSamplingPipeline sampling) return sampling;
        throw new LLMEngineException(LLMFailure.InvalidRequest,
            $"NPC inference settings must use a DefaultSamplingPipeline so each reply can get a fresh seed; got {template.SamplingPipeline?.GetType().Name ?? "no sampling pipeline"}.", npcId);
    }

    private static uint NextSeed()
    {
        lock (seedLock) return (uint)seedSource.Next();
    }
}
