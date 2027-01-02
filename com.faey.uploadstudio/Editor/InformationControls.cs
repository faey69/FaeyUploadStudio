using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.Core;
using VRC.SDKBase.Editor.Api;
using static Faey.Uploads.L10n;

namespace Faey.Uploads
{
    public partial class StudioWindow
    {
        bool defaultsOpen, loadingStyles, stylesFailed;

        async void FetchStyles()
        {
            if (loadingStyles) return;
            loadingStyles = true;
            stylesFailed = false;
            try { await InfoPlan.LoadStyles(); }
            catch { stylesFailed = true; }
            finally { loadingStyles = false; if (this) Repaint(); }
        }

        void Defaults()
        {
            int count = Q.rows.Count(r => r.included && r.source && !r.needsId &&
                r.nameChoice?.Update != true && r.Information(r.Blueprint) == InfoMode.Defaults);
            defaultsOpen = EditorGUILayout.Foldout(defaultsOpen,T("info.defaults",count),true);
            GUILayout.Label(T("info.hint"),EditorStyles.wordWrappedMiniLabel);
            if (!defaultsOpen) return;
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            GUILayout.Label(T("info.scope"),EditorStyles.wordWrappedLabel);
            Fields(Q.defaultInfo,default);
            if (GUILayout.Button(T("info.reset")) && EditorUtility.DisplayDialog(T("info.reset"),
                T("info.resetAsk"),T("info.reset"),T("cancel")))
            {
                Q.defaultInfo = new();
                Q.Store();
                GUI.FocusControl(null);
            }
        }

        void Information(Row row,string id,bool manual = false)
        {
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            GUILayout.Label(T("info.title"),EditorStyles.boldLabel);
            int start = id == "" ? 1 : 0;
            var mode = (InfoMode)(start + EditorGUILayout.Popup((int)row.Information(id,manual)-start,
                Enumerable.Range(start,3-start).Select(i => T("info.mode" + i)).ToArray()));
            var online = row.online;
            bool known = id != "" && online.ID == id && online.AuthorId == APIUser.CurrentUser?.id;
            if (id != "")
                EditorGUILayout.HelpBox(T(mode == InfoMode.Keep ? "info.keep" : "info.replace"),
                    mode == InfoMode.Keep ? MessageType.Info : MessageType.Warning);
            if (mode == InfoMode.Custom)
            {
                if (GUILayout.Button(T("info.copy")))
                {
                    row.customInfo = Q.defaultInfo.Copy();
                    GUI.FocusControl(null);
                    Q.Store();
                }
                if (id != "")
                {
                    using var disabled = new EditorGUI.DisabledScope(!known);
                    if (GUILayout.Button(T("info.copyOnline")))
                    {
                        row.customInfo = AvatarInfo.Read(online);
                        GUI.FocusControl(null);
                        Q.Store();
                    }
                }
                Fields(row.customInfo,known ? online : default);
            }
            else if (mode == InfoMode.Defaults)
                GUILayout.Label(known ? AvatarInfo.Read(Q.defaultInfo.Apply(online)).Summary() :
                    Q.defaultInfo.Summary(),EditorStyles.wordWrappedLabel);
            else if (known)
                GUILayout.Label(AvatarInfo.Read(online).Summary(),EditorStyles.wordWrappedLabel);
            if (id != "" && !known && !manual) GUILayout.Label(T("info.fetch"),EditorStyles.wordWrappedMiniLabel);
            if (manual)
            {
                using var disabled = new EditorGUI.DisabledScope(fetching || checking != null || !Batch.ValidId(id));
                if (GUILayout.Button(T("info.manual"))) Fetch(row);
            }
            GUILayout.Label(T("info.visibility"),EditorStyles.boldLabel);
            var labels = new[] { known ? T("info.current",InfoPlan.Status(online.ReleaseStatus)) : T("info.keepAccess"),
                T("info.private"), T("info.public") };
            var access = (Visibility)(start + EditorGUILayout.Popup((int)row.Access(id,manual)-start,labels.Skip(start).ToArray()));
            if (access == Visibility.Public) EditorGUILayout.HelpBox(T("info.publicHint"),MessageType.Warning);
            if (mode != row.Information(id,manual) || access != row.Access(id,manual))
                row.SelectInfo(id,manual,mode,access);
        }

        static string Style(string label,string current,string exclude)
        {
            var choices = (InfoPlan.styles ?? new()).Select(s => s.StyleName).Where(s => s != exclude)
                .Prepend("").ToList();
            if (!choices.Contains(current)) choices.Add(current);
            return choices[EditorGUILayout.Popup(T(label),choices.IndexOf(current),
                choices.Select(s => s == "" ? T("info.none") : s).ToArray())];
        }

        void Fields(AvatarInfo info,VRCAvatar online)
        {
            if (InfoPlan.styles == null)
            {
                if (!loadingStyles && !stylesFailed && APIUser.CurrentUser != null) FetchStyles();
                if (stylesFailed) GUILayout.Label(T("info.stylesError"),EditorStyles.wordWrappedLabel);
                using var disabled = new EditorGUI.DisabledScope(loadingStyles);
                if (GUILayout.Button(T("info.styles")))
                {
                    if (APIUser.CurrentUser == null) Batch.Message = T("login");
                    else FetchStyles();
                }
            }
            info.primary = Style("info.primary",info.primary,"");
            if (info.primary == "" || info.primary == info.secondary) info.secondary = "";
            using (new EditorGUI.DisabledScope(info.primary == ""))
                info.secondary = Style("info.secondary",info.secondary,info.primary);
            GUILayout.Label(T("info.description"),EditorStyles.boldLabel);
            info.description = EditorGUILayout.TextArea(info.description,new GUIStyle(EditorStyles.textArea) { wordWrap = true },
                GUILayout.MinHeight(52));
            GUILayout.Label(T("info.tags",info.tags.Count,AvatarInfo.Limit),EditorStyles.boldLabel);
            foreach (var tag in info.tags.ToArray())
            {
                using var line = new EditorGUILayout.HorizontalScope(EditorStyles.helpBox);
                GUILayout.Label(tag,EditorStyles.wordWrappedLabel);
                if (GUILayout.Button(new GUIContent("×",T("info.remove")),GUILayout.Width(24)))
                {
                    info.tags.Remove(tag);
                    Q.Store();
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                info.draft = EditorGUILayout.TextField(info.draft ?? "");
                string tag = AvatarInfo.Normalize(info.draft);
                using var disabled = new EditorGUI.DisabledScope(!info.CanAdd(tag));
                if (GUILayout.Button(T("info.add"),GUILayout.Width(90)))
                {
                    info.tags.Add(tag);
                    info.draft = "";
                    GUI.FocusControl(null);
                    Q.Store();
                }
            }
            GUILayout.Label(T("info.warnings"),EditorStyles.boldLabel);
            GUILayout.Label(T("info.review"),EditorStyles.wordWrappedMiniLabel);
            foreach (string warning in AvatarInfo.Warnings)
            {
                bool locked = AvatarInfo.Locked(online,warning);
                using var disabled = new EditorGUI.DisabledScope(locked);
                bool current = locked || info.warnings.Contains(warning);
                bool selected = EditorGUILayout.ToggleLeft(T("info." + warning),current);
                if (selected == current) continue;
                if (selected) info.warnings.Add(warning);
                else info.warnings.Remove(warning);
            }
        }
    }
}
