using System;
using System.IO;
using ReRightTests.Harness;

namespace UnityEngine
{
    public class Object
    {
        public string name { get; set; } = "";
    }

    public class MonoBehaviour : Object
    {
        public bool enabled { get; set; } = true;
    }

    public class ScriptableObject : Object
    {
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class SerializeField : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class TextAreaAttribute : Attribute
    {
        public TextAreaAttribute(int minLines, int maxLines)
        {
        }
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class MinAttribute : Attribute
    {
        public MinAttribute(float min)
        {
        }
    }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class CreateAssetMenuAttribute : Attribute
    {
        public string fileName { get; set; }
        public string menuName { get; set; }
    }

    public enum RuntimePlatform
    {
        WindowsEditor,
        WindowsPlayer
    }

    public static class Application
    {
        private static string assetsFolder;

        public static string dataPath => assetsFolder ?? throw new InvalidOperationException("Test harness has not pointed Application.dataPath at the repository's Assets folder.");
        public static string streamingAssetsPath => Path.Combine(dataPath, "StreamingAssets");
        public static bool isEditor => true;
        public static RuntimePlatform platform => RuntimePlatform.WindowsEditor;

        internal static void UseAssetsFolder(string folder)
        {
            assetsFolder = folder;
        }
    }

    public static class Debug
    {
        public static bool isDebugBuild => true;

        public static void Log(object message) => EngineLog.Write("Log", message?.ToString());
        public static void LogWarning(object message) => EngineLog.Write("Warning", message?.ToString());
        public static void LogError(object message) => EngineLog.Write("Error", message?.ToString());
        public static void LogException(Exception exception) => EngineLog.Write("Exception", exception.ToString());
    }

    public static class Time
    {
        public static float deltaTime { get; internal set; }
        public static float timeScale { get; internal set; } = 1f;
    }
}
