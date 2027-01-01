using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace ReRightTests.Harness
{
    internal static class ProfileAssets
    {
        internal static NPCProfile Load(string assetName)
        {
            string path = Path.Combine(RepositoryPaths.NPCProfilesFolder, assetName + ".asset");
            if (!File.Exists(path))
                throw new FileNotFoundException($"NPC profile asset {assetName} was not found.", path);

            Dictionary<string, string> fields = ReadTopLevelFields(File.ReadAllLines(path));
            var profile = new NPCProfile { name = assetName };
            SetField(profile, "displayName", Require(fields, "displayName", path));
            SetField(profile, "persona", Require(fields, "persona", path));
            SetField(profile, "memoryHalfLifeGameMinutes", int.Parse(Require(fields, "memoryHalfLifeGameMinutes", path)));
            return profile;
        }

        internal static NPCProfile Make(string assetName, string displayName, string persona, int memoryHalfLifeGameMinutes)
        {
            var profile = new NPCProfile { name = assetName };
            SetField(profile, "displayName", displayName);
            SetField(profile, "persona", persona);
            SetField(profile, "memoryHalfLifeGameMinutes", memoryHalfLifeGameMinutes);
            return profile;
        }

        private static string Require(Dictionary<string, string> fields, string key, string path)
        {
            if (!fields.TryGetValue(key, out string value))
                throw new InvalidDataException($"{path} has no '{key}' field; NPCProfile's serialized fields may have been renamed.");
            return value;
        }

        private static void SetField(NPCProfile profile, string fieldName, object value)
        {
            FieldInfo field = typeof(NPCProfile).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingFieldException(nameof(NPCProfile), fieldName);
            field.SetValue(profile, value);
        }

        private static Dictionary<string, string> ReadTopLevelFields(string[] lines)
        {
            var fields = new Dictionary<string, string>();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (!line.StartsWith("  ") || line.StartsWith("   ")) continue;
                int colon = line.IndexOf(':');
                if (colon < 0) continue;

                string key = line.Substring(2, colon - 2);
                var value = new StringBuilder(line.Substring(colon + 1).Trim());
                while (i + 1 < lines.Length && lines[i + 1].StartsWith("    "))
                {
                    i++;
                    string continuation = lines[i].Trim();
                    value.Append(continuation.Length == 0 ? "\n" : " " + continuation);
                }
                fields[key] = Unquote(value.ToString());
            }
            return fields;
        }

        private static string Unquote(string value)
        {
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                return value.Substring(1, value.Length - 2).Replace("\\\"", "\"").Replace("\\n", "\n").Replace("\\\\", "\\");
            if (value.Length >= 2 && value[0] == '\'' && value[value.Length - 1] == '\'')
                return value.Substring(1, value.Length - 2).Replace("''", "'");
            return value;
        }
    }
}
