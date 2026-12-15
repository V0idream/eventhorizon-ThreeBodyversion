namespace Game.Adventure
{
    public enum ExpeditionPhase { Departure, Combat, Refit, Promotion, Flagship, Finished }

    /// <summary>Run-local checkpoint, independent of CombatScene and its UI.</summary>
    public sealed class ExpeditionProgress
    {
        public const int SectorCount = 4;
        public ExpeditionPhase Phase { get; private set; }
        public int Sector { get; private set; }
        public int Salvage { get; private set; }
        public int RefitSector { get; private set; }

        public void BeginSector()
        {
            if (Phase != ExpeditionPhase.Departure && Phase != ExpeditionPhase.Promotion) return;
            Sector++;
            Phase = Sector > SectorCount ? ExpeditionPhase.Flagship : ExpeditionPhase.Combat;
        }
        public void AddSalvage(int amount) { if (amount > 0) Salvage += amount; }
        public bool CompleteSector()
        {
            if (Phase != ExpeditionPhase.Combat) return false;
            Phase = ExpeditionPhase.Refit;
            return true;
        }
        public bool ChooseRefit()
        {
            if (Phase != ExpeditionPhase.Refit || RefitSector == Sector) return false;
            RefitSector = Sector;
            Phase = ExpeditionPhase.Promotion;
            return true;
        }
        public void EnterFlagship() { Phase = ExpeditionPhase.Flagship; }
        public void Finish() { Phase = ExpeditionPhase.Finished; }
    }
}
