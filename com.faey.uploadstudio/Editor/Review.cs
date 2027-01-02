using System.Collections.Generic;
using System.Linq;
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
        List<(string source,string uploadName,string destination,string targets,string action,string savePath,InfoPlan info)> avatars;
        string platforms;
        int replacements, changes, publishing, removals, publicTotal;
        bool confirmPublic, confirmRemoval;

        internal static string ActionKey(ThumbnailMode mode,bool fresh) => mode switch
        {
            ThumbnailMode.Custom => fresh ? "thumbnail" : "thumbnail.replaceCustom",
            ThumbnailMode.Automatic => fresh ? "thumbnail.auto" : "thumbnail.replaceAuto",
            _ => "thumbnail.keep"
        };
        bool creating, warningHidden, expanded;
        internal const string AgreementPath =
            "Packages/com.vrchat.base/Editor/VRCSDK/Dependencies/VRChat/VRCCopyrightAgreement.cs";

        internal static void ConsentInfo(ref bool open)
        {
            open = EditorGUILayout.Foldout(open,T("rights.title"),true);
            if (!open) return;
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            GUILayout.Label(T("rights.original"),EditorStyles.boldLabel);
            GUILayout.Label(VRCCopyrightAgreement.AgreementText,EditorStyles.wordWrappedLabel);
            if (EditorGUILayout.LinkButton(T("rights.source")))
            {
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(AgreementPath);
                if (script)
                {
                    int line = System.Array.FindIndex(script.text.Split('\n'),l => l.Contains("string AgreementText"));
                    AssetDatabase.OpenAsset(script,line + 1);
                }
                else EditorUtility.DisplayDialog(T("rights.title"),AgreementPath,T("cancel"));
            }
            GUILayout.Label(T("rights.session"),EditorStyles.wordWrappedLabel);
            if (EditorGUILayout.LinkButton(T("rights.release")))
                Application.OpenURL("https://creators.vrchat.com/releases/release-3-8-0/#:~:text=The%20modal%20only%20appears");
            GUILayout.Label(T("rights.view"),EditorStyles.boldLabel);
            GUILayout.Label(T("rights.reason"),EditorStyles.wordWrappedLabel);
            if (EditorGUILayout.LinkButton(T("rights.api"))) Application.OpenURL("https://creators.vrchat.com/sdk/public-sdk-api/");
            if (EditorGUILayout.LinkButton(T("terms"))) Application.OpenURL("https://hello.vrchat.com/legal");
        }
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
                if (!fresh && item.info.Changed) window.changes++;
                if (item.info.release == "public") window.publicTotal++;
                if (item.info.Publishing) window.publishing++;
                if (item.info.Removed != "") window.removals++;
                window.avatars.Add((pair.Key.source.name,item.uploadName,fresh ? null : data.Name + "\n" + data.ID,
                    Targets.Names(targets.Where(t => (pair.Key.allowed & Targets.Flag(t)) != 0)),ActionKey(mode,fresh),
                    item.saveNewId ? AssetDatabase.GetAssetPath(pair.Key.source) : null,item.info));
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
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (creating && !warningHidden) warningHidden = Notice.Draw(T("warning"),MessageType.Warning);
            if (replacements > 0) EditorGUILayout.HelpBox(T("thumbnail.warning",replacements),MessageType.Warning);
            if (publicTotal > 0) EditorGUILayout.HelpBox(T("info.publicTotal",publicTotal),MessageType.Warning);
            if (changes > 0) EditorGUILayout.HelpBox(T("info.changes",changes),MessageType.Warning);
            EditorGUILayout.HelpBox(T("info.review"),MessageType.Info);
            foreach (var item in avatars)
            {
                var info = item.info;
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                GUILayout.Label(item.source + "  →  " + (item.destination ?? T("new") + " · " + item.uploadName) + "\n" + item.targets + "\n" + T(item.action) +
                    (item.savePath == null ? "" : "\n" + T("prefab.review",item.savePath)),EditorStyles.wordWrappedLabel);
                if (item.destination != null && info.Changed)
                    GUILayout.Label(T("info.before",InfoPlan.Status(info.oldVisibility)) + "\n" +
                        info.before.Summary(),EditorStyles.wordWrappedMiniLabel);
                GUILayout.Label(info.Summary,EditorStyles.wordWrappedLabel);
                if (info.BlankOnCreation)
                    GUILayout.Label(T("info.blank"),EditorStyles.wordWrappedMiniLabel);
                if (info.Publishing) EditorGUILayout.HelpBox(T("info.publicHint"),MessageType.Warning);
                if (info.Removed != "") EditorGUILayout.HelpBox(T("info.removed",info.Removed),MessageType.Warning);
            }
            if (publishing > 0) confirmPublic = EditorGUILayout.ToggleLeft(T("info.publish",publishing),confirmPublic);
            if (removals > 0) confirmRemoval = EditorGUILayout.ToggleLeft(T("info.removeConfirm",removals),confirmRemoval);
            ConsentInfo(ref expanded);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.HelpBox(T("sdkPrompt"),MessageType.Info);
            using var bar = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button(T("cancel"))) { Close(); return; }
            using var disabled = new EditorGUI.DisabledScope(publishing > 0 && !confirmPublic || removals > 0 && !confirmRemoval);
            if (GUILayout.Button(T("continue")))
            {
                answer.TrySetResult(true);
                Close();
            }
        }
    }
}
