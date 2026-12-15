using UnityEngine;
using UnityEngine.UI;

namespace ReUI
{
    public enum ReUIIconKind
    {
        None,
        Fleet,
        Technology,
        ShipEditor,
        Equipment,
        Missions,
        Settings,
        Battle,
        StarMap,
        Store,
        Multiplayer,
        Encyclopedia,
        Back,
        Close,
        Skills,
        Faction,
        Captain,
        Undo,
        QuickBattle,
        NextEnemy,
        Shield,
        Energy,
        Drone,
        Engine,
        Special,
        OriginalContent,
        ThreeBodyContent,
        OtherContent,
        LeftSatellite,
        RightSatellite,
        Forward,
        Story,
        Visibility,
        Resume,
        // Append only: existing prefabs serialize the preceding values as integers.
        Begin, Adventure, ExitDoor, Reload, Controls, Database, Ship, Delete,
        Sound, Music, Log, Save, Load, Info, Collapse, SystemView, GalaxyView,
        BerthBlueprint, TitanBerth, TitanPBerth,
    }

    [DisallowMultipleComponent]
    public sealed class ReUIIconGraphic : MaskableGraphic
    {
        [SerializeField] private ReUIIconKind _kind;

        public ReUIIconKind Kind
        {
            get => _kind;
            set
            {
                if (_kind == value) return;
                _kind = value;
                SetVerticesDirty();
            }
        }

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            ModernGlyph.Draw(vh, GetPixelAdjustedRect(), _kind, color, canvas ? canvas.scaleFactor : 1f);
        }

    }
}
