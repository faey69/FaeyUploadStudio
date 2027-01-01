using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;
using VRC.Core;
using VRC.SDK3A.Editor;
using VRC.SDKBase;
using VRC.SDKBase.Editor;
using VRC.SDKBase.Editor.Api;
using static Faey.Uploads.L10n;

namespace Faey.Uploads
{
    internal static class Batch
    {
        static UploadQueue Q => UploadQueue.instance;
        static CancellationTokenSource current;
        static bool stop;
        public static bool Busy { get; private set; }
        public static Row Active { get; private set; }
        public static bool ShowResults;
        public static string Hook = "";
        static string message;
        public static int MessageRevision { get; private set; }
        public static string Message
        {
            get => message;
            set { message = value; MessageRevision++; }
        }
        public static double Until, Started;
        public static double Now => EditorApplication.timeSinceStartup;
        public static void Skip(bool all)
        {
            stop |= all;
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

        internal static string Check(Row r, string manualId = null)
        {
            r.problem = null;
            if (!UploadQueue.Valid(r.Resolve())) return T("missing");
            if (manualId != null)
            {
                if (!manualId.StartsWith("avtr_",StringComparison.Ordinal) ||
                    !Guid.TryParseExact(manualId.Substring(5),"D",out _)) return T("badId");
                if (Q.rows.Any(o => o != r && o.Blueprint == manualId)) return T("duplicate");
            }
            else if (Q.Duplicate(r)) return T("duplicate");
            r.problem = UploadQueue.Missing(r.source);
            if (r.problem) return T("script",r.problem.name);
            if (manualId == null && r.Blueprint == "")
            {
                if (r.needsId) return T("useList");
                if (!string.IsNullOrEmpty(r.image) && AvatarThumbnail.OverridePath(r.image) == null) return T("image");
            }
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
            !(error is OwnershipException or LocalSaveException or OperationCanceledException);

        public static async void Run(Row manual = null)
        {
            if (Busy) return;
            if (APIUser.CurrentUser == null || !VRCSdkControlPanel.TryGetBuilder<IVRCSdkAvatarBuilderApi>(out var builder))
            {
                Message = T("login");
                return;
            }
            stop = false;
            Message = "";
            double start = Now;
            var rows = manual == null ? Q.rows.Where(r => r.included).ToArray() : new[] { manual };
            var overrideId = manual == null ? null : (manual.manualId ?? "").Trim();
            var originals = rows.ToDictionary(r => r,r => { r.Resolve(); return r.Blueprint; });
            var platform = EditorUserBuildSettings.activeBuildTarget;
            var plans = new Dictionary<Row,VRCAvatar>();
            var owner = APIUser.CurrentUser.id;
            Busy = true;
            try
            {
                foreach (var r in Q.rows) r.Resolve();
                foreach (var r in rows)
                {
                    r.ShowNotices();
                    r.status = "ready";
                    r.error = "";
                    r.seconds = r.attempt = 0;
                }
                foreach (var r in rows)
                {
                    if (stop) break;
                    Active = r;
                    r.status = "review";
                    using var cts = new CancellationTokenSource();
                    current = cts;
                    try
                    {
                        var issue = Check(r,overrideId);
                        if (issue != "") { Fail(r,issue); continue; }
                        var id = overrideId ?? r.Blueprint;
                        var data = new VRCAvatar { Name = r.source.name, Description = "", ReleaseStatus = "private", Tags = new() };
                        if (id != "")
                        {
                            data = await VRCApi.GetAvatar(id,true,cts.Token);
                            cts.Token.ThrowIfCancellationRequested();
                            if (data.ID != id || data.AuthorId != owner || data.PendingUpload || originals[r] != r.Blueprint)
                                throw new Exception(T("owner"));
                            r.remote = data.Name;
                            r.remoteId = id;
                        }
                        cts.Token.ThrowIfCancellationRequested();
                        plans.Add(r,data);
                        r.status = "ready";
                    }
                    catch (OperationCanceledException) { r.status = "skipped"; }
                    catch (Exception e) { Fail(r,e.ToString()); }
                    finally { current = null; }
                }

                Active = null;
                if (stop || plans.Count == 0) { Message = T("summary",0,rows.Count(r => r.status == "failed"),
                    rows.Count(r => r.status != "failed"),(int)(Now-start)); return; }
                if (!await Review.Ask(plans) || stop) return;
                foreach (var pair in plans.ToArray())
                {
                    if (stop || owner != APIUser.CurrentUser?.id || platform != EditorUserBuildSettings.activeBuildTarget) return;
                    var id = pair.Value.ID;
                    if (string.IsNullOrEmpty(id)) continue;
                    try { await Review.Record(id); }
                    catch (Exception e)
                    {
                        Fail(pair.Key,e.ToString());
                        plans.Remove(pair.Key);
                    }
                }
                int index = 0;
                foreach (var r in rows.Where(plans.ContainsKey))
                {
                    if (stop) break;
                    Active = r;
                    using var cts = new CancellationTokenSource();
                    current = cts;
                    try
                    {
                        if (index++ > 0) await Wait(Q.delay,cts.Token);
                        var data = plans[r];
                        string expected = originals[r];
                        for (int i = 0; i <= Q.retries; i++)
                        {
                            cts.Token.ThrowIfCancellationRequested();
                            var issue = Check(r,overrideId);
                            if (issue != "" || r.Blueprint != expected || (overrideId ?? r.Blueprint) != (data.ID ?? "") || APIUser.CurrentUser?.id != owner ||
                                platform != EditorUserBuildSettings.activeBuildTarget || EditorApplication.isPlayingOrWillChangePlaymode)
                            { Fail(r,issue != "" ? issue : T("owner")); break; }
                            r.attempt = i + 1;
                            r.status = "running";
                            Started = Now;
                            Q.Store();
                            try
                            {
                                using var thumbnail = string.IsNullOrEmpty(data.ID) ? new AvatarThumbnail(r,Q.SolidBackground) : null;
                                cts.Token.ThrowIfCancellationRequested();
                                await Publish(r,data,overrideId != null,target => thumbnail != null
                                    ? Create(builder,target,r,data,thumbnail.FileName,cts.Token)
                                    : Update(builder,target,data,cts.Token));
                                r.status = "success";
                                r.included = false;
                                r.error = "";
                                break;
                            }
                            catch (Exception ex) when (!(ex is OperationCanceledException))
                            {
                                if (cts.IsCancellationRequested) { r.status = "skipped"; break; }
                                Fail(r,ex.ToString());
                                // A failed create may already have reserved a remote record.
                                if (!Retry(r.attempt,Q.retries,data.ID,ex)) break;
                            }
                            finally { r.seconds = Now - Started; }
                            if (manual != null && !EditorUtility.IsPersistent(r.source)) expected = overrideId;
                            await Wait(Math.Max(1,Q.delay),cts.Token);
                        }
                    }
                    catch (OperationCanceledException) { r.status = "skipped"; }
                    finally
                    {
                        current = null;
                        Until = 0;
                        Q.Store();
                    }
                    if (index % 5 == 0)
                    {
                        EditorUtility.UnloadUnusedAssetsImmediate();
                        GC.Collect();
                    }
                    await Task.Yield();
                }
                Message = T("summary",rows.Count(r => r.status == "success"),rows.Count(r => r.status == "failed"),
                    rows.Count(r => r.status == "skipped" || r.status == "ready"),(int)(Now-start));
                if (Q.beep) EditorApplication.Beep();
                if (Hook.Length > 0) await Notify();
            }
            catch (Exception e) { Message = e.ToString(); }
            finally
            {
                if (manual == null && rows.Any(r => r.needsId)) ShowResults = true;
                Active = null;
                current = null;
                Busy = false;
                Q.Store();
            }
        }

        static async Task Wait(int seconds, CancellationToken token)
        {
            Active.status = "waiting";
            Until = Now + seconds;
            while (Now < Until) await Task.Delay(100,token);
            Until = 0;
        }

        internal static async Task Publish(Row r, VRCAvatar data, bool manual, Func<GameObject,Task> upload)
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
                    r.included = false;
                    Q.Store();
                    await upload(target);
                }
                else
                {
                    if (manual) SetId(target,data.ID);
                    if (target.GetComponent<PipelineManager>().blueprintId != data.ID) throw new Exception(T("owner"));
                    await upload(target);
                    if (manual && prefab && r.writeBack)
                    {
                        if (!source || r.Blueprint != before) throw new LocalSaveException(T("save",data.ID),null);
                        try { SetId(source,data.ID); }
                        catch (Exception e) { throw new LocalSaveException(T("save",data.ID),e); }
                    }
                }
                if (!prefab && Q.hide) active = false;
            }
            finally
            {
                if (prefab && target) UnityEngine.Object.DestroyImmediate(target);
                else if (target) target.SetActive(active);
            }
        }

        static async Task Update(IVRCSdkAvatarBuilderApi builder, GameObject target, VRCAvatar data, CancellationToken token)
        {
            string confirmed = null;
            void Success(object sender,string id) => confirmed = id;
            builder.OnSdkUploadSuccess += Success;
            try
            {
                await builder.BuildAndUpload(target,data,null,token);
                if (confirmed != data.ID) throw new Exception(T("unconfirmed"));
            }
            finally { builder.OnSdkUploadSuccess -= Success; }
        }

        sealed class LocalSaveException : Exception
        {
            public LocalSaveException(string message, Exception inner) : base(message,inner) { }
        }

        // The SDK allocates IDs inside BuildAndUpload. Reserve explicitly so the user's
        // batch agreement can be recorded against the real ID before starting the build.
        static async Task Create(IVRCSdkAvatarBuilderApi builder, GameObject target, Row r,
            VRCAvatar draft, string path, CancellationToken token)
        {
            var owner = APIUser.CurrentUser;
            if (owner == null || !owner.canPublishAvatars) throw new Exception(T("login"));
            var data = await VRCApi.CreateAvatarRecord(draft,null,token);
            if (string.IsNullOrEmpty(data.ID)) throw new Exception(T("unconfirmed"));
            r.createdId = data.ID;
            Q.Store();
            data = await VRCApi.GetAvatar(r.createdId,true,token);
            if (data.ID != r.createdId || data.AuthorId != owner.id || !data.PendingUpload ||
                data.ReleaseStatus != "private" || APIUser.CurrentUser?.id != owner.id) throw new Exception(T("unconfirmed"));
            token.ThrowIfCancellationRequested();
            await Review.Record(data.ID);
            token.ThrowIfCancellationRequested();
            if (!target || !string.IsNullOrEmpty(target.GetComponent<PipelineManager>().blueprintId))
                throw new Exception(T("owner"));
            SetId(target,data.ID);
            string bundle = await builder.Build(target);
            token.ThrowIfCancellationRequested();
            if (!System.IO.File.Exists(bundle) || APIUser.CurrentUser?.id != owner.id ||
                target.GetComponent<PipelineManager>().blueprintId != data.ID) throw new Exception(T("owner"));
            var uploaded = await VRCApi.CreateNewAvatar(data.ID,data,bundle,path,null,token);
            if (uploaded.PendingUpload || uploaded.ID != data.ID) throw new Exception(T("unconfirmed"));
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
