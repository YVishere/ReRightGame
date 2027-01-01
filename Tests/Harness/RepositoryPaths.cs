using System;
using System.IO;

namespace ReRightTests.Harness
{
    internal static class RepositoryPaths
    {
        internal static string Root { get; } = FindRoot();
        internal static string AssetsFolder => Path.Combine(Root, "Assets");
        internal static string NPCProfilesFolder => Path.Combine(AssetsFolder, "Data", "NPCProfiles");
        internal static string ResultsFolder => Path.Combine(Root, "Tests", "TestResults");

        private static string FindRoot()
        {
            DirectoryInfo directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, "Assets", "Scripts", "LLMEngine")))
                    return directory.FullName;
                directory = directory.Parent;
            }
            throw new DirectoryNotFoundException($"No folder above {AppContext.BaseDirectory} contains Assets/Scripts/LLMEngine; run the tests from inside the ReRightGame repository.");
        }
    }
}
