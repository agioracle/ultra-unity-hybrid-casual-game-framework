using System;
using System.Buffers;
using System.IO;
using System.Reflection;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Audio;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Network;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Platform;
using HCGF.Contracts.Save;
using HCGF.Kernel.Collections;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Math;
using HCGF.Kernel.Random;
using HCGF.Kernel.Results;
using HCGF.Kernel.Serialization;
using HCGF.Kernel.Time;
using OperationStatus = HCGF.Kernel.Results.OperationStatus;

namespace HCGF.Kernel.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run(nameof(OperationResult_FiveStatesAndEquality), OperationResult_FiveStatesAndEquality);
            Run(nameof(IdentityTypes_ValidationAndPlatformIsolation), IdentityTypes_ValidationAndPlatformIsolation);
            Run(nameof(TimeRange_HalfOpenSemantics), TimeRange_HalfOpenSemantics);
            Run(nameof(OfflineRegenClock_AllBoundaryCases), OfflineRegenClock_AllBoundaryCases);
            Run(nameof(SafeMath_OverflowAndSaturating), SafeMath_OverflowAndSaturating);
            Run(nameof(DeterministicRng_SeedAndSnapshotReplay), DeterministicRng_SeedAndSnapshotReplay);
            Run(nameof(BoundedRingBuffer_WrapAroundAndDrops), BoundedRingBuffer_WrapAroundAndDrops);
            Run(nameof(AssetLease_IdempotentDisposeAndGuard), AssetLease_IdempotentDisposeAndGuard);
            Run(nameof(SaveBinaryIO_RoundTripAndTruncationGuard), SaveBinaryIO_RoundTripAndTruncationGuard);
            Run(nameof(MiniJsonReader_NestedObjects_Escapes_Numbers_And_Malformed), MiniJsonReader_NestedObjects_Escapes_Numbers_And_Malformed);
            Run(nameof(Contracts_CapabilityCardinalityAndMetadata), Contracts_CapabilityCardinalityAndMetadata);
            Run(nameof(Contracts_ZeroUnityEngineAndZeroVContainerReferences), Contracts_ZeroUnityEngineAndZeroVContainerReferences);

            Console.WriteLine($"HCGF Ultra L1 Kernel & Contracts Verification: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void OperationResult_FiveStatesAndEquality()
        {
            var ok = OperationResult.Completed("rcpt_1");
            Assert(ok.Succeeded && !ok.IsPendingRecovery && ok.Receipt == "rcpt_1", "Completed failed");

            var pend = OperationResult.PendingRecovery(ErrorCode.SaveRecoveryRequired, "op_9");
            Assert(!pend.Succeeded && pend.IsPendingRecovery && pend.Reason == ErrorCode.SaveRecoveryRequired, "PendingRecovery failed");

            var rej = OperationResult.Rejected("custom_err");
            Assert(rej.Status == OperationStatus.Rejected && rej.Reason == (ErrorCode)"custom_err", "Rejected failed");

            var unavail = OperationResult.Unavailable();
            Assert(unavail.Status == OperationStatus.Unavailable && unavail.Reason == ErrorCode.NotReady, "Unavailable failed");

            var cancel = OperationResult.Cancelled();
            Assert(cancel.IsCancelled && cancel.Reason == ErrorCode.Cancelled, "Cancelled failed");
        }

        private static void IdentityTypes_ValidationAndPlatformIsolation()
        {
            Assert(!PlayerId.TryParse("bad/id", out _), "Slash must fail PlayerId");
            Assert(PlayerId.TryParse("player_01", out var pid), "Valid PlayerId failed");

            var appScope = new PlatformScope("Com.Studio.Merge", "App", pid);
            var wxScope = new PlatformScope("com.studio.merge", "wechat", pid);
            Assert(appScope.StorageId == "com.studio.merge__app__player_01", "Normalization failed");
            Assert(appScope != wxScope, "App and WeChat scopes must never collide");

            var op = OperationId.Compose("result", "10086");
            Assert(op.IsValid && op.Value == "result:10086", "OperationId.Compose failed");

            var e0 = new SessionEpoch(1);
            Assert(e0.Next().Value == 2, "Epoch increment failed");
        }

        private static void TimeRange_HalfOpenSemantics()
        {
            var r = new TimeRange(100, 200);
            Assert(r.Contains(100) && r.Contains(199) && !r.Contains(200), "Half-open boundary failed");
            Assert(!r.Overlaps(new TimeRange(200, 300)), "Adjacent half-open ranges must not overlap");
            Assert(r.Overlaps(new TimeRange(150, 250)), "Overlapping ranges failed");
        }

        private static void OfflineRegenClock_AllBoundaryCases()
        {
            var r1 = OfflineRegenClock.Compute(current: 10, maxCap: 30, lastAnchorUtcMs: 1000, nowUtcMs: 1000 + 250_000, intervalMs: 100_000);
            Assert(r1.NewAmount == 12 && r1.Gained == 2 && r1.NewAnchorUtcMs == 201_000 && r1.RemainingMsToNext == 50_000, "Partial regen mismatch");

            var cap = OfflineRegenClock.Compute(current: 28, maxCap: 30, lastAnchorUtcMs: 0, nowUtcMs: 999_999, intervalMs: 10_000);
            Assert(cap.NewAmount == 30 && cap.Gained == 2 && cap.RemainingMsToNext == 0, "Cap clamp failed");

            var rb = OfflineRegenClock.Compute(current: 5, maxCap: 30, lastAnchorUtcMs: 5000, nowUtcMs: 2000, intervalMs: 1000);
            Assert(rb.NewAmount == 5 && rb.Gained == 0 && rb.NewAnchorUtcMs == 5000, "Rollback must not grant");
        }

        private static void SafeMath_OverflowAndSaturating()
        {
            Assert(!SafeMath.TryAdd(long.MaxValue, 1, out _), "Add overflow not detected");
            Assert(!SafeMath.TrySub(long.MinValue, 1, out _), "Sub underflow not detected");
            Assert(!SafeMath.TryMul(long.MaxValue, 2, out _), "Mul overflow not detected");
            Assert(SafeMath.SaturatingAdd(long.MaxValue - 5, 100) == long.MaxValue, "SaturatingAdd failed");
            Assert(SafeMath.Clamp(50, 0, 10) == 10, "Clamp failed");
        }

        private static void DeterministicRng_SeedAndSnapshotReplay()
        {
            var a = new DeterministicRng(123456UL);
            var b = new DeterministicRng(123456UL);
            for (var i = 0; i < 10; i++)
                Assert(a.NextUInt64() == b.NextUInt64(), "Same seed must match");

            var snap = a.Capture();
            var next1 = a.NextInt(0, 1000);
            var next2 = a.NextInt(0, 1000);
            a.Restore(snap);
            Assert(a.NextInt(0, 1000) == next1 && a.NextInt(0, 1000) == next2, "Snapshot replay diverged");
        }

        private static void BoundedRingBuffer_WrapAroundAndDrops()
        {
            var buf = new BoundedRingBuffer<int>(3);
            for (var i = 1; i <= 5; i++) buf.Push(i);
            Assert(buf.Count == 3 && buf.DroppedCount == 2 && buf[0] == 3 && buf[2] == 5, "Ring buffer wrap failed");
        }

        private static void AssetLease_IdempotentDisposeAndGuard()
        {
            var released = 0;
            var lease = new AssetLease<string>("ui/home", "payload", () => released++);
            Assert(lease.IsValid && lease.Asset == "payload", "Lease valid failed");
            lease.Dispose();
            lease.Dispose();
            Assert(released == 1 && !lease.IsValid, "Lease dispose must be idempotent");
            var threw = false;
            try { _ = lease.Asset; } catch (ObjectDisposedException) { threw = true; }
            Assert(threw, "Disposed lease must throw ObjectDisposedException");
        }

        private static void SaveBinaryIO_RoundTripAndTruncationGuard()
        {
            var w = new ArrayBufferWriter<byte>();
            SaveBinaryIO.WriteByte(w, 7);
            SaveBinaryIO.WriteBool(w, true);
            SaveBinaryIO.WriteInt32(w, -42);
            SaveBinaryIO.WriteInt64(w, 9_876_543_210L);
            SaveBinaryIO.WriteString(w, "hello_世界");

            var span = w.WrittenSpan;
            var off = 0;
            Assert(SaveBinaryIO.TryReadByte(span, ref off, out var b) && b == 7, "Byte roundtrip failed");
            Assert(SaveBinaryIO.TryReadBool(span, ref off, out var bo) && bo, "Bool roundtrip failed");
            Assert(SaveBinaryIO.TryReadInt32(span, ref off, out var i32) && i32 == -42, "Int32 roundtrip failed");
            Assert(SaveBinaryIO.TryReadInt64(span, ref off, out var i64) && i64 == 9_876_543_210L, "Int64 roundtrip failed");
            Assert(SaveBinaryIO.TryReadString(span, ref off, out var s) && s == "hello_世界", "String roundtrip failed");
            Assert(off == span.Length, "Offset mismatch");

            var badOff = 0;
            Assert(!SaveBinaryIO.TryReadInt64(span.Slice(0, 3), ref badOff, out _), "Truncated span must return false");
        }

        private static void MiniJsonReader_NestedObjects_Escapes_Numbers_And_Malformed()
        {
            var json = "{\"error\":\"version_conflict\",\"version\":99,\"remote\":{\"version\":42,\"payloadBase64\":\"a\\\"b\\\\c\\u4e2d\"},\"ok\":true,\"ratio\":1.5,\"arr\":[1,{\"x\":\"y\"}]}";
            var root = MiniJsonReader.ParseObject(json);
            Assert(root.GetString("error") == "version_conflict", "Root string failed");
            Assert(root.GetInt64("version") == 99, "Root int64 failed");
            Assert(root.GetBool("ok"), "Root bool failed");
            Assert(System.Math.Abs(root.GetDouble("ratio") - 1.5) < 0.0001, "Root double failed");

            var remote = root.GetObject("remote");
            Assert(remote != null, "Nested remote object missing");
            Assert(remote.GetInt64("version") == 42, "Nested remote.version must NOT collide with root version");
            Assert(remote.GetString("payloadBase64") == "a\"b\\c中", "Nested string unescape failed: " + remote.GetString("payloadBase64"));

            var arrRoot = MiniJsonReader.ParseObject("{\"tags\":[\"a\",\"b\"],\"skus\":{\"apple\":\"ios.1\",\"wechat\":\"180\"},\"items\":[{\"id\":\"coins\",\"amt\":10},{\"id\":\"gems\",\"amt\":5}]}");
            var tags = arrRoot.GetStrings("tags");
            var skus = arrRoot.GetStringMap("skus");
            var items = arrRoot.GetObjects("items");
            Assert(tags.Count == 2 && tags[1] == "b", "GetStrings failed");
            Assert(skus.Count == 2 && skus["apple"] == "ios.1" && skus["wechat"] == "180", "GetStringMap failed");
            Assert(items.Count == 2 && items[0].GetString("id") == "coins" && items[1].GetInt64("amt") == 5, "GetObjects failed");

            var escaped = MiniJsonReader.EscapeString("a\"b\\c\n\t");
            Assert(escaped == "a\\\"b\\\\c\\n\\t", "EscapeString failed: " + escaped);

            // Malformed inputs fail gracefully without throwing or hanging
            foreach (var bad in new[] { "", "not json", "{bad", "{\"a\": [1, 2", new string('{', 60),
                "{\"a\":\"ok\"}{}", "{\"a\":1,\"a\":2}", "{\"a\":{\"id\":1,\"\\u0069d\":2}}",
                "{\"a\":\"\\q\"}", "{\"a\":\"raw\ntext\"}", "{\"a\":01}", "{\"a\":1.}", "{\"a\":1e+}" })
            {
                var obj = MiniJsonReader.ParseObject(bad);
                Assert(obj != null && obj.GetString("a") == null, "Malformed input should return empty MiniJsonObject");
            }
        }

        private static void Contracts_CapabilityCardinalityAndMetadata()
        {
            Assert(GetCardinality(typeof(IAssetService)) == ProviderCardinality.Single, "IAssetService must be Single");
            Assert(GetCardinality(typeof(ISceneService)) == ProviderCardinality.Single, "ISceneService must be Single");
            Assert(GetCardinality(typeof(ISaveBucketStore)) == ProviderCardinality.Single, "ISaveBucketStore must be Single");
            Assert(GetCardinality(typeof(IAudioService)) == ProviderCardinality.Single, "IAudioService must be Single");
            Assert(GetCardinality(typeof(IHttpService)) == ProviderCardinality.Single, "IHttpService must be Single");
            Assert(GetCardinality(typeof(IPlatformService)) == ProviderCardinality.Single, "IPlatformService must be Single");
            Assert(GetCardinality(typeof(IAnalyticsSink)) == ProviderCardinality.Multiple, "IAnalyticsSink must be Multiple");
            Assert(GetCardinality(typeof(IAttributionProvider)) == ProviderCardinality.Multiple, "IAttributionProvider must be Multiple");
            Assert(GetCardinality(typeof(IMemoryPressureResponder)) == ProviderCardinality.Multiple, "IMemoryPressureResponder must be Multiple");
        }

        private static void Contracts_ZeroUnityEngineAndZeroVContainerReferences()
        {
            foreach (var asm in new[] { typeof(OperationResult).Assembly, typeof(IHcgfModuleInstaller).Assembly })
            {
                foreach (var r in asm.GetReferencedAssemblies())
                {
                    Assert(!r.Name.StartsWith("UnityEngine", StringComparison.OrdinalIgnoreCase), $"{asm.GetName().Name} references {r.Name}");
                    Assert(!r.Name.StartsWith("VContainer", StringComparison.OrdinalIgnoreCase), $"{asm.GetName().Name} references {r.Name}");
                }
            }
        }

        private static ProviderCardinality GetCardinality(Type t)
        {
            var attr = t.GetCustomAttribute<HcgfCapabilityAttribute>();
            Assert(attr != null, $"Missing [HcgfCapability] on {t.Name}");
            return attr.Cardinality;
        }

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine($"  [PASS] {name}"); }
            catch (Exception ex) { _failed++; Console.WriteLine($"  [FAIL] {name}: {ex.Message}"); }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new InvalidOperationException(msg);
        }
    }
}
