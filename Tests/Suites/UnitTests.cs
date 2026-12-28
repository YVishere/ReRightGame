using System;
using System.Collections.Generic;
using System.Linq;
using LLama.Common;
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

            yield return new UnitTest("summarized_stage_is_left_for_the_next_conversation", () =>
            {
                NPCContext ctx = NewContext(60, (AuthorRole.User, "Hello."), (AuthorRole.Assistant, "Hi."));
                NPCMemoryDecay.MarkConversationHappened(ctx, morning);
                NPCMemoryDecay.ApplyDecayThatNeedsNoInference(ctx, At(90));
                Check.Equal(MemoryDecayStage.Fresh, ctx.DecayStage, "sweep does not summarise");
                Check.Equal(3, ctx.History.Messages.Count, "verbatim turns kept until the player returns");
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
            return new NPCContext(Guid.NewGuid(), history, null, null, new InferenceParams(), persona, NPCMemoryTrait.FromGameMinutes(halfLifeGameMinutes));
        }
    }
}
