using System;
using System.Windows.Threading;

namespace VectoNotch
{
    /// <summary>One countdown and one stopwatch. Uses wall time, so sleep or lag never makes them drift.</summary>
    internal sealed class TimerService
    {
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        DateTime endsAt, watchStart;
        TimeSpan left = TimeSpan.FromMinutes(5), watchBase;

        public TimeSpan Length = TimeSpan.FromMinutes(5);
        public bool Running, WatchRunning;
        public event Action Tick, Finished;

        public TimerService() { tick.Tick += delegate { OnTick(); }; }

        public TimeSpan Left { get { return Running ? endsAt - DateTime.UtcNow : left; } }
        public double Part { get { return Length.TotalSeconds <= 0 ? 0 : Math.Max(0, Math.Min(1, Left.TotalSeconds / Length.TotalSeconds)); } }
        public TimeSpan Watch { get { return watchBase + (WatchRunning ? DateTime.UtcNow - watchStart : TimeSpan.Zero); } }

        public void Set(TimeSpan t)
        {
            if (t < TimeSpan.FromMinutes(1)) t = TimeSpan.FromMinutes(1);
            if (t > TimeSpan.FromHours(12)) t = TimeSpan.FromHours(12);
            Running = false;
            Length = left = t;
            Update();
        }

        /// <summary>A minute more or less. A running countdown keeps running.</summary>
        public void Add(TimeSpan t)
        {
            if (!Running) { Set(Length + t); return; }
            var rest = Left + t;
            if (rest < TimeSpan.FromSeconds(1) || rest > TimeSpan.FromHours(12)) return;
            endsAt += t;
            Length = Length + t < rest ? rest : Length + t;
            Update();
        }

        public void Toggle()
        {
            if (Running) { left = Left; Running = false; }
            else
            {
                if (left <= TimeSpan.Zero) left = Length;
                endsAt = DateTime.UtcNow + left;
                Running = true;
            }
            Update();
        }

        public void Reset() { Running = false; left = Length; Update(); }

        public void ToggleWatch()
        {
            if (WatchRunning) { watchBase = Watch; WatchRunning = false; }
            else { watchStart = DateTime.UtcNow; WatchRunning = true; }
            Update();
        }

        public void ResetWatch() { WatchRunning = false; watchBase = TimeSpan.Zero; Update(); }

        void Update()
        {
            tick.IsEnabled = Running || WatchRunning;
            if (Tick != null) Tick();
        }

        void OnTick()
        {
            if (Running && Left <= TimeSpan.Zero)
            {
                Running = false;
                left = Length;
                Update();
                if (Finished != null) Finished();
                return;
            }
            if (Tick != null) Tick();
        }
    }
}
