using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ReRightTests.Suites;

namespace ReRightTests.Harness
{
    internal static class Program
    {
        private sealed class Options
        {
            internal bool RunUnit;
            internal bool RunLlm;
            internal int Runs = 3;
            internal string Filter;
            internal LLMAdminModelSettings AdminSettings = LLMAdminModelSettings.FromConstData();
            internal string AdminModelName;
            internal LLMModelPlacement? AdminPlacement;
        }

        private static readonly Dictionary<string, (string path, string prefill, LLMAdminPromptFormat format)> adminModels = new Dictionary<string, (string, string, LLMAdminPromptFormat)>
        {
            ["llama-1b"] = (LLMConstData._LLM_LLAMA_3_2_1B_PATH, LLMConstData._LLM_NO_PREFILL, LLMAdminPromptFormat.ModelChatTemplate),
            ["qwen3.5-4b"] = (LLMConstData._LLM_QWEN_3_5_4B_PATH, LLMConstData._LLM_QWEN_SKIP_THINKING_PREFILL, LLMAdminPromptFormat.ModelChatTemplate),
            ["lfm3-1.7b"] = (AdminComparisonModels.Lfm3_1_7bPath, AdminComparisonModels.Lfm3SkipThinkingPrefill, LLMAdminPromptFormat.ModelChatTemplate),
            ["llama-3b"] = (AdminComparisonModels.Llama3_2_3bPath, LLMConstData._LLM_NO_PREFILL, LLMAdminPromptFormat.ModelChatTemplate),
            ["spark-x2.6-4b"] = (AdminComparisonModels.SparkX2_6_4bPath, AdminComparisonModels.SparkSkipThinkingPrefill, LLMAdminPromptFormat.SparkX)
        };

        private static async Task<int> Main(string[] args)
        {
            Options options = Parse(args);
            GameWorld.PointUnityAtRepository();
            bool allPassed = true;
            var report = new StringBuilder();
            report.AppendLine($"# ReRight test run {DateTime.Now:yyyy-MM-dd HH:mm:ss}").AppendLine();

            if (options.RunUnit) allPassed &= RunUnitSuite(options, report);
            if (options.RunLlm) allPassed &= await RunLlmSuite(options, report);

            Directory.CreateDirectory(RepositoryPaths.ResultsFolder);
            string reportPath = Path.Combine(RepositoryPaths.ResultsFolder, $"run-{DateTime.Now:yyyyMMdd-HHmmss}.md");
            File.WriteAllText(reportPath, report.ToString());
            Console.WriteLine();
            Console.WriteLine($"Report: {reportPath}");
            Console.WriteLine(allPassed ? "RESULT: PASS" : "RESULT: FAIL");
            return allPassed ? 0 : 1;
        }

        private static Options Parse(string[] args)
        {
            var options = new Options();
            string suite = "unit";
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "unit":
                    case "llm":
                    case "all":
                        suite = args[i];
                        break;
                    case "--runs":
                        options.Runs = int.Parse(RequireValue(args, ref i));
                        if (options.Runs < 1) throw new ArgumentException("--runs must be at least 1.");
                        break;
                    case "--filter":
                        options.Filter = RequireValue(args, ref i);
                        break;
                    case "--verbose":
                        EngineLog.EchoToConsole = true;
                        break;
                    case "--admin":
                        options.AdminModelName = RequireValue(args, ref i);
                        if (!adminModels.ContainsKey(options.AdminModelName))
                            throw new ArgumentException($"Unknown admin model '{options.AdminModelName}'. Known: {string.Join(", ", adminModels.Keys)}.");
                        break;
                    case "--admin-on":
                        string placement = RequireValue(args, ref i);
                        options.AdminPlacement = placement switch
                        {
                            "gpu" => LLMModelPlacement.Gpu,
                            "cpu" => LLMModelPlacement.Cpu,
                            _ => throw new ArgumentException($"--admin-on must be gpu or cpu, got '{placement}'.")
                        };
                        break;
                    default:
                        throw new ArgumentException($"Unknown argument '{args[i]}'. Usage: [unit|llm|all] [--runs N] [--filter text] [--verbose] [--admin {string.Join("|", adminModels.Keys)}] [--admin-on gpu|cpu]");
                }
            }
            if (options.AdminModelName != null || options.AdminPlacement != null)
            {
                LLMAdminModelSettings game = options.AdminSettings;
                (string path, string prefill, LLMAdminPromptFormat format) = options.AdminModelName != null ? adminModels[options.AdminModelName] : (game.ModelRelativePath, game.AssistantPrefill, game.PromptFormat);
                options.AdminSettings = new LLMAdminModelSettings(path, options.AdminPlacement ?? game.Placement, prefill, format, game.ContextSizeTokens, game.CpuThreads);
            }
            options.RunUnit = suite == "unit" || suite == "all";
            options.RunLlm = suite == "llm" || suite == "all";
            return options;
        }

        private static string RequireValue(string[] args, ref int i)
        {
            if (i + 1 >= args.Length) throw new ArgumentException($"{args[i]} needs a value.");
            return args[++i];
        }

        private static bool Selected(Options options, string name)
        {
            return options.Filter == null || name.IndexOf(options.Filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool RunUnitSuite(Options options, StringBuilder report)
        {
            Console.WriteLine("== unit suite (no model) ==");
            report.AppendLine("## Unit suite").AppendLine();
            int passed = 0, failed = 0;
            foreach (UnitTest test in UnitTests.All().Concat(SaveTests.All()).Concat(AdminTests.All()).Where(t => Selected(options, t.Name)))
            {
                string failure = null;
                try
                {
                    test.Body();
                }
                catch (CheckFailed e)
                {
                    failure = e.Message;
                }
                catch (Exception e)
                {
                    failure = $"{e.GetType().Name}: {e.Message}";
                }

                if (failure == null)
                {
                    passed++;
                    Console.WriteLine($"  PASS  {test.Name}");
                    report.AppendLine($"- PASS `{test.Name}`");
                }
                else
                {
                    failed++;
                    Console.WriteLine($"  FAIL  {test.Name}: {failure}");
                    report.AppendLine($"- **FAIL** `{test.Name}`: {failure}");
                }
            }
            Console.WriteLine($"  {passed} passed, {failed} failed");
            report.AppendLine().AppendLine($"{passed} passed, {failed} failed").AppendLine();
            return failed == 0;
        }

        private static async Task<bool> RunLlmSuite(Options options, StringBuilder report)
        {
            Console.WriteLine($"== llm suite (real model, {options.Runs} runs per scenario) ==");
            report.AppendLine($"## LLM suite ({options.Runs} runs per scenario)").AppendLine();

            var loadTimer = Stopwatch.StartNew();
            GameWorld.StartRealEngine(options.AdminSettings);
            GameWorld.StartClock();
            Console.WriteLine($"  models loaded in {loadTimer.Elapsed.TotalSeconds:F1}s | conversation: {System.IO.Path.GetFileName(LLMConstData._LLM_MODEL_RELATIVE_PATH)} | admin: {options.AdminSettings}");
            report.AppendLine($"Conversation model: {System.IO.Path.GetFileName(LLMConstData._LLM_MODEL_RELATIVE_PATH)}. Admin model: {options.AdminSettings}.").AppendLine();

            bool gatingPassed = true;
            foreach (LlmScenario scenario in LlmScenarios.All().Where(s => Selected(options, s.Name)))
            {
                var details = new StringBuilder();
                int cleanRuns = 0;
                string hardFailure = null;
                var timer = Stopwatch.StartNew();

                for (int runIndex = 1; runIndex <= options.Runs; runIndex++)
                {
                    var run = new ScenarioRun();
                    string runFailure = null;
                    try
                    {
                        await scenario.Body(run);
                    }
                    catch (CheckFailed e)
                    {
                        runFailure = "engine check failed: " + e.Message;
                    }
                    catch (Exception e)
                    {
                        runFailure = $"{e.GetType().Name}: {e.Message}";
                    }
                    finally
                    {
                        run.DespawnAll();
                    }

                    hardFailure ??= runFailure;
                    bool clean = runFailure == null && run.Expect.Misses.Count == 0;
                    if (clean) cleanRuns++;

                    details.AppendLine($"#### Run {runIndex}: {(clean ? "clean" : "issues")}");
                    if (runFailure != null) details.AppendLine($"- **{runFailure}**");
                    foreach (string miss in run.Expect.Misses) details.AppendLine($"- {miss}");
                    details.AppendLine("```");
                    foreach (NpcUnderTest npc in run.Npcs)
                        foreach (string line in npc.Transcript) details.AppendLine(line);
                    details.AppendLine("```");
                }

                double passRate = (double)cleanRuns / options.Runs;
                bool passed = hardFailure == null && passRate >= scenario.RequiredPassRate;
                string verdict = hardFailure != null ? "FAIL (engine)" : passed ? "PASS" : "FAIL (output)";
                if (scenario.KnownIssue != null) verdict += $" [known issue {scenario.KnownIssue}, not gating]";
                else if (!passed) gatingPassed = false;

                Console.WriteLine($"  {verdict,-12} {scenario.Name}: {cleanRuns}/{options.Runs} clean runs (needs {scenario.RequiredPassRate:P0}) in {timer.Elapsed.TotalSeconds:F1}s");
                if (hardFailure != null) Console.WriteLine($"               {hardFailure}");

                report.AppendLine($"### {scenario.Name}: {verdict}");
                report.AppendLine($"{scenario.Purpose}").AppendLine();
                report.AppendLine($"{cleanRuns}/{options.Runs} clean runs, needs {scenario.RequiredPassRate:P0}.").AppendLine();
                report.Append(details).AppendLine();
            }
            return gatingPassed;
        }
    }
}
