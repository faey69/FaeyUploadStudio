using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using VRC.Core;
using VRC.SDKBase.Editor.Api;
using static Faey.Uploads.L10n;

namespace Faey.Uploads
{
    internal sealed class NameCheck : EditorWindow
    {
        internal readonly struct Online
        {
            public readonly string id, name, url;
            public Online(string id,string name,string url = null)
            { this.id = id; this.name = name; this.url = url; }
        }

        // Same signed-in collection, filters and pagination as SDK Content Manager.
        static async Task<Online[]> Page(int offset,CancellationToken token)
        {
            var result = new TaskCompletionSource<Online[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            ApiAvatar.FetchList((avatars,_) =>
            {
                try
                {
                    result.TrySetResult(avatars.Select(a => new Online(a.id,a.name,a.thumbnailImageUrl)).ToArray());
                }
                catch (Exception e) { result.TrySetException(e); }
            },_ => result.TrySetException(new Exception(T("names.unavailable"))),
                ApiAvatar.Owner.Mine,ApiAvatar.ReleaseStatus.All,null,20,offset,
                ApiAvatar.SortHeading.None,ApiAvatar.SortOrder.Descending,null,null,true,false,null,false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            using var registration = timeout.Token.Register(() => result.TrySetCanceled());
            try { return await result.Task; }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            { throw new TimeoutException(); }
        }

        internal static async Task<List<Online>> Collect(Func<int,Task<Online[]>> page,Func<bool> valid)
        {
            var all = new List<Online>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (valid())
            {
                var next = await page(all.Count);
                if (!valid()) break;
                if (next.Length == 0) return all;
                foreach (var entry in next)
                {
                    // A changing or repeated page is not a complete inventory.
                    if (!Batch.ValidId(entry.id) || !ids.Add(entry.id)) throw new Exception(T("names.unavailable"));
                    all.Add(entry);
                }
            }
            throw new OperationCanceledException();
        }

        internal sealed class Choice
        {
            public const string Skip = "skip";
            public readonly Row row;
            public readonly string owner, source, upload, prefab;
            public readonly Online[] matches;
            // null = unresolved, empty = deliberate new creation, otherwise skip or a chosen ID.
            public string decision;
            public bool Update => !string.IsNullOrEmpty(decision) && decision != Skip;

            static string PrefabName(GameObject target)
            {
                string path = EditorUtility.IsPersistent(target) ? AssetDatabase.GetAssetPath(target) :
                    PrefabUtility.IsAnyPrefabInstanceRoot(target) ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(target) : null;
                return string.IsNullOrEmpty(path) ? "" : System.IO.Path.GetFileNameWithoutExtension(path);
            }

            public Choice(Row row,string owner,IEnumerable<Online> all)
            {
                this.row = row;
                this.owner = owner;
                source = row.source.name;
                upload = row.UploadName;
                prefab = PrefabName(row.source);
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    { source.Trim(),upload.Trim(),prefab.Trim() };
                names.Remove("");
                matches = all.Where(a => names.Contains(a.name?.Trim())).OrderBy(a => a.id,StringComparer.Ordinal).ToArray();
                var old = row.nameChoice;
                if (old != null && old.Valid(owner) && old.matches.Select(a => (a.id,a.name))
                    .SequenceEqual(matches.Select(a => (a.id,a.name)))) decision = old.decision;
                if (matches.Length == 0 && old?.Update != true) decision = "";
            }

            public bool Valid(string account) => account == owner && row.source && row.Blueprint == "" &&
                source == row.source.name && upload == row.UploadName && prefab == PrefabName(row.source);
        }

        internal static bool Resolved(Choice[] choices,Func<string,bool> taken) =>
            choices.All(c => c.decision != null && (!c.Update ||
                c.matches.Any(a => a.id == c.decision) && !taken(c.decision) &&
                choices.Count(other => other.decision == c.decision) == 1));

        internal static async Task<Choice[]> Scan(Row[] rows,string owner,CancellationToken token)
        {
            if (rows.Length == 0) return Array.Empty<Choice>();
            if (string.IsNullOrEmpty(owner)) throw new Exception(T("login"));
            bool Valid() => !token.IsCancellationRequested && owner == APIUser.CurrentUser?.id;
            var all = await Collect(offset => Page(offset,token),Valid);
            var choices = rows.Select(row => new Choice(row,owner,all)).ToArray();
            var conflicts = choices.Where(c => c.matches.Length != 0 || c.decision == null).ToArray();
            if (!Resolved(conflicts,Taken))
            {
                var window = CreateInstance<NameCheck>();
                window.titleContent = new GUIContent(T("names.title"));
                window.minSize = new Vector2(410,340);
                window.choices = conflicts;
                var answer = window.answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                window.ShowUtility();
                window.LoadPictures();
                using var registration = token.Register(() => answer.TrySetResult(false));
                if (!await answer.Task) throw new OperationCanceledException();
            }
            if (!Valid() || choices.Any(c => !c.Valid(owner)) || !Resolved(choices,Taken))
                throw new OperationCanceledException();
            return choices;
        }

        static bool Taken(string id) => UploadQueue.instance.rows.Any(r =>
            string.Equals(r.Blueprint,id,StringComparison.OrdinalIgnoreCase));

        TaskCompletionSource<bool> answer;
        Choice[] choices;
        Vector2 scroll;
        readonly Dictionary<string,Texture2D> pictures = new();

        async void LoadPictures()
        {
            foreach (var a in choices.SelectMany(c => c.matches))
            {
                if (!this || answer.Task.IsCompleted) return;
                if (pictures.ContainsKey(a.id) || string.IsNullOrEmpty(a.url)) continue;
                try
                {
                    var image = await VRCApi.GetImage(a.url);
                    if (!this || answer.Task.IsCompleted) { if (image) DestroyImmediate(image); return; }
                    pictures[a.id] = image;
                    Repaint();
                }
                catch { /* The name and ID remain available if a thumbnail fails. */ }
            }
        }

        void OnDisable()
        {
            answer?.TrySetResult(false);
            foreach (var image in pictures.Values) if (image) DestroyImmediate(image);
            pictures.Clear();
        }

        void OnInspectorUpdate()
        {
            if (answer == null || answer.Task.IsCompleted || choices.Any(c => !c.Valid(APIUser.CurrentUser?.id)))
                Close();
            else Repaint();
        }

        void OnGUI()
        {
            if (answer == null) return;
            EditorGUILayout.HelpBox(T("names.prompt"),MessageType.Warning);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var c in choices)
            {
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                GUILayout.Label(c.source + "  →  " + c.upload,EditorStyles.wordWrappedLabel);
                if (c.prefab != "" && c.prefab != c.source)
                    GUILayout.Label(T("names.prefab",c.prefab),EditorStyles.wordWrappedMiniLabel);
                if (c.matches.Length == 0) GUILayout.Label(T("names.changed"),EditorStyles.wordWrappedLabel);
                foreach (var a in c.matches)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (pictures.TryGetValue(a.id,out var image) && image)
                            GUILayout.Label(image,GUILayout.Width(60),GUILayout.Height(45));
                        using var column = new EditorGUILayout.VerticalScope();
                        GUILayout.Label(a.name,EditorStyles.wordWrappedLabel);
                        EditorGUILayout.SelectableLabel(a.id,EditorStyles.miniLabel,GUILayout.Height(18));
                    }
                    bool used = Taken(a.id) || choices.Any(other => other != c && other.decision == a.id);
                    using var disabled = new EditorGUI.DisabledScope(used);
                    if (EditorGUILayout.ToggleLeft(T(used ? "duplicate" : "lookup.use"),c.decision == a.id))
                        c.decision = a.id;
                }
                if (EditorGUILayout.ToggleLeft(T("names.create"),c.decision == "")) c.decision = "";
                if (EditorGUILayout.ToggleLeft(T("names.skip"),c.decision == Choice.Skip)) c.decision = Choice.Skip;
            }
            EditorGUILayout.EndScrollView();
            using var bar = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button(T("cancel"))) { Close(); return; }
            using var block = new EditorGUI.DisabledScope(!Resolved(choices,Taken));
            if (GUILayout.Button(T("names.apply"))) { answer.TrySetResult(true); Close(); }
        }
    }
}
