using System;
using System.Collections.Generic;
using System.Linq;
using Combat.Component.Ship;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using Combat.Unit;
using UnityEngine;
using Zenject;

namespace Combat.Helpers
{
    // Scene-owned ledger. Only actual damage and actual destruction enter the report.
    // Ship references remain local to this scene and never enter saved reports.
    public sealed class BattleTelemetry : ITickable
    {
        public sealed class Row
        {
            public int Id, Model, Kills, Skills, Interceptions;
            public UnitSide Side;
            public float Damage, Taken, Repair;
            public bool Lost;
            public Row Copy() => (Row)MemberwiseClone();
        }
        public sealed class Kill
        {
            public float Time;
            public int Killer, Victim;
        }
        public sealed class Notice
        {
            public string Kind, Detail;
            public IShip Subject, Source;
            public float Time;
        }
        private readonly Dictionary<IShip, Row> _rows = new();
        private readonly Dictionary<IShip, IShip> _lastHit = new();
        private readonly Dictionary<IShip, float> _lastHitTime = new(), _radioTime = new(), _fireTime = new();
        private readonly Queue<Notice> _notices = new();
        private readonly HashSet<IShip> _critical = new();
        private readonly List<Kill> _kills = new();
        private readonly object _gate = new();
        public float Elapsed { get; private set; }
        public bool Finished { get; private set; }
        public void Tick() { lock (_gate) if (!Finished) Elapsed += Time.deltaTime; }
        public static IShip Owner(IUnit unit)
        {
            var ship = unit as IShip ?? unit?.Type.Owner;
            for (int i = 0; i < 12 && ship?.Type.Owner != null && ship.Type.Owner != ship; i++) ship = ship.Type.Owner;
            return ship;
        }
        public static bool Friendly(IShip ship) => ship != null &&
            (ship.Type.Side == UnitSide.Player || ship.Type.Side == UnitSide.Ally);
        public Row Register(IShip ship)
        {
            if (ship == null || ship.Type.Class != UnitClass.Ship || ship.Type.Owner != null) return null;
            lock (_gate)
            {
                if (_rows.TryGetValue(ship, out var row)) return row;
                row = new Row { Id = _rows.Count + 1, Model = ship.Specification.Info.Id.Value, Side = ship.Type.Side };
                _rows.Add(ship, row); return row;
            }
        }
        public Row Get(IShip ship) { lock (_gate) return ship != null && _rows.TryGetValue(ship, out var row) ? row.Copy() : null; }
        public Row[] Rows() { lock (_gate) return _rows.Values.Select(r => r.Copy()).ToArray(); }
        public Kill[] Kills() { lock (_gate) return _kills.ToArray(); }
        public Notice Pop() { lock (_gate) return _notices.Count > 0 ? _notices.Dequeue() : null; }
        private void Notify(string kind, IShip ship, IShip source = null, string detail = null)
        {
            if (_notices.Count >= 32) _notices.Dequeue();
            _notices.Enqueue(new Notice { Kind = kind, Subject = ship, Source = source, Detail = detail, Time = Elapsed });
        }
        public void Damage(IShip victim, IUnit source, float armor, float shield)
        {
            float amount = Mathf.Max(0, armor) + Mathf.Max(0, shield);
            if (amount <= 0) return;
            lock (_gate)
            {
                if (Finished) return;
                var target = Register(victim); if (target == null) return;
                target.Taken += amount;
                var attacker = Owner(source);
                var attack = Register(attacker);
                if (attack != null && attacker != victim)
                {
                    attack.Damage += amount;
                    _lastHit[victim] = attacker; _lastHitTime[victim] = Elapsed;
                }
                else { _lastHit.Remove(victim); _lastHitTime.Remove(victim); }
                bool critical = victim.Stats.Armor.Percentage < .3f;
                bool newlyCritical = critical && _critical.Add(victim);
                if (!critical) _critical.Remove(victim);
                if (newlyCritical || !_radioTime.TryGetValue(victim, out var last) || Elapsed - last > 9)
                {
                    _radioTime[victim] = Elapsed;
                    Notify(victim.Stats.Armor.Percentage < .3f ? "critical" : "hit", victim, attacker);
                    if (Friendly(victim)) victim.Broadcast(victim.Stats.Armor.Percentage < .3f ? "舰体重创，请求掩护！" : "遭到攻击，正在应对！", new Color(.3f, .9f, 1));
                }
            }
        }
        public void Destroyed(IShip victim)
        {
            lock (_gate)
            {
                if (Finished) return;
                var row = Register(victim); if (row == null || row.Lost) return;
                row.Lost = true;
                IShip attacker = null;
                if (_lastHitTime.TryGetValue(victim, out var last) && Elapsed - last <= 30) _lastHit.TryGetValue(victim, out attacker);
                var killer = Register(attacker);
                if (killer != null) killer.Kills++;
                _kills.Add(new Kill { Time = Elapsed, Killer = killer?.Id ?? 0, Victim = row.Id });
                Notify("destroyed", victim, attacker);
                if (Friendly(attacker) && attacker.IsActive()) attacker.Broadcast("目标已击毁！", new Color(.45f, 1, .75f));
            }
        }
        public void Fired(IShip ship, IUnit target, UnitClass projectile)
        {
            ship = Owner(ship);
            lock (_gate)
            {
                if (Finished || ship == null) return;
                if (_fireTime.TryGetValue(ship, out var last) && Elapsed - last < 6) return;
                _fireTime[ship] = Elapsed; Notify("fire", ship, Owner(target), projectile == UnitClass.Missile ? "导弹" : projectile == UnitClass.EnergyBolt ? "能量武器" : projectile == UnitClass.AreaOfEffect ? "范围武器" : "武器");
            }
        }
        public void Skill(IShip ship) { lock (_gate) { if (!Finished) { var row = Register(Owner(ship)); if (row != null) row.Skills++; } } }
        public void Repair(IShip ship, float amount) { lock (_gate) { if (!Finished && amount > 0) { var row = Register(Owner(ship)); if (row != null) row.Repair += amount; } } }
        public void Intercept(IUnit source) { lock (_gate) { if (!Finished) { var row = Register(Owner(source)); if (row != null) row.Interceptions++; } } }
        public void Finish() { lock (_gate) Finished = true; }
    }
    public static class AdjutantPreferences
    {
        public const string VoiceKey = "ThreeBody.Adjutant.Voice";
        public static bool VoiceEnabled { get => PlayerPrefs.GetInt(VoiceKey, 0) != 0; set { PlayerPrefs.SetInt(VoiceKey, value ? 1 : 0); PlayerPrefs.Save(); } }
        public static bool Enabled(bool rts) => PlayerPrefs.GetInt(rts ? "ThreeBody.Adjutant.Rts" : "ThreeBody.Adjutant.Direct", 1) != 0;
        public static void Toggle(bool rts) { PlayerPrefs.SetInt(rts ? "ThreeBody.Adjutant.Rts" : "ThreeBody.Adjutant.Direct", Enabled(rts) ? 0 : 1); PlayerPrefs.Save(); }
    }
}
