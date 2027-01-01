using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDKBase.Editor.Api;
using static Faey.Uploads.L10n;

namespace Faey.Uploads
{
    internal sealed class Review : EditorWindow
    {
        TaskCompletionSource<bool> answer;
        List<string> avatars;
        string agreement;
        bool creating;
        Vector2 scroll;

        internal static Task<bool> Ask(Dictionary<Row,VRCAvatar> plans)
        {
            var window = CreateInstance<Review>();
            window.titleContent = new GUIContent("Faey Upload Studio");
            window.minSize = new Vector2(410,410);
            window.answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            window.agreement = VRCCopyrightAgreement.AgreementText;
            window.avatars = new();
            foreach (var pair in plans)
            {
                var data = pair.Value;
                bool fresh = string.IsNullOrEmpty(data.ID);
                window.creating |= fresh;
                window.avatars.Add(pair.Key.source.name + "  →  " +
                    (fresh ? T("new") : data.Name + "\n" + data.ID) + (data.Lock ? "\n" + T("sale") : ""));
            }
            window.ShowUtility();
            return window.answer.Task;
        }

        void OnDisable() => answer?.TrySetResult(false);

        void OnGUI()
        {
            if (answer == null) { Close(); return; }
            GUILayout.Label(T("confirm",avatars.Count,EditorUserBuildSettings.activeBuildTarget),EditorStyles.wordWrappedLabel);
            if (creating) EditorGUILayout.HelpBox(T("warning"),MessageType.Warning);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (string line in avatars) GUILayout.Label(line,EditorStyles.helpBox);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.HelpBox(agreement,MessageType.Info);
            using var bar = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button(T("cancel"))) { Close(); return; }
            if (GUILayout.Button(T("agree")))
            {
                answer.TrySetResult(agreement == VRCCopyrightAgreement.AgreementText);
                Close();
            }
        }

        // Use the installed SDK's per-content request and session tracking only after explicit review.
        internal static async Task Record(string id)
        {
            var method = typeof(VRCCopyrightAgreement).GetMethod("Agree",BindingFlags.Static | BindingFlags.NonPublic |
                BindingFlags.Public,null,new[] { typeof(string) },null);
            if (string.IsNullOrEmpty(id) || method?.ReturnType != typeof(Task<bool>) ||
                !await (Task<bool>)method.Invoke(null,new object[] { id })) throw new InvalidOperationException(T("consent"));
        }
    }
}
