using System;
using System.Collections.Generic;
using System.Linq;

namespace ReRightTests.Harness
{
    internal static class EngineLog
    {
        private static readonly object gate = new object();
        private static readonly List<(string level, string message)> entries = new List<(string, string)>();

        internal static bool EchoToConsole { get; set; }

        internal static void Write(string level, string message)
        {
            lock (gate) entries.Add((level, message));
            if (EchoToConsole) Console.WriteLine($"    [engine {level}] {message}");
        }

        internal static int Mark()
        {
            lock (gate) return entries.Count;
        }

        internal static List<(string level, string message)> Since(int mark)
        {
            lock (gate) return entries.Skip(mark).ToList();
        }

        internal static string LastException()
        {
            lock (gate) return entries.LastOrDefault(entry => entry.level == "Exception").message;
        }
    }
}
