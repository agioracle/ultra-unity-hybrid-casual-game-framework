using System;
using System.Threading;

namespace HCGF.Runtime.Diagnostics
{
    /// <summary>
    /// Lightweight main-thread identity guard preventing accidental cross-thread access
    /// to Unity APIs or single-threaded state machines from background workers/callbacks.
    /// </summary>
    public static class MainThreadGuard
    {
        private static int _mainThreadId;

        public static bool IsInitialized => Volatile.Read(ref _mainThreadId) != 0;
        public static int MainThreadId => Volatile.Read(ref _mainThreadId);

        public static bool IsMainThread
        {
            get
            {
                var mainId = Volatile.Read(ref _mainThreadId);
                return mainId != 0 && Thread.CurrentThread.ManagedThreadId == mainId;
            }
        }

#if UNITY_5_3_OR_NEWER
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
#endif
        public static void Initialize()
        {
            Volatile.Write(ref _mainThreadId, Thread.CurrentThread.ManagedThreadId);
        }

        public static void ResetForTest()
        {
            Volatile.Write(ref _mainThreadId, 0);
        }

        public static void AssertMainThread(string context = null)
        {
            var mainId = Volatile.Read(ref _mainThreadId);
            if (mainId == 0) return;
            var currentId = Thread.CurrentThread.ManagedThreadId;
            if (currentId != mainId)
            {
                var label = string.IsNullOrEmpty(context) ? "Operation" : context;
                throw new InvalidOperationException(
                    $"{label} must be called on the main thread (expected thread {mainId}, actual {currentId}).");
            }
        }
    }
}
