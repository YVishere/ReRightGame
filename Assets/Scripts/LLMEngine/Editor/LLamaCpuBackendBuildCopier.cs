#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public class LLamaCpuBackendBuildCopier : IPostprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.StandaloneWindows64)
        {
            Debug.LogWarning($"LLamaCpuBackendBuildCopier: {report.summary.platform} build gets no llama backend; LLMEngine only ships Windows x64 backends.");
            return;
        }

        string sourceRoot = CpuVariantsSourceRoot();
        string destinationRoot = Path.Combine(PlayerDataDirectory(report.summary.outputPath),
                                              LLMConstData._LLM_PLAYER_PLUGINS_SUBPATH,
                                              LLMConstData._LLM_PLAYER_CPU_VARIANTS_FOLDER);

        foreach (string variantDirectory in Directory.GetDirectories(sourceRoot))
        {
            string variantDestination = Path.Combine(destinationRoot, Path.GetFileName(variantDirectory));
            Directory.CreateDirectory(variantDestination);
            foreach (string dll in Directory.GetFiles(variantDirectory, "*.dll"))
            {
                File.Copy(dll, Path.Combine(variantDestination, Path.GetFileName(dll)), true);
            }
        }
        Debug.Log($"LLamaCpuBackendBuildCopier: copied CPU backend variants to {destinationRoot}");
    }

    private static string CpuVariantsSourceRoot()
    {
        string packagesRoot = Path.Combine(Application.dataPath, LLMConstData._LLM_EDITOR_PACKAGES_FOLDER);
        string[] matchingPackages = Directory.GetDirectories(packagesRoot, LLMConstData._LLM_CPU_PACKAGE_PATTERN, SearchOption.TopDirectoryOnly);
        if (matchingPackages.Length != 1)
            throw new BuildFailedException($"Expected exactly one package matching '{LLMConstData._LLM_CPU_PACKAGE_PATTERN}' in {packagesRoot}, found {matchingPackages.Length}.");

        string variantsRoot = Path.Combine(matchingPackages[0], LLMConstData._LLM_CPU_NATIVE_SUBPATH);
        if (!Directory.Exists(variantsRoot))
            throw new BuildFailedException($"CPU backend variants folder is missing: {variantsRoot}");
        return variantsRoot;
    }

    private static string PlayerDataDirectory(string executablePath)
    {
        string dataDirectory = Path.Combine(Path.GetDirectoryName(executablePath), Path.GetFileNameWithoutExtension(executablePath) + "_Data");
        if (!Directory.Exists(dataDirectory))
            throw new BuildFailedException($"Player data folder not found next to the executable: {dataDirectory}");
        return dataDirectory;
    }
}
#endif
