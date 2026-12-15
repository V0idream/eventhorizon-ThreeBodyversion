using System;
using Combat.Unit.HitPoints;

namespace Combat.Component.Stats
{
    // A life belongs to one instantiated ship, not to its faction or blueprint.
    // Only damage actually paid by the armor pool counts. Death is never undone.
    internal sealed class FactionDoctrine
    {
        internal enum Signal { None, Anchor, Restored, Broken }
        internal readonly int Faction;
        internal bool Anchored => Faction == 24 && _remaining > 0;
        internal bool Retaliates => Faction != 24;
        internal int Effect => Faction == 21 ? 922 : Faction == 22 ? 923 : Faction == 23 ? 924 : 926;
        internal float Power => Faction == 21 ? 0 : Faction == 22 ? 340 : Faction == 23 ? 15500 : 2500;
        internal float Range => Faction == 21 ? 350 : Faction == 22 ? 320 : Faction == 23 ? 480 : 190;
        internal float Cooldown => _cooldown;

        private float _remaining, _cooldown, _window, _lost, _before, _followup;
        private float _pulse;
        private Signal _signal;
        private FactionDoctrine(int faction) { Faction = faction; }

        internal static FactionDoctrine Create(int faction, int hull)
        {
            switch (faction)
            {
                case 21: if (hull == 163 || hull == 164 || hull == 165 || hull == 94008 || hull == 94000) break; return null;
                case 22: if (hull == 114514 || (hull >= 1145140 && hull <= 1145142) || hull == 1145148 || hull == 1145149) break; return null;
                case 23: if ((hull >= 11001 && hull <= 11004) || hull == 11009) break; return null;
                case 25: if (hull >= 11020 && hull <= 11024) break; return null;
                case 24: if (hull >= 11030 && hull <= 11034) break; return null;
                default: return null;
            }
            return new FactionDoctrine(faction);
        }

        private void Finish(Signal result)
        {
            _remaining = _lost = _followup = _before = _window = 0;
            _cooldown = 10;
            _signal = result;
        }

        // An enemy drain or true hit can close a window even between physics steps.
        internal void DetectBreak(IResourcePoints armor, IResourcePoints battery, float loss, bool trueHit)
        {
            if (_remaining <= 0) return;
            _followup += Math.Max(0, loss);
            if (armor.Value <= 0 || trueHit || battery.Percentage < .10f ||
                (Faction == 24 && _followup + .00001f >= armor.MaxValue * .10f))
                Finish(Signal.Broken);
        }

        // Returns true only for a paid retaliatory action. If an existing effect,
        // invulnerability or a fresh transit rejects it, RejectReply refunds it.
        internal bool Receive(IResourcePoints armor, IResourcePoints battery, float loss, bool trueHit)
        {
            if (_remaining > 0)
            {
                DetectBreak(armor, battery, loss, trueHit);
                return false;
            }
            if (_cooldown > 0 || loss <= 0 || armor.Value <= 0 || !battery.Exists || !armor.Exists) return false;
            if (trueHit && !Retaliates) { _window = _lost = 0; return false; }
            if (_window <= 0)
            {
                _window = 3;
                _lost = 0;
                _before = Math.Min(armor.MaxValue, armor.Value + loss);
            }
            _lost += loss;
            var trigger = Faction == 21 ? .08f : Faction == 22 ? .07f : .06f;
            if (_lost + .00001f < trigger * armor.MaxValue) return false;
            _lost = _window = 0;
            var spend = Cost * battery.MaxValue;
            if ((!Retaliates && battery.Value < spend + .1f * battery.MaxValue) || !battery.TryGet(spend)) return false;
            if (Retaliates)
            {
                _cooldown = Faction == 21 ? 12 : Faction == 22 ? 11 : 10;
                return true;
            }
            _remaining = 2.5f;
            _followup = 0;
            _signal = Signal.Anchor;
            _pulse = .78f;
            return false;
        }

        private float Cost => Faction == 21 ? .04f : Faction == 22 ? .06f : Faction == 24 ? .20f : .08f;

        internal void RejectReply(IResourcePoints battery)
        {
            battery.Get(-Cost * battery.MaxValue);
            _cooldown = 0;
        }

        internal void Advance(IResourcePoints armor, IResourcePoints battery, float seconds)
        {
            if (seconds <= 0) return;
            _cooldown = Math.Max(0, _cooldown - seconds);
            _window = Math.Max(0, _window - seconds);
            if (_remaining <= 0) return;
            float step = Math.Min(_remaining, seconds);
            if (armor.Value <= 0 || battery.Percentage < .10f)
            {
                Finish(Signal.Broken);
                return;
            }
            _remaining -= step;
            if (_remaining <= 0)
            {
                float recover = Math.Min(.15f * armor.MaxValue, _before - armor.Value);
                if (recover > 0) armor.Get(-recover);
                Finish(Signal.Restored);
                return;
            }
            _pulse -= step;
            if (_pulse <= 0) { _pulse = .78f; _signal = Signal.Anchor; }
        }

        internal Signal ReadSignal()
        {
            var result = _signal;
            _signal = Signal.None;
            return result;
        }
    }
}
