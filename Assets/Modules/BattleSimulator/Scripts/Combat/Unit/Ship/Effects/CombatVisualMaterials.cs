using UnityEngine;
namespace Combat.Component.Ship.Effects
{
    /// <summary>Immutable shared material for colored line effects; colors belong to renderers.</summary>
    public static class CombatVisualMaterials
    {
        private static Material _line;
        private static Material _glow,_energy;
        public static Material Glow => _glow ? _glow : (_glow = new Material(Resources.Load<Shader>("ModWeaponGlow")){name="Shared soft weapon glow"});
        public static Material Energy => _energy ? _energy : (_energy = new Material(Resources.Load<Shader>("ModWeaponEnergy")){name="Shared mod weapon energy"});
        public static Material Line
        {
            get
            {
                if (_line == null) _line = new Material(Shader.Find("Sprites/Default")) { name = "Shared combat line surface" };
                return _line;
            }
        }
    }
}
