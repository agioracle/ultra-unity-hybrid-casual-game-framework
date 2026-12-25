using System;
using HCGF.Kit.Attributes;
using HCGF.Kit.Simulation;
using HCGF.Kit.Timeline;
using HCGF.Kit.UtilityAI;

namespace HCGF.Verification.Consumers
{
    /// <summary>Genre 5: Action (enemy AI driven by UtilityAI + FixedStepSimulationLoop + DeterministicTimeline + AttributeSet).</summary>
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
        public FixedStepSimulationLoop SimLoop { get; } = new FixedStepSimulationLoop(1f / 60f);
        public DeterministicTimeline AttackTimeline { get; } = new DeterministicTimeline(1.0f);
        public AttributeSet Stats { get; } = new AttributeSet(2);

        public ActionConsumerCore()
        {
            Stats.SetBase(0, 100f, 0f, 999f);
            AttackTimeline.AddCue(0.25f, cueId: 101, payload: 25);
            AttackTimeline.AddCue(0.75f, cueId: 102, payload: 50);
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

        public int AdvanceAttackTimeline(float dt)
        {
            Span<TimelineCue> cues = stackalloc TimelineCue[4];
            return AttackTimeline.Advance(dt, cues);
        }
    }
}
