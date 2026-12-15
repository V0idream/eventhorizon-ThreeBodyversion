namespace Services.Audio
{
    // Scoped by combat scene: disposal of a retiring scene cannot clear a newer scene.
    public static class BattleScoreInput
    {
        private static object _owner;
        public static int? FactionId { get; private set; }

        public static void Begin(object owner)
        {
            if (owner == null) throw new System.ArgumentNullException(nameof(owner));
            _owner = owner;
            FactionId = null;
        }

        public static void Publish(object owner, int? factionId)
        {
            if (_owner != null && object.ReferenceEquals(owner, _owner)) FactionId = factionId;
        }

        public static void End(object owner)
        {
            if (_owner == null || !object.ReferenceEquals(owner, _owner)) return;
            _owner = null;
            FactionId = null;
        }
    }

    public sealed class BattleScoreRoute
    {
        // null=quiet/hold while deployment settles; empty=original bundled combat BGM.
        public const string Legacy = "";
        private const float QuietGraceSeconds = 0.95f;
        private float _emptyTime;
        public void Reset() => _emptyTime = 0f;

        public string Select(int? factionId, float elapsed)
        {
            if (factionId.HasValue)
            {
                _emptyTime = 0f;
                return TrackKey(factionId.Value);
            }

            if (elapsed > 0f) _emptyTime += elapsed;
            return _emptyTime >= QuietGraceSeconds ? Legacy : null;
        }

        public static string TrackKey(int id)
        {
            switch (id)
            {
                case 21: return "earth";
                case 22: return "trisolaris";
                case 23: return "singer";
                case 24: return "zeroer";
                case 25: return "edge";
                case 27: return "four_dimensional";
                default: return Legacy;
            }
        }
    }
}
