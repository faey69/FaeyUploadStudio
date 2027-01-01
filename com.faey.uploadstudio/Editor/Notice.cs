using UnityEditor;
using UnityEngine;
using static Faey.Uploads.L10n;

namespace Faey.Uploads
{
    internal static class Notice
    {
        const float ButtonWidth = 26, Gap = 4;

        internal static (Rect box, Rect close) Split(Rect row)
        {
            var close = new Rect(row.xMax - ButtonWidth,row.y,ButtonWidth,row.height);
            row.xMax = close.xMin - Gap;
            return (row,close);
        }

        // Match Toggle Studio. The text and close button share a single layout row.
        public static bool Draw(string text, MessageType severity, bool inQueue = false)
        {
            float width = Mathf.Max(80,EditorGUIUtility.currentViewWidth - ButtonWidth - Gap - (inQueue ? 88 : 56));
            float height = Mathf.Max(40,EditorStyles.helpBox.CalcHeight(new GUIContent(text),width) + 6);
            var (box,close) = Split(EditorGUILayout.GetControlRect(false,height));
            EditorGUI.HelpBox(box,text,severity);
            var style = new GUIStyle(EditorStyles.miniButton)
            {
                alignment = TextAnchor.MiddleCenter, fixedHeight = 0, fontSize = 16,
                padding = new RectOffset(), contentOffset = Vector2.zero
            };
            return GUI.Button(close,new GUIContent("×",T("message.close.tooltip")),style);
        }
    }
}
