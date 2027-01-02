using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.Core;
using VRC.SDKBase.Editor.Api;
using A = UnityEditor.AssetDatabase;
using static Faey.Uploads.L10n;

namespace Faey.Uploads
{
    public partial class StudioWindow : EditorWindow
    {
        static UploadQueue Q => UploadQueue.instance;
        Vector2 scroll;
        bool settings, hot, fetching, shown, rights;
        Row checking, checkedRow;
        string checkedId, checkedOwner, lookupState, lookupName;
        int generation;
        Texture2D portrait;
        Row portraitRow;
        bool manualPortrait;
        int dragControl, dragButton;
        bool refreshPortrait;
        int hiddenMessage = -1;
        Row[] hiddenFresh;

        internal bool PreviewOpen(Row row) => portrait && portraitRow == row;

        internal void TogglePreview(Row row)
        {
            bool open = PreviewOpen(row);
            ClearPortrait();
            if (open) return;
            RenderPortrait(row);
        }

        void RenderPortrait(Row row)
        {
            refreshPortrait = false;
            try
            {
                var next = AvatarThumbnail.Render(row.source,Q.SolidBackground,row.framing);
                if (portrait) DestroyImmediate(portrait);
                portrait = next;
                portraitRow = row;
            }
            catch (Exception e) { ClearPortrait(); Batch.Message = e.Message; }
        }

        void ClearPortrait()
        {
            EndDrag();
            if (portrait) DestroyImmediate(portrait);
            portrait = null;
            portraitRow = null;
        }

        [MenuItem("Tools/Faey/Upload Studio")]
        public static void Open() => GetWindow<StudioWindow>("Faey Upload Studio").minSize = new Vector2(365,380);

        void OnEnable()
        {
            Q.InitializeTargets();
            foreach (var row in Q.rows) row.ShowNotices();
            EditorApplication.hierarchyChanged += Resolve;
            EditorApplication.projectChanged += Resolve;
            EditorApplication.delayCall += Resolve;
            if (!Batch.Busy)
                foreach (var row in Q.rows)
                    if (row.status is "running" or "waiting" or "review" or "consent")
                    { row.status = "interrupted"; row.included = false; }
        }

        void Resolve()
        {
            if (!this) return;
            foreach (var row in Q.rows) row.Resolve();
            Repaint();
        }

        void OnDisable()
        {
            ClearPortrait();
            EditorApplication.hierarchyChanged -= Resolve;
            EditorApplication.projectChanged -= Resolve;
            EditorApplication.delayCall -= Resolve;
            generation++;
            checking = checkedRow = null;
            fetching = false;
            foreach (var row in Q.rows) row.DisposePreview();
            Q.Store();
        }

        void OnInspectorUpdate() => Repaint();
        void OnLostFocus() { hot = false; EndDrag(); }

        void EndDrag()
        {
            if (dragControl != 0 && GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
            dragControl = 0;
        }
        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label(position.width < 395 ? "FAEY / Upload Studio" : "FAEY    /    Upload Studio",EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label("0.1.0",EditorStyles.miniLabel);
                Selector();
            }
            if (Batch.ShowResults && !settings && !Batch.Busy && !shown)
            {
                scroll = Vector2.zero;
                shown = true;
            }
            if (Batch.Busy) shown = false;
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUI.BeginChangeCheck();
            using (new EditorGUI.DisabledScope(Batch.Busy))
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    GUILayout.Label(T("folder"),EditorStyles.boldLabel);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var old = A.LoadAssetAtPath<DefaultAsset>(Q.Path);
                        var next = EditorGUILayout.ObjectField(old,typeof(DefaultAsset),false);
                        if (next != old)
                        {
                            if (!next || UploadQueue.Folder(A.GetAssetPath(next)))
                                Q.folder = next ? A.AssetPathToGUID(A.GetAssetPath(next)) : "";
                            else Batch.Message = T("invalid");
                        }
                        using (new EditorGUI.DisabledScope(!UploadQueue.Folder(Q.Path)))
                            if (GUILayout.Button(T("refresh"),GUILayout.ExpandWidth(false))) Added(Q.Refresh());
                    }
                    GUILayout.Label(T("append"),EditorStyles.wordWrappedMiniLabel);
                }
                Drop();
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(T("scan"))) Added(Q.Append(UploadQueue.SceneAvatars()));
                    using (new EditorGUI.DisabledScope(!Q.HasSceneAvatar))
                        if (GUILayout.Button(new GUIContent(T("sort"),T("sort.tooltip")))) Q.Sort();
                }
                PlatformControls(null);
                settings = EditorGUILayout.Foldout(settings,T("settings"),true);
                if (settings) Settings();
                Review.ConsentInfo(ref rights);
                Defaults();
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(T("queue",Q.rows.Count),EditorStyles.boldLabel);
                    using (new EditorGUI.DisabledScope(fetching))
                        if (GUILayout.Button(new GUIContent(T("fetch"),T("fetch.tooltip")))) Fetch();
                    if (GUILayout.Button(new GUIContent(T("check"),T("check.tooltip"))))
                    {
                        Resolve();
                        hiddenFresh = null;
                        Batch.Precheck();
                    }
                }
                if (!Batch.Busy && Q.rows.Any(r => r.HasResult)) Results();
                foreach (var r in Q.rows.ToArray()) DrawRow(r);
            }
            if (EditorGUI.EndChangeCheck()) Q.Store();
            EditorGUILayout.EndScrollView();
            if (!string.IsNullOrEmpty(Batch.Message) && hiddenMessage != Batch.MessageRevision &&
                Notice.Draw(Batch.Message,MessageType.Info)) hiddenMessage = Batch.MessageRevision;
            Footer();
        }

        void PlatformControls(Row row)
        {
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            bool batch = row == null;
            var mask = batch ? Q.platforms : row.allowed;
            GUILayout.Label(T(batch ? "platform.title" : "platform.allowed"),EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (var target in Targets.Order)
                {
                    var flag = Targets.Flag(target);
                    bool selected = (mask & flag) != 0;
                    bool installed = Targets.Installed(target);
                    string hint = installed ? T("platform.tooltip") : T("platform.missing",Targets.Name(target));
                    using var disabled = new EditorGUI.DisabledScope(!installed && !selected);
                    bool next = EditorGUILayout.ToggleLeft(new GUIContent(Targets.Name(target),hint),selected,
                        GUILayout.Width(target == BuildTarget.Android ? 142 : 58));
                    if (next != selected)
                    {
                        mask ^= flag;
                        if (batch) Q.platforms = mask;
                        else row.allowed = mask;
                    }
                }
            }
            string issue = batch ? Targets.Issue(mask) :
                (mask & Q.platforms) == Platforms.None ? T("platform.noMatch") : "";
            if (issue != "") GUILayout.Label(issue,EditorStyles.wordWrappedMiniLabel);
            else if (batch) GUILayout.Label(T("platform.hint"),EditorStyles.wordWrappedMiniLabel);
        }

        void Settings()
        {
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            Q.delay = EditorGUILayout.IntSlider(T("delay"),Q.delay,0,300);
            Q.onError = (ErrorAction)EditorGUILayout.Popup(new GUIContent(T("onError"),T("onError.tooltip")),
                (int)Q.onError,new[] { new GUIContent(T("continue")),new GUIContent(T("pause")),new GUIContent(T("stop")) });
            Q.retries = EditorGUILayout.IntSlider(new GUIContent(T("retries"),T("retries.tooltip")),Q.retries,0,3);
            bool scene = EditorGUILayout.ToggleLeft(T("capture.scene"),Q.SceneBackground);
            if (scene != Q.SceneBackground)
            {
                Q.SceneBackground = scene;
                ClearPortrait();
            }
            if (!scene)
            {
                var color = EditorGUILayout.ColorField(new GUIContent(T("capture.background")),Q.background,true,false,false);
                if (color != Q.background)
                {
                    Q.background = color;
                    ClearPortrait();
                }
            }
            Q.restoreTarget = EditorGUILayout.ToggleLeft(new GUIContent(T("platform.return"),T("platform.return.tooltip")),Q.restoreTarget);
            Q.saveNewPrefabIds = EditorGUILayout.ToggleLeft(T("prefab.save"),Q.saveNewPrefabIds);
            if (Q.saveNewPrefabIds) GUILayout.Label(T("prefab.hint"),EditorStyles.wordWrappedMiniLabel);
            Q.hide = EditorGUILayout.ToggleLeft(T("hide"),Q.hide);
            Q.freeMemory = EditorGUILayout.ToggleLeft(new GUIContent(T("memory"),T("memory.tooltip")),Q.freeMemory);
            Q.beep = EditorGUILayout.ToggleLeft(T("sound"),Q.beep);
            GUILayout.Label(T("hook"),EditorStyles.wordWrappedLabel);
            Batch.Hook = EditorGUILayout.PasswordField(Batch.Hook).Trim();
            using var footer = new EditorGUILayout.HorizontalScope();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(new GUIContent(T("reset"),T("reset.tooltip")),EditorStyles.miniButton,GUILayout.Width(80)) &&
                (Batch.Hook.Length == 0 || EditorUtility.DisplayDialog(T("settings"),T("reset.confirm"),T("reset"),T("cancel"))))
            {
                GUI.FocusControl(null);
                Q.ResetSettings();
                ClearPortrait();
            }
        }

        void Added(int count)
        {
            Batch.Message = T("added",count);
            if (count > 0) Fetch();
        }

        async void Fetch(Row manual = null)
        {
            if (APIUser.CurrentUser == null) { Batch.Message = T("login"); return; }
            int stamp = ++generation;
            checking = null;
            fetching = true;
            int failures = 0;
            foreach (var r in manual == null ? Q.rows.ToArray() : new[] { manual })
            {
                if (stamp != generation || Batch.Busy) break;
                string id = manual == null ? r.Blueprint : r.manualId;
                if (id == "") continue;
                r.online = default;
                try
                {
                    var data = await VRCApi.GetAvatar(id,true);
                    if (stamp != generation || (manual == null ? r.Blueprint : r.manualId) != id) continue;
                    if (manual != null)
                    {
                        Batch.VerifyDestination(data,id,APIUser.CurrentUser?.id);
                        r.online = data;
                        continue;
                    }
                    r.online = data.AuthorId == APIUser.CurrentUser?.id && data.ID == id ? data : default;
                    r.remote = data.Name;
                    r.remoteId = id;
                    r.DisposePreview();
                    if (string.IsNullOrEmpty(data.ThumbnailImageUrl)) continue;
                    var image = await VRCApi.GetImage(data.ThumbnailImageUrl);
                    if (stamp == generation && Q.rows.Contains(r) && r.Blueprint == id) r.preview = image;
                    else DestroyImmediate(image);
                }
                catch { failures++; }
            }
            if (stamp != generation) return;
            fetching = false;
            if (failures > 0) Batch.Message = T("fetchError",failures);
            Q.Store();
        }

        void DrawRow(Row r)
        {
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            if (r.ReconcileDestination()) Q.Store();
            string id = r.Blueprint;
            string name = r.source ? r.source.name : r.label;
            if (r.nameChoice != null && !r.nameChoice.Valid(APIUser.CurrentUser?.id)) r.nameChoice = null;
            bool duplicate = Q.Duplicate(r);
            string warning = !r.source ? T("missing") : duplicate ? T("duplicate") :
                id == "" && !r.needsId && r.nameChoice?.Update != true ? T("warning") : null;
            double seconds = r.status == "running" ? r.seconds + Batch.Now - Batch.Started : r.seconds;
            string summary = ((r.allowed & Q.platforms) == Platforms.None ? T("platform.excluded") : T(r.status)) + "   " + TimeSpan.FromSeconds(Math.Max(0,seconds)).ToString(@"hh\:mm\:ss") +
                (r.attempt > 0 ? "   ×" + r.attempt : "");
            bool stack = EditorStyles.miniLabel.CalcSize(new GUIContent(summary)).x + 365 > position.width;
            using (new EditorGUILayout.HorizontalScope())
            {
                r.included = GUILayout.Toggle(r.included,"",GUILayout.Width(17));
                var rect = GUILayoutUtility.GetRect(0,EditorGUIUtility.singleLineHeight,GUILayout.ExpandWidth(true));
                bool changed = GUI.changed;
                r.expanded = EditorGUI.Foldout(rect,r.expanded,new GUIContent(name,name),true,EditorStyles.foldout);
                GUI.changed = changed;
                if (warning != null)
                    GUILayout.Label(new GUIContent(EditorGUIUtility.IconContent("console.warnicon.sml").image,warning),
                        GUILayout.Width(18),GUILayout.Height(18));
                if (!stack) GUILayout.Label(summary,EditorStyles.miniLabel,GUILayout.ExpandWidth(false));
                using (new EditorGUI.DisabledScope(!r.source))
                {
                    if (GUILayout.Button(T("locate"),GUILayout.Width(54)))
                    {
                        Selection.activeObject = r.problem ? r.problem : r.source;
                        EditorGUIUtility.PingObject(Selection.activeObject);
                    }
                }
                int i = Q.rows.IndexOf(r);
                using (new EditorGUI.DisabledScope(i <= 0))
                    if (GUILayout.Button(new GUIContent("▲",T("up.tooltip")),GUILayout.Width(24)))
                        Q.Move(r,i-1);
                using (new EditorGUI.DisabledScope(i >= Q.rows.Count-1))
                    if (GUILayout.Button(new GUIContent("▼",T("down.tooltip")),GUILayout.Width(24)))
                        Q.Move(r,i+1);
                if (GUILayout.Button(new GUIContent("×",T("remove")),GUILayout.Width(24)) &&
                    (!r.needsId || EditorUtility.DisplayDialog(name,T("forget"),T("remove"),T("cancel"))))
                {
                    if (portraitRow == r) ClearPortrait();
                    r.DisposePreview();
                    Q.rows.Remove(r);
                    Q.Store();
                    return;
                }
            }
            if (portraitRow == r && !manualPortrait && (!r.expanded || !r.source || r.Mode(id) != ThumbnailMode.Automatic || (id == "" && r.needsId))) ClearPortrait();
            string issue = warning == null ? null : warning + id;
            if (r.hiddenWarning != issue) r.hiddenWarning = null;
            if (stack) GUILayout.Label(summary,EditorStyles.wordWrappedMiniLabel);
            if (!r.expanded) return;
            if (warning != null && r.hiddenWarning == null &&
                Notice.Draw(warning,duplicate ? MessageType.Error : MessageType.Warning,true)) r.hiddenWarning = issue;
            if (r.source) GUILayout.Label(T(r.SourceKey),EditorStyles.wordWrappedMiniLabel);
            PlatformControls(r);
            if (r.completed != Platforms.None)
                GUILayout.Label(T("platform.done",Targets.Names(Targets.Selected(r.completed))),EditorStyles.wordWrappedMiniLabel);
            if (r.source && id.Length > 0)
            {
                if (r.remoteId == id)
                {
                    using var details = new EditorGUILayout.HorizontalScope();
                    if (r.preview) GUILayout.Label(r.preview,GUILayout.Width(52),GUILayout.Height(39));
                    GUILayout.Label(r.remote,EditorStyles.wordWrappedLabel);
                }
                EditorGUILayout.SelectableLabel(id,EditorStyles.miniLabel,GUILayout.Height(17));
            }
            else if (r.source && r.needsId) GUILayout.Label(T("useList"),EditorStyles.wordWrappedLabel);
            if (r.source && id == "" && (!r.needsId || (!r.creationConfirmed && r.completed == Platforms.None)))
            {
                var custom = EditorGUILayout.TextField(new GUIContent(T("names.custom"),T("names.custom.tooltip")),r.customName ?? "");
                if (custom != (r.customName ?? "")) { r.customName = custom; r.nameChoice = null; }
                if (r.nameChoice != null)
                {
                    var choice = r.nameChoice;
                    EditorGUILayout.HelpBox(choice.Update ? T("names.selected",choice.decision) :
                        T("names.intentional",r.UploadName),MessageType.Warning);
                    if (GUILayout.Button(T("names.reset"))) r.nameChoice = null;
                }
                if (r.nameChoice?.Update != true)
                {
                    GUILayout.Label(T("names.new",r.UploadName),EditorStyles.wordWrappedMiniLabel);
                    Information(r,id);
                    ThumbnailControls(r,id);
                }
            }
            else if (r.source && id != "") { Information(r,id); ThumbnailControls(r,id); }
            if (!string.IsNullOrEmpty(r.error))
            {
                string detail = r.error.Split('\n')[0];
                bool imageWarning = r.source && r.Mode(id) == ThumbnailMode.Custom &&
                    detail == T("image") && AvatarThumbnail.OverridePath(r.image) == null;
                if (!r.errorHidden && detail != warning && !imageWarning &&
                    Notice.Draw(detail,r.status == "uploadedWarning" ? MessageType.Warning : MessageType.Error,true)) r.errorHidden = true;
            }
            if (!string.IsNullOrEmpty(r.FailureLog) && GUILayout.Button(T(r.status == "uploadedWarning" ? "copyWarning" : "copy")))
                EditorGUIUtility.systemCopyBuffer = r.FailureLog;
            if (id != "" && GUILayout.Button(T("detach")) &&
                EditorUtility.DisplayDialog(T("detach"),T("detachAsk",r.source.name,id),T("detach"),T("cancel")))
            {
                Batch.SetId(r.source,"");
                r.ReconcileDestination();
                r.DisposePreview();
                r.remoteId = r.error = "";
                r.status = "ready";
            }
        }

        void ThumbnailControls(Row r,string id,bool manual = false)
        {
            bool fresh = id == "";
            var mode = r.Mode(id,manual);
            int offset = fresh ? 1 : 0;
            var labels = fresh ? new[] { T("thumbnail.auto"), T("thumbnail") } :
                new[] { T("thumbnail.keep"), T("thumbnail.auto"), T("thumbnail") };
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(T("thumbnail.label"),GUILayout.Width(92));
                var next = (ThumbnailMode)(EditorGUILayout.Popup((int)mode-offset,labels)+offset);
                if (next != mode)
                {
                    r.SelectMode(id,next,manual);
                    mode = next;
                    ClearPortrait();
                }
            }
            if (mode == ThumbnailMode.Keep) return;
            if (mode == ThumbnailMode.Custom)
            {
                var texture = A.LoadAssetAtPath<Texture2D>(A.GUIDToAssetPath(r.image ?? ""));
                using (new EditorGUILayout.HorizontalScope())
                {
                    var next = EditorGUILayout.ObjectField(texture,typeof(Texture2D),false);
                    bool clear = GUILayout.Button(T("thumbnail.clear"),GUILayout.ExpandWidth(false));
                    if (clear) next = null;
                    if (texture != next || clear)
                    {
                        r.image = next ? A.AssetPathToGUID(A.GetAssetPath(next)) : "";
                        r.hiddenImage = null;
                    }
                }
                if (texture && AvatarThumbnail.OverridePath(r.image) != null)
                {
                    var preview = GUILayoutUtility.GetRect(0,110,GUILayout.ExpandWidth(true));
                    if (Event.current.type == EventType.Repaint) GUI.DrawTexture(preview,texture,ScaleMode.ScaleToFit);
                }
                else if (r.hiddenImage != (r.image ?? "") && Notice.Draw(T("image"),MessageType.Error,true))
                    r.hiddenImage = r.image ?? "";
                return;
            }
            bool open = PreviewOpen(r) && manualPortrait == manual;
            if (GUILayout.Button(T(open ? "capture.close" : "capture.preview")))
            {
                if (!open) ClearPortrait();
                manualPortrait = manual;
                TogglePreview(r);
            }
            if (!PreviewOpen(r) || manualPortrait != manual) return;
            var area = GUILayoutUtility.GetRect(0,210,GUILayout.ExpandWidth(true));
            float height = Mathf.Min(area.height,area.width * .75f);
            var rect = new Rect(0,0,height * 4 / 3,height) { center = area.center };
            ref var frame = ref r.framing;
            EditorGUI.BeginChangeCheck();
            HandlePreview(rect,ref frame);
            GUILayout.Label(T("capture.controls"),EditorStyles.wordWrappedMiniLabel);
            frame.Zoom = Slider("zoom",frame.Zoom,.5f,8);
            frame.x = Slider("horizontal",frame.x,-Framing.PanLimit,Framing.PanLimit);
            frame.y = Slider("vertical",frame.y,-Framing.PanLimit,Framing.PanLimit);
            frame.yaw = Slider("yaw",frame.yaw,-180,180);
            frame.pitch = Slider("pitch",frame.pitch,-90,90);
            if (GUILayout.Button(T("capture.restore")))
            {
                frame = default;
                GUI.changed = true;
            }
            if (EditorGUI.EndChangeCheck())
            {
                refreshPortrait = true;
                Repaint();
            }
            if (Event.current.type == EventType.Repaint)
            {
                if (refreshPortrait) RenderPortrait(r);
                if (portrait) GUI.DrawTexture(rect,portrait);
            }
        }

        static float Slider(string key, float value, float min, float max)
        {
            using var line = new EditorGUILayout.HorizontalScope();
            GUILayout.Label(T("capture." + key),GUILayout.Width(92));
            return EditorGUILayout.Slider(value,min,max);
        }

        void HandlePreview(Rect rect, ref Framing frame)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive,rect);
            var e = Event.current;
            if (dragControl == id && GUIUtility.hotControl == id)
            {
                if (e.rawType == EventType.MouseUp || e.type == EventType.Ignore || !GUI.enabled)
                {
                    EndDrag();
                    if (e.type == EventType.MouseUp) e.Use();
                }
                else if (e.type == EventType.MouseDrag && rect.height > 0)
                {
                    frame.Drag(e.delta,rect.height,dragButton == 1);
                    GUI.changed = true;
                    e.Use();
                }
                return;
            }
            if (!GUI.enabled || GUIUtility.hotControl != 0 || !rect.Contains(e.mousePosition)) return;
            if (e.type == EventType.ScrollWheel)
            {
                frame.Zoom *= Mathf.Pow(1.05f,-e.delta.y);
                GUI.changed = true;
                e.Use();
            }
            else if (e.type == EventType.MouseDown && (e.button == 0 || e.button == 1))
            {
                dragControl = GUIUtility.hotControl = id;
                dragButton = e.button;
                e.Use();
            }
            else if (e.type == EventType.ContextClick) e.Use();
        }

        void StartBatch(Row manual,string retryOwner = null,string previousId = null)
        {
            hiddenFresh = null;
            generation++;
            fetching = false;
            Q.Store();
            checking = checkedRow = null;
            EditorApplication.delayCall += () => Batch.Run(manual,retryOwner,previousId);
        }

        async void VerifyOnline(Row row,string id,string owner)
        {
            int stamp = ++generation;
            checkedRow = null;
            checking = row;
            try
            {
                var result = await Batch.Lookup(id,owner,key => VRCApi.GetAvatar(key,true));
                if (stamp != generation || Batch.Busy || !Q.rows.Contains(row) || APIUser.CurrentUser?.id != owner) return;
                checkedRow = row;
                checkedId = id;
                checkedOwner = owner;
                lookupState = result.state;
                lookupName = result.name;
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (stamp == generation) checking = null;
                if (this) Repaint();
            }
        }

        void Recovery(Row r)
        {
            var owner = APIUser.CurrentUser?.id;
            var id = r.createdId ?? "";
            bool verified = checkedRow == r && checkedId == id && checkedOwner == owner;
            if (id.Length == 0) GUILayout.Label(T("lookup.noId"),EditorStyles.wordWrappedLabel);
            else
            {
                EditorGUILayout.SelectableLabel(id,EditorStyles.miniLabel,GUILayout.Height(18));
                using (new EditorGUI.DisabledScope(fetching || checking != null))
                    if (GUILayout.Button(T(checking == r ? "lookup.busy" : "lookup.check")))
                        VerifyOnline(r,id,owner);
                if (verified)
                {
                    GUILayout.Label(T(lookupState,lookupName),EditorStyles.wordWrappedLabel);
                    if (lookupState == "lookup.found" && GUILayout.Button(T("lookup.use")))
                    {
                        r.manualId = id;
                        r.writeBack = false;
                        r.ReconcileDestination();
                        GUI.FocusControl(null);
                        Q.Store();
                    }
                }
            }
            if (!r.source || r.Blueprint != "" || r.creationConfirmed || r.completed != Platforms.None) return;
            if (string.IsNullOrEmpty(owner)) GUILayout.Label(T("login"),EditorStyles.wordWrappedMiniLabel);
            else if (!string.IsNullOrEmpty(r.creationOwner) && r.creationOwner != owner)
                GUILayout.Label(T("lookup.other"),EditorStyles.wordWrappedMiniLabel);
            else if (!string.IsNullOrWhiteSpace(r.manualId))
                GUILayout.Label(T("retry.clear"),EditorStyles.wordWrappedMiniLabel);
            else if (id.Length > 0 && !verified) GUILayout.Label(T("retry.verify"),EditorStyles.wordWrappedMiniLabel);
            using var disabled = new EditorGUI.DisabledScope(!r.CanRetryNew(owner) || fetching || checking != null ||
                (id.Length > 0 && (!verified || lookupState != "lookup.absent")) ||
                (Q.platforms & r.allowed) == Platforms.None || Targets.Issue(Q.platforms) != "" ||
                EditorApplication.isPlayingOrWillChangePlaymode);
            if (GUILayout.Button(T("retry.new")) && EditorUtility.DisplayDialog(T("retry.new"),
                T("retry.ask",r.label),T("retry.confirm"),T("cancel")))
                StartBatch(r,owner,id);
        }

        void Results()
        {
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            var items = Q.rows.Where(r => r.HasResult).ToArray();
            Batch.ShowResults = EditorGUILayout.Foldout(Batch.ShowResults,T("results",items.Length),true);
            if (!Batch.ShowResults) return;
            GUILayout.Label(T("manual"),EditorStyles.wordWrappedLabel);
            foreach (var r in items)
            {
                using var item = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                GUILayout.Label(r.label + "  ·  " + T(r.status),EditorStyles.wordWrappedLabel);
                GUILayout.Label(T(r.SourceKey),EditorStyles.wordWrappedMiniLabel);
                if (r.completed != Platforms.None)
                    GUILayout.Label(T("platform.done",Targets.Names(Targets.Selected(r.completed))),EditorStyles.wordWrappedMiniLabel);
                if (!string.IsNullOrEmpty(r.FailureLog))
                {
                    if (r.status == "uploadedWarning") EditorGUILayout.HelpBox(r.error,MessageType.Warning);
                    else GUILayout.Label(r.FailureLog.Split('\n')[0],EditorStyles.wordWrappedLabel);
                    if (GUILayout.Button(T(r.status == "uploadedWarning" ? "copyWarning" : "copy"))) EditorGUIUtility.systemCopyBuffer = r.FailureLog;
                }
                if (!r.needsId) continue;
                Recovery(r);
                GUILayout.Label(T("existing"));
                r.manualId = EditorGUILayout.TextField(r.manualId ?? "").Trim();
                if (r.ReconcileDestination()) Q.Store();
                if (manualPortrait && portraitRow == r && r.Mode(r.manualId,true) != ThumbnailMode.Automatic)
                    ClearPortrait();
                if (r.source && r.manualId.Length > 0)
                {
                    Information(r,r.manualId,true);
                    ThumbnailControls(r,r.manualId,true);
                }
                if (r.source && EditorUtility.IsPersistent(r.source))
                    r.writeBack = EditorGUILayout.ToggleLeft(T("write"),r.writeBack);
                using var disabled = new EditorGUI.DisabledScope(!r.source || r.manualId.Length == 0 || (Q.platforms & r.allowed) == Platforms.None || Targets.Issue(Q.platforms) != "" ||
                    EditorApplication.isPlayingOrWillChangePlaymode);
                if (GUILayout.Button(T("upload")) && EditorUtility.DisplayDialog(r.label,
                    T("replace",r.manualId) + (r.writeBack ? "\n" + T("write") : ""),T("upload"),T("cancel")))
                    StartBatch(r);
            }
        }

        void Footer()
        {
            int count = Q.rows.Count(r => r.included && (Q.platforms & r.allowed) != Platforms.None);
            if (!Batch.Busy)
            {
                using var disabled = new EditorGUI.DisabledScope(count == 0 || Targets.Issue(Q.platforms) != "" || EditorApplication.isPlayingOrWillChangePlaymode);
                var freshRows = Q.rows.Where(r => r.included && (Q.platforms & r.allowed) != Platforms.None && r.source && r.Blueprint == "" && !r.needsId && r.nameChoice?.Update != true);
                bool fresh = freshRows.Any();
                if (hiddenFresh != null && !freshRows.SequenceEqual(hiddenFresh)) hiddenFresh = null;
                if (fresh && hiddenFresh == null && Notice.Draw(T("warning"),MessageType.Warning)) hiddenFresh = freshRows.ToArray();
                if (GUILayout.Button(new GUIContent(T("start",count),T("sdkPrompt")),GUILayout.Height(30)) &&
                    (!fresh || EditorUtility.DisplayDialog("Faey Upload Studio",T("warning"),T("continue"),T("cancel"))))
                    StartBatch(null);
                return;
            }
            var failed = Batch.PausedRow;
            if (failed != null)
            {
                GUILayout.Label(T("paused",failed.label,Targets.Name(EditorUserBuildSettings.activeBuildTarget)),
                    EditorStyles.wordWrappedLabel);
                using var controls = new EditorGUILayout.HorizontalScope();
                if (GUILayout.Button(T("copy"))) EditorGUIUtility.systemCopyBuffer = failed.error;
                if (GUILayout.Button(T("resume"))) Batch.Resume(true);
                if (GUILayout.Button(T("stop"))) Batch.Skip(true);
                return;
            }
            GUILayout.Label(Targets.Name(EditorUserBuildSettings.activeBuildTarget) +
                (Batch.Active != null ? " · " + Batch.Active.label + " · " + T(Batch.Active.status) : ""),
                EditorStyles.wordWrappedLabel);
            if (Batch.Active?.status == "consent")
                GUILayout.Label(Batch.Active.remote + "\n" + Batch.Active.remoteId,EditorStyles.wordWrappedLabel);
            if (Batch.Active?.status is "consent" or "running")
            {
                if (AgreementWatch.Waiting)
                    EditorGUILayout.HelpBox(T("consent.waiting",Batch.Active.label),MessageType.Warning);
                using var sdk = new EditorGUI.DisabledScope(!VRCSdkControlPanel.window);
                if (GUILayout.Button(T("consent.show"))) AgreementWatch.ShowPanel();
            }
            using var line = new EditorGUILayout.HorizontalScope();
            if (Batch.Until > Batch.Now && GUILayout.Button(T("now",(int)Math.Ceiling(Batch.Until-Batch.Now)))) Batch.Until = 0;
            using (new EditorGUI.DisabledScope(Batch.Active == null))
                if (GUILayout.Button(T("skip"))) Batch.Skip(false);
            if (GUILayout.Button(T("stop"))) Batch.Skip(true);
        }

        void Drop()
        {
            var style = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter,wordWrap = true };
            var hint = new GUIContent(T("hint"));
            float h = Mathf.Max(58,38+style.CalcHeight(hint,Mathf.Max(1,position.width-60)));
            var area = GUILayoutUtility.GetRect(0,h,GUILayout.ExpandWidth(true));
            var e = Event.current;
            if (!area.Contains(e.mousePosition) || !GUI.enabled || e.type is EventType.DragExited or EventType.MouseLeaveWindow ||
                e.keyCode == KeyCode.Escape || DragAndDrop.objectReferences.Length == 0) hot = false;
            if (GUI.enabled && area.Contains(e.mousePosition) && e.type is EventType.DragUpdated or EventType.DragPerform)
            {
                var refs = DragAndDrop.objectReferences;
                hot = refs.Length > 0 && refs.All(o => UploadQueue.Valid(o as GameObject));
                DragAndDrop.visualMode = hot ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                if (hot && e.type == EventType.DragPerform)
                {
                    DragAndDrop.AcceptDrag();
                    hot = false;
                    Added(Q.Append(refs.Cast<GameObject>()));
                }
                e.Use();
                Repaint();
            }
            if (e.type != EventType.Repaint) return;
            var blue = new Color(.13f,.60f,.96f);
            int w = hot ? 3 : 2;
            EditorGUI.DrawRect(area,new Color(blue.r,blue.g,blue.b,hot ? .34f : .16f));
            foreach (float y in new[] {area.y,area.yMax-w}) EditorGUI.DrawRect(new Rect(area.x,y,area.width,w),blue);
            foreach (float x in new[] {area.x,area.xMax-w}) EditorGUI.DrawRect(new Rect(x,area.y,w,area.height),blue);
            GUI.Label(new Rect(area.x,area.y+5,area.width,24),T(hot ? "release" : "drop"),
                new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter,fontSize = 14 });
            GUI.Label(new Rect(area.x+6,area.y+28,area.width-12,h-32),hint,style);
        }
    }
}
