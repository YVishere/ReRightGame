namespace ReRightTests.Harness
{
    internal static class AdminComparisonModels
    {
        private const string folder = "Models/AdminComparison~/";

        internal const string Lfm3_1_7bPath = folder + "models--LiquidAI--LFM3-1.7B-GGUF/LFM3-1.7B-Q4_K_M.gguf";
        internal const string Llama3_2_3bPath = folder + "models--unsloth--Llama-3.2-3B-Instruct-GGUF/Llama-3.2-3B-Instruct-Q4_K_M.gguf";
        internal const string SparkX2_6_4bPath = folder + "models--XHToken--Spark-X2.6-4B-GGUF/Spark-X2.6-4B-Q4_K_M.gguf";

        internal const string Lfm3SkipThinkingPrefill = "<think></think>";
        internal const string SparkSkipThinkingPrefill = "</think>";
    }
}
