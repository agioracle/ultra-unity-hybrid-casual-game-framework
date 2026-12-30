using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace HCGF.Codegen.Tests
{
    internal static partial class Program
    {
        private static ISaveableModel CompileSave(string source)
        {
            var options = new CSharpParseOptions(LanguageVersion.CSharp9);
            var compilation = CSharpCompilation.Create("Codec_" + Guid.NewGuid().ToString("N"),
                new[] { CSharpSyntaxTree.ParseText(source, options) }, BaseRefs(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var driver = CSharpGeneratorDriver.Create(new[] { new HcgfSaveModelGenerator().AsSourceGenerator() }, parseOptions: options);
            driver.RunGeneratorsAndUpdateCompilation(compilation, out var result, out var diagnostics);
            AssertNoErrors(diagnostics);
            using var stream = new MemoryStream();
            var emit = result.Emit(stream);
            Assert(emit.Success, string.Join("\n", emit.Diagnostics));
            return (ISaveableModel)Activator.CreateInstance(Assembly.Load(stream.ToArray()).GetType("Model", true));
        }

        private static ShardedSaveService CreateSaveService(ISaveableModel model, InMemoryBucketStore store, params ISaveMigrator[] migrators)
        {
            var session = new PlayerSessionService();
            session.SignIn(new PlatformScope("game", "test", PlayerId.Parse("codec")), false);
            return new ShardedSaveService(store, session, new[] { model }, migrators);
        }

        private static void ExpectFailure<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new Exception(message);
        }

        private static void GeneratedCollections_EnforceReadLimitOnCommit()
        {
            var model = CompileSave(@"
using HCGF.Contracts.Save;
using System.Collections.Generic;
[HcgfSave(""collections"")] public partial class Model
{
    [SaveField(0)] public byte[] Bytes;
    [SaveField(1)] public List<int> List;
    [SaveField(2)] public HashSet<int> Set;
    [SaveField(3)] public Dictionary<int,int> Map;
}");
            const int limit = 65536;
            var cases = new (string Field, Func<int, object> Create)[]
            {
                ("Bytes", n => new byte[n]),
                ("List", n => Enumerable.Range(0, n).ToList()),
                ("Set", n => Enumerable.Range(0, n).ToHashSet()),
                ("Map", n => Enumerable.Range(0, n).ToDictionary(i => i))
            };

            foreach (var test in cases)
            {
                var field = model.GetType().GetField(test.Field);
                using var service = CreateSaveService(model, new InMemoryBucketStore());
                service.LoadForCurrentSession();
                using (var batch = service.BeginBatch(model.Bucket))
                {
                    batch.MarkDirty(model);
                    field.SetValue(model, test.Create(limit));
                    Assert(service.Commit(batch).Succeeded, "Boundary rejected for " + test.Field);
                }
                service.LoadForCurrentSession();
                int Count() => ((System.Collections.IEnumerable)field.GetValue(model)).Cast<object>().Count();
                Assert(Count() == limit, "Boundary reload failed for " + test.Field);
                foreach (var coalesced in new[] { false, true })
                {
                    ExpectFailure<ArgumentOutOfRangeException>(() =>
                    {
                        using var batch = service.BeginBatch(model.Bucket);
                        batch.MarkDirty(model);
                        field.SetValue(model, test.Create(limit + 1));
                        if (coalesced) service.CommitCoalesced(batch);
                        else service.Commit(batch);
                    }, "Oversize accepted for " + test.Field);
                    Assert(Count() == limit && !service.HasPendingFlush, "Oversize did not roll back " + test.Field);
                    service.LoadForCurrentSession();
                    Assert(Count() == limit && service.GetSequence(model.Bucket) == 1, "Oversize changed disk for " + test.Field);
                }
            }
        }

        private static void GeneratedNestedValues_EvolveWithinTheirOwnFrame()
        {
            const string source = @"
using HCGF.Contracts.Save;
[HcgfSaveStruct] public partial struct Item
{
    [SaveField(0)] public int Value;
    // append
}
[HcgfSave(""nested"")] public partial class Model
{
    [SaveField(0)] public Item First = new Item { Value = 1 };
    [SaveField(1)] public int Coins = 99;
    [SaveField(2)] public Item[] Items = { new Item { Value = 2 }, new Item { Value = 3 } };
    public int Total => First.Value + Items[0].Value + Items[1].Value;
}";
            var old = CompileSave(source);
            var current = CompileSave(source.Replace("// append", "[SaveField(1)] public int Extra;"));
            var writer = new ArrayBufferWriter<byte>();
            old.Serialize(writer);
            current.Deserialize(writer.WrittenSpan, 1);
            Assert((int)current.GetType().GetField("Coins").GetValue(current) == 99, "Nested item consumed outer field");
            Assert((int)current.GetType().GetProperty("Total").GetValue(current) == 6, "Nested array crossed item boundary");

            var legacy = new byte[] { 1, 0, 0, 0, 99, 0, 0, 0 };
            ExpectFailure<FormatException>(() => current.Deserialize(legacy, 1), "Unframed data was silently misread");
            var truncated = writer.WrittenSpan.Slice(0, writer.WrittenCount - 1).ToArray();
            ExpectFailure<FormatException>(() => current.Deserialize(truncated, 1), "Truncated item was accepted");

            var buffer = new SaveByteBufferWriter(32);
            old.Serialize(buffer);
            Assert(buffer.WrittenSpan.SequenceEqual(writer.WrittenSpan), "Backpatch changed after buffer growth");
            ExpectFailure<ArgumentOutOfRangeException>(() => buffer.PatchInt32(-1, 0), "Negative offset accepted");
            ExpectFailure<ArgumentOutOfRangeException>(() => buffer.PatchInt32(buffer.WrittenSpan.Length - 3, 0), "Patched unwritten data");
            buffer.PatchInt32(sizeof(ulong), int.MaxValue);
            ExpectFailure<FormatException>(() => current.Deserialize(buffer.WrittenSpan, 1), "Invalid length was accepted");

            var upgraded = CompileSave(@"
using HCGF.Contracts.Save;
[HcgfSaveStruct] public partial struct PlayerStats
{
    [SaveField(0)] public int Level;
    [SaveField(1)] public int Extra;
}
[HcgfSave(""nested"", Version = 2)] public partial class Model
{
    [SaveField(0)] public PlayerStats Stats;
    [SaveField(1)] public int Coins;
    partial void OnMigrate(int fromVersion, ref SaveReader reader, ref bool handled)
    {
        if (fromVersion != 1 || !reader.TryReadInt32(out var level) ||
            !reader.TryReadInt32(out var coins) || !reader.IsEnd)
            return;
        Stats = new PlayerStats { Level = level };
        Coins = coins;
        handled = true;
    }
}");
            upgraded.Deserialize(legacy, 1);
            buffer.Clear();
            upgraded.Serialize(buffer);
            upgraded.Deserialize(buffer.WrittenSpan, 2);
            var stats = upgraded.GetType().GetField("Stats").GetValue(upgraded);
            Assert((int)stats.GetType().GetField("Level").GetValue(stats) == 1 &&
                   (int)stats.GetType().GetField("Extra").GetValue(stats) == 0 &&
                   (int)upgraded.GetType().GetField("Coins").GetValue(upgraded) == 99, "Failed to migrate unframed data");
        }

        private sealed class TestMigrator : ISaveMigrator
        {
            public string SaveKey => "migration";
            public int FromVersion { get; }
            public int ToVersion { get; }
            public TestMigrator(int from, int to) { FromVersion = from; ToVersion = to; }
            public byte[] Migrate(ReadOnlySpan<byte> oldPayload) => new byte[] { (byte)(oldPayload[0] + 1), 0, 0, 0 };
        }

        private static void GeneratedMigrations_LoadThroughService_WithoutBypassingChains()
        {
            var model = CompileSave(@"
using HCGF.Contracts.Save;
[HcgfSave(""migration"", Version = 3, Bucket = SaveBucket.Prefs)] public partial class Model
{
    [SaveField(0)] public int Value;
    public int AfterVersion;
    partial void OnAfterDeserialize(int schemaVersion) => AfterVersion = schemaVersion;
    partial void OnMigrate(int fromVersion, ref SaveReader reader, ref bool handled)
    {
        if (fromVersion == 1 && reader.TryReadInt32(out int old) && reader.IsEnd)
        {
            Value = old * 10;
            handled = true;
        }
    }
}");

            ShardedSaveService Seed(int version, params ISaveMigrator[] migrators)
            {
                var writer = new SaveByteBufferWriter();
                var record = new BucketRecordFrame(model.SaveKey, version, new byte[] { 4, 0, 0, 0 });
                BucketFrameCodec.Encode(writer, model.Bucket, 1, new[] { record });
                var store = new InMemoryBucketStore();
                store.WriteSlotBytes(ShardedSaveService.DevicePrefsScopeId, model.Bucket, 0, writer.WrittenSpan);
                return CreateSaveService(model, store, migrators);
            }

            int Read(string field) => (int)model.GetType().GetField(field).GetValue(model);
            using (var service = Seed(1))
            {
                service.LoadForCurrentSession();
                Assert(Read("Value") == 40 && Read("AfterVersion") == 1, "Load did not use generated migration");
                using var batch = service.BeginBatch(model.Bucket);
                batch.MarkDirty(model);
                Assert(service.Commit(batch).Succeeded, "Migrated commit failed");
                service.LoadForCurrentSession();
                Assert(Read("Value") == 40 && Read("AfterVersion") == 3, "Migration reran on current payload");
            }

            var first = new TestMigrator(1, 2);
            var second = new TestMigrator(2, 3);
            using (var service = Seed(1, first, second))
            {
                service.LoadForCurrentSession();
                Assert(Read("Value") == 6 && Read("AfterVersion") == 3, "External chain must take precedence");
            }

            void Reject(int version, params ISaveMigrator[] chain)
            {
                using var service = Seed(version, chain);
                ExpectFailure<InvalidOperationException>(service.LoadForCurrentSession, "Accepted version " + version);
                Assert(!service.IsLoaded && Read("Value") == 0, "Failed load exposed partial state");
            }
            Reject(1, first);
            Reject(1, second);
            Reject(1, new TestMigrator(1, 4));
            Reject(2);
            Reject(4);
        }
    }
}
