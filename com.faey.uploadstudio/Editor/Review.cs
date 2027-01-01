using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase.Editor.Api;
using static Faey.Uploads.L10n;

namespace Faey.Uploads
{
    internal sealed class Review : EditorWindow
    {
        TaskCompletionSource<bool> answer;
        List<(string source,string destination,string targets)> avatars;
        string platforms;
        bool creating, warningHidden, promptHidden;
        Vector2 scroll;

        internal static Task<bool> Ask(Dictionary<Row,VRCAvatar> plans,BuildTarget[] targets)
        {
            var window = CreateInstance<Review>();
            window.titleContent = new GUIContent("Faey Upload Studio");
            window.minSize = new Vector2(410,410);
            window.answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            window.platforms = Targets.Names(targets);
            window.avatars = new();
            foreach (var pair in plans)
            {
                var data = pair.Value;
                bool fresh = string.IsNullOrEmpty(data.ID);
                window.creating |= fresh;
                window.avatars.Add((pair.Key.source.name,fresh ? null : data.Name + "\n" + data.ID,
                    Targets.Names(targets.Where(t => (pair.Key.allowed & Targets.Flag(t)) != 0))));
            }
            window.ShowUtility();
            return window.answer.Task;
        }

        void OnDisable() => answer?.TrySetResult(false);
        void OnInspectorUpdate() => Repaint();

        void OnGUI()
        {
            if (answer == null) { Close(); return; }
            GUILayout.Label(T("confirm",avatars.Count,platforms),EditorStyles.wordWrappedLabel);
            if (creating && !warningHidden) warningHidden = Notice.Draw(T("warning"),MessageType.Warning);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var item in avatars)
                GUILayout.Label(item.source + "  →  " + (item.destination ?? T("new")) + "\n" + item.targets,EditorStyles.helpBox);
            EditorGUILayout.EndScrollView();
            if (!promptHidden) promptHidden = Notice.Draw(T("sdkPrompt"),MessageType.Info);
            if (EditorGUILayout.LinkButton(T("terms"))) Application.OpenURL("https://hello.vrchat.com/legal");
            using var bar = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button(T("cancel"))) { Close(); return; }
            if (GUILayout.Button(T("continue")))
            {
                answer.TrySetResult(true);
                Close();
            }
        }
    }
}
