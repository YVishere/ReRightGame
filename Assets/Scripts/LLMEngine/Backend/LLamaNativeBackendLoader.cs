using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

internal enum NativeBackendKind
{
    Cuda,
    Cpu
}

internal static class LLamaNativeBackendLoader
{
    private const uint LOAD_WITH_ALTERED_SEARCH_PATH = 0x8;
    private const uint PF_AVX_INSTRUCTIONS_AVAILABLE = 39;
    private const uint PF_AVX2_INSTRUCTIONS_AVAILABLE = 40;
    private const uint PF_AVX512F_INSTRUCTIONS_AVAILABLE = 41;
    private const int ERROR_MOD_NOT_FOUND = 126;
    private const int ERROR_BAD_EXE_FORMAT = 193;

    private const string GgmlBaseDll = "ggml-base.dll";
    private const string GgmlCpuDll = "ggml-cpu.dll";
    private const string GgmlCudaDll = "ggml-cuda.dll";
    private const string GgmlDll = "ggml.dll";
    private const string LlamaDll = "llama.dll";

    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadLibraryEx(string lpFileName, IntPtr hFile, uint dwFlags);

    [DllImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeLibrary(IntPtr hModule);

    [DllImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsProcessorFeaturePresent(uint processorFeature);

    internal static NativeBackendKind PreloadBackendDlls()
    {
        RequireWindowsX64();
        string cpuVariantDirectory = CpuVariantDirectory();

        try
        {
            LoadInDependencyOrder(CudaDllPaths(cpuVariantDirectory));
            Debug.Log($"LLMEngine: native backend = CUDA 12 (CPU ops from {Path.GetFileName(cpuVariantDirectory)}).");
            return NativeBackendKind.Cuda;
        }
        catch (LLMEngineException cudaFailure) when (cudaFailure.Failure == LLMFailure.NativeBackendMissing)
        {
            Debug.LogWarning($"LLMEngine: CUDA backend unavailable, falling back to CPU backend ({Path.GetFileName(cpuVariantDirectory)}). Reason: {cudaFailure.Message}");
            return LoadCpuBackend(cpuVariantDirectory, cudaFailure);
        }
    }

    private static NativeBackendKind LoadCpuBackend(string cpuVariantDirectory, LLMEngineException cudaFailure)
    {
        try
        {
            LoadInDependencyOrder(CpuDllPaths(cpuVariantDirectory));
        }
        catch (LLMEngineException cpuFailure) when (cpuFailure.Failure == LLMFailure.NativeBackendMissing)
        {
            throw new LLMEngineException(LLMFailure.NativeBackendMissing,
                $"CUDA and CPU backends both failed to load. CUDA: {cudaFailure.Message} CPU: {cpuFailure.Message}", cpuFailure);
        }
        Debug.LogWarning($"LLMEngine: native backend = CPU ({Path.GetFileName(cpuVariantDirectory)}). Inference will be slower than on CUDA.");
        return NativeBackendKind.Cpu;
    }

    private static void RequireWindowsX64()
    {
        bool isWindows = Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer;
        if (!isWindows || !Environment.Is64BitProcess)
            throw new LLMEngineException(LLMFailure.NativeBackendMissing, $"Native llama backends are only wired for Windows x64; running on {Application.platform} (64-bit: {Environment.Is64BitProcess}).");
    }

    private static IReadOnlyList<string> CudaDllPaths(string cpuVariantDirectory)
    {
        string cudaDirectory = CudaDirectory();
        return new[]
        {
            Path.Combine(cudaDirectory, GgmlBaseDll),
            Path.Combine(cpuVariantDirectory, GgmlCpuDll),
            Path.Combine(cudaDirectory, GgmlCudaDll),
            Path.Combine(cudaDirectory, GgmlDll),
            Path.Combine(cudaDirectory, LlamaDll)
        };
    }

    private static IReadOnlyList<string> CpuDllPaths(string cpuVariantDirectory)
    {
        return new[]
        {
            Path.Combine(cpuVariantDirectory, GgmlBaseDll),
            Path.Combine(cpuVariantDirectory, GgmlCpuDll),
            Path.Combine(cpuVariantDirectory, GgmlDll),
            Path.Combine(cpuVariantDirectory, LlamaDll)
        };
    }

    private static string CudaDirectory()
    {
        return Application.isEditor
            ? EditorPackageNativeDirectory(LLMConstData._LLM_CUDA_PACKAGE_PATTERN, LLMConstData._LLM_CUDA_NATIVE_SUBPATH)
            : PlayerPluginsDirectory();
    }

    private static string CpuVariantDirectory()
    {
        string variantsRoot = Application.isEditor
            ? EditorPackageNativeDirectory(LLMConstData._LLM_CPU_PACKAGE_PATTERN, LLMConstData._LLM_CPU_NATIVE_SUBPATH)
            : Path.Combine(PlayerPluginsDirectory(), LLMConstData._LLM_PLAYER_CPU_VARIANTS_FOLDER);
        string variantDirectory = Path.Combine(variantsRoot, SupportedCpuVariant());
        if (!Directory.Exists(variantDirectory))
            throw new LLMEngineException(LLMFailure.NativeBackendMissing, $"CPU backend folder for this processor is missing: {variantDirectory}");
        return variantDirectory;
    }

    private static string SupportedCpuVariant()
    {
        if (IsProcessorFeaturePresent(PF_AVX512F_INSTRUCTIONS_AVAILABLE)) return "avx512";
        if (IsProcessorFeaturePresent(PF_AVX2_INSTRUCTIONS_AVAILABLE)) return "avx2";
        if (IsProcessorFeaturePresent(PF_AVX_INSTRUCTIONS_AVAILABLE)) return "avx";
        return "noavx";
    }

    private static string EditorPackageNativeDirectory(string packagePattern, string nativeSubpath)
    {
        string packagesRoot = Path.Combine(Application.dataPath, LLMConstData._LLM_EDITOR_PACKAGES_FOLDER);
        string[] matchingPackages = Directory.Exists(packagesRoot)
            ? Directory.GetDirectories(packagesRoot, packagePattern, SearchOption.TopDirectoryOnly)
            : Array.Empty<string>();
        if (matchingPackages.Length != 1)
            throw new LLMEngineException(LLMFailure.NativeBackendMissing, $"Expected exactly one package matching '{packagePattern}' in {packagesRoot}, found {matchingPackages.Length}.");
        return Path.Combine(matchingPackages[0], nativeSubpath);
    }

    private static string PlayerPluginsDirectory()
    {
        return Path.Combine(Application.dataPath, LLMConstData._LLM_PLAYER_PLUGINS_SUBPATH);
    }

    private static void LoadInDependencyOrder(IReadOnlyList<string> dllPaths)
    {
        var loadedHandles = new List<IntPtr>();
        foreach (string dllPath in dllPaths)
        {
            if (!File.Exists(dllPath))
            {
                FreeInReverseOrder(loadedHandles);
                throw new LLMEngineException(LLMFailure.NativeBackendMissing, $"{dllPath} does not exist.");
            }

            IntPtr handle = LoadLibraryEx(dllPath, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH);
            if (handle == IntPtr.Zero)
            {
                int win32Error = Marshal.GetLastWin32Error();
                FreeInReverseOrder(loadedHandles);
                throw new LLMEngineException(LLMFailure.NativeBackendMissing, $"{dllPath} failed to load: {DescribeLoadError(win32Error)}");
            }

            loadedHandles.Add(handle);
            Debug.Log($"LLMEngine: preloaded {dllPath}");
        }
    }

    private static void FreeInReverseOrder(List<IntPtr> loadedHandles)
    {
        for (int i = loadedHandles.Count - 1; i >= 0; i--)
        {
            if (!FreeLibrary(loadedHandles[i]))
                Debug.LogError($"LLMEngine: FreeLibrary failed while unwinding a partial backend load (Win32 error {Marshal.GetLastWin32Error()}).");
        }
        loadedHandles.Clear();
    }

    private static string DescribeLoadError(int win32Error)
    {
        switch (win32Error)
        {
            case ERROR_MOD_NOT_FOUND:
                return $"Win32 error {win32Error}, a dependency was not found (for CUDA this usually means the CUDA 12 runtime or NVIDIA driver is not installed).";
            case ERROR_BAD_EXE_FORMAT:
                return $"Win32 error {win32Error}, the DLL is built for a different CPU architecture.";
            default:
                return $"Win32 error {win32Error}.";
        }
    }
}
