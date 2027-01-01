using System;
using System.Collections.Generic;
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
        List<(string source,string destination,bool sale)> avatars;
        bool creating, warningHidden, promptHidden;
        Vector2 scroll;

        internal static Task<bool> Ask(Dictionary<Row,VRCAvatar> plans)
        {
            var window = CreateInstance<Review>();
            window.titleContent = new GUIContent("Faey Upload Studio");
            window.minSize = new Vector2(410,410);
            window.answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            window.avatars = new();
            foreach (var pair in plans)
            {
                var data = pair.Value;
                bool fresh = string.IsNullOrEmpty(data.ID);
                window.creating |= fresh;
                window.avatars.Add((pair.Key.source.name,fresh ? null : data.Name + "\n" + data.ID,data.Lock));
            }
            window.ShowUtility();
            return window.answer.Task;
        }

        void OnDisable() => answer?.TrySetResult(false);
        void OnInspectorUpdate() => Repaint();

        void OnGUI()
        {
            if (answer == null) { Close(); return; }
            GUILayout.Label(T("confirm",avatars.Count,EditorUserBuildSettings.activeBuildTarget),EditorStyles.wordWrappedLabel);
            if (creating && !warningHidden) warningHidden = Notice.Draw(T("warning"),MessageType.Warning);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var item in avatars)
                GUILayout.Label(item.source + "  →  " + (item.destination ?? T("new")) +
                    (item.sale ? "\n" + T("sale") : ""),EditorStyles.helpBox);
            EditorGUILayout.EndScrollView();
            if (!promptHidden) promptHidden = Notice.Draw(T("sdkPrompt"),MessageType.Info);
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
