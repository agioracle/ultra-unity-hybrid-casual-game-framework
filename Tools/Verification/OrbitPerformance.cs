// Opt-in development exporter only. Never included by the normal player or framework.
using System;
using Cysharp.Threading.Tasks;
using Game.Bootstrap;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Platform;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using UnityEngine;
using VContainer;

public sealed class OrbitPerformance : MonoBehaviour
{
    private string _result;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void StartProbe()
    {
        new GameObject("OrbitPerformance").AddComponent<OrbitPerformance>().Measure().Forget();
    }

    private async UniTask Measure()
    {
        try
        {
            var root = FindObjectOfType<OrbitMergeLifetimeScope>();
            var boot = root.Container.Resolve<OrbitMergeBootEntry>();
            var ct = this.GetCancellationTokenOnDestroy();
            await UniTask.WaitUntil(() => boot.FirstInteractiveReached, cancellationToken: ct);
            var hud = root.Container.Resolve<BootTimings>().HudMs;
            var ready = Time.realtimeSinceStartupAsDouble;
            // Exercise the same Samples command on IL2CPP. Do not synthesize touch events.
            var game = root.Container.Resolve<OrbitMergeUseCase>();
            var view = FindObjectOfType<OrbitMergeHudViewBehaviour>();
            var localSave = root.Container.Resolve<ISaveService>();
            var sequence = localSave.GetSequence(SaveBucket.HotProgress);
            var cells = view.RenderedCells;
            int renders = view.BoardRenderCount;
            bool IdleLabs() => root.CreatedLabCount == 1 && game.AccessedLabCount == 0 && !boot.OrderRunActive;
            if (cells == null || !IdleLabs()) throw new InvalidOperationException("Unexpected boot state");
            for (int i = 0; i < 100; ++i)
            {
                var before = view.RenderedStatusText;
                game.ChangePreference(PreferenceAction.Inbox);
                if (before == view.RenderedStatusText || !ReferenceEquals(cells, view.RenderedCells))
                    throw new InvalidOperationException("Inbox update or snapshot reuse failed");
            }
            if (view.BoardRenderCount != renders || !IdleLabs() ||
                sequence != localSave.GetSequence(SaveBucket.HotProgress))
                throw new InvalidOperationException("Inbox caused board, lab or save work");
            var store = root.Container.Resolve<ISaveBucketStore>();
            if (!(store is MiniGameSyncBucketStore)) throw new InvalidOperationException("Host slots required");
            var scope = new PlatformScope("com.studio.perf", "bench", PlayerId.Parse(Guid.NewGuid().ToString("N")));
            using var owner = new PlayerSessionService();
            owner.SignIn(scope, true);
            var ledger = new LocalClaimLedgerModel();
            var save = new ShardedSaveService(store, owner, new ISaveableModel[] { ledger });
            save.LoadForCurrentSession();
            var times = new double[100];
            try
            {
                for (int i = -5; i < times.Length; i++)
                {
                    await UniTask.NextFrame(cancellationToken: ct);
                    var start = Time.realtimeSinceStartupAsDouble;
                    using var batch = save.BeginBatch(SaveBucket.HotProgress);
                    if (!ledger.TryReserveOnce(batch, OperationId.Compose("merge", (i+6).ToString())) ||
                        !save.Commit(batch).Succeeded) throw new InvalidOperationException("Host commit failed");
                    if (i >= 0) times[i] = (Time.realtimeSinceStartupAsDouble - start) * 1000;
                }
                ledger.ResetToDefault();
                save.LoadForCurrentSession();
                if (ledger.Count != 105) throw new InvalidOperationException("Host reload failed");
            }
            finally { store.DeleteScope(scope.StorageId); }
            Array.Sort(times);
            _result = $"Inbox 100/100   Host 105/105\nLabs {root.CreatedLabCount}/{game.AccessedLabCount}/{(boot.OrderRunActive ? 1 : 0)}\nHUD {hud}ms   Unity {ready:F2}s\nP95 {times[94]:F2}ms   P99 {times[98]:F2}ms";
            Debug.Log("[PERF] " + _result);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _result = "Probe failed: " + ex.Message; Debug.LogException(ex); }
    }

    // Draw only after the last measured commit.
    private void OnGUI()
    {
        if (_result == null) return;
        GUI.Box(new Rect(0, Screen.height / 3, Screen.width, Screen.width / 3), _result,
            new GUIStyle(GUI.skin.box) { fontSize = Mathf.Max(12, Screen.width / 24) });
    }
}
