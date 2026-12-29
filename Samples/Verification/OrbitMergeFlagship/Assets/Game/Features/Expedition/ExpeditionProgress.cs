using System;
using System.Buffers;
using Game.Core;
using HCGF.Contracts.Save;

namespace Game.Features.Expedition
{
    [HCGF.Contracts.Modules.Preserve]
    public sealed class ExpeditionProgress : ISaveableModel
    {
        public string SaveKey => "game.forge.expedition";
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        internal struct Snapshot
        {
            public int Wins, Spent, Moves, DailyWins;
            public long Anchor, Day, ClaimedDay;
            public ForgeRound.Combat Battle;
            public bool Active => Battle.Health > 0 && Battle.Boss > 0;
            public int Stage => Wins % 3 + 1;
        }

        internal Snapshot Current { get; private set; }
        internal void Store(ISaveBatch batch, Snapshot next)
        {
            if (batch.Bucket != Bucket) throw new InvalidOperationException();
            batch.MarkDirty(this);
            Current = next;
        }

        public void ResetToDefault() => Current = default;
        public void Serialize(IBufferWriter<byte> writer)
        {
            var s = Current;
            void Write(int value) => SaveBinaryIO.WriteInt32(writer, value);
            Write(s.Wins);
            Write(s.Spent);
            Write(s.Moves);
            Write(s.DailyWins);
            SaveBinaryIO.WriteInt64(writer, s.Anchor);
            SaveBinaryIO.WriteInt64(writer, s.Day);
            SaveBinaryIO.WriteInt64(writer, s.ClaimedDay);
            Write(s.Battle.Health);
            Write(s.Battle.Boss);
            Write(s.Battle.Energy);
            Write(s.Battle.Shield);
            Write(s.Battle.Turn);
        }

        public void Deserialize(ReadOnlySpan<byte> bytes, int schemaVersion)
        {
            int i = 0;
            Snapshot s = default;
            if (schemaVersion != 1 || bytes.Length != 60 ||
                !SaveBinaryIO.TryReadInt32(bytes, ref i, out s.Wins) ||
                !SaveBinaryIO.TryReadInt32(bytes, ref i, out s.Spent) ||
                !SaveBinaryIO.TryReadInt32(bytes, ref i, out s.Moves) ||
                !SaveBinaryIO.TryReadInt32(bytes, ref i, out s.DailyWins) ||
                !SaveBinaryIO.TryReadInt64(bytes, ref i, out s.Anchor) ||
                !SaveBinaryIO.TryReadInt64(bytes, ref i, out s.Day) ||
                !SaveBinaryIO.TryReadInt64(bytes, ref i, out s.ClaimedDay) ||
                !SaveBinaryIO.TryReadInt32(bytes, ref i, out s.Battle.Health) ||
                !SaveBinaryIO.TryReadInt32(bytes, ref i, out s.Battle.Boss) ||
                !SaveBinaryIO.TryReadInt32(bytes, ref i, out s.Battle.Energy) ||
                !SaveBinaryIO.TryReadInt32(bytes, ref i, out s.Battle.Shield) ||
                !SaveBinaryIO.TryReadInt32(bytes, ref i, out s.Battle.Turn) ||
                s.Wins < 0 || s.Spent < 0 || s.Spent > 3 || s.Moves < 0 || s.Moves > 2 ||
                s.DailyWins < 0 || s.DailyWins > 2 || s.Battle.Health < 0 || s.Battle.Health > 14 ||
                s.Battle.Boss < 0 || s.Battle.Boss > 30 || s.Battle.Energy < 0 || s.Battle.Energy > 5 ||
                s.Battle.Shield < 0 || s.Battle.Shield > 10 || s.Battle.Turn < 0)
                throw new FormatException("Invalid expedition checkpoint.");
            Current = s;
        }
    }
}
