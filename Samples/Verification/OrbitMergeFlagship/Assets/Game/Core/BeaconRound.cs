namespace Game.Core
{
    public interface IBeaconSession
    {
        BeaconRound Round { get; }
        bool Paused { get; }
        void Start(System.Action<string> render);
        void TogglePause();
        void Stop();
        bool Tap(int cell);
    }

    // A moving signal. Each hit shortens the next deadline by a quarter second.
    public sealed class BeaconRound
    {
        private static readonly int[] Route = { 0, 1, 2, 3, 7, 11, 15, 14, 13, 12, 8, 4, 5, 6, 10, 9 };
        private int _step;
        public int Hits { get; private set; }
        public int Lives { get; private set; } = 3;
        public float Deadline => 4f - Hits * .25f;
        public bool Won => Hits == 8;
        public bool Finished => Won || Lives == 0;
        public int this[int cell] => Finished ? 0 : Route[_step] == cell ? 1 : Route[_step + 1] == cell ? 2 : 0;

        public bool Advance(int? tap)
        {
            if (Finished || tap < 0 || tap >= 16) return false;
            if (tap == Route[_step]) Hits++;
            else Lives--;
            _step++;
            return true;
        }
    }
}
