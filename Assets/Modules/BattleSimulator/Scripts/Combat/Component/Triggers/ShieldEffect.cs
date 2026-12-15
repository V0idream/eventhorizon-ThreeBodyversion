using System.Runtime.CompilerServices;
using Combat.Component.Ship;
using Combat.Component.Unit;
using Combat.Effects;
using UnityEngine;

namespace Combat.Component.Triggers
{
    public class ShieldEffect : IUnitEffect
    {
        public ShieldEffect(IEffect effect, IShip ship)
        {
            _effect=effect;_ship=ship;
            _live.Add(ship,this);
        }

        public ConditionType TriggerCondition => ConditionType.None;

        internal static void RegisterHit(IShip ship, Vector2 contact, float loss)
        {
            if (!(loss>0) || !_live.TryGetValue(ship,out var effect) || effect._trace==null) return;
            var amount = loss / Mathf.Max(1f,ship.Stats.Shield.MaxValue);
            effect._trace.Hit(contact,Mathf.Clamp01(amount*5f));
        }

        public bool TryUpdateEffect(float elapsedTime)
        {
            var strength=_ship.Features.Opacity*_ship.Stats.Shield.Percentage;
            if (EnergyShieldVisualSettings.Style==EnergyShieldVisualStyle.Modern &&
                (_trace!=null || TryCreateTrace()))
            {
                _effect.Visible=false; _effect.Life=0f;
                _trace.Show(true,strength,elapsedTime);
            }
            else
            {
                _trace?.Show(false,0f,elapsedTime);
                _effect.Visible=true;
                _effect.Life=strength;
            }
            return true;
        }

        private bool TryCreateTrace()
        {
            if (_ship.View is not UnityEngine.Component view || view==null) return false;
            var path=HullShieldTrace.ResolveHull(_ship,view.transform,1.045f);
            if (path==null) return false;
            var go=new GameObject("Rechargeable hull shield edge");
            go.transform.SetParent(view.transform,false);
            var line=go.AddComponent<LineRenderer>();
            if (view.TryGetComponent<SpriteRenderer>(out var sprite))
            {
                line.sortingLayerID=sprite.sortingLayerID;
                line.sortingOrder=sprite.sortingOrder+1;
            }
            _trace=new HullShieldTrace(line,_effect.Color);
            _trace.Build(path);
            _anchor=go;
            return true;
        }

        public bool TryInvokeEffect(ConditionType condition) => true;
        public void Dispose()
        {
            _live.Remove(_ship);
            _trace?.Dispose();
            if (_anchor!=null) UnityEngine.Object.Destroy(_anchor);
            _effect.Dispose();
        }
        private readonly IEffect _effect;
        private readonly IShip _ship;
        private HullShieldTrace _trace;
        private GameObject _anchor;
        private static readonly ConditionalWeakTable<IShip,ShieldEffect> _live=new();
    }
}

