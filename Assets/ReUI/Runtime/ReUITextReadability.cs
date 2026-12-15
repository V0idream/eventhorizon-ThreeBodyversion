using UnityEngine;
using UnityEngine.UI;

namespace ReUI
{
    /// <summary>Keep localized UGUI text independent of platform font fallbacks and tiny best-fit sizes.</summary>
    public static class ReUITextReadability
    {
        private static Font _font;
        public static Font BodyFont => _font != null ? _font : (_font=Resources.Load<Font>("UI/Fonts/NotoSansCJKsc-Regular"));
        public static void Apply(Canvas canvas)
        {
            if(canvas==null || canvas.renderMode==RenderMode.WorldSpace)return;
            foreach(var label in canvas.GetComponentsInChildren<Text>(true))
            {
                var guard=label.GetComponent<ReUIReadableLabel>();
                if(guard==null)guard=label.gameObject.AddComponent<ReUIReadableLabel>();
                guard.Refresh();
            }
        }
        internal static bool HasCjk(string value)
        {
            if(value==null)return false;
            foreach(var c in value)if(c>='\u2e80'&&c<='\ud7af')return true;
            return false;
        }
    }

    [DisallowMultipleComponent]
    public sealed class ReUIReadableLabel : MonoBehaviour
    {
        private Text _label;
        private string _previous;
        private Font _previousFont;
        private bool _previousFit;
        private int _previousSize;
        private void OnEnable(){Refresh();}
        private void LateUpdate()
        {
            if(_label==null || _previous!=_label.text || _previousFont!=_label.font || _previousFit!=_label.resizeTextForBestFit || _previousSize!=_label.fontSize)Refresh();
        }
        public void Refresh()
        {
            if(_label==null)_label=GetComponent<Text>();
            if(_label==null)return;
            if((ReUITextReadability.HasCjk(_label.text) || GetComponentInParent<ShipEditor.UI.ComponentItem>()!=null) && ReUITextReadability.BodyFont!=null)
                _label.font=ReUITextReadability.BodyFont;
            // Best-fit uses a constrained rectangle, but a layout's preferred height must
            // first measure the full-size text. Combining the two can shrink rows to 2px.
            var layout=transform.parent!=null?transform.parent.GetComponent<HorizontalOrVerticalLayoutGroup>():null;
            var element=GetComponent<LayoutElement>();
            if(layout!=null && layout.childControlHeight && (element==null || !element.ignoreLayout))
            {
                _label.resizeTextForBestFit=false;
                _label.verticalOverflow=VerticalWrapMode.Overflow;
            }
            else if(_label.resizeTextForBestFit)
                _label.resizeTextMinSize=Mathf.Min(_label.resizeTextMaxSize,Mathf.Max(18,_label.resizeTextMinSize));
            _previous=_label.text;_previousFont=_label.font;_previousFit=_label.resizeTextForBestFit;_previousSize=_label.fontSize;
        }
    }
}
