using System.Collections.Generic;

namespace Game.Adventure
{
    /// <summary>Run-owned loot snapshot, surviving a trip through the ship editor.</summary>
    public sealed class SalvageCheckpoint
    {
        public sealed class Crate
        {
            public readonly float X, Y;
            public readonly SalvageRecovery Recovery;
            public Crate(float x, float y, SalvageRecovery recovery) { X=x;Y=y;Recovery=recovery; }
        }
        private readonly List<Crate> _crates=new();
        public IReadOnlyList<Crate> Crates=>_crates;
        // An empty snapshot means all crates were collected, not "spawn another starting crate".
        public bool Exists {get;private set;}
        public float SpawnElapsed {get;private set;}
        public void Save(IEnumerable<Crate> crates,float elapsed)
        {
            _crates.Clear();_crates.AddRange(crates);SpawnElapsed=elapsed;Exists=true;
        }
        public void Reset() { _crates.Clear();SpawnElapsed=0;Exists=false; }
    }
}
