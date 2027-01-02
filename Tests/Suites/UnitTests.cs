using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LLama.Common;
using LLama.Sampling;
using ReRightTests.Harness;

namespace ReRightTests.Suites
{
    internal static class UnitTests
    {
        private static readonly GameTimestamp morning = GameTimestamp.FromDayHourMinuteSecond(1, 8, 0, 0);

        internal static IEnumerable<UnitTest> All()
        {
            yield return new UnitTest("timestamp_fields_and_minute_display", () =>
            {
                GameTimestamp t = GameTimestamp.FromDayHourMinuteSecond(3, 14, 5, 9);
                Check.Equal(3, t.Day, "day");
                Check.Equal(14, t.Hour, "hour");
                Check.Equal(5, t.Minute, "minute");
                Check.Equal(9, t.Second, "second");
                Check.Equal("Day 3 14:05", t.ToMinutePrecisionString(), "minute-precision display");
            });

            yield return new UnitTest("timestamp_rejects_invalid_values", () =>
            {
                Check.Throws<ArgumentOutOfRangeException>(() => new GameTimestamp(-1), "negative seconds");
                Check.Throws<ArgumentOutOfRangeException>(() => GameTimestamp.FromDayHourMinuteSecond(0, 0, 0, 0), "day 0");
                Check.Throws<ArgumentOutOfRangeException>(() => GameTimestamp.FromDayHourMinuteSecond(1, 24, 0, 0), "hour 24");
                Check.Throws<ArgumentException>(() => morning.SecondsSince(At(1)), "SecondsSince a later time");
            });

            yield return new UnitTest("clock_advance_fires_minute_event_once", () =>
            {
                GameClock clock = GameWorld.NewDetachedClock();
                var fired = new List<GameTimestamp>();
                clock.OnGameMinutePassed += fired.Add;
                GameTimestamp before = clock.Now;
                clock.AdvanceBy(GameTimestamp.SecondsPerHour);
                Check.Equal(1, fired.Count, "events fired");
                Check.Equal(before.TotalSeconds + GameTimestamp.SecondsPerHour, fired[0].TotalSeconds, "event time");
                Check.Throws<ArgumentOutOfRangeException>(() => clock.AdvanceBy(0), "advancing by zero");
            });

            yield return new UnitTest("memory_trait_and_request_validation", () =>
            {
                Check.EngineFailure(LLMFailure.InvalidRequest, () => NPCMemoryTrait.FromGameMinutes(0), "zero half-life");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => new NPCRequest(Guid.Empty, "hi", morning), "empty NPC id");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => new NPCRequest(Guid.NewGuid(), "  ", morning), "blank message");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => new NPCRequest(Guid.NewGuid(), new string('a', LLMConstData._USER_LLM_INPUT_CHAR_LIM + 1), morning), "message over the limit");
                Check.Equal(morning, new NPCRequest(Guid.NewGuid(), "hi", morning).SentAt, "SentAt kept");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => new NPCOpeningRequest(Guid.Empty, morning), "opening with empty NPC id");
            });

            yield return new UnitTest("decay_stage_boundaries", () =>
            {
                NPCContext ctx = NewContext(60);
                Check.Equal(MemoryDecayStage.Fresh, NPCMemoryDecay.StageAt(ctx, At(500)), "never talked");
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);
                Check.Equal(MemoryDecayStage.Fresh, NPCMemoryDecay.StageAt(ctx, AtSeconds(60 * 60 - 1)), "just under one half-life");
                Check.Equal(MemoryDecayStage.Summarized, NPCMemoryDecay.StageAt(ctx, At(60)), "one half-life");
                Check.Equal(MemoryDecayStage.Faded, NPCMemoryDecay.StageAt(ctx, At(120)), "two half-lives");
                Check.Equal(MemoryDecayStage.Forgotten, NPCMemoryDecay.StageAt(ctx, At(240)), "four half-lives");
            });

            yield return new UnitTest("decay_rejects_time_going_backwards", () =>
            {
                NPCContext ctx = NewContext(60);
                NPCMemoryDecay.MarkConversationHappened(ctx, At(10));
                Check.EngineFailure(LLMFailure.InvalidRequest, () => NPCMemoryDecay.StageAt(ctx, morning), "now earlier than last conversation");
            });

            yield return new UnitTest("resume_only_while_fresh_after_a_conversation", () =>
            {
                NPCContext ctx = NewContext(60);
                Check.True(!NPCMemoryDecay.CanResume(ctx, morning), "cannot resume before any conversation");
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);
                Check.True(NPCMemoryDecay.CanResume(ctx, At(30)), "resumes after half a half-life");
                Check.True(!NPCMemoryDecay.CanResume(ctx, At(60)), "greets after one half-life");
            });

            yield return new UnitTest("faded_drops_turns_and_summary_but_keeps_facts", () =>
            {
                NPCContext ctx = NewContext(60,
                    (AuthorRole.User, "My name is Aditya and the secret word is pineapple."),
                    (AuthorRole.Assistant, "Nice to meet you, Aditya."));
                ctx.ConversationSummary = "The player introduced themselves.";
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);

                NPCMemoryDecay.ApplyDecayThatNeedsNoInference(ctx, At(120));

                Check.Equal(MemoryDecayStage.Faded, ctx.DecayStage, "stage");
                Check.Equal(1, ctx.History.Messages.Count, "only the persona message remains");
                Check.Equal("", ctx.ConversationSummary, "summary");
                Check.True(ctx.RememberedFacts.Contains("the player's name is Aditya"), "keeps the player's name, facts: " + string.Join("; ", ctx.RememberedFacts));
                Check.True(ctx.RememberedFacts.Contains("the secret word is pineapple"), "keeps the secret word, facts: " + string.Join("; ", ctx.RememberedFacts));
            });

            yield return new UnitTest("faded_halves_keywords_oldest_first", () =>
            {
                NPCContext ctx = NewContext(60);
                ctx.FadingKeywords.AddRange(new[] { "oldest", "older", "newer", "newest" });
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);
                NPCMemoryDecay.ApplyDecayThatNeedsNoInference(ctx, At(120));
                Check.Equal("newer,newest", string.Join(",", ctx.FadingKeywords), "kept keywords");
            });

            yield return new UnitTest("each_stage_applies_once", () =>
            {
                NPCContext ctx = NewContext(60, (AuthorRole.User, "My name is Aditya."));
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);
                NPCMemoryDecay.ApplyDecayThatNeedsNoInference(ctx, At(120));
                ctx.RememberedFacts.Add("marker added after fading");
                NPCMemoryDecay.ApplyDecayThatNeedsNoInference(ctx, At(130));
                Check.True(ctx.RememberedFacts.Contains("marker added after fading"), "second sweep at the same stage changes nothing");
            });

            yield return new UnitTest("forgotten_resets_to_persona", () =>
            {
                NPCContext ctx = NewContext(60,
                    (AuthorRole.User, "My name is Aditya."),
                    (AuthorRole.Assistant, "Hello Aditya."));
                ctx.ConversationSummary = "They met.";
                ctx.RememberedFacts.Add("the player's name is Aditya");
                ctx.FadingKeywords.Add("Aditya");
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);

                NPCMemoryDecay.ApplyDecayThatNeedsNoInference(ctx, At(240));

                Check.Equal(MemoryDecayStage.Forgotten, ctx.DecayStage, "stage");
                Check.Equal(1, ctx.History.Messages.Count, "only the persona message remains");
                Check.Equal(AuthorRole.System, ctx.History.Messages[0].AuthorRole, "remaining message is the persona");
                Check.Equal("", ctx.ConversationSummary, "summary");
                Check.Equal(0, ctx.RememberedFacts.Count, "facts");
                Check.Equal(0, ctx.FadingKeywords.Count, "keywords");
            });

            yield return new UnitTest("no_inference_decay_leaves_summarizing_to_the_admin", () =>
            {
                NPCContext ctx = NewContext(60, (AuthorRole.User, "Hello."), (AuthorRole.Assistant, "Hi."));
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);
                NPCMemoryDecay.ApplyDecayThatNeedsNoInference(ctx, At(90));
                Check.Equal(MemoryDecayStage.Fresh, ctx.DecayStage, "no-inference decay does not summarise");
                Check.Equal(3, ctx.History.Messages.Count, "verbatim turns kept for the admin summary");
            });

            yield return new UnitTest("sweep_starts_admin_summary_and_keeps_turns_when_it_fails", () =>
            {
                if (LLMAdmin.IsLoaded) return;
                NPCContext ctx = NewContext(60, (AuthorRole.User, "My name is Aditya."), (AuthorRole.Assistant, "Hi Aditya."));
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);
                NPCMemoryDecay.ApplySweep(ctx, At(90));
                Check.True(ctx.MemoryWork != null, "sweep started background memory work");
                Check.True(ctx.MemoryWork.IsFaulted, "work faults when no admin model is loaded");
                Check.Equal(LLMFailure.ModelNotLoaded, ((LLMEngineException)ctx.MemoryWork.Exception.GetBaseException()).Failure, "failure kind");
                Task faulted = ctx.MemoryWork;
                NPCMemoryDecay.ApplySweep(ctx, At(91));
                Check.True(ReferenceEquals(faulted, ctx.MemoryWork), "a failed summary is kept for the next conversation to report, not retried every minute");
                Check.Equal(MemoryDecayStage.Fresh, ctx.DecayStage, "stage unchanged");
                Check.Equal(3, ctx.History.Messages.Count, "turns kept");
            });

            yield return new UnitTest("conversation_resets_stage_to_fresh", () =>
            {
                NPCContext ctx = NewContext(60, (AuthorRole.User, "Hello."));
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);
                NPCMemoryDecay.ApplyDecayThatNeedsNoInference(ctx, At(120));
                NPCMemoryDecay.MarkConversationHappened(ctx, At(125));
                Check.Equal(MemoryDecayStage.Fresh, ctx.DecayStage, "stage after talking again");
                Check.Equal(At(125), ctx.LastConversationAt.Value, "last conversation time");
            });

            yield return new UnitTest("fact_extraction_maps_speaker_to_subject", () =>
            {
                var facts = new List<string>();
                NPCMemoryExtractor.RememberFacts(facts, new List<ChatHistory.Message>
                {
                    new ChatHistory.Message(AuthorRole.User, "Just call me Bob."),
                    new ChatHistory.Message(AuthorRole.Assistant, "Well, my name is Mira.")
                });
                Check.True(facts.Contains("the player's name is Bob"), "player name, facts: " + string.Join("; ", facts));
                Check.True(facts.Contains("your name is Mira"), "NPC name, facts: " + string.Join("; ", facts));
            });

            yield return new UnitTest("fact_extraction_keeps_latest_value_and_capacity", () =>
            {
                var facts = new List<string>();
                NPCMemoryExtractor.RememberFacts(facts, new List<ChatHistory.Message>
                {
                    new ChatHistory.Message(AuthorRole.User, "My name is Bob."),
                    new ChatHistory.Message(AuthorRole.User, "Actually my name is Aditya.")
                });
                Check.Equal(1, facts.Count(f => f.StartsWith("the player's name is ")), "one name fact");
                Check.True(facts.Contains("the player's name is Aditya"), "latest name wins");
                Check.True(facts.Count <= LLMConstData._LLM_REMEMBERED_FACTS_CAPACITY, "within capacity");
            });

            yield return new UnitTest("wrapping_quotes_are_removed_from_replies", () =>
            {
                Check.Equal("Ah, welcome back!", NPCHistoryManager.CleanOutput("  \"Ah, welcome back!\"  "), "straight quotes around the line");
                Check.Equal("Ah, welcome back!", NPCHistoryManager.CleanOutput("\u201CAh, welcome back!\u201D"), "curly quotes around the line");
                Check.Equal("Let's just say 'good luck'.", NPCHistoryManager.CleanOutput("\"Let's just say 'good luck'.\""), "single quotes and apostrophes inside are kept");
                Check.Equal("I was about to say", NPCHistoryManager.CleanOutput("\"I was about to say"), "an opening quote left by a cut-off reply");
                Check.Equal("Stay a while.", NPCHistoryManager.CleanOutput("Stay a while.\""), "a stray closing quote");
                Check.Equal("\"Hi,\" she said. \"Come in.\"", NPCHistoryManager.CleanOutput("\"Hi,\" she said. \"Come in.\""), "quotes inside the line mean they are not just wrapping, so nothing is removed");
                Check.Equal("They call it \"the Griffin\".", NPCHistoryManager.CleanOutput("They call it \"the Griffin\"."), "quoted words in the middle are kept");
                Check.Equal("", NPCHistoryManager.CleanOutput("\""), "a lone quote leaves nothing, so NPCReply reports an empty reply");
            });

            yield return new UnitTest("reply_style_rule_is_appended", () =>
            {
                string styled = NPCHistoryManager.WithReplyStyle("You are a baker.");
                Check.True(styled.StartsWith("You are a baker."), "persona first");
                Check.True(styled.Contains("Stay in character."), "stay-in-character rule");
            });

            yield return new UnitTest("scene_profiles_are_valid", () =>
            {
                foreach (string asset in new[] { "NPCProfile_Mira", "NPCProfile_Tobin" })
                {
                    NPCProfile profile = ProfileAssets.Load(asset);
                    profile.Validate();
                    Check.True(profile.BuildSystemPrompt().StartsWith($"Your name is {profile.DisplayName}. "), asset + " prompt starts with its name");
                }
            });

            yield return new UnitTest("incomplete_profile_throws_naming_the_asset", () =>
            {
                NPCProfile broken = ProfileAssets.Make("NPCProfile_Broken", "Nobody", "", 30);
                InvalidOperationException thrown = Check.Throws<InvalidOperationException>(() => broken.BuildSystemPrompt(), "blank persona");
                Check.True(thrown.Message.Contains("NPCProfile_Broken"), "message names the asset: " + thrown.Message);
            });

            yield return new UnitTest("copy_guard_measures_longest_shared_word_run", () =>
            {
                string[] earlier = { "The tavern's just a short walk that way, Aditya. You'd like to join me for a pint?" };
                Check.Equal(14, NPCCopyGuard.LongestSharedRun("The tavern's just a short walk that way, Aditya. You'd like to join me", earlier), "copied fragment");
                Check.True(NPCCopyGuard.Copies("the TAVERNS just a short walk that way!", earlier), "case, punctuation and apostrophes are ignored");
                Check.True(!NPCCopyGuard.Copies("The tavern is down the lane, past the well.", earlier), "own words are not a copy");
                Check.Equal(0, NPCCopyGuard.LongestSharedRun("anything", new string[0]), "no sources");
            });

            yield return new UnitTest("opening_kind_follows_memory_stage", () =>
            {
                NPCContext ctx = NewContext(60, (AuthorRole.User, "Hello."), (AuthorRole.Assistant, "Hi there."));
                Check.Equal(NPCOpeningKind.FirstMeeting, NPCOpeningDirector.ChooseKind(ctx), "never talked");
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);
                Check.Equal(NPCOpeningKind.PickUpWhereLeftOff, NPCOpeningDirector.ChooseKind(ctx), "fresh");
                ctx.DecayStage = MemoryDecayStage.Summarized;
                Check.Equal(NPCOpeningKind.ReturnAfterSummary, NPCOpeningDirector.ChooseKind(ctx), "summarized");
                ctx.DecayStage = MemoryDecayStage.Faded;
                Check.Equal(NPCOpeningKind.ReturnAfterFading, NPCOpeningDirector.ChooseKind(ctx), "faded");
                ctx.DecayStage = MemoryDecayStage.Forgotten;
                Check.Equal(NPCOpeningKind.StrangerAgain, NPCOpeningDirector.ChooseKind(ctx), "forgotten");

                NPCContext noOwnLine = NewContext(60, (AuthorRole.User, "Hello."));
                NPCMemoryDecay.MarkConversationHappened(noOwnLine, morning);
                Check.EngineFailure(LLMFailure.InvalidMemoryState, () => NPCOpeningDirector.ChooseKind(noOwnLine), "fresh memory without an NPC line");
            });

            yield return new UnitTest("pick_up_shows_the_last_line_again_without_a_stage_direction", () =>
            {
                NPCContext ctx = NewContext(60, (AuthorRole.User, "Where is the tavern?"), (AuthorRole.Assistant, "Down the lane past the old well."), (AuthorRole.User, "Thanks."));
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);
                NPCReply shownAgain = NPCOpeningDirector.LastLineShownAgain(ctx);
                Check.Equal("Down the lane past the old well.", shownAgain.Text, "the NPC's own last line, word for word");
                Check.Equal(0, shownAgain.GeneratedTokenCount, "no inference");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => NPCOpeningDirector.BuildStageDirection(ctx, NPCOpeningKind.PickUpWhereLeftOff, At(12)), "a pick-up has no stage direction");
                Check.EngineFailure(LLMFailure.InvalidMemoryState, () => NPCOpeningDirector.LastLineShownAgain(NewContext(60, (AuthorRole.User, "Hello."))), "no line of its own to show");
            });

            yield return new UnitTest("return_direction_says_how_long_ago", () =>
            {
                NPCContext ctx = NewContext(60, (AuthorRole.User, "Hello."), (AuthorRole.Assistant, "Hi there."));
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);
                string direction = NPCOpeningDirector.BuildStageDirection(ctx, NPCOpeningKind.ReturnAfterSummary, At(120));
                Check.True(direction.Contains("about 2 hours ago"), "says how long ago: " + direction);
                Check.Equal("less than a minute", NPCOpeningDirector.DescribeElapsed(30), "seconds");
                Check.Equal("a minute", NPCOpeningDirector.DescribeElapsed(60), "one minute");
                Check.Equal("about an hour", NPCOpeningDirector.DescribeElapsed(GameTimestamp.SecondsPerHour + 600), "an hour");
                Check.Equal("about 5 hours", NPCOpeningDirector.DescribeElapsed(5 * GameTimestamp.SecondsPerHour), "hours");
                Check.Equal("about 2 days", NPCOpeningDirector.DescribeElapsed(2 * GameTimestamp.SecondsPerDay), "days");
            });

            yield return new UnitTest("each_generation_gets_a_fresh_seed_and_keeps_npc_settings", () =>
            {
                var template = new InferenceParams
                {
                    MaxTokens = 77,
                    TokensKeep = 5,
                    AntiPrompts = new List<string> { "<|eot_id|>" },
                    SamplingPipeline = new DefaultSamplingPipeline { Temperature = 0.7f, RepeatPenalty = 1.15f, TopP = 0.9f }
                };
                Guid npcId = Guid.NewGuid();
                var seeds = new HashSet<uint>();
                for (int i = 0; i < 5; i++)
                {
                    InferenceParams fresh = NPCSampling.FreshFor(template, 0.95f, npcId);
                    var sampling = (DefaultSamplingPipeline)fresh.SamplingPipeline;
                    seeds.Add(sampling.Seed);
                    Check.Equal(0.95f, sampling.Temperature, "temperature for this generation");
                    Check.Equal(1.15f, sampling.RepeatPenalty, "repeat penalty kept");
                    Check.Equal(0.9f, sampling.TopP, "top-p kept");
                    Check.Equal(77, fresh.MaxTokens, "max tokens kept");
                    Check.Equal(5, fresh.TokensKeep, "tokens keep kept");
                    Check.Equal("<|eot_id|>", string.Join(",", fresh.AntiPrompts), "anti-prompts kept");
                }
                Check.True(seeds.Count > 1, "seeds differ between generations, so a retry is not the same reply again");
                Check.Equal(0.7f, NPCSampling.TemperatureOf(template, npcId), "base temperature read from the NPC's settings");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => NPCSampling.FreshFor(new InferenceParams { SamplingPipeline = new GreedySamplingPipeline() }, 0.7f, npcId), "greedy settings cannot take a fresh seed");
            });

            yield return new UnitTest("pending_opening_commits_on_reply_and_clears_on_stage_change", () =>
            {
                NPCContext ctx = NewContext(60, (AuthorRole.User, "Hello."), (AuthorRole.Assistant, "Hi there."));
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);
                ctx.PendingOpening = new NPCPendingOpening(NPCOpeningKind.ReturnAfterSummary, "Stage direction: they came back.", new NPCReply(ctx.NpcId, "Back already?", false, 4));
                NPCOpeningDirector.CommitPendingOpening(ctx);
                Check.True(ctx.PendingOpening == null, "pending cleared after commit");
                Check.Equal(5, ctx.History.Messages.Count, "stage direction and line added");
                Check.Equal(AuthorRole.System, ctx.History.Messages[3].AuthorRole, "stage direction is a system message");
                Check.Equal("Back already?", ctx.History.Messages[4].Content, "the line is the NPC's");
                Check.True(ctx.LastConversationAt.Value == morning, "an opening line does not reset the memory timer");

                ctx.PendingOpening = new NPCPendingOpening(NPCOpeningKind.ReturnAfterSummary, "Stage direction: again.", new NPCReply(ctx.NpcId, "Hello again.", false, 3));
                NPCMemoryDecay.ApplyDecayThatNeedsNoInference(ctx, At(120));
                Check.True(ctx.PendingOpening == null, "a stage change discards the stale opening");
            });

            yield return new UnitTest("stage_directions_are_not_mined_for_facts", () =>
            {
                var facts = new List<string>();
                var keywords = new List<string>();
                var messages = new List<ChatHistory.Message>
                {
                    new ChatHistory.Message(AuthorRole.System, "Stage direction: your last words were \"My name is Mira\". Pick the Conversation back up.")
                };
                NPCMemoryExtractor.RememberFacts(facts, messages);
                NPCMemoryExtractor.RememberKeywords(keywords, messages);
                Check.Equal(0, facts.Count, "no facts from a stage direction");
                Check.Equal(0, keywords.Count, "no keywords from a stage direction");
            });

            yield return new UnitTest("summarize_tool_call_round_trips_its_arguments", () =>
            {
                Guid npcId = Guid.NewGuid();
                var messages = new List<ChatHistory.Message>
                {
                    new ChatHistory.Message(AuthorRole.System, "Stage direction: skipped."),
                    new ChatHistory.Message(AuthorRole.User, "I like \"fishes\"."),
                    new ChatHistory.Message(AuthorRole.Assistant, "Fishes, eh?")
                };
                AdminToolCall call = SummarizeConversationTool.Request(npcId, "Mira", "They met.", messages);
                Check.Equal(SummarizeConversationTool.ToolName, call.ToolName, "tool name");
                SummarizeConversationTool.Arguments arguments = SummarizeConversationTool.ParseArguments(call);
                Check.Equal("Mira", arguments.NpcName, "npc name");
                Check.Equal("They met.", arguments.EarlierSummary, "earlier summary");
                Check.Equal(2, arguments.Lines.Count, "stage directions are left out");
                Check.Equal("player", arguments.Lines[0].Speaker, "player speaker");
                Check.Equal("I like \"fishes\".", arguments.Lines[0].Text, "quotes survive JSON");
                Check.Equal("npc", arguments.Lines[1].Speaker, "npc speaker");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => SummarizeConversationTool.ParseArguments(new AdminToolCall(SummarizeConversationTool.ToolName, npcId, "{\"npc_name\":\"Mira\"}")), "missing arguments");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => SummarizeConversationTool.ParseArguments(new AdminToolCall(SummarizeConversationTool.ToolName, npcId, "not json")), "invalid JSON");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => SummarizeConversationTool.ParseArguments(new AdminToolCall(SummarizeConversationTool.ToolName, npcId, "{\"npc_name\":\"Mira\",\"earlier_summary\":\"\",\"lines\":[{\"speaker\":\"player\",\"text\":\"hi\"}],\"mood\":\"sad\"}")), "unknown argument");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => SummarizeConversationTool.ParseArguments(new AdminToolCall(SummarizeConversationTool.ToolName, npcId, "{\"npc_name\":\"Mira\",\"earlier_summary\":\"\",\"lines\":[{\"speaker\":\"guard\",\"text\":\"hi\"}]}")), "unknown speaker");
            });

            yield return new UnitTest("admin_rejects_unknown_tools_and_bad_settings", () =>
            {
                LLMEngineException unknown = Check.Throws<LLMEngineException>(() => LLMAdmin.Call(new AdminToolCall("launch_rockets", Guid.NewGuid(), "{}")).GetAwaiter().GetResult(), "unknown tool");
                Check.True(unknown.Message.Contains(SummarizeConversationTool.ToolName), "error lists the known tools: " + unknown.Message);
                Check.EngineFailure(LLMFailure.InvalidRequest, () => new LLMAdminModelSettings(" ", LLMModelPlacement.Cpu, "", LLMAdminPromptFormat.ModelChatTemplate, 2048, 4), "blank path");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => new LLMAdminModelSettings("a.gguf", LLMModelPlacement.Cpu, null, LLMAdminPromptFormat.ModelChatTemplate, 2048, 4), "null prefill");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => new LLMAdminModelSettings("a.gguf", LLMModelPlacement.Cpu, "", LLMAdminPromptFormat.ModelChatTemplate, 0, 4), "zero context");
                Check.EngineFailure(LLMFailure.InvalidRequest, () => new LLMAdminModelSettings("a.gguf", LLMModelPlacement.Cpu, "", LLMAdminPromptFormat.ModelChatTemplate, 2048, 0), "zero threads");
            });

            yield return new UnitTest("spark_x_prompt_matches_its_chat_template_with_thinking_off", () =>
            {
                var request = new ChatHistory();
                request.AddMessage(AuthorRole.System, "Write notes.");
                request.AddMessage(AuthorRole.User, "Example in.");
                request.AddMessage(AuthorRole.Assistant, "Example out.");
                request.AddMessage(AuthorRole.User, "Real in.");
                const string b = "<｜start▁of▁sentence｜>";
                const string e = "<｜end▁of▁sentence｜>";
                string expected =
                    b + "<|System|>\nyou are a helpful assistant.\n\nWrite notes." + e +
                    b + "<|User|>Example in." + e +
                    b + "<|Bot|></think>Example out." + e +
                    b + "<|User|>Real in." + e +
                    b + "<|Bot|>";
                Check.Equal(expected, AdminPromptWriter.WriteSparkX(request), "Spark-X prompt");
            });

            yield return new UnitTest("registry_rejects_duplicates_and_unknown_npcs", () =>
            {
                var registry = new UnityLLMContextHasher();
                registry.Awake();
                NPCContext ctx = NewContext(60);
                registry.HashNPC(ctx.NpcId, ctx);
                Check.EngineFailure(LLMFailure.ContextAlreadyExists, () => registry.HashNPC(ctx.NpcId, ctx), "hashing twice");
                Check.EngineFailure(LLMFailure.ContextNotFound, () => registry.getNPCContext(Guid.NewGuid()), "unknown NPC");
                registry.removeNPC(ctx.NpcId);
                Check.True(!registry.containsNPC(ctx.NpcId), "removed");
            });
        }

        private static GameTimestamp At(int minutesAfterMorning) => new GameTimestamp(morning.TotalSeconds + minutesAfterMorning * GameTimestamp.SecondsPerMinute);

        private static GameTimestamp AtSeconds(long secondsAfterMorning) => new GameTimestamp(morning.TotalSeconds + secondsAfterMorning);

        private static NPCContext NewContext(int halfLifeGameMinutes, params (AuthorRole role, string text)[] turns)
        {
            const string persona = "Your name is Testa. You are a tester.";
            var history = new ChatHistory();
            history.AddMessage(AuthorRole.System, persona);
            foreach (var (role, text) in turns) history.AddMessage(role, text);
            return new NPCContext(Guid.NewGuid(), "Testa", history, null, null, new InferenceParams(), persona, NPCMemoryTrait.FromGameMinutes(halfLifeGameMinutes));
        }
    }
}
