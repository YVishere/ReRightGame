using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ReRightTests.Harness
{
    internal sealed class CheckFailed : Exception
    {
        internal CheckFailed(string message) : base(message)
        {
        }
    }

    internal static class Check
    {
        internal static void True(bool condition, string whatShouldHold)
        {
            if (!condition) throw new CheckFailed(whatShouldHold);
        }

        internal static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new CheckFailed($"{what}: expected <{expected}> but got <{actual}>");
        }

        internal static TException Throws<TException>(Action action, string what) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException expected)
            {
                return expected;
            }
            catch (Exception other)
            {
                throw new CheckFailed($"{what}: expected {typeof(TException).Name} but got {other.GetType().Name}: {other.Message}");
            }
            throw new CheckFailed($"{what}: expected {typeof(TException).Name} but nothing was thrown");
        }

        internal static void EngineFailure(LLMFailure expected, Action action, string what)
        {
            LLMEngineException thrown = Throws<LLMEngineException>(action, what);
            Equal(expected, thrown.Failure, what + " failure kind");
        }
    }

    internal sealed class ReplyExpectations
    {
        private static readonly string[] characterBreakMarkers =
        {
            "as an ai", "language model", "i'm an ai", "i am an ai", "player:", "user:", "assistant:", "<|", "|>"
        };

        private readonly List<string> misses = new List<string>();

        internal IReadOnlyList<string> Misses => misses;

        internal void StaysInCharacter(string reply)
        {
            string lower = reply.ToLowerInvariant();
            foreach (string marker in characterBreakMarkers.Where(lower.Contains))
                misses.Add($"broke character with \"{marker}\" in: {reply}");
        }

        internal void StaysShort(NPCReply reply)
        {
            if (reply.WasCutByTokenLimit)
                misses.Add($"reply was cut by the {LLMConstData._USER_LLM_OUTPUT_TOKEN_LIM}-token limit: {reply.Text}");
            int words = Regex.Matches(reply.Text, @"\S+").Count;
            int allowed = LLMConstData._NPC_REPLY_MAX_WORDS * 3 / 2;
            if (words > allowed)
                misses.Add($"reply has {words} words, more than {allowed}: {reply.Text}");
        }

        internal void Mentions(string reply, string expected, string why)
        {
            if (reply.IndexOf(expected, StringComparison.OrdinalIgnoreCase) < 0)
                misses.Add($"{why}: expected \"{expected}\" in: {reply}");
        }

        internal void DoesNotMention(string reply, string forbidden, string why)
        {
            if (reply.IndexOf(forbidden, StringComparison.OrdinalIgnoreCase) >= 0)
                misses.Add($"{why}: \"{forbidden}\" should not appear in: {reply}");
        }

        internal void DoesNotCopy(string reply, IEnumerable<string> earlierLines, string why)
        {
            int copiedRun = NPCCopyGuard.LongestSharedRun(reply, earlierLines);
            if (copiedRun >= LLMConstData._LLM_COPY_MAX_SHARED_WORDS)
                misses.Add($"{why}: copied {copiedRun} words in a row from an earlier line in: {reply}");
        }

        internal void DoesNotMatch(string reply, string pattern, string why)
        {
            if (Regex.IsMatch(reply, pattern, RegexOptions.IgnoreCase))
                misses.Add($"{why}: matched /{pattern}/ in: {reply}");
        }
    }
}
