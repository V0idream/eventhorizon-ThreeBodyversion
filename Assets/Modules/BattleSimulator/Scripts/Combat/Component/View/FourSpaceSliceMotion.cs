using System;
namespace Combat.Component.View
{
    // Presentation clock only. No body translation, rotation, shake or echo.
    internal sealed class FourSpaceSliceMotion
    {
        internal readonly struct Cut
        {
            internal Cut(float sweep,float strength,float pulse)
            { Sweep=sweep; Strength=strength; Pulse=pulse; }
            internal readonly float Sweep, Strength, Pulse;
        }
        internal static bool AppliesTo(int hull,int faction) => faction==27 && hull>=11050 && hull<=11054;

        private readonly bool _quiet;
        private readonly double _period;
        private double _phase;
        private float _contact=1, _amplitude;

        internal FourSpaceSliceMotion(int hull,bool quiet,int instance=0)
        {
            _quiet=quiet;
            var seed=unchecked((uint)(instance*1664525+hull*1013904223));
            _period=4.55+.012*((seed>>7)&31);
            _phase=((seed>>5)&127)/128.0;
        }

        private static float Ease(float x)
        {
            x=Math.Max(0f,Math.Min(1f,x));
            return x*x*(3f-2f*x);
        }

        internal Cut Step(float delta,float heading,int hit)
        {
            // Lower motion is a stationary, faint prismatic contour. Never
            // use ship heading for oscillation or hit energy for camera shake.
            if (_quiet) return new Cut(.19f,.47f,0);
            if (!(delta>=0) || float.IsInfinity(delta)) delta=0;
            delta=Math.Min(.1f,delta);
            _phase=(_phase+delta/_period)%1.0;
            _contact=Math.Min(1f,_contact+delta);
            if (hit>0 && _contact>=.7f)
            {
                _amplitude=hit>1 ? .10f : .045f;
                _contact=0f;
            }
            float pulse=_amplitude*Ease(_contact/.16f)*(1f-Ease((_contact-.16f)/.46f));
            float t=(float)_phase;
            // A single stern-to-bow sweep. At wrap both sides are invisible.
            float sweep=2.54f*(t+.021f*(float)Math.Sin(_phase*2*Math.PI)) - 1.27f;
            float strength=Ease((Math.Min(t,1f-t) - .025f)/.135f);
            return new Cut(sweep,strength,pulse);
        }
    }
}
