using System;
using HCGF.Kernel.Math;
using HCGF.Kit.SpatialQuery;
using HCGF.Kit.SpawnSystem;

namespace HCGF.Verification.Consumers
{
    /// <summary>Genre 3: Runner (3-lane endless runner with WaveSpawner + SpatialHashGrid2D obstacle query + revive).</summary>
    public sealed class RunnerConsumerCore
    {
        public int Lane { get; private set; } = 1;
        public int Distance { get; private set; }
        public bool Alive { get; private set; } = true;
        public SpatialHashGrid2D Obstacles { get; } = new SpatialHashGrid2D(4f, 128, 64);
        public WaveSpawner Spawner { get; }

        public RunnerConsumerCore()
        {
            Spawner = new WaveSpawner(
                new[] { new WaveDefinition(10, 0.5f, 4) },
                new[] { new WeightedSpawnEntry(1, 70), new WeightedSpawnEntry(2, 30) },
                seed: 42UL);
        }

        public void MoveLane(int delta) => Lane = (int)SafeMath.Clamp(Lane + delta, 0, 2);
        public void Advance(bool hitObstacle) { if (!Alive) return; if (hitObstacle) Alive = false; else Distance += 10; }
        public void Revive() => Alive = true;

        public int DetectNearbyObstacles(float x, float y, float radius)
        {
            Span<int> hits = stackalloc int[16];
            return Obstacles.QueryRadius(x, y, radius, hits);
        }
    }
}
