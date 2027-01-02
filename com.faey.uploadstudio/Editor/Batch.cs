using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UIElements;
using Modal = VRC.SDKBase.Editor.Elements.Modal;
using VRC.Core;
using VRC.SDK3A.Editor;
using VRC.SDKBase;
using VRC.SDKBase.Editor;
using VRC.SDKBase.Editor.Api;
using static Faey.Uploads.L10n;

namespace Faey.Uploads
{
    // Observe only while the SDK owns an upload or agreement check. The SDK
    // creates and handles its own dialog, including any native Unity fallback.
    internal sealed class AgreementWatch : IDisposable
    {
        internal static bool Waiting { get; private set; }
        Modal current;
        StudioWindow previous;
        double next;

        public AgreementWatch() => EditorApplication.update += Poll;

        internal static Modal Find(VisualElement root) => root?.Query<Modal>().Where(m =>
            m.IsOpen && m.contentContainer.Children().OfType<Label>()
                .Any(label => label.text == VRCCopyrightAgreement.AgreementText)).First();

        internal static void ShowPanel()
        {
            var panel = VRCSdkControlPanel.window;
            if (panel) panel.Focus();
        }

        void Poll()
        {
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + .25;
            var panel = VRCSdkControlPanel.window;
            var prompt = panel ? Find(panel.rootVisualElement) : null;
            if (prompt == current) return;
            if (prompt == null) { Clear(); return; }
            current = prompt;
            Waiting = true;
            previous = EditorWindow.focusedWindow as StudioWindow;
            ShowPanel();
        }

        void Clear()
        {
            current = null;
            Waiting = false;
            if (previous && EditorWindow.focusedWindow == VRCSdkControlPanel.window)
                previous.Focus();
            previous = null;
        }

        public void Dispose()
        {
            EditorApplication.update -= Poll;
            Clear();
        }
    }

    internal static class Batch
    {
        static UploadQueue Q => UploadQueue.instance;
        static CancellationTokenSource current;
        static bool stop;
        const string Pending = "com.faey.uploadstudio.switch";
        const string SessionHook = "com.faey.uploadstudio.webhook";
        const string ReturnMessage = "com.faey.uploadstudio.return";
        static bool running;
        static bool Switching => SessionState.GetString(Pending,"").Length > 0;
        public static bool Busy => running || Switching || SessionState.GetString(ReturnMessage,"").Length > 0;
        public static string Hook
        {
            get => SessionState.GetString(SessionHook,"");
            set => SessionState.SetString(SessionHook,value);
        }

        static bool ChangeTarget(BuildTarget target)
        {
            var group = BuildPipeline.GetBuildTargetGroup(target);
            EditorUserBuildSettings.selectedBuildTargetGroup = group;
            return EditorUserBuildSettings.SwitchActiveBuildTargetAsync(group,target);
        }

        static void Restore(PlatformPlan plan)
        {
            var active = EditorUserBuildSettings.activeBuildTarget;
            if (!Q.restoreTarget || active == plan.original || !plan.targets.Contains(active) ||
                EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetString(ReturnMessage,Message);
            try
            {
                if (ChangeTarget(plan.original)) return;
            }
            catch { SessionState.EraseString(ReturnMessage); throw; }
            SessionState.EraseString(ReturnMessage);
            Message += " " + T("platform.restore",Targets.Name(plan.original));
        }

        static void Switch(PlatformPlan plan)
        {
            if (stop || plan.owner != APIUser.CurrentUser?.id || EditorApplication.isPlayingOrWillChangePlaymode ||
                !Targets.Installed(plan.Target)) throw new Exception(T("platform.interrupted"));
            Q.Store();
            Message = T("platform.switch",Targets.Name(plan.Target));
            SessionState.SetString(Pending,JsonUtility.ToJson(plan));
            try
            {
                if (!ChangeTarget(plan.Target))
                    throw new Exception(T("platform.interrupted"));
            }
            catch { SessionState.EraseString(Pending); throw; }
        }

        [InitializeOnLoadMethod]
        static void OnReload()
        {
            var summary = SessionState.GetString(ReturnMessage,"");
            if (summary.Length > 0)
            {
                SessionState.EraseString(ReturnMessage);
                Message = summary;
                EditorApplication.delayCall += () => ShowResults = Q.rows.Any(row => row.HasResult);
            }
            if (!Switching) return;
            double deadline = Now + 120;
            EditorApplication.update += Resume;
            void Resume()
            {
                if (!Switching) { EditorApplication.update -= Resume; return; }
                if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                bool ready = APIUser.CurrentUser != null &&
                    VRCSdkControlPanel.TryGetBuilder<IVRCSdkAvatarBuilderApi>(out _);
                if (!ready && Now < deadline && !EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    if (string.IsNullOrEmpty(Message)) Message = T("platform.wait");
                    return;
                }
                EditorApplication.update -= Resume;
                var json = SessionState.GetString(Pending,"");
                SessionState.EraseString(Pending);
                var plan = JsonUtility.FromJson<PlatformPlan>(json);
                if (!ready || !plan.Valid(APIUser.CurrentUser?.id,EditorUserBuildSettings.activeBuildTarget))
                { Message = T("platform.interrupted"); return; }
                Execute(plan,false);
            }
        }

        public static Row Active { get; private set; }
        public static bool ShowResults;
        static string message;
        public static int MessageRevision { get; private set; }
        public static string Message
        {
            get => message;
            set { message = value; MessageRevision++; }
        }
        public static double Until, Started;
        public static double Now => EditorApplication.timeSinceStartup;
        static TaskCompletionSource<bool> pause;
        public static Row PausedRow { get; private set; }

        // The failed item has already been removed from every remaining pass.
        internal static Task<bool> AfterFailure(Row row,ErrorAction action,bool moreWork)
        {
            if (!moreWork || action == ErrorAction.Continue) return Task.FromResult(true);
            if (action != ErrorAction.Pause) return Task.FromResult(false);
            PausedRow = row;
            pause = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            return pause.Task;
        }

        public static void Resume(bool proceed)
        {
            var pending = pause;
            pause = null;
            PausedRow = null;
            pending?.TrySetResult(proceed);
        }

        public static void Skip(bool all)
        {
            if (all && Switching)
            {
                SessionState.EraseString(Pending);
                Message = T("platform.interrupted");
            }
            stop |= all;
            if (all) Resume(false);
            current?.Cancel();
            Until = 0;
        }

        public static void SetId(GameObject g, string id)
        {
            var pm = g.GetComponent<PipelineManager>();
            if (!pm) pm = Undo.AddComponent<PipelineManager>(g);
            Undo.RecordObject(pm, "Blueprint ID");
            pm.blueprintId = id;
            EditorUtility.SetDirty(pm);
            if (EditorUtility.IsPersistent(g))
            {
                PrefabUtility.SavePrefabAsset(g, out bool saved);
                if (!saved) throw new Exception(T("save",id));
            }
            else PrefabUtility.RecordPrefabInstancePropertyModifications(pm);
        }

        internal static bool ValidId(string id) => id != null && id.StartsWith("avtr_",StringComparison.Ordinal) &&
            Guid.TryParseExact(id.Substring(5),"D",out _);

        // Never infer absence from a permission error, timeout or empty SDK response.
        internal static async Task<(string state,string name)> Lookup(string id,string owner,
            Func<string,Task<VRCAvatar>> get)
        {
            if (!ValidId(id)) return ("badId","");
            if (string.IsNullOrEmpty(owner)) return ("login","");
            try
            {
                var data = await get(id);
                if (data.ID != id) return ("lookup.unknown","");
                if (data.AuthorId != owner) return ("lookup.other","");
                if (data.Lock) return ("sale","");
                if (data.PendingUpload) return ("lookup.pending","");
                return ("lookup.found",data.Name);
            }
            catch (ApiErrorException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound)
            { return ("lookup.absent",""); }
            catch (RequestFailedException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound)
            { return ("lookup.absent",""); }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { return ("lookup.unknown",""); }
        }

        internal static string Check(Row r, string manualId = null, ThumbnailMode? reviewed = null,
            PlatformPlan plan = null)
        {
            r.problem = null;
            if (!UploadQueue.Valid(r.Resolve())) return T("missing");
            r.ReconcileDestination();
            if (manualId != null)
            {
                if (!ValidId(manualId)) return T("badId");
                if (Q.rows.Any(o => o != r && o.Blueprint == manualId)) return T("duplicate");
            }
            else if (Q.Duplicate(r)) return T("duplicate");
            r.problem = UploadQueue.Missing(r.source);
            if (r.problem) return T("script",r.problem.name);
            if (manualId == null && plan?.retryNew == true)
            {
                if (!r.CanRetryNew(plan.owner) || (r.createdId ?? "") != plan.previousId) return T("retry.blocked");
            }
            else if (manualId == null && r.Blueprint == "" && r.needsId) return T("useList");
            if ((reviewed ?? r.Mode(manualId ?? r.Blueprint,manualId != null)) == ThumbnailMode.Custom &&
                !AvatarThumbnail.ValidImage(AvatarThumbnail.OverridePath(r.image))) return T("image");
            return "";
        }

        static void Fail(Row r, string error)
        {
            r.errorHidden = false;
            r.error = error;
            r.status = "failed";
            Q.Store();
        }

        internal static bool Retry(int attempt, int retries, string id, Exception error) =>
            attempt <= Mathf.Clamp(retries,0,3) && !string.IsNullOrEmpty(id) &&
            !(error is OwnershipException or ValidationException or BuildBlockedException or UnconfirmedUploadException or PostUploadException or OperationCanceledException);

        public static void Run(Row single = null,string retryOwner = null,string previousId = null)
        {
            if (Busy || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            Q.InitializeTargets();
            var selected = Q.platforms;
            var issue = Targets.Issue(selected);
            if (issue != "") { Message = issue; return; }
            if (APIUser.CurrentUser == null || !VRCSdkControlPanel.TryGetBuilder<IVRCSdkAvatarBuilderApi>(out _))
            { Message = T("login"); return; }
            bool retryNew = retryOwner != null;
            if (retryNew && (APIUser.CurrentUser.id != retryOwner || single == null ||
                !single.CanRetryNew(retryOwner) || (single.createdId ?? "") != previousId))
            { Message = T("retry.blocked"); return; }
            var candidates = single == null ? Q.rows.Where(r => r.included) : new[] { single };
            var rows = candidates.Where(r => (r.allowed & selected) != Platforms.None).ToArray();
            if (rows.Length == 0) { Message = T("platform.noMatch"); return; }
            Q.platforms = selected;
            var plan = new PlatformPlan
            {
                owner = APIUser.CurrentUser.id, original = EditorUserBuildSettings.activeBuildTarget,
                targets = Targets.Selected(Q.platforms), keys = rows.Select(r => r.key).ToArray(),
                manual = single != null && !retryNew, retryNew = retryNew, previousId = previousId, start = Now
            };
            Execute(plan,true);
        }

        internal sealed class SellerException : Exception
        {
            public SellerException() : base(T("sale")) { }
        }

        internal static void VerifyDestination(VRCAvatar data,string id,string owner)
        {
            if (data.ID != id || data.AuthorId != owner || data.PendingUpload)
                throw new Exception(T("owner"));
            if (data.Lock) throw new SellerException();
        }

        static async Task<VRCAvatar> Details(Row row,string id,string owner,CancellationToken token)
        {
            if (string.IsNullOrEmpty(id))
                return new VRCAvatar { Name = row.UploadName, Description = "", ReleaseStatus = "private", Tags = new() };
            var data = await VRCApi.GetAvatar(id,true,token);
            token.ThrowIfCancellationRequested();
            VerifyDestination(data,id,owner);
            if (row.remoteId != id) row.DisposePreview();
            row.online = data;
            row.remote = data.Name;
            row.remoteId = id;
            return data;
        }

        static async Task<NameCheck.Choice[]> Names(Row[] rows,string owner)
        {
            using var cts = new CancellationTokenSource();
            current = cts;
            Message = T("names.busy");
            try
            {
                var choices = await NameCheck.Scan(rows,owner,cts.Token);
                Message = "";
                foreach (var choice in choices)
                {
                    var row = choice.row;
                    row.nameChoice = choice.matches.Length == 0 ? null : choice;
                    if (choice.decision == NameCheck.Choice.Skip)
                    {
                        row.included = false;
                        row.status = "skipped";
                        row.nameChoice = null;
                    }
                }
                return choices;
            }
            catch (OperationCanceledException) { Message = T("names.cancel"); }
            catch (Exception) { Message = T("names.unavailable"); }
            finally { current = null; }
            foreach (var row in rows)
                if (row.status == "ready") row.status = "names.incomplete";
            return null;
        }

        internal static async void Precheck()
        {
            if (Busy) return;
            running = true;
            stop = false;
            Message = "";
            try
            {
                var selected = Q.rows.Where(r => r.included).ToArray();
                foreach (var row in selected)
                {
                    row.ShowNotices();
                    row.error = Check(row);
                    if (row.error == "" && row.Information(row.Blueprint) != InfoMode.Keep &&
                        !(row.Information(row.Blueprint) == InfoMode.Custom ? row.customInfo : Q.defaultInfo).Valid)
                        row.error = T("info.invalid");
                    row.status = row.error == "" ? "ready" : "failed";
                }
                var fresh = selected.Where(r => r.source && r.Blueprint == "" && !r.needsId).ToArray();
                if (fresh.Length == 0) return;
                var choices = await Names(fresh,APIUser.CurrentUser?.id);
                if (choices == null) return;
                foreach (var c in choices.Where(c => c.Update))
                {
                    c.row.error = Check(c.row,c.decision,ThumbnailMode.Keep);
                    c.row.status = c.row.error == "" ? "ready" : "failed";
                }
                Message = T("names.checked",choices.Length,choices.Count(c => c.matches.Length > 0));
            }
            catch (Exception e) { Message = e.Message; }
            finally { running = false; Q.Store(); }
        }

        static async Task<bool> Prepare(PlatformPlan plan,Row[] rows)
        {
            var candidates = rows.Where(r => !plan.manual && r.source && r.Blueprint == "" &&
                (!r.needsId || plan.retryNew)).ToArray();
            var choices = candidates.Length == 0 ? Array.Empty<NameCheck.Choice>() : await Names(candidates,plan.owner);
            if (choices == null) return false;
            var review = new Dictionary<Row,VRCAvatar>();
            foreach (var row in rows)
            {
                if (stop) return false;
                var choice = choices.FirstOrDefault(c => c.row == row);
                if (choice?.decision == NameCheck.Choice.Skip) continue;
                if (choice != null && !choice.Valid(plan.owner) ||
                    choice == null && !plan.manual && row.source && row.Blueprint == "" && (!row.needsId || plan.retryNew))
                    throw new Exception(T("names.changed"));
                Active = row;
                row.ShowNotices();
                row.status = "review";
                row.error = "";
                row.seconds = row.attempt = 0;
                using var cts = new CancellationTokenSource();
                current = cts;
                try
                {
                    bool matched = choice?.Update == true;
                    var manualId = matched ? choice.decision : plan.manual ? (row.manualId ?? "").Trim() : null;
                    var issue = Check(row,manualId,matched ? ThumbnailMode.Keep : null,plan);
                    if (issue != "") { Fail(row,issue); continue; }
                    var item = new PlatformPlan.Item(row,manualId ?? row.Blueprint,plan.manual,matched);
                    var data = await Details(row,item.destination,plan.owner,cts.Token);
                    if (!item.Matches(row)) throw new Exception(T("owner"));
                    if (matched && !choice.matches.Any(a => a.id == data.ID && a.name == data.Name))
                        throw new Exception(T("names.changed"));
                    item.info = InfoPlan.Create(row,data,plan.manual,matched,Q.defaultInfo);
                    await item.info.ValidateStyles();
                    cts.Token.ThrowIfCancellationRequested();
                    plan.items.Add(item);
                    review.Add(row,data);
                    row.status = "ready";
                }
                catch (SellerException e) { row.status = "skipped"; row.error = e.Message; }
                catch (OperationCanceledException) { row.status = "skipped"; }
                catch (Exception e) { Fail(row,e.ToString()); }
                finally { current = null; Active = null; }
            }
            if (stop || review.Count == 0) return false;
            if (plan.items.Where(i => i.destination != "").GroupBy(i => i.destination,StringComparer.OrdinalIgnoreCase)
                .Any(group => group.Count() > 1)) throw new Exception(T("duplicate"));
            plan.targets = plan.targets.Where(t => plan.items.Any(item => item.Includes(t))).ToArray();
            if (!await Review.Ask(review,plan) || stop) return false;
            return await Agreements(plan,review,
                () => APIUser.CurrentUser?.id == plan.owner && APIUser.CurrentUser.canPublishAvatars &&
                    EditorUserBuildSettings.activeBuildTarget == plan.original &&
                    !EditorApplication.isPlayingOrWillChangePlaymode,
                (pipeline,data) => VRCCopyrightAgreement.CheckCopyrightAgreement(pipeline,data));
        }

        // The SDK owns both the dialog and the consent record. Run it serially
        // for reviewed updates before any build or switch. Creation needs the
        // ID reserved inside BuildAndUpload, so leave its check to the builder.
        internal static async Task<bool> Agreements(PlatformPlan plan,Dictionary<Row,VRCAvatar> review,
            Func<bool> ready,Func<PipelineManager,VRCAvatar,Task> prompt)
        {
            foreach (var item in plan.items.ToArray())
            {
                if (stop) return false;
                if (string.IsNullOrEmpty(item.destination)) continue;
                var row = review.Keys.Single(r => r.key == item.key);
                var data = review[row];
                Active = row;
                row.status = "consent";
                using var cts = new CancellationTokenSource();
                current = cts;
                GameObject temporary = null;
                try
                {
                    if (!ready() || !item.Matches(row)) throw new Exception(T("owner"));
                    VerifyDestination(data,item.destination,plan.owner);
                    var pipeline = row.source.GetComponent<PipelineManager>();
                    if (item.manual && (!pipeline || pipeline.blueprintId != item.destination))
                    {
                        // Do not change the source just to check a manual ID.
                        temporary = new GameObject(row.label) { hideFlags = HideFlags.HideAndDontSave };
                        temporary.SetActive(false);
                        pipeline = temporary.AddComponent<PipelineManager>();
                        pipeline.blueprintId = item.destination;
                    }
                    if (!pipeline || pipeline.blueprintId != item.destination) throw new Exception(T("owner"));
                    using (new AgreementWatch()) await prompt(pipeline,data);
                    cts.Token.ThrowIfCancellationRequested();
                    if (!ready() || !item.Matches(row)) throw new Exception(T("owner"));
                    row.status = "ready";
                }
                catch (OperationCanceledException) when (cts.IsCancellationRequested)
                {
                    row.status = "skipped";
                    plan.items.Remove(item);
                }
                catch (Exception e)
                {
                    // A declined or unverified agreement never starts a batch.
                    Fail(row,e.ToString());
                    Message = T("consent.stopped",row.label);
                    return false;
                }
                finally
                {
                    if (temporary) UnityEngine.Object.DestroyImmediate(temporary);
                    current = null;
                    Active = null;
                }
            }
            plan.targets = plan.targets.Where(t => plan.items.Any(item => item.Includes(t))).ToArray();
            return !stop && plan.items.Count > 0;
        }

        // Every pass uses the public single-target builder. Unity reloads scripts on a target change.
        static async void Execute(PlatformPlan plan,bool first)
        {
            running = true;
            stop = false;
            Message = "";
            try
            {
                foreach (var r in Q.rows) r.Resolve();
                var rows = plan.keys.Select(key => Q.rows.Single(r => r.key == key)).ToArray();
                if (first && !await Prepare(plan,rows))
                {
                    if (plan.items.Count == 0 && string.IsNullOrEmpty(Message)) Message = Summary(rows,plan.start);
                    return;
                }
                if (plan.owner != APIUser.CurrentUser?.id || EditorApplication.isPlayingOrWillChangePlaymode ||
                    (first && plan.original != EditorUserBuildSettings.activeBuildTarget))
                    throw new Exception(T("owner"));
                if (first)
                {
                    foreach (var item in plan.items)
                        rows.Single(row => row.key == item.key).completed = Platforms.None;
                }
                if (first && plan.Target != EditorUserBuildSettings.activeBuildTarget)
                {
                    Switch(plan);
                    return;
                }
                if (!plan.Valid(APIUser.CurrentUser?.id,EditorUserBuildSettings.activeBuildTarget))
                    throw new Exception(T("owner"));
                int index = 0;
                var pass = plan.items.Where(i => i.Includes(plan.Target)).ToArray();
                foreach (var item in pass)
                {
                    if (stop) break;
                    var row = rows.Single(r => r.key == item.key);
                    Active = row;
                    using var cts = new CancellationTokenSource();
                    current = cts;
                    try
                    {
                        if (index++ > 0 || plan.index > 0) await Wait(Q.delay,cts.Token);
                        await UploadRow(plan,item,row,cts.Token);
                        row.nameChoice = null;
                        row.completed |= Targets.Flag(plan.Target);
                        row.included = false;
                        row.status = plan.LastFor(item) ? "success" : "ready";
                        row.error = row.uploadFailure = "";
                    }
                    catch (PostUploadException e)
                    {
                        RecordWarning(row,plan.Target,e);
                        plan.items.Remove(item);
                    }
                    catch (SellerException e)
                    {
                        row.status = "skipped";
                        row.error = e.Message;
                        plan.items.Remove(item);
                    }
                    catch (OperationCanceledException) { row.status = "skipped"; plan.items.Remove(item); }
                    catch (Exception e)
                    {
                        row.uploadFailure = Targets.Name(plan.Target) + " · " + e;
                        Fail(row,row.uploadFailure);
                        plan.items.Remove(item);
                    }
                    finally
                    {
                        Active = null;
                        current = null;
                        Until = 0;
                        Q.Store();
                    }
                    bool moreWork = index < pass.Length || plan.NextIndex() >= 0;
                    if (!stop && row.status == "failed" && !await AfterFailure(row,Q.onError,moreWork))
                        stop = true;
                    if (stop) break;
                    if (Q.freeMemory && moreWork && row.status != "skipped")
                    {
                        EditorUtility.UnloadUnusedAssetsImmediate();
                        GC.Collect();
                    }
                    await Task.Yield();
                }
                int next = plan.NextIndex();
                if (!stop && next >= 0)
                {
                    if (!plan.Valid(APIUser.CurrentUser?.id,EditorUserBuildSettings.activeBuildTarget))
                        throw new Exception(T("platform.interrupted"));
                    plan.index = next;
                    Switch(plan);
                    return;
                }
                foreach (var row in rows.Where(r => r.status == "ready")) row.status = "skipped";
                Message = Summary(rows,plan.start);
                if (Q.beep) EditorApplication.Beep();
                if (Hook.Length > 0) await Notify();
                Restore(plan);
            }
            catch (Exception e) { Message = e.ToString(); }
            finally
            {
                if (!plan.manual && Q.rows.Any(r => r.needsId)) ShowResults = true;
                Active = null;
                current = null;
                running = false;
                Q.Store();
            }
        }

        internal static void RecordWarning(Row row,BuildTarget target,PostUploadException warning)
        {
            row.completed |= Targets.Flag(target);
            row.included = false;
            row.status = "uploadedWarning";
            row.errorHidden = false;
            row.error = warning.Message;
            row.uploadFailure = Targets.Name(target) + " · " + warning;
        }

        internal static string Summary(Row[] rows,double start) => T("summary",rows.Count(r => r.status == "success"),
            rows.Count(r => r.status == "failed"),rows.Count(r => r.status is "skipped" or "ready"),(int)(Now-start),
            rows.Count(r => r.status == "uploadedWarning"));

        static async Task UploadRow(PlatformPlan plan,PlatformPlan.Item item,Row row,CancellationToken token)
        {
            string id = item.destination;
            bool followUp = !plan.FirstFor(item);
            bool last = plan.LastFor(item);
            string overrideId = item.manual || followUp ? id : null;
            for (int i = 0; i <= Q.retries; i++)
            {
                token.ThrowIfCancellationRequested();
                if (!item.Matches(row) || !plan.Valid(APIUser.CurrentUser?.id,EditorUserBuildSettings.activeBuildTarget))
                    throw new Exception(T("owner"));
                var issue = Check(row,overrideId,item.thumbnail,plan);
                if (issue != "") throw new Exception(issue);
                row.status = "review";
                if (plan.retryNew && !item.matched && !followUp && !string.IsNullOrEmpty(plan.previousId))
                {
                    var result = await Lookup(plan.previousId,plan.owner,key => VRCApi.GetAvatar(key,true,token));
                    token.ThrowIfCancellationRequested();
                    if (result.state != "lookup.absent") throw new Exception(T("retry.blocked"));
                }
                // The first eligible target can come after a domain reload.
                if (!followUp) await item.info.ValidateStyles();
                var data = await Details(row,id,plan.owner,token);
                token.ThrowIfCancellationRequested();
                if (!item.Matches(row) || !plan.Valid(APIUser.CurrentUser?.id,EditorUserBuildSettings.activeBuildTarget))
                    throw new Exception(T("owner"));
                if (!VRCSdkControlPanel.TryGetBuilder<IVRCSdkAvatarBuilderApi>(out var builder))
                    throw new Exception(T("login"));
                if (!followUp) data = item.info.Apply(data);
                else if (!item.info.MatchesUploaded(data) || !item.info.after.SameStyles(AvatarInfo.Read(data)))
                    throw new InvalidOperationException(T("info.changed"));
                item.CheckImage(data.ImageUrl,i > 0);
                row.attempt = i + 1;
                row.status = "running";
                Started = Now;
                Q.Store();
                double previous = row.seconds;
                try
                {
                    using var thumbnail = AvatarThumbnail.Prepare(row,Q.SolidBackground,item.thumbnail);
                    token.ThrowIfCancellationRequested();
                    await Publish(row,data,item.manual,async target =>
                    {
                        token.ThrowIfCancellationRequested();
                        if (!plan.Valid(APIUser.CurrentUser?.id,EditorUserBuildSettings.activeBuildTarget))
                            throw new OperationCanceledException();
                        await Upload(builder,target,data,thumbnail?.FileName,token);
                        item.Uploaded(row);
                        if (!followUp)
                        {
                            string assigned = target.GetComponent<PipelineManager>().blueprintId;
                            if (id == "")
                            {
                                row.creationConfirmed = true;
                                row.createdId = assigned;
                            }
                            Q.Store();
                            try { await item.info.VerifyStyles(assigned,plan.owner,token); }
                            catch (Exception e) { throw new PostUploadException(T("info.partial",assigned),e); }
                        }
                    },last,followUp,item.saveNewId,item.matched);
                    item.Advance(row,plan.manual && last);
                    return;
                }
                catch (Exception ex)
                {
                    if (ex is PostUploadException) throw;
                    token.ThrowIfCancellationRequested();
                    if (!Retry(row.attempt,Q.retries,id,ex)) throw;
                }
                finally { row.seconds = previous + Now - Started; }
                if (item.manual && !EditorUtility.IsPersistent(row.source)) item.sourceId = id;
                await Wait(Math.Max(1,Q.delay),token);
            }
        }

        static async Task Wait(int seconds, CancellationToken token)
        {
            Active.status = "waiting";
            Until = Now + seconds;
            while (Now < Until) await Task.Delay(100,token);
            Until = 0;
        }

        internal static async Task Publish(Row r, VRCAvatar data, bool manual, Func<GameObject,Task> upload,
            bool last = true,bool followUp = false,bool saveNewId = false,bool matched = false)
        {
            var source = r.source;
            string before = r.Blueprint;
            bool prefab = EditorUtility.IsPersistent(source);
            bool active = source.activeSelf;
            var target = prefab ? (GameObject)PrefabUtility.InstantiatePrefab(source) : source;
            try
            {
                target.SetActive(true);
                if (!target.activeInHierarchy) throw new Exception(T("parent"));
                if (!target.GetComponent<PipelineManager>()) Undo.AddComponent<PipelineManager>(target);
                if (string.IsNullOrEmpty(data.ID))
                {
                    r.needsId = true;
                    r.creationOwner = APIUser.CurrentUser?.id;
                    r.creationConfirmed = false;
                    r.included = false;
                    Q.Store();
                    // The SDK assigns the ID and may clear it again after cancellation.
                    // Read the final value before a temporary prefab instance is destroyed.
                    try { await upload(target); r.creationConfirmed = true; }
                    finally
                    {
                        if (target && target.TryGetComponent<PipelineManager>(out var pipeline))
                            r.createdId = pipeline.blueprintId;
                    }
                }
                else
                {
                    if (manual || (followUp && prefab && before == "")) SetId(target,data.ID);
                    if (target.GetComponent<PipelineManager>().blueprintId != data.ID) throw new Exception(T("owner"));
                    await upload(target);
                }
                // Only write after the final confirmed upload. The setting never
                // authorizes a manual destination or a write through a scene instance.
                if (last && prefab && !matched && (manual ? r.writeBack : saveNewId))
                {
                    var id = manual ? data.ID : r.createdId;
                    if (!source || r.source != source || r.Blueprint != before || string.IsNullOrEmpty(id) ||
                        (!manual && (before != "" || (!string.IsNullOrEmpty(data.ID) && (!followUp || data.ID != id)))))
                        throw new PostUploadException(T("save",id),null);
                    try { SetId(source,id); }
                    catch (Exception e) { throw new PostUploadException(T("save",id),e); }
                }
                if (last && !prefab && Q.hide) active = false;
            }
            finally
            {
                if (prefab && target) UnityEngine.Object.DestroyImmediate(target);
                else if (target) target.SetActive(active);
            }
        }

        internal static bool Confirmed(string requested, string assigned, string reported) =>
            !string.IsNullOrWhiteSpace(reported) && reported == assigned &&
            (string.IsNullOrEmpty(requested) || reported == requested);

        static async Task Upload(IVRCSdkAvatarBuilderApi builder, GameObject target, VRCAvatar data,
            string thumbnailPath, CancellationToken token)
        {
            var pipeline = target.GetComponent<PipelineManager>();
            if ((pipeline.blueprintId ?? "") != (data.ID ?? "")) throw new Exception(T("owner"));
            string confirmed = null;
            void Success(object sender,string id) => confirmed = id;
            builder.OnSdkUploadSuccess += Success;
            try
            {
                using var watch = new AgreementWatch();
                await builder.BuildAndUpload(target,PerPlatformOverrides.GetPlatformOverrides(target),data,thumbnailPath,token);
                if (!pipeline || !Confirmed(data.ID,pipeline.blueprintId,confirmed))
                    throw new UnconfirmedUploadException();
            }
            finally { builder.OnSdkUploadSuccess -= Success; }
        }

        internal sealed class PostUploadException : Exception
        {
            public PostUploadException(string message, Exception inner) : base(message,inner) { }
        }

        internal sealed class UnconfirmedUploadException : Exception
        {
            public UnconfirmedUploadException() : base(T("unconfirmed")) { }
        }

        [Serializable] class Payload { public string text, content; }
        static async Task Notify()
        {
            if (!Uri.TryCreate(Hook,UriKind.Absolute,out var uri) || uri.Scheme != "https")
            { Message += " " + T("hookError"); return; }
            try
            {
                var escaped = JsonUtility.ToJson(new Payload { text = Message });
                string body = uri.Host.EndsWith(".feishu.cn") || uri.Host.EndsWith(".larksuite.com")
                    ? "{\"msg_type\":\"text\",\"content\":" + escaped + "}"
                    : uri.Host.Contains("discord") ? JsonUtility.ToJson(new Payload { content = Message }) : escaped;
                using var req = new UnityWebRequest(Hook,"POST");
                req.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));
                req.SetRequestHeader("Content-Type","application/json");
                req.timeout = 12;
                req.redirectLimit = 0;
                var op = req.SendWebRequest();
                while (!op.isDone) await Task.Yield();
                if (req.result != UnityWebRequest.Result.Success) Message += " " + T("hookError");
            }
            catch { Message += " " + T("hookError"); }
        }
    }
}
