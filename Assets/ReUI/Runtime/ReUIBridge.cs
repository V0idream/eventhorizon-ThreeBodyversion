using System;
using UnityEngine;
using UnityEngine.UI;
using static ReUI.ReUIFlightDeck;

namespace ReUI
{
    /// <summary>Shared, canvas-space shell. The game's Selectables remain the input and business layer.</summary>
    internal static class ReUIBridge
    {
        internal static readonly Color Muted = new Color(.726f,.823f,.893f);
        internal static readonly Color Warn = new Color(1f,.69f,.64f);
        internal readonly struct Frame
        {
            internal readonly float X,Y,W,H,Gap;
            internal Frame(RectTransform view,float horizontal=.038f,float vertical=.036f)
            {
                var s=Insets(view);
                var width=Mathf.Max(1f,view.rect.width-s.x-s.z);
                var height=Mathf.Max(1f,view.rect.height-s.y-s.w);
                var dx=Mathf.Clamp(width*horizontal,14,88);
                var dy=Mathf.Clamp(height*vertical,12,52);
                X=s.x+dx;
                Y=s.y+dy;
                W=Mathf.Max(1f,width-2*dx);
                H=Mathf.Max(1f,height-2*dy);
                Gap=Mathf.Clamp(W*.012f,12,24);
            }
            internal float Top=>Y+H;
            internal float Right=>X+W;
        }

        internal static void Box(Transform item,float x,float y,float w,float h)
        {
            if(item is RectTransform rt) Place(rt,x,y,Mathf.Max(1,w),Mathf.Max(1,h),0,0,0,0);
        }

        internal static void Line(Text line)
        {
            if(!line)return;
            line.horizontalOverflow=HorizontalWrapMode.Wrap;
            line.verticalOverflow=VerticalWrapMode.Truncate;
            line.resizeTextMinSize=Mathf.Min(line.fontSize,16);
            line.supportRichText=false;
        }

        internal static void Chain(Selectable item,Selectable left,Selectable right,Selectable up,Selectable down)
        {
            if(!item)return;
            var n=item.navigation;
            if(n.mode==Navigation.Mode.None)return;
            n.mode=Navigation.Mode.Explicit;
            n.selectOnLeft=left;
            n.selectOnRight=right;
            n.selectOnUp=up;
            n.selectOnDown=down;
            item.navigation=n;
        }

        internal static Text Marker(Transform parent,string id,string caption,int size=20)
        {
            var text=Label(parent,id,caption,size,Accent,TextAnchor.MiddleLeft,FontStyle.Bold);
            Line(text);
            return text;
        }

        internal static RectTransform Rule(Transform parent,string name)
            =>Decor(parent,name,ReUIDeckMotif.Rule,Alpha(Muted,.43f)).rectTransform;

        internal static string Local(string zh,string en)
        {
            var lang=PlayerPrefs.GetString("language","");
            if(string.IsNullOrEmpty(lang))return zh; // the mod's default locale
            return lang.StartsWith("zh",StringComparison.OrdinalIgnoreCase) ||
                lang.StartsWith("Chinese",StringComparison.OrdinalIgnoreCase) || lang.Contains("中文")?zh:en;
        }

        internal static void Unlock(Transform target)
        {
            if(!target)return;
            if(target.TryGetComponent<LayoutGroup>(out var group))group.enabled=false;
            if(target.TryGetComponent<ContentSizeFitter>(out var content))content.enabled=false;
            if(target.TryGetComponent<AspectRatioFitter>(out var ratio))ratio.enabled=false;
        }

        internal static void SetActive(Transform target,bool value)
        {
            if(target&&target.gameObject.activeSelf!=value)target.gameObject.SetActive(value);
        }
    }
}
