using System;

namespace Gui.Quests
{
    internal enum CutResult { Completed, Skipped, Fallback, Cancelled, ReadStill }

    // The media backend may signal the same terminal edge more than once, including on Stop().
    // No game state is stored here. The presenter closes first, then relays one terminal result.
    internal sealed class CutTimeline
    {
        internal const double DockSeconds = 260d / 24;
        private readonly bool _film;
        private readonly double _length;
        private readonly Action<CutResult> _finished;
        private double _waiting;
        private bool _userPause, _background, _lostFocus;
        internal double Time { get; private set; }
        internal bool Started { get; private set; }
        internal bool Ended { get; private set; }
        internal bool Paused => _userPause || _background || _lostFocus;
        internal bool UserPaused => _userPause;
        internal CutTimeline(bool film, double length, Action<CutResult> finished)
        {
            _film = film; _length = length; _finished = finished; Started = !film;
        }

        internal void UserPause(bool value) => _userPause = value;
        internal void Background(bool value) => _background = value;
        internal void LostFocus(bool value) => _lostFocus = value;

        internal void Step(double deltaSeconds, bool hasTexture = false, double mediaTime = 0)
        {
            if (Ended || Paused || double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0)
                return;
            if (!_film)
            {
                Time = Math.Min(_length, Time + deltaSeconds);
                if (Time >= _length - 1e-7) Finish(CutResult.Completed);
                return;
            }
            if (hasTexture && !double.IsNaN(mediaTime) && !double.IsInfinity(mediaTime) &&
                mediaTime > Time + 0.0001)
            {
                Started = true;
                Time = mediaTime;
                _waiting = 0;
            }
            else _waiting += deltaSeconds;
            // Platforms differ in whether the final decoded frame produces a loop event.
            if (Started && Time >= _length - 0.09 && _waiting >= 0.6) Finish(CutResult.Completed);
            else if (_waiting >= (Started ? 4.0 : 7.0)) Finish(CutResult.Fallback);
        }

        internal void MediaEnded()
        {
            if (!Ended) Finish(Started && Time >= _length - 0.5 ? CutResult.Completed : CutResult.Fallback);
        }

        internal void Finish(CutResult result)
        {
            if (Ended) return;
            Ended = true;
            _finished?.Invoke(result);
        }
    }

    // Absolute-time tracks make seeking deterministic; reduced motion keeps the same dialogue timing.
    internal readonly struct HarborShot
    {
        internal readonly float Pan, Station, Near, Beacon, Scan;
        internal readonly int Cue;
        internal HarborShot(double t, bool quiet)
        {
            var time = (float)Math.Max(0, Math.Min(CutTimeline.DockSeconds, t));
            Cue = t + 1e-7 < 87d/24 ? 0 : t + 1e-7 < 152d/24 ? 1 : 2;
            var progress = time / (float)CutTimeline.DockSeconds;
            Pan = quiet ? .57f : progress;
            Station = quiet ? .8f : Smooth(time / 7.8f);
            Near = quiet ? 1f : Smooth((time + .4f) / 4.8f);
            Beacon = quiet ? .65f : Smooth((time - 4.8f) / 1.3f) * (1f - .82f * Smooth((time - 6.1f) / 2.1f));
            Scan = quiet ? 0 : Smooth((time - 4.9f) / 2.5f);
        }
        private static float Smooth(float value)
        {
            if (value <= 0) return 0;
            if (value >= 1) return 1;
            return value * value * (3f - 2f * value);
        }
    }
}
