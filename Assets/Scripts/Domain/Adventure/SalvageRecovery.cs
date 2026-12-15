using UnityEngine;

namespace Game.Adventure
{
    /// <summary>A latched tractor acquisition survives brief fly-bys and only pays once.</summary>
    public sealed class SalvageRecovery
    {
        public bool Acquired { get; private set; }
        public bool Collected { get; private set; }
        public float Progress { get; private set; }
        public bool Tick(float distance, float acquireRange, float elapsed)
        {
            if (Collected) return false;
            if (distance <= acquireRange) Acquired = true;
            if (!Acquired) return false;
            Progress = Mathf.Clamp01(Progress + Mathf.Max(0, elapsed) / 1.2f);
            if (Progress < 1) return false;
            Collected = true;
            return true;
        }
    }
}
