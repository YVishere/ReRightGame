using System;
using System.Reflection;
using LLama.Native;
using UnityEngine;

namespace ReRightTests.Harness
{
    internal static class GameWorld
    {
        private static bool engineStarted;
        private static GameClock clock;

        internal static LLMEngine_intf Engine => UnityLLM.Instance;
        internal static GameClock Clock => clock ?? throw new InvalidOperationException("GameWorld.StartClock has not run.");

        internal static void PointUnityAtRepository()
        {
            Application.UseAssetsFolder(RepositoryPaths.AssetsFolder);
        }

        internal static void StartRealEngine(LLMAdminModelSettings adminSettings)
        {
            if (engineStarted) return;
            PointUnityAtRepository();

            NativeBackendKind backend = LLamaNativeBackendLoader.PreloadBackendDlls();
            NativeLogConfig.llama_log_set((level, message) => EngineLog.Write("native " + level, message.TrimEnd()));
            LLMAdmin.Load(adminSettings, backend);

            new UnityLLMContextHasher().Awake();
            var engine = new UnityLLM();
            InvokeUnityMessage(engine, "Awake");
            if (UnityLLM.model == null)
                throw new InvalidOperationException("UnityLLM.Awake did not load the model: " + EngineLog.LastException());
            engineStarted = true;
        }

        internal static void StartClock()
        {
            if (clock != null) return;
            clock = new GameClock();
            InvokeUnityMessage(clock, "Awake");
            clock.SetPaused(true);
            clock.OnGameMinutePassed += now => UnityLLM.Instance.ApplyMemoryDecay(now);
        }

        internal static GameClock NewDetachedClock()
        {
            var detached = new GameClock();
            InvokeUnityMessage(detached, "Awake");
            return detached;
        }

        internal static void AdvanceHalfLives(NPCProfile profile, double halfLives)
        {
            long seconds = (long)Math.Ceiling(halfLives * profile.MemoryHalfLifeGameMinutes * GameTimestamp.SecondsPerMinute);
            Clock.AdvanceBy(seconds);
        }

        internal static void InvokeUnityMessage(object component, string messageName)
        {
            MethodInfo message = component.GetType().GetMethod(messageName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new MissingMethodException(component.GetType().Name, messageName);
            message.Invoke(component, null);
        }
    }
}
