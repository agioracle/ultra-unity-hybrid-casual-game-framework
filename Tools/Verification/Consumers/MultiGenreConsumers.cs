using System;
using HCGF.Kernel.Math;
using HCGF.Kernel.Time;
using HCGF.Kit.Rewind;
using HCGF.Kit.UtilityAI;

namespace HCGF.Verification.Consumers
{
    /// <summary>Genre 1: Merge (pure C# board merge & combo scoring).</summary>
    public sealed class MergeConsumerCore
    {
        public int[] Cells { get; } = new int[16];
        public long Score { get; private set; }

        public bool TryMerge(int a, int b)
        {
            if (a == b || a < 0 || b < 0 || a >= Cells.Length || b >= Cells.Length) return false;
            if (Cells[a] <= 0 || Cells[a] != Cells[b]) return false;
            var nextTier = Cells[a] + 1;
            Cells[a] = 0;
            Cells[b] = nextTier;
            Score = SafeMath.SaturatingAdd(Score, nextTier * 10L);
            return true;
        }
    }

    /// <summary>Genre 2: Idle (pure C# offline production via Kernel OfflineRegenClock).</summary>
    public sealed class IdleConsumerCore
    {
        public long CollectOfflineProduction(long stored, long cap, long lastMs, long nowMs, long tickMs)
            => OfflineRegenClock.Compute(stored, cap, lastMs, nowMs, tickMs).Gained;
    }

    /// <summary>Genre 3: Runner (3-lane endless runner with revive support).</summary>
    public sealed class RunnerConsumerCore
    {
        public int Lane { get; private set; } = 1;
        public int Distance { get; private set; }
        public bool Alive { get; private set; } = true;

        public void MoveLane(int delta) => Lane = (int)SafeMath.Clamp(Lane + delta, 0, 2);
        public void Advance(bool hitObstacle) { if (!Alive) return; if (hitObstacle) Alive = false; else Distance += 10; }
        public void Revive() => Alive = true;
    }

    /// <summary>Genre 4: Puzzle (uses zero-GC HCGF.Kit.Rewind for undo & branch-on-move).</summary>
    public sealed class PuzzleConsumerCore
    {
        public struct BoardSnapshot { public int CursorX; public int CursorY; public int MovesLeft; }
        private readonly RewindBuffer<BoardSnapshot> _rewind = new RewindBuffer<BoardSnapshot>(32);
        public BoardSnapshot Current { get; private set; } = new BoardSnapshot { CursorX = 0, CursorY = 0, MovesLeft = 10 };

        public PuzzleConsumerCore() => _rewind.Record(Current);

        public bool Move(int dx, int dy)
        {
            if (Current.MovesLeft <= 0) return false;
            Current = new BoardSnapshot { CursorX = Current.CursorX + dx, CursorY = Current.CursorY + dy, MovesLeft = Current.MovesLeft - 1 };
            _rewind.Record(Current);
            return true;
        }

        public bool Undo()
        {
            if (!_rewind.TryUndo(out var prev)) return false;
            Current = prev;
            return true;
        }
    }

    /// <summary>Genre 5: Action (enemy AI driven by zero-GC HCGF.Kit.UtilityAI).</summary>
    public sealed class ActionConsumerCore
    {
        public struct EnemyCtx { public float HpRatio; public float Distance; public int LastDecision; }
        private sealed class LowHpCond : IUtilityConsideration<EnemyCtx> { public float Evaluate(in EnemyCtx c) => 1f - c.HpRatio; }
        private sealed class CloseCond : IUtilityConsideration<EnemyCtx> { public float Evaluate(in EnemyCtx c) => c.Distance <= 5f ? 0.9f : 0.1f; }
        private sealed class SimpleAct : IUtilityAction<EnemyCtx>
        {
            public string Id { get; }
            public float Weight { get; }
            public IUtilityConsideration<EnemyCtx>[] Considerations { get; }
            private readonly int _code;
            public SimpleAct(string id, int code, float w, IUtilityConsideration<EnemyCtx>[] c) { Id = id; _code = code; Weight = w; Considerations = c; }
            public void Enter(ref EnemyCtx ctx) => ctx.LastDecision = _code;
            public void Tick(ref EnemyCtx ctx, float dt) => ctx.LastDecision = _code;
            public void Exit(ref EnemyCtx ctx) { }
        }

        private readonly UtilityAiAgent<EnemyCtx> _agent;
        public ActionConsumerCore()
        {
            _agent = new UtilityAiAgent<EnemyCtx>(new IUtilityAction<EnemyCtx>[]
            {
                new SimpleAct("attack", 1, 1.0f, new IUtilityConsideration<EnemyCtx>[] { new CloseCond() }),
                new SimpleAct("retreat", 2, 1.0f, new IUtilityConsideration<EnemyCtx>[] { new LowHpCond() })
            });
        }

        public int Decide(float hpRatio, float distance)
        {
            var ctx = new EnemyCtx { HpRatio = hpRatio, Distance = distance };
            _agent.Tick(ref ctx, 0.016f);
            return ctx.LastDecision;
        }
    }
}
