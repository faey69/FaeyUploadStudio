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
        List<(string source,string destination,string targets,string action,string savePath)> avatars;
        string platforms;
        int replacements;

        internal static string ActionKey(ThumbnailMode mode,bool fresh) => mode switch
        {
            ThumbnailMode.Custom => fresh ? "thumbnail" : "thumbnail.replaceCustom",
            ThumbnailMode.Automatic => fresh ? "thumbnail.auto" : "thumbnail.replaceAuto",
            _ => "thumbnail.keep"
        };
        bool creating, warningHidden, promptHidden;
        Vector2 scroll;

        internal static Task<bool> Ask(Dictionary<Row,VRCAvatar> plans,PlatformPlan plan)
        {
            var window = CreateInstance<Review>();
            window.titleContent = new GUIContent("Faey Upload Studio");
            window.minSize = new Vector2(410,410);
            window.answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var targets = plan.targets;
            window.platforms = Targets.Names(targets);
            window.avatars = new();
            foreach (var pair in plans)
            {
                var data = pair.Value;
                bool fresh = string.IsNullOrEmpty(data.ID);
                var item = plan.items.Single(i => i.key == pair.Key.key);
                var mode = item.thumbnail;
                if (!fresh && mode != ThumbnailMode.Keep) window.replacements++;
                window.creating |= fresh;
                window.avatars.Add((pair.Key.source.name,fresh ? null : data.Name + "\n" + data.ID,
                    Targets.Names(targets.Where(t => (pair.Key.allowed & Targets.Flag(t)) != 0)),ActionKey(mode,fresh),
                    item.saveNewId ? AssetDatabase.GetAssetPath(pair.Key.source) : null));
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
            if (replacements > 0) EditorGUILayout.HelpBox(T("thumbnail.warning",replacements),MessageType.Warning);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var item in avatars)
                GUILayout.Label(item.source + "  →  " + (item.destination ?? T("new")) + "\n" + item.targets + "\n" + T(item.action) +
                    (item.savePath == null ? "" : "\n" + T("prefab.review",item.savePath)),EditorStyles.helpBox);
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
