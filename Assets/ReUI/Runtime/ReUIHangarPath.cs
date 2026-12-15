using UnityEngine;

namespace ReUI
{
    // The fleet has no gameplay clock. The camera and the
    // two centrifuges share a phase. All ship poses stay fixed in world space.
    internal static class ReUIHangarPath
    {
        private static readonly Vector3 Target=new(0,.04f,8f);

        internal readonly struct Frame
        {
            internal readonly Vector3 Eye, Focus;
            internal readonly float Fov, Bank;
            internal Frame(Vector3 eye,Vector3 focus,float fov,float bank)
            {
                Eye=eye; Focus=focus; Fov=fov; Bank=bank;
            }
        }
        internal readonly struct Ship
        {
            internal readonly Vector3 Position, Orientation;
            internal readonly float Scale;
            internal Ship(Vector3 p,Vector3 r,float scale) { Position=p; Orientation=r; Scale=scale; }
        }

        // Transit | 48 second seamless take. Coordinates are in the formation's
        // level frame (+Z along the flagship); they drive the EYE, not a mesh.
        // Look through the upper-port windows of the two rotating wheels.
        // Keep path and aperture in the SAME phase even when the player stops,
        // reverses a swipe, cancels it, or enables reduced motion.
        private readonly struct Guide
        {
            internal readonly Vector4 Rail, Lens;
            internal Guide(float x,float y,float z,float ahead,float lift,float fov,float margin,float bank)
            {
                Rail=new Vector4(x,y,z,ahead);
                Lens=new Vector4(lift,fov,margin,bank);
            }
        }
        private static readonly Guide[] Take =
        {
            new Guide(21.419856f,8.47432f,-3.72047f,0f,0.215f,39.5f,0.339f,1.24f), // 0s
            new Guide(21.2f,7.68f,2.76f,0f,0.182f,39.13f,0.339f,1.84f), // 2s
            new Guide(18.5f,6.33f,8.63f,0f,0.152f,38.96f,0.341f,1.8f), // 4s
            new Guide(13.2f,4.71f,13.25f,0f,0.117f,38.32f,0.342f,1.45f), // 6s
            new Guide(7.2f,3.51f,15.77f,0f,0.092f,36.44f,0.342f,0.95f), // 8s
            new Guide(1.84f,2.75f,15.8f,-0.12f,0.049f,36.5f,0.346f,0.38f), // 10s
            new Guide(-1.0517976f,2.8240152f,14.1604015f,-0.48f,0.012f,39.8f,0.356f,-0.32f), // 12s
            new Guide(-1.5830226f,2.4239704f,11.3425364f,-1.02f,0.105f,45.4f,0.389f,-0.88f), // 14s
            new Guide(-1.4988458f,1.9771115f,8.2585867f,-1.76431f,0.20704f,51.1f,0.41457f,-1.2f), // 16s
            new Guide(-1.2977855f,1.643127f,5.7057976f,-2.67546f,0.40251f,55.8f,0.42835f,-1.59f), // 18s
            new Guide(-1.1073402f,1.3244012f,3.1649964f,-3.56708f,0.7007f,60.1f,0.43274f,-1.68f), // 20s
            new Guide(-0.9703426f,1.0214951f,1.134867f,-4.21757f,0.69131f,63.4f,0.46845f,-1.36f), // 22s
            new Guide(-0.800967f,0.8241112f,-0.7601297f,-2.70246f,0.57893f,64.3f,0.55493f,-0.57f), // 24s
            new Guide(-1.6228586f,1.6795232f,-2.7358762f,-4.04981f,1.36521f,62.2f,0.47919f,0.28f), // 26s
            new Guide(-3.6812488f,2.198679f,-4.9881134f,-5.35215f,1.33665f,56.8f,0.42815f,1.12f), // 28s
            new Guide(-5.8652575f,2.4075654f,-7.3647527f,-4.54448f,0.6327f,52.1f,0.39053f,1.72f), // 30s
            new Guide(-6.3916257f,2.4510887f,-10.103564f,-2.9846f,-0.12226f,47.2f,0.36529f,2.12f), // 32s
            new Guide(-6.26f,2.7f,-13f,-1.72f,0.03f,41.32f,0.35f,2.43f), // 34s
            new Guide(-4.86f,3.9f,-16.55f,-0.81f,-0.08f,35.9f,0.345f,2.05f), // 36s
            new Guide(-1.34f,5.21f,-19.18f,-0.27f,-0.12f,32.41f,0.34f,1.51f), // 38s
            new Guide(3.45f,6.46f,-20.04f,0f,-0.112f,31.78f,0.333f,1.02f), // 40s
            new Guide(9f,7.42f,-18.7f,0f,-0.031f,34.31f,0.333f,0.59f), // 42s
            new Guide(14.55f,8f,-15.2f,0f,0.082f,37.2f,0.336f,0.44f), // 44s
            new Guide(18.68f,8.42f,-9.8f,0f,0.172f,38.44f,0.338f,0.67f), // 46s
        };

        // The front and rear pressure drums turn around the hull's own Z.
        // The slight periodic lead keeps the open sectors centred on the lens
        // at the crossings and makes speed continuous over the seam.
        internal static Vector4 Wheels(float phase)
        {
            float theta=Mathf.Repeat(phase,1f)*(Mathf.PI*2f);
            float lead=(1f-Mathf.Cos(theta))*(.5f*Mathf.Deg2Rad);
            float aft=-theta+10.10f*lead, fore=theta+18.65f*lead;
            return new Vector4(Mathf.Cos(aft),Mathf.Sin(aft),Mathf.Cos(fore),Mathf.Sin(fore));
        }

        internal static float NearPlane(Vector3 eye)
        {
            // The original distant near plane would shave the passing spokes.
            // Retain its depth precision outside the close pass.
            float t=Mathf.InverseLerp(6f,13f,(eye-Target).magnitude);
            return Mathf.Lerp(.063f,.75f,t*t*(3f-2f*t));
        }

        private static Vector3 World(float x, float y, float z)
        {
            const float c=.71933980034f, s=.69465837046f;
            return new Vector3(c*x+s*z, y, 8f+c*z-s*x);
        }

        internal static Frame Sample(float phase,float aspect)
        {
            // Uniform periodic cubic B-spline: position, velocity, and
            // acceleration match exactly across every join, including the wrap.
            int n=Take.Length;
            float cursor=Mathf.Repeat(phase,1f)*n;
            int k=Mathf.FloorToInt(cursor);
            float u=cursor-k, v=1f-u;
            float a=v*v*v/6f, d=u*u*u/6f;
            float b=(4f-6f*u*u+3f*u*u*u)/6f;
            float c=1f-a-b-d;
            Guide q0=Take[(k+n-1)%n],q1=Take[k%n],q2=Take[(k+1)%n],q3=Take[(k+2)%n];
            var r=q0.Rail*a+q1.Rail*b+q2.Rail*c+q3.Rail*d;
            var l=q0.Lens*a+q1.Lens*b+q2.Lens*c+q3.Lens*d;
            var eye=World(r.x,r.y,r.z);
            var aim=World(0,l.x,r.w);
            var side=Vector3.Cross(Vector3.up,aim-eye).normalized;
            float narrow=Mathf.Clamp01((1.73f-aspect)/.66f);
            float wide=Mathf.Clamp01((aspect-2.18f)/.60f);
            float fov=l.y+15f*narrow-3f*wide;
            if(aspect>3f)
                fov=2f*Mathf.Rad2Deg*Mathf.Atan(Mathf.Tan(fov*Mathf.Deg2Rad*.5f)*3f/aspect);
            float margin=l.z+.080f*narrow-.009f*wide;
            float span=(aim-eye).magnitude*Mathf.Tan(fov*(Mathf.Deg2Rad*.5f));
            var focus=aim+side*((1f-2f*margin)*Mathf.Min(2.75f,aspect)*span);
            return new Frame(eye,focus,fov,l.w);
        }

        internal static Frame WithPitch(Frame frame,float aspect,float degrees)
        {
            if(degrees==0f && aspect>=1f)return frame;
            var eye=frame.Eye;
            var focus=frame.Focus;
            if(degrees!=0f)
            {
                // Open water: pivot round the flagship. In the narrow lane the
                // camera stays on the certified rail, tilting in place. Blend
                // both behaviours so a vertical drag never swings into a hull.
                float radial=Mathf.InverseLerp(11f,19f,(Target-eye).magnitude);
                float weight=radial*radial*(3f-2f*radial);
                var pivot=Vector3.Lerp(eye,Target,weight);
                var axis=Vector3.Cross(Vector3.up,Vector3.Lerp(focus,Target,weight)-eye).normalized;
                var turn=Quaternion.AngleAxis(degrees,axis);
                eye=pivot+turn*(eye-pivot);
                focus=pivot+turn*(focus-pivot);
            }
            // Cap extreme portrait devices so the frustum stays finite and
            // the sky quad still covers the display.
            float fov=frame.Fov;
            if(aspect<1f)
                fov=Mathf.Min(110f,2f*Mathf.Rad2Deg*Mathf.Atan(Mathf.Tan(fov*Mathf.Deg2Rad*.5f)/Mathf.Max(.1f,aspect)));
            return new Frame(eye,focus,fov,frame.Bank);
        }

        internal static Ship Vessel(int index)
        {
            switch(index)
            {
                case 0: return new Ship(new Vector3(0,-.26f,8),new Vector3(-3,44,-9),1.277f);
                case 1: return new Ship(new Vector3(-5.11f,3.93f,4.54f),new Vector3(-4,46,-4),.68f);
                case 2: return new Ship(new Vector3(4.06f,5.42f,10.07f),new Vector3(-1,43,7),.72f);
                case 3: return new Ship(new Vector3(3.96f,-5.03f,5.68f),new Vector3(-3,46,-8),.60f);
                case 4: return new Ship(new Vector3(-4.05f,-5.38f,10.28f),new Vector3(-5,47,8),.65f);
                case 5: return new Ship(new Vector3(0.31f,5.40f,15.08f),new Vector3(-3,47,3),.56f);
                case 6: return new Ship(new Vector3(0.71f,5.41f,2.16f),new Vector3(-3,43,-6),.49f);
                case 7: return new Ship(new Vector3(-3.69f,3.44f,13.60f),new Vector3(-5,45,12),.45f);
                case 8: return new Ship(new Vector3(2.01f,-5.18f,2.16f),new Vector3(-5,43,6),.52f);
                case 9: return new Ship(new Vector3(-2.37f,-5.42f,3.83f),new Vector3(-3,44,-9),.44f);
                case 10: return new Ship(new Vector3(3.72f,3.90f,14.54f),new Vector3(-4,43,3),.38f);
                default: return new Ship(new Vector3(-2.14f,-1.45f,16.25f),new Vector3(-3,42,-4),.42f);
            }
        }
    }
}
