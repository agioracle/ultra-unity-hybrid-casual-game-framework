using System;
using HCGF.Kernel.Random;

namespace HCGF.Kit.SpawnSystem
{
    public readonly struct WeightedSpawnEntry
    {
        public readonly int ArchetypeId;
        public readonly int Weight;

        public WeightedSpawnEntry(int archetypeId, int weight)
        {
            ArchetypeId = archetypeId;
            Weight = weight > 0 ? weight : 0;
        }
    }

    public readonly struct WaveDefinition
    {
        public readonly int TotalToSpawn;
        public readonly float IntervalSeconds;
        public readonly int MaxSimultaneousActive;

        public WaveDefinition(int totalToSpawn, float intervalSeconds, int maxSimultaneousActive)
        {
            TotalToSpawn = Math.Max(0, totalToSpawn);
            IntervalSeconds = Math.Max(0.01f, intervalSeconds);
            MaxSimultaneousActive = Math.Max(1, maxSimultaneousActive);
        }
    }

    /// <summary>
    /// Deterministic zero-GC wave spawner with weighted archetype selection and active-entity capping.
    /// </summary>
    public sealed class WaveSpawner
    {
        private readonly WaveDefinition[] _waves;
        private readonly WeightedSpawnEntry[] _entries;
        private readonly int _totalWeight;
        private DeterministicRng _rng;
        private float _timer;

        public int CurrentWaveIndex { get; private set; }
        public int SpawnedInCurrentWave { get; private set; }
        public bool AllWavesCompleted => CurrentWaveIndex >= _waves.Length;

        public WaveSpawner(WaveDefinition[] waves, WeightedSpawnEntry[] entries, ulong seed = 1337UL)
        {
            if (waves == null || waves.Length == 0) throw new ArgumentException("At least one wave required.", nameof(waves));
            if (entries == null || entries.Length == 0) throw new ArgumentException("At least one spawn entry required.", nameof(entries));
            _waves = waves;
            _entries = entries;
            for (var i = 0; i < entries.Length; i++) _totalWeight += entries[i].Weight;
            _rng = new DeterministicRng(seed);
        }

        public int Tick(float deltaSeconds, int currentActiveCount, Span<int> outSpawnedArchetypes)
        {
            if (AllWavesCompleted || deltaSeconds <= 0f || outSpawnedArchetypes.Length == 0) return 0;

            var wave = _waves[CurrentWaveIndex];
            if (SpawnedInCurrentWave >= wave.TotalToSpawn)
            {
                if (currentActiveCount <= 0)
                {
                    CurrentWaveIndex++;
                    SpawnedInCurrentWave = 0;
                    _timer = 0f;
                }
                return 0;
            }

            _timer += deltaSeconds;
            if (currentActiveCount >= wave.MaxSimultaneousActive)
            {
                // Clamp accumulated timer while at active cap so enemies never burst on a single frame after cap frees
                if (_timer > wave.IntervalSeconds) _timer = wave.IntervalSeconds;
                return 0;
            }
            var emitted = 0;
            var active = currentActiveCount;

            while (_timer >= wave.IntervalSeconds &&
                   SpawnedInCurrentWave < wave.TotalToSpawn &&
                   active < wave.MaxSimultaneousActive &&
                   emitted < outSpawnedArchetypes.Length)
            {
                _timer -= wave.IntervalSeconds;
                outSpawnedArchetypes[emitted++] = PickWeightedArchetype();
                SpawnedInCurrentWave++;
                active++;
            }
            return emitted;
        }

        private int PickWeightedArchetype()
        {
            var roll = _rng.NextInt(0, _totalWeight);
            var acc = 0;
            for (var i = 0; i < _entries.Length; i++)
            {
                acc += _entries[i].Weight;
                if (roll < acc) return _entries[i].ArchetypeId;
            }
            return _entries[_entries.Length - 1].ArchetypeId;
        }
    }
}
