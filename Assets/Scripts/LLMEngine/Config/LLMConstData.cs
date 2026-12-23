public static class LLMConstData
{
    public const bool _llmDebug = true;
    public const bool _llmStartupSelfTest = false;
    public const bool _useKvCache = false;

    public const string _LLM_MODEL_RELATIVE_PATH = "Models/models--unsloth--Llama-3.2-1B-Instruct-GGUF/snapshots/b69aef112e9f895e6f98d7ae0949f72ff09aa401/Llama-3.2-1B-Instruct-Q4_K_M.gguf";

    public const string _LLM_EDITOR_PACKAGES_FOLDER = "Packages";
    public const string _LLM_CUDA_PACKAGE_PATTERN = "LLamaSharp.Backend.Cuda12.Windows.*";
    public const string _LLM_CUDA_NATIVE_SUBPATH = "LLamaSharpRuntimes/win-x64/native/cuda12";
    public const string _LLM_CPU_PACKAGE_PATTERN = "LLamaSharp.Backend.Cpu.*";
    public const string _LLM_CPU_NATIVE_SUBPATH = "LLamaSharpRuntimes/win-x64/native";
    public const string _LLM_PLAYER_PLUGINS_SUBPATH = "Plugins/x86_64";
    public const string _LLM_PLAYER_CPU_VARIANTS_FOLDER = "LLamaSharpCpu";

    public const int _USER_LLM_INPUT_CHAR_LIM = 240;
    public const int _USER_LLM_OUTPUT_TOKEN_LIM = 112;
    public const int _NPC_REPLY_MAX_SENTENCES = 2;
    public const int _NPC_REPLY_MAX_WORDS = 35;

    public const float _NPC_LLM_TEMPERATURE = 0.7f;
    public const float _NPC_LLM_REPEAT_PENALTY = 1.15f;
    public const float _NPC_LLM_NUCLEAS_SAMPLING = 0.9f;

    public const int _LLM_CONTEXT_SIZE_TOKENS = 1024;
    public const int _LLM_NUM_GPU_LAYERS = -1;
    public const int _LLM_FILTER_BUFFER_NUM_CHARS = 8;
    public const int _LLM_MAX_TOKENS_GENERATED = 256;

    public const float _LLM_FOLD_TRIGGER_FRACTION = 0.85f;
    public const float _LLM_FOLD_TARGET_FRACTION = 0.6f;
    public const int _LLM_MIN_VERBATIM_MESSAGES = 2;

    public const int _LLM_SUMMARY_MAX_WORDS = 60;
    public const float _LLM_SUMMARY_TEMPERATURE = 0.2f;
    public const float _LLM_SUMMARY_REPEAT_PENALTY = 1.0f;

    public const int _LLM_REMEMBERED_FACTS_CAPACITY = 8;
    public const int _LLM_FADING_KEYWORDS_CAPACITY = 16;
    public const int _LLM_KEYWORDS_PER_FOLD = 4;
    public const int _LLM_KEYWORD_MIN_SCORE = 2;

    public const float _MEMORY_SUMMARIZE_AFTER_HALF_LIVES = 1f;
    public const float _MEMORY_FADE_AFTER_HALF_LIVES = 2f;
    public const float _MEMORY_FORGET_AFTER_HALF_LIVES = 4f;
    public const float _MEMORY_FADED_KEYWORD_FRACTION = 0.5f;
}
