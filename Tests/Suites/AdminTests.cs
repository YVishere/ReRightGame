using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LLama.Common;
using ReRightTests.Harness;

namespace ReRightTests.Suites
{
    internal static class AdminTests
    {
        internal static IEnumerable<UnitTest> All()
        {
            yield return new UnitTest("admin_call_envelope_round_trips_as_json", () =>
            {
                Guid npcId = Guid.NewGuid();
                var messages = new List<ChatHistory.Message>
                {
                    new ChatHistory.Message(AuthorRole.User, "I'm Aditya and I like \"fishes\"."),
                    new ChatHistory.Message(AuthorRole.Assistant, "Fishes, eh?")
                };
                AdminToolCall call = SummarizeConversationTool.Request(npcId, "Mira", "They met.", messages);
                string json = call.ToJson();
                Check.True(json.StartsWith("{\"tool\":\"summarize_conversation\",\"npc_id\":\"" + npcId.ToString("D") + "\",\"arguments\":{"), "envelope shape: " + json);

                AdminToolCall parsed = AdminToolCall.Parse(json);
                Check.Equal(call.ToolName, parsed.ToolName, "tool");
                Check.Equal(npcId, parsed.NpcId, "npc id");
                SummarizeConversationTool.Arguments arguments = SummarizeConversationTool.ParseArguments(parsed);
                Check.Equal("I'm Aditya and I like \"fishes\".", arguments.Lines[0].Text, "arguments survive the envelope");

                Check.EngineFailure(LLMFailure.InvalidRequest, () => AdminToolCall.Parse("{\"tool\":\"t\",\"npc_id\":\"not-a-guid\",\"arguments\":{}}"), "bad npc id");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => AdminToolCall.Parse("{\"tool\":\"t\",\"npc_id\":\"" + npcId + "\",\"arguments\":{},\"priority\":1}"), "unknown envelope field");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => AdminToolCall.Parse("{\"tool\":\"t\",\"npc_id\":\"" + npcId + "\",\"arguments\":[]}"), "arguments not an object");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => AdminToolCall.Parse("{\"tool\":\" \",\"npc_id\":\"" + npcId + "\",\"arguments\":{}}"), "blank tool");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => new AdminToolCall("t", npcId, "[]"), "arguments must be an object");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => new AdminToolCall("t", npcId, "{\"a\":"), "arguments must be valid JSON");
            });

            yield return new UnitTest("admin_result_envelope_round_trips_and_is_read_strictly", () =>
            {
                Guid npcId = Guid.NewGuid();
                var result = new AdminToolResult(SummarizeConversationTool.ToolName, npcId, SummarizeConversationTool.NotesJson("The player, Aditya, likes \"fishes\"."));
                string json = result.ToJson();
                Check.Equal("{\"tool\":\"summarize_conversation\",\"npc_id\":\"" + npcId.ToString("D") + "\",\"result\":{\"notes\":\"The player, Aditya, likes \\u0022fishes\\u0022.\"}}", json, "envelope JSON");

                AdminToolResult parsed = AdminToolResult.Parse(json);
                Check.Equal(npcId, parsed.NpcId, "npc id");
                Check.Equal("The player, Aditya, likes \"fishes\".", SummarizeConversationTool.ReadNotes(parsed), "notes survive the envelope");

                Check.EngineFailure(LLMFailure.InvalidRequest, () => SummarizeConversationTool.ReadNotes(new AdminToolResult("create_npc_profile", npcId, "{\"notes\":\"x\"}")), "result from another tool");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => SummarizeConversationTool.ReadNotes(new AdminToolResult(SummarizeConversationTool.ToolName, npcId, "{\"notes\":\"x\",\"mood\":\"sad\"}")), "unknown result field");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => SummarizeConversationTool.ReadNotes(new AdminToolResult(SummarizeConversationTool.ToolName, npcId, "{\"notes\":\"  \"}")), "blank notes");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => SummarizeConversationTool.ReadNotes(new AdminToolResult(SummarizeConversationTool.ToolName, npcId, "{\"notes\":3}")), "notes not text");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => new AdminToolResult(SummarizeConversationTool.ToolName, npcId, "\"notes\""), "result must be an object");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => AdminToolResult.Parse("{\"tool\":\"t\",\"npc_id\":\"" + npcId + "\"}"), "missing result");
            });

            yield return new UnitTest("admin_notes_grammar_is_exact_gbnf", () =>
            {
                string expected =
                    "root ::= \"{\" ws \"\\\"notes\\\"\" ws \":\" ws field-1 ws \"}\"\n" +
                    "field-1 ::= \"\\\"\" text-char{1," + LLMConstData._LLM_SUMMARY_MAX_CHARS + "} \"\\\"\"\n" +
                    "text-char ::= [^\"\\\\\\x7F\\x00-\\x1F] | [\\\\] [\"\\\\]\n" +
                    "ws ::= [ \\n]{0,2}\n";
                Check.Equal(expected, SummarizeConversationTool.NotesGrammar.Gbnf, "notes grammar");
                Check.True(SummarizeConversationTool.NotesGrammar.TokenBudget > 2 * LLMConstData._LLM_SUMMARY_MAX_CHARS, "token budget covers the longest answer the grammar allows, escapes included");
            });

            yield return new UnitTest("admin_grammar_builder_joins_fields_and_rejects_bad_ones", () =>
            {
                AdminJsonGrammar profile = AdminJsonGrammar.Object(AdminJsonField.Text("name", 40), AdminJsonField.Text("backstory", 300));
                Check.True(profile.Gbnf.StartsWith("root ::= \"{\" ws \"\\\"name\\\"\" ws \":\" ws field-1 ws \",\" ws \"\\\"backstory\\\"\" ws \":\" ws field-2 ws \"}\"\n"), "fields joined by commas in order: " + profile.Gbnf);
                Check.True(profile.Gbnf.Contains("field-2 ::= \"\\\"\" text-char{1,300} \"\\\"\""), "each field has its own limit");
                Check.True(profile.TokenBudget > 2 * (40 + 300), "budget covers both fields");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => AdminJsonGrammar.Object(), "no fields");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => AdminJsonGrammar.Object(AdminJsonField.Text("name", 40), AdminJsonField.Text("name", 10)), "duplicate field");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => AdminJsonField.Text("Name", 40), "uppercase field name");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => AdminJsonField.Text("speech style", 40), "space in field name");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => AdminJsonField.Text("name", 0), "zero character limit");
            });

            yield return new UnitTest("admin_model_notes_are_read_strictly_and_trimmed_at_the_cap", () =>
            {
                Guid npcId = Guid.NewGuid();
                Check.Equal("The player is Aditya.", SummarizeConversationTool.ReadModelNotes("{\"notes\": \"The player is Aditya.\"}", npcId), "grammar-shaped output");
                Check.EngineFailure(LLMFailure.SummaryFailed, () => SummarizeConversationTool.ReadModelNotes("{\"notes\": \"   \"}", npcId), "blank notes");
                Check.EngineFailure(LLMFailure.SummaryFailed, () => SummarizeConversationTool.ReadModelNotes("{\"note\": \"x\"}", npcId), "wrong field");
                Check.EngineFailure(LLMFailure.SummaryFailed, () => SummarizeConversationTool.ReadModelNotes("The player is Aditya.", npcId), "plain text");

                string shortNotes = "The player is Aditya and likes fish";
                Check.Equal(shortNotes, SummarizeConversationTool.FinishNotes(shortNotes), "notes under the cap are left alone");
                string atCap = string.Concat(System.Linq.Enumerable.Repeat("The player likes fish. ", 40)).Substring(0, LLMConstData._LLM_SUMMARY_MAX_CHARS);
                Check.Equal(LLMConstData._LLM_SUMMARY_MAX_CHARS, atCap.Length, "test notes hit the cap");
                string finished = SummarizeConversationTool.FinishNotes(atCap);
                Check.True(finished.Length < atCap.Length && finished.EndsWith("fish."), "notes cut mid-sentence by the grammar cap end at the last full sentence: " + finished.Substring(finished.Length - 30));
            });

            yield return new UnitTest("admin_job_queue_runs_one_job_at_a_time_in_order", () =>
            {
                var queue = new AdminJobQueue();
                var order = new List<string>();
                var releaseFirst = new TaskCompletionSource<bool>();
                int running = 0;
                int mostRunning = 0;

                async Task<string> Job(string name, Task waitFor)
                {
                    running++;
                    mostRunning = Math.Max(mostRunning, running);
                    order.Add(name + " start");
                    await waitFor;
                    order.Add(name + " end");
                    running--;
                    return name;
                }

                Task<string> first = queue.Enqueue(() => Job("first", releaseFirst.Task));
                Task<string> failing = queue.Enqueue<string>(() => throw new InvalidOperationException("second job failed"));
                Task<string> third = queue.Enqueue(() => Job("third", Task.Delay(10)));
                Check.Equal(3, queue.PendingCount, "three jobs pending");
                Check.True(!failing.IsCompleted && !third.IsCompleted, "later jobs wait for the first");

                releaseFirst.SetResult(true);
                Check.True(third.Wait(TimeSpan.FromSeconds(5)), "third job finished");
                Check.Equal("first", first.Result, "first result");
                Check.True(failing.IsFaulted && failing.Exception.GetBaseException().Message == "second job failed", "the failure goes to its own caller");
                Check.Equal("first start,first end,third start,third end", string.Join(",", order), "jobs ran in order, one after another");
                Check.Equal(1, mostRunning, "never two at once");
                Check.Equal(0, queue.PendingCount, "queue drained");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => queue.Enqueue<string>(null), "null job");
            });

            yield return new UnitTest("admin_completions_require_an_output_grammar", () =>
            {
                Check.EngineFailure(LLMFailure.InvalidRequest, () => LLMAdmin.Complete(new ChatHistory(), 0.2f, null, Guid.NewGuid()).GetAwaiter().GetResult(), "no grammar");
            });
        }
    }
}
