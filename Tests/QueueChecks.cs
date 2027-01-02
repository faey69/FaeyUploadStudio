using System;
using System.Linq;
using System.Threading.Tasks;
using VRC.SDKBase.Editor.Api;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.Core;
using A = UnityEditor.AssetDatabase;

namespace Faey.Uploads
{
    // Copy into the package Editor folder only in a disposable test project.
    public static class QueueChecks
    {
        static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception(what);
        }

        public static void Run()
        {
            Check(Application.isBatchMode && Application.dataPath.Contains("FaeyUploadCheck"), "Use a temporary test project");
            string root = "Assets/Test" + Guid.NewGuid().ToString("N");
            var q = UploadQueue.instance;
            q.rows.Clear();
            q.ResetSettings();
            Check(q.retries == 0 && q.onError == ErrorAction.Continue && !q.saveNewPrefabIds &&
                !Batch.Retry(1,q.retries,"avtr_test",new Exception()),"Safe upload defaults");
            foreach (var height in new[] { 40f, 84f, 130f })
            {
                var (box,close) = Notice.Split(new Rect(7,12,330,height));
                Check(box.y == close.y && box.height == close.height && close.height == height &&
                    close.xMax == 337 && close.width == 26 && close.xMin - box.xMax == 4, "Full-height message close");
            }
            Batch.Message = "test";
            int revision = Batch.MessageRevision;
            Batch.Message = "test";
            Check(Batch.MessageRevision != revision,"Repeated notifications can be shown again");
            // A prior test run may have saved an explicit solid background.
            using (var state = new SerializedObject(q))
            {
                state.FindProperty("backgroundMode").enumValueIndex = 0;
                state.ApplyModifiedPropertiesWithoutUndo();
            }
            q.background = new Color(.35f,.43f,.56f,1f);
            Check(q.SceneBackground && q.SolidBackground == null,"Old default follows Scene view");
            q.background = Color.red;
            Check(!q.SceneBackground && q.SolidBackground == Color.red,"Old custom color preserved");
            q.SceneBackground = true;
            Check(q.SolidBackground == null && q.background == Color.red,"Remember custom color");
            q.folder = A.CreateFolder("Assets", root.Substring(7));
            A.CreateFolder(root, "Sub");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var a = new GameObject("A");
            PrefabUtility.SaveAsPrefabAsset(a, root + "/Plain.prefab");
            a.AddComponent<VRCAvatarDescriptor>();
            if (!a.GetComponent<PipelineManager>()) a.AddComponent<PipelineManager>();
            var b = UnityEngine.Object.Instantiate(a);
            b.SetActive(false);
            EditorSceneManager.SaveScene(scene, root + "/Scene.unity");
            GameObject Make(string name) => PrefabUtility.SaveAsPrefabAsset(a, root + "/" + name + ".prefab");
            var z = Make("Z");
            Make("Sub/Child");
            Check(q.Append(new[] { b, z, a, z }) == 3, "Mixed selection");
            Check(q.HasSceneAvatar, "Mixed queue can sort by hierarchy");
            Check(q.rows.All(r => !r.expanded), "Initially collapsed");
            q.rows[1].expanded = true;
            q.rows[1].included = false;
            q.rows[1].status = "success";
            var keys = q.rows.Select(r => r.key).ToArray();
            var collapsed = q.rows[0];
            q.Move(collapsed,-1);
            Check(q.rows[0] == collapsed, "Cannot move above first row");
            q.Move(collapsed,1);
            Check(q.rows[1] == collapsed && !collapsed.expanded && collapsed.included &&
                q.rows[0].expanded && !q.rows[0].included, "Move down preserves foldout and selection");
            q.Move(collapsed,0);
            q.Move(q.rows.Last(),q.rows.Count);
            Check(q.rows.Select(r => r.key).SequenceEqual(keys), "Move up and lower boundary");
            Make("B");
            Make("A");
            Check(q.Refresh() == 2 && q.rows[3].label == "A" && q.rows[4].label == "B", "Append order");
            Check(q.rows.Take(3).Select(r => r.key).SequenceEqual(keys), "Prefix");
            Check(q.rows.Single(r => r.expanded).source == z, "Refresh preserves only the open row");
            Check(A.MoveAsset(root + "/Z.prefab", root + "/Moved.prefab") == "", "Move");
            Check(q.Refresh() == 0 && !q.rows[1].included && q.rows[1].status == "success", "Idempotence");
            Check(q.Refresh() == 0, "Ignore subfolders");
            Check(q.Append(UploadQueue.SceneAvatars()) == 0, "Scene scan");
            q.Sort();
            Check(q.rows[2].expanded && !q.rows[2].included, "Foldout follows avatar independently of selection");
            Check(q.rows[0].source == a && q.rows[1].source == b, "Hierarchy");
            a.GetComponent<PipelineManager>().blueprintId = b.GetComponent<PipelineManager>().blueprintId = "avtr_test";
            Check(q.Duplicate(q.rows[0]), "Duplicate");
            var failed = q.rows[0];
            failed.error = Batch.Check(failed);
            failed.hiddenWarning = failed.error;
            failed.errorHidden = true;
            Check(Batch.Check(failed) == L10n.T("duplicate"),"Dismissal cannot bypass precheck");
            failed.ShowNotices();
            Check(failed.hiddenWarning == null && !failed.errorHidden && failed.error == L10n.T("duplicate"),
                "New checks restore notices without losing the log");
            Batch.SetId(a,"");
            Check(!q.Duplicate(q.rows[0]) && q.rows[0].Blueprint == "", "Detach scene");
            Batch.SetId(z,"avtr_test");
            Check(q.Duplicate(q.rows[1]), "Assign prefab");
            Batch.SetId(z,"");
            Check(!q.Duplicate(q.rows[1]), "Detach prefab");
            Check(Batch.Retry(3,3,"avtr_test",new Exception()) && !Batch.Retry(4,9,"avtr_test",new Exception()) &&
                !Batch.Retry(1,3,"",new Exception()) && !Batch.Retry(1,3,"avtr_test",new OperationCanceledException()),"Retry limits");
            Check(!Batch.Retry(1,3,"avtr_test",new VRC.SDKBase.Editor.OwnershipException("Declined")) &&
                !Batch.Retry(1,3,"avtr_test",new Batch.UnconfirmedUploadException()),"No retry after refusal or uncertain upload");
            var prefab = q.rows[2];
            var data = new VRCAvatar { ID = "avtr_12345678-1234-1234-1234-123456789012" };
            NameChecks(a,z,data.ID);
            RecoveryChecks(a,z,data.ID);
            AgreementPanelChecks();
            AgreementChecks(a,b,z,data.ID);
            WriteBackChecks(root,z,data.ID);
            Check(Batch.Confirmed(null,data.ID,data.ID) && Batch.Confirmed(data.ID,data.ID,data.ID) &&
                !Batch.Confirmed(null,null,null) && !Batch.Confirmed("",data.ID,null) &&
                !Batch.Confirmed(null,data.ID,"other") && !Batch.Confirmed(data.ID,"other","other"),
                "SDK success must match the assigned and requested IDs");
            Check(Batch.AfterFailure(prefab,ErrorAction.Continue,true).Result &&
                !Batch.AfterFailure(prefab,ErrorAction.Stop,true).Result,"Continue or stop on failure");
            Check(Batch.AfterFailure(prefab,ErrorAction.Pause,false).IsCompleted && Batch.PausedRow == null,
                "No pause after the final upload");
            var paused = Batch.AfterFailure(prefab,ErrorAction.Pause,true);
            Check(!paused.IsCompleted && Batch.PausedRow == prefab,"Pause while another target or avatar remains");
            Batch.Resume(true);
            Check(paused.Result && Batch.PausedRow == null,"Resume releases the queue");
            paused = Batch.AfterFailure(prefab,ErrorAction.Pause,true);
            Batch.Skip(true);
            Check(!paused.Result && Batch.PausedRow == null,"Stop from pause");
            q.onError = ErrorAction.Pause;
            q.freeMemory = false;
            var seller = new VRCAvatar { ID = data.ID, AuthorId = "test", Lock = true };
            try
            {
                Batch.VerifyDestination(seller,data.ID,"test");
                Check(false,"Marketplace uploads require the SDK seller flow");
            }
            catch (Batch.SellerException) { }
            seller.Lock = false;
            Batch.VerifyDestination(seller,data.ID,"test");
            Check(!Batch.Retry(1,3,data.ID,new VRC.SDKBase.Editor.ValidationException("invalid")) &&
                !Batch.Retry(1,3,data.ID,new VRC.SDKBase.Editor.BuildBlockedException("blocked")),
                "Do not retry validation failures or blocked builds");
            q.platforms = Platforms.PC | Platforms.Android;
            var targets = Targets.Selected(q.platforms | Platforms.IOS);
            Check(targets.SequenceEqual(new[] { BuildTarget.StandaloneWindows64, BuildTarget.Android, BuildTarget.iOS })
                && Targets.Issue(Platforms.None) != "" && Targets.Selected(Platforms.Android).Single() == BuildTarget.Android,
                "Target selection and PC-first ordering");
            var plan = new PlatformPlan { owner = "test", targets = targets, keys = new[] { prefab.key } };
            Check(prefab.allowed == Targets.Flag(EditorUserBuildSettings.activeBuildTarget),"Default per-avatar platform");
            prefab.allowed = Platforms.PC | Platforms.Android;
            plan.items.Add(new PlatformPlan.Item(prefab,""));
            var mobileOnly = new PlatformPlan.Item(prefab,"") { allowed = Platforms.Android };
            var pcOnly = new PlatformPlan.Item(prefab,"") { allowed = Platforms.PC };
            Check(plan.FirstFor(pcOnly) && plan.LastFor(pcOnly) && !mobileOnly.Includes(plan.Target) &&
                plan.NextIndex() == 1 && !plan.LastFor(plan.items[0]),"PC pass respects avatar limits");
            plan.index = 1;
            Check(plan.FirstFor(mobileOnly) && plan.LastFor(mobileOnly) && !plan.FirstFor(plan.items[0]) &&
                plan.NextIndex() == -1, "Android-only creation and empty iOS pass");
            plan.index = 2;
            Check(plan.NextIndex() == -1,"Last pass");
            plan.index = 0;
            GameObject created = null;
            Batch.Publish(prefab,new VRCAvatar(),false,g =>
            {
                created = g;
                var pipeline = g.GetComponent<PipelineManager>();
                Check(string.IsNullOrEmpty(pipeline.blueprintId),"SDK starts with an unassigned avatar");
                pipeline.blueprintId = data.ID;
                return Task.CompletedTask;
            }).GetAwaiter().GetResult();
            Check(!created && prefab.Blueprint == "" && prefab.createdId == data.ID && prefab.needsId,
                "Capture SDK ID before disposing the temporary instance");
            prefab.manualId = data.ID;
            Check(Batch.Check(prefab,"wrong") != "" && Batch.Check(prefab,data.ID) == "", "Manual ID");
            GameObject temp = null;
            Task Fake(GameObject g)
            {
                temp = g;
                Check(g.GetComponent<PipelineManager>().blueprintId == data.ID, "Instance ID");
                return Task.CompletedTask;
            }
            plan.items[0].Uploaded(prefab);
            plan.items[0].Advance(prefab,false);
            plan.index++;
            var restored = JsonUtility.FromJson<PlatformPlan>(JsonUtility.ToJson(plan));
            Check(restored.items.Single().Matches(prefab) && restored.items.Single().destination == data.ID &&
                restored.Valid("test",BuildTarget.Android) && !restored.Valid("other",BuildTarget.Android) &&
                !restored.Valid("test",BuildTarget.iOS), "Resume only reviewed destination, platform and user");
            Batch.Publish(prefab,data,false,Fake,false,true).GetAwaiter().GetResult();
            Check(!temp && prefab.Blueprint == "", "Additional platform reuses ID without writing to asset");
            Batch.Publish(prefab,data,true,Fake).GetAwaiter().GetResult();
            Check(!temp && prefab.Blueprint == "", "Temporary ID only");
            prefab.writeBack = true;
            Check(!restored.items.Single().Matches(prefab),"Changed write-back invalidates plan");
            Batch.Publish(prefab,data,true,Fake,false).GetAwaiter().GetResult();
            Check(prefab.Blueprint == "", "Write back only after final target");
            try
            {
                Batch.Publish(prefab,data,true,g => { temp = g; throw new OperationCanceledException(); }).GetAwaiter().GetResult();
                Check(false,"Expected cancellation");
            }
            catch (OperationCanceledException) { Check(!temp && prefab.Blueprint == "", "Cancelled"); }
            Batch.Publish(prefab,data,true,Fake).GetAwaiter().GetResult();
            Check(prefab.Blueprint == data.ID, "Persist ID");
            ReplacementChecks(prefab,data);
            Batch.SetId(prefab.source,"");
            Check(prefab.ReconcileDestination() && prefab.Mode("") == ThumbnailMode.Automatic,"Detach clears request");
            var sceneRow = q.rows[1];
            Batch.SetId(b,"");
            try
            {
                Batch.Publish(sceneRow,new VRCAvatar(),false,g =>
                {
                    var pipeline = g.GetComponent<PipelineManager>();
                    pipeline.blueprintId = data.ID;
                    pipeline.blueprintId = "";
                    throw new VRC.SDKBase.Editor.OwnershipException("Declined");
                }).GetAwaiter().GetResult();
                Check(false,"Expected SDK refusal");
            }
            catch (VRC.SDKBase.Editor.OwnershipException)
            {
                Check(string.IsNullOrEmpty(sceneRow.createdId),"Discard an ID cleared by the SDK");
            }
            Check(!b.activeSelf && sceneRow.needsId && !sceneRow.included, "New avatar history");
            Batch.Publish(sceneRow,data,true,Fake).GetAwaiter().GetResult();
            Check(!b.activeSelf && sceneRow.Blueprint == data.ID,"Manual scene upload");
            q.hide = true;
            b.SetActive(true);
            Batch.Publish(sceneRow,data,false,Fake).GetAwaiter().GetResult();
            Check(!b.activeSelf, "Deactivate the scene root after success");
            b.SetActive(true);
            try
            {
                Batch.Publish(sceneRow,data,false,g => throw new OperationCanceledException()).GetAwaiter().GetResult();
                Check(false,"Expected cancellation");
            }
            catch (OperationCanceledException) { Check(b.activeSelf, "Cancellation restores the active root"); }
            q.hide = false;
            var catalog = L10n.Load("en");
            Check(catalog.Count > 45, "English");
            Check(L10n.Choice("") == 0 && L10n.Choice("unknown") == 0, "Auto for unset and unknown preferences");
            Check(L10n.Resolve(0,SystemLanguage.Japanese) == "ja" &&
                L10n.Resolve(0,SystemLanguage.French) == "en", "Automatic language");
            Check(L10n.Resolve(L10n.Choice("en"),SystemLanguage.Japanese) == "en" &&
                L10n.Resolve(L10n.Choice("ja"),SystemLanguage.English) == "ja", "Language overrides");
            foreach (string code in new[] { "en","ja" })
            {
                var other = L10n.Load(code);
                Check(other.Count == catalog.Count, code);
                foreach (var pair in catalog)
                {
                    string value = other[pair.Key];
                    Check(!string.IsNullOrWhiteSpace(value),pair.Key);
                    string.Format(value,1,2,3,4,5);
                    for (int n = 0; n < 4; n++)
                        Check(value.Contains("{" + n + "}") == pair.Value.Contains("{" + n + "}"),pair.Key);
                }
            }
            var broken = Make("Broken");
            string file = A.GetAssetPath(broken);
            var text = System.IO.File.ReadAllText(file);
            var script = new System.Text.RegularExpressions.Regex(@"m_Script: \{fileID: [^}]+\}");
            System.IO.File.WriteAllText(file, script.Replace(text,
                "m_Script: {fileID: 11500000, guid: 88888888888888888888888888888888, type: 3}",1));
            A.ImportAsset(file,ImportAssetOptions.ForceUpdate);
            Check(UploadQueue.Missing(A.LoadAssetAtPath<GameObject>(file)), "Missing script");
            A.MoveAsset(file,root + "/Sub/Broken.prefab");
            var frame = new Framing();
            Check(frame.Zoom == 1, "Default framing");
            frame.Zoom = 2;
            frame.Drag(new Vector2(50,-25),200,false);
            frame.Drag(new Vector2(200,120),200,true);
            Check(frame.x == .25f && frame.y == .125f && frame.yaw == -160 && frame.pitch == 90,"Pan and orbit");
            prefab.SelectMode(prefab.manualId,ThumbnailMode.Automatic,true);
            q.Move(prefab,3);
            q.Refresh();
            q.Move(prefab,2);
            Check(q.rows[2].Mode(data.ID,true) == ThumbnailMode.Automatic,"Refresh and move preserve manual choice");
            q.saveNewPrefabIds = true;
            q.retries = 2;
            prefab.uploadFailure = "original failure";
            prefab.error = Batch.Check(prefab);
            Check(prefab.error == L10n.T("useList") && prefab.FailureLog == "original failure","Preserve failure on precheck");
            q.rows[2].customName = "  日曜日  ";
            q.rows[2].framing = frame;
            InformationChecks(q);
            q.Store();
            Debug.Log("QUEUE PASS");
        }

        static void InformationChecks(UploadQueue q)
        {
            var row = new Row();
            var shared = q.defaultInfo = new AvatarInfo
            {
                description = "テスト", primary = "A", secondary = "B", tags = new() { "tag" },
                warnings = new() { "content_sex" }
            };
            var fresh = new VRCAvatar { Name = "New", ReleaseStatus = "private", Tags = new() };
            var create = InfoPlan.Create(row,fresh,false,false,shared);
            Check(create.mode == InfoMode.Defaults && create.release == "private" &&
                create.Apply(fresh).Tags.SequenceEqual(new[]{"author_tag_tag","content_sex"}),"Private creation defaults");
            row.customInfo = shared.Copy();
            row.customInfo.tags.Clear();
            row.customInfo.warnings.Clear();
            row.SelectInfo("",false,InfoMode.Custom,Visibility.Public);
            Check(InfoPlan.Create(row,fresh,false,false,shared).Publishing && shared.tags.Count == 1 &&
                shared.warnings.Count == 1,"Public creation and independent custom draft");
            var data = new VRCAvatar { ID = "id", Name = "Online", Description = "Old", ReleaseStatus = "private",
                Tags = new() { "author_tag_old","system","content_horror","content_other" } };
            var keep = InfoPlan.Create(row,data,false,false,shared);
            Check(!keep.Changed && keep.Apply(data).Tags == data.Tags,"Updates preserve all fields");
            row.SelectInfo("id",false,InfoMode.Defaults,Visibility.Public);
            Check(!InfoPlan.Create(row,data,false,true,shared).Changed && !InfoPlan.Create(row,data,true,false,shared).Changed &&
                row.Information("other") == InfoMode.Keep && row.Access("other") == Visibility.Keep,"ID and route isolation");
            var plan = InfoPlan.Create(row,data,false,false,shared);
            var saved = JsonUtility.FromJson<InfoPlan>(JsonUtility.ToJson(plan));
            var changed = saved.Apply(data);
            Check(saved.Publishing && saved.Removed != "" && changed.Name == "Online" && changed.Styles.Secondary == "B" &&
                changed.Description == "テスト" && changed.Tags.SequenceEqual(new[]{"system","content_other","author_tag_tag","content_sex"}) &&
                data.Tags.Contains("author_tag_old"),"Reviewed changes persist across platform switches without mutating input");
            var priorStyles = InfoPlan.styles;
            try
            {
                InfoPlan.styles = new() { new() { StyleName = "A", ID = "styleA" }, new() { StyleName = "B", ID = "styleB" } };
                BlankDescriptionChecks(fresh);
                changed.Styles = default;
                var correction = saved.StyleCorrection(changed);
                Check(correction.Styles.Primary == "styleA" && correction.Styles.Secondary == "styleB" &&
                    correction.Tags == changed.Tags && correction.ReleaseStatus == "public","Style-only SDK correction uses IDs");
                changed.Description = "Someone edited this";
                bool blocked = false;
                try { saved.StyleCorrection(changed); } catch (InvalidOperationException) { blocked = true; }
                Check(blocked,"No style correction after another online edit");
            }
            finally { InfoPlan.styles = priorStyles; }
            data.Tags.Add("admin_content_reviewed");
            bool rejected = false;
            try { saved.Apply(data); } catch (InvalidOperationException) { rejected = true; }
            Check(rejected && InfoPlan.Create(row,data,false,false,shared).Removed == "","Moderation locks and drift");
            Check(AvatarInfo.Normalize(" Hi There ") == "hi_there" && !shared.CanAdd("tag") &&
                !shared.CanAdd("a,b") && !new AvatarInfo { tags = Enumerable.Range(0,10).Select(i => i.ToString()).ToList() }.CanAdd("x"),
                "Author tag rules");
            q.rows[2].customInfo = row.customInfo;
            q.rows[2].SelectInfo(q.rows[2].manualId,true,InfoMode.Custom,Visibility.Private);
        }

        static void BlankDescriptionChecks(VRCAvatar fresh)
        {
            var row = new Row();
            var fields = new AvatarInfo { primary = "A", warnings = new() { "content_sex" } };
            var plan = InfoPlan.Create(row,fresh,false,false,fields);
            var online = plan.Apply(fresh);
            online.ID = "new-id";
            online.Styles = default;
            Check(plan.MatchesUploaded(online),"Empty descriptions still match");
            online.Description = online.Name;
            var corrected = plan.StyleCorrection(online);
            Check(corrected.Styles.Primary == "styleA" && corrected.Description == online.Name &&
                corrected.Tags == online.Tags && plan.after.description == "","Preserve the returned description during style repair");
            var resumed = JsonUtility.FromJson<InfoPlan>(JsonUtility.ToJson(plan));
            Check(resumed.MatchesUploaded(online),"Name fallback survives platform reload");
            var update = online;
            update.Description = "";
            Check(!InfoPlan.Create(row,update,false,false,fields).MatchesUploaded(online),"Existing ID stays strict");
            fields.description = "Reviewed";
            Check(!InfoPlan.Create(row,fresh,false,false,fields).MatchesUploaded(online),"Explicit descriptions stay strict");
            var drift = online;
            drift.Description += "!";
            Check(!plan.MatchesUploaded(drift),"Exact name required");
            drift = online;
            drift.Tags = new();
            Check(!plan.MatchesUploaded(drift),"Missing warning blocks correction");
            drift = online;
            drift.ReleaseStatus = "public";
            Check(!plan.MatchesUploaded(drift),"Visibility drift blocks correction");
            drift = online;
            drift.Name = "Changed";
            Check(!plan.MatchesUploaded(drift),"Renames block correction");

            var warning = new Batch.PostUploadException("Style check",new InvalidOperationException());
            row.completed = Platforms.Android;
            row.createdId = online.ID;
            row.needsId = row.creationConfirmed = true;
            Batch.RecordWarning(row,BuildTarget.StandaloneWindows64,warning);
            var result = JsonUtility.FromJson<Row>(JsonUtility.ToJson(row));
            Check(result.status == "uploadedWarning" && !result.included && result.HasResult &&
                result.createdId == online.ID && result.creationConfirmed && !result.CanRetryNew("me") &&
                result.completed == (Platforms.PC | Platforms.Android) && result.FailureLog.Contains("Style check") &&
                !Batch.Retry(1,3,online.ID,warning),"Confirmed upload with warning persists without retry");
            Check(Batch.Summary(new[] { result, new Row { status = "success" }, new Row { status = "success" } },
                Batch.Now) == L10n.T("summary",2,0,0,0,1),"Separate warning count for the three-avatar test");
        }

        static void NameChecks(GameObject scene,GameObject prefab,string id)
        {
            var row = new Row { source = prefab, key = "asset", writeBack = true };
            Check(row.UploadName == prefab.name,"New upload defaults to root name");
            row.customName = "   Sunday  ";
            Check(row.UploadName == "Sunday" && prefab.name != row.UploadName,"Independent custom name");
            string id2 = "avtr_22222222-1234-1234-1234-123456789012";
            string id3 = "avtr_33333333-1234-1234-1234-123456789012";
            var first = new NameCheck.Online(id," " + prefab.name.ToLowerInvariant() + " ");
            var second = new NameCheck.Online(id2,"SUNDAY");
            var third = new NameCheck.Online(id3,"Sunday");
            var pages = NameCheck.Collect(offset => Task.FromResult(offset switch {
                0 => new[] { first }, 1 => new[] { second, third }, _ => Array.Empty<NameCheck.Online>()
            }),() => true).GetAwaiter().GetResult();
            Check(pages.Count == 3,"Read all owned-avatar pages, including a short page");
            var choice = new NameCheck.Choice(row,"me",pages);
            Check(choice.matches.Length == 3 && !NameCheck.Resolved(new[] { choice },_ => false),
                "Both names match with case and whitespace ignored, decision required");
            choice.decision = id2;
            row.nameChoice = choice;
            Check(NameCheck.Resolved(new[] { choice },_ => false) &&
                !NameCheck.Resolved(new[] { choice },key => key == id2),"Existing destination must be available");
            var repeat = new NameCheck.Choice(row,"me",pages);
            Check(repeat.decision == id2 && !NameCheck.Resolved(new[] { choice,repeat },_ => false),
                "Reuse same reviewed choice, never share destination across rows");
            Check(new NameCheck.Choice(row,"me",new[] { first }).decision == null &&
                new NameCheck.Choice(row,"other",pages).decision == null &&
                new NameCheck.Choice(row,"me",Array.Empty<NameCheck.Online>()).decision == null,
                "Changing matches, missing update or changed account requires review");
            var item = new PlatformPlan.Item(row,id2,false,true);
            var restored = JsonUtility.FromJson<PlatformPlan.Item>(JsonUtility.ToJson(item));
            Check(restored.manual && restored.matched && restored.Matches(row) &&
                restored.thumbnail == ThumbnailMode.Keep && !restored.saveNewId,"Matched update survives a platform switch");
            Batch.Publish(row,new VRCAvatar { ID = id2 },true,g =>
            {
                Check(g.GetComponent<PipelineManager>().blueprintId == id2,"Use chosen ID on temporary instance");
                return Task.CompletedTask;
            },matched:true).GetAwaiter().GetResult();
            Check(row.Blueprint == "" && !row.needsId,"Never write through an old manual setting");
            row.customName = "Different";
            Check(!choice.Valid("me") && !restored.Matches(row),"Changing custom name invalidates review");
            row.nameChoice = null;
            row.customName = "  ";
            Check(new NameCheck.Choice(row,"me",new[] { second }).decision == "" && row.UploadName == prefab.name,
                "Blank override falls back, unrelated name does not prompt");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = "Hierarchy outfit";
            var instanceRow = new Row { source = instance, customName = "Sunday" };
            var instanceChoice = new NameCheck.Choice(instanceRow,"me",new[] {
                first,second,new NameCheck.Online(id3,"Hierarchy outfit") });
            Check(instanceChoice.matches.Length == 3,"Match renamed instance, prefab and custom names");
            UnityEngine.Object.DestroyImmediate(instance);
            var sceneChoice = new NameCheck.Choice(new Row { source = scene },"me",new[] {
                new NameCheck.Online(id,scene.name) });
            sceneChoice.decision = "";
            choice.decision = NameCheck.Choice.Skip;
            Check(NameCheck.Resolved(new[] { choice,sceneChoice },_ => false),"Explicit skip and create");
            try
            {
                NameCheck.Collect(_ => Task.FromResult(new[] { first }),() => true).GetAwaiter().GetResult();
                Check(false,"Repeated pages must block");
            }
            catch (Exception e) when (e.Message == L10n.T("names.unavailable")) { }
            try
            {
                NameCheck.Collect(_ => Task.FromResult(new[] { first }),() => false).GetAwaiter().GetResult();
                Check(false,"Changed owner must stop pagination");
            }
            catch (OperationCanceledException) { }
        }

        static void RecoveryChecks(GameObject scene, GameObject prefab, string id)
        {
            var script = A.LoadAssetAtPath<MonoScript>(Review.AgreementPath);
            Check(script && script.text.Contains(VRC.SDKBase.VRCCopyrightAgreement.AgreementText),
                "GUI agreement and direct link match the installed SDK");
            var row = new Row { source = prefab, needsId = true, createdId = id, creationOwner = "me",
                status = "failed", uploadFailure = "test failure" };
            Check(row.SourceKey == "source.prefab" && new Row { source = scene }.SourceKey == "source.scene",
                "Source asset and scene labels");
            var plan = new PlatformPlan { retryNew = true, previousId = id, owner = "me" };
            Check(row.HasResult && Batch.Check(row) == L10n.T("useList") &&
                Batch.Check(row,plan:plan) == "" && row.FailureLog == "test failure","Recovery only through explicit review");
            var restored = JsonUtility.FromJson<PlatformPlan>(JsonUtility.ToJson(plan));
            Check(Batch.Check(row,plan:restored) == "" && !row.CanRetryNew("other"),"Retry bound to account");
            row.createdId = "";
            Check(Batch.Check(row,plan:restored) == L10n.T("retry.blocked"),"Saved ID changed");
            restored.previousId = "";
            Check(Batch.Check(row,plan:restored) == "" && row.needsId,"Missing ID requires explicit retry");
            row.manualId = id;
            Check(!row.CanRetryNew("me"),"Manual destination excludes retry as new");
            row.manualId = "";
            row.completed = Platforms.Android;
            Check(!row.CanRetryNew("me"),"Partial success excludes duplicate creation");
            row.completed = Platforms.None;
            row.creationConfirmed = true;
            Check(!row.CanRetryNew("me"),"Confirmed creation excludes duplicates after local save failure");

            var data = new VRCAvatar { ID = id, Name = "Test", AuthorId = "me" };
            string Lookup() => Batch.Lookup(id,"me",_ => Task.FromResult(data)).GetAwaiter().GetResult().state;
            Check(Lookup() == "lookup.found","Verified ID");
            data.PendingUpload = true;
            Check(Lookup() == "lookup.pending","Pending is not missing");
            data.PendingUpload = false;
            data.Lock = true;
            Check(Lookup() == "sale","Marketplace remains excluded");
            data.AuthorId = "other";
            Check(Lookup() == "lookup.other","Other account");
            data.ID = "wrong";
            Check(Lookup() == "lookup.unknown","Mismatched response");
            string Error(System.Net.HttpStatusCode code) => Batch.Lookup(id,"me",_ =>
                Task.FromException<VRCAvatar>(new RequestFailedException("test") { StatusCode = code }))
                .GetAwaiter().GetResult().state;
            Check(Error(System.Net.HttpStatusCode.NotFound) == "lookup.absent" &&
                Error(System.Net.HttpStatusCode.Forbidden) == "lookup.unknown" &&
                Error((System.Net.HttpStatusCode)429) == "lookup.unknown","Only 404 permits manual absence review");
            Check(Batch.Lookup("invalid","me",_ => throw new Exception()).Result.state == "badId",
                "Invalid ID rejected locally");
        }

        static void AgreementPanelChecks()
        {
            var root = new UnityEngine.UIElements.VisualElement();
            Check(AgreementWatch.Find(null) == null && AgreementWatch.Find(root) == null,"Missing panel and native dialog");
            var other = new VRC.SDKBase.Editor.Elements.Modal("Other","Unrelated",root);
            root.Add(other);
            other.Open();
            var agreement = new VRC.SDKBase.Editor.Elements.Modal("Test",VRC.SDKBase.VRCCopyrightAgreement.AgreementText,root);
            root.Add(agreement);
            Check(AgreementWatch.Find(root) == null,"Ignore unrelated and closed dialogs");
            agreement.Open();
            Check(AgreementWatch.Find(root) == agreement && agreement.IsOpen,"Detect SDK dialog without responding");
            agreement.Close();
            Check(AgreementWatch.Find(root) == null && other.IsOpen,"No stale prompt after dismissal");
        }

        static void AgreementChecks(GameObject fresh,GameObject existing,GameObject asset,string id)
        {
            var a = new Row { source = fresh, key = "new", allowed = Platforms.PC };
            var b = new Row { source = existing, key = "update", allowed = Platforms.PC };
            var c = new Row { source = asset, key = "manual", manualId = id, allowed = Platforms.PC };
            var plan = new PlatformPlan { owner = "test", targets = Targets.Order };
            plan.items.Add(new PlatformPlan.Item(a,""));
            plan.items.Add(new PlatformPlan.Item(b,b.Blueprint));
            plan.items.Add(new PlatformPlan.Item(c,id,true));
            var review = new System.Collections.Generic.Dictionary<Row,VRCAvatar> {
                [a] = new VRCAvatar(),
                [b] = new VRCAvatar { ID = b.Blueprint, AuthorId = plan.owner },
                [c] = new VRCAvatar { ID = id, AuthorId = plan.owner }
            };
            int calls = 0;
            PipelineManager temporary = null;
            Task Prompt(PipelineManager pipeline,VRCAvatar data)
            {
                calls++;
                Check(pipeline.blueprintId == data.ID && data.ID == (calls == 1 ? b.Blueprint : id),
                    "SDK checks only existing reviewed IDs in order");
                if (data.ID == id) temporary = pipeline;
                return Task.CompletedTask;
            }
            bool Run(Func<PipelineManager,VRCAvatar,Task> prompt) =>
                Batch.Agreements(plan,review,() => true,prompt).GetAwaiter().GetResult();
            Check(Run(Prompt) && calls == 2 && !temporary && c.Blueprint == "" && !a.needsId &&
                plan.targets.Length == 1,"No source changes, reservations or extra platform prompts");
            calls = 0;
            Check(!Run((p,d) => { calls++; throw new VRC.SDKBase.Editor.OwnershipException("Declined"); }) &&
                calls == 1 && Batch.Active == null,"Declining stops the batch before the next agreement");
            calls = 0;
            c.manualId = "changed";
            Check(!Run(Prompt) && calls == 1,"Changed manual destination blocks consent");
            c.manualId = id;
            review[b] = new VRCAvatar { ID = b.Blueprint, AuthorId = plan.owner, Lock = true };
            calls = 0;
            Check(!Run(Prompt) && calls == 0,"No agreement for Marketplace content");
            review[b] = new VRCAvatar { ID = b.Blueprint, AuthorId = "other" };
            Check(!Run(Prompt) && calls == 0,"Wrong owner blocks prompts");
        }

        static void WriteBackChecks(string root,GameObject asset,string id)
        {
            var q = UploadQueue.instance;
            var row = new Row { source = asset };
            Check(!new PlatformPlan.Item(row,"").saveNewId,"New prefab write-back opt-in");
            q.saveNewPrefabIds = true;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            var sceneRow = new Row { source = instance };
            Check(sceneRow.SourceKey == "source.instance","Hierarchy instance label");
            Check(!new PlatformPlan.Item(sceneRow,"").saveNewId && !new PlatformPlan.Item(row,id,true).saveNewId,
                "Never opt in a scene instance or manual destination");
            var variant = PrefabUtility.SaveAsPrefabAsset(instance,root + "/Sub/Variant.prefab");
            Task Assign(GameObject target)
            {
                target.GetComponent<PipelineManager>().blueprintId = id;
                return Task.CompletedTask;
            }
            Batch.Publish(sceneRow,new VRCAvatar(),false,Assign).GetAwaiter().GetResult();
            Check(sceneRow.Blueprint == id && row.Blueprint == "","Instance cannot write through to base");
            UnityEngine.Object.DestroyImmediate(instance);
            var outfit = new Row { source = variant };
            Check(outfit.SourceKey == "source.variant","Variant label");
            var item = new PlatformPlan.Item(outfit,"");
            Check(item.saveNewId,"Reviewed new prefab");
            try
            {
                Batch.Publish(outfit,new VRCAvatar(),false,g => throw new OperationCanceledException(),
                    saveNewId:true).GetAwaiter().GetResult();
                Check(false,"Expected cancellation");
            }
            catch (OperationCanceledException) { Check(outfit.Blueprint == "","No write on cancellation"); }
            Batch.Publish(outfit,new VRCAvatar(),false,Assign,last:false,saveNewId:true).GetAwaiter().GetResult();
            Check(outfit.Blueprint == "" && outfit.createdId == id,"Defer until last platform");
            item.Advance(outfit,false);
            item = JsonUtility.FromJson<PlatformPlan.Item>(JsonUtility.ToJson(item));
            Batch.Publish(outfit,new VRCAvatar { ID = id },false,g => Task.CompletedTask,
                followUp:true,saveNewId:item.saveNewId).GetAwaiter().GetResult();
            Check(outfit.Blueprint == id && row.Blueprint == "","Save only to variant after last platform");
            Batch.Publish(row,new VRCAvatar(),false,Assign,saveNewId:true).GetAwaiter().GetResult();
            Check(row.Blueprint == id && !new PlatformPlan.Item(row,id).saveNewId,"Single platform ID saved");
            Batch.SetId(asset,"");
            q.saveNewPrefabIds = false;
        }

        static void ReplacementChecks(Row row,VRCAvatar data)
        {
            string id = data.ID;
            var legacy = JsonUtility.FromJson<Row>("{\"image\":\"old\"}");
            Check(legacy.Mode(id) == ThumbnailMode.Keep && legacy.Mode("") == ThumbnailMode.Custom &&
                new Row().Mode("") == ThumbnailMode.Automatic,"Legacy creation images never authorize updates");
            Check(row.Mode(id) == ThumbnailMode.Keep && row.Mode(id,true) == ThumbnailMode.Keep,"Default keep");
            row.SelectMode(id,ThumbnailMode.Custom);
            Check(Batch.Check(row) == L10n.T("image") && Batch.Check(row,id) == "","Empty custom and manual isolation");
            row.image = Guid.NewGuid().ToString("N");
            Check(Batch.Check(row) == L10n.T("image"),"Missing custom");
            row.SelectMode(id,ThumbnailMode.Automatic);
            Check(Batch.Check(row) == "" && row.image.Length > 0,"Unused custom retained");
            var item = new PlatformPlan.Item(row,id);
            Batch.SetId(row.source,"other");
            Check(!item.Matches(row) && row.Mode("other") == ThumbnailMode.Keep && row.ReconcileDestination(),"Changed ID");
            Batch.SetId(row.source,id);
            Check(row.Mode(id) == ThumbnailMode.Keep,"Returning to old ID does not rearm");
            row.SelectMode(id,ThumbnailMode.Custom,true);
            Check(Batch.Check(row,id) == L10n.T("image"),"Manual custom validation");
            row.manualId = "other";
            Check(row.ReconcileDestination() && row.Mode(id,true) == ThumbnailMode.Keep,"Manual ID change");
            row.manualId = id;
            row.SelectMode(id,ThumbnailMode.Automatic,true);
            item = new PlatformPlan.Item(row,id,true);
            foreach (var error in new Exception[] { new Exception(), new OperationCanceledException() })
            {
                try { Batch.Publish(row,data,true,g => Task.FromException(error)).GetAwaiter().GetResult(); }
                catch (Exception e) when (e == error) { }
                Check(item.Matches(row) && row.Mode(id,true) == ThumbnailMode.Automatic &&
                    Batch.Retry(1,3,id,error) == !(error is OperationCanceledException),"Failure preserves reviewed choice");
            }
            item.CheckImage("before",false);
            item.CheckImage("before",true);
            try { item.CheckImage("after",true); Check(false,"Changed image must stop retry"); }
            catch (InvalidOperationException e) { Check(e.Message == L10n.T("thumbnail.changed"),"Partial success warning"); }
            Check(Review.ActionKey(item.thumbnail,false) == "thumbnail.replaceAuto" &&
                Review.ActionKey(ThumbnailMode.Custom,false) == "thumbnail.replaceCustom" &&
                Review.ActionKey(ThumbnailMode.Keep,false) == "thumbnail.keep","Review distinguishes updates");
            item.Uploaded(row);
            item.Advance(row,false);
            var resumed = JsonUtility.FromJson<PlatformPlan.Item>(JsonUtility.ToJson(item));
            Check(resumed.Matches(row) && resumed.thumbnail == ThumbnailMode.Keep &&
                AvatarThumbnail.Prepare(row,null,resumed.thumbnail) == null && row.image.Length > 0,
                "First success consumes replacement before later platform failures");
            row.SelectMode(id,ThumbnailMode.Automatic);
            var all = new PlatformPlan.Item(row,id) { allowed = Platforms.PC | Platforms.Android | Platforms.IOS };
            foreach (var target in Targets.Order)
            {
                Check(all.Includes(target) && all.thumbnail == (target == BuildTarget.StandaloneWindows64 ?
                    ThumbnailMode.Automatic : ThumbnailMode.Keep),"Only first platform replaces");
                all.Uploaded(row);
                all = JsonUtility.FromJson<PlatformPlan.Item>(JsonUtility.ToJson(all));
            }
            row.SelectMode(id,ThumbnailMode.Automatic);
        }

        public static void Reload()
        {
            var q = UploadQueue.instance;
            Check(q.defaultInfo.description == "テスト" && q.defaultInfo.tags.Single() == "tag" &&
                q.rows[2].customInfo.tags.Count == 0 && q.rows[2].Information(q.rows[2].manualId,true) == InfoMode.Custom &&
                q.rows[2].Access(q.rows[2].manualId,true) == Visibility.Private,"Project and row information persists");
            Check(q.saveNewPrefabIds && q.retries == 2 && q.rows[2].FailureLog == "original failure",
                "Write-back, retries and last failure persist");
            Check(q.rows.All(r => !r.expanded), "Foldouts reset on reload");
            Check(q.rows[2].Mode(q.rows[2].manualId,true) == ThumbnailMode.Automatic &&
                q.rows[2].image.Length > 0,"Replacement and inactive custom GUID survive restart");
            var frame = q.rows[2].framing;
            Check(frame.Zoom == 2 && frame.x == .25f && frame.y == .125f && frame.yaw == -160 &&
                frame.pitch == 90 && q.rows[1].framing.Zoom == 1,"Independent framing persists");
            Check(q.platforms == (Platforms.PC | Platforms.Android),"Platforms persist");
            Check(q.SceneBackground && q.background == Color.red,"Scene preference persisted");
            q.SceneBackground = false;
            Check(q.SolidBackground == Color.red,"Switch back to custom color");
            Check(q.rows[1].needsId && q.rows[2].manualId.StartsWith("avtr_") && q.rows.Count == 5 && !q.rows[2].included && q.rows[2].status == "success", "Persistence");
            EditorSceneManager.OpenScene(q.Path + "/Scene.unity");
            Check(q.rows.All(r => r.Resolve()) && q.Refresh() == 0, "Resolve");
            var folder = q.folder;
            var rows = JsonUtility.ToJson(q.rows[2]);
            var order = q.rows.ToArray();
            Check(q.rows[2].UploadName == "日曜日" && q.rows[2].nameChoice == null,
                "Persist custom name but never duplicate decisions across editor restarts");
            Check(q.onError == ErrorAction.Pause && !q.freeMemory,"Error and memory settings persist");
            Check(q.rows[2].allowed == (Platforms.PC | Platforms.Android),"Avatar platforms persist");
            q.restoreTarget = false;
            q.delay = 90;
            q.retries = 0;
            q.beep = false;
            q.hide = true;
            Batch.Hook = "test";
            q.ResetSettings();
            Check(q.restoreTarget && q.platforms == Targets.Flag(EditorUserBuildSettings.activeBuildTarget),"Default to current target and return");
            Check(q.onError == ErrorAction.Continue && q.freeMemory,"Default error and memory settings");
            Check(q.delay == 5 && q.retries == 0 && !q.saveNewPrefabIds && q.beep && !q.hide && Batch.Hook == "", "Restore upload defaults");
            Check(q.SceneBackground && q.background == new Color(.35f,.43f,.56f,1f), "Restore thumbnail defaults");
            Check(q.folder == folder && q.rows.SequenceEqual(order) && JsonUtility.ToJson(q.rows[2]) == rows,
                "Reset preserves folder, queue order, selection and saved IDs");
            Debug.Log("RELOAD PASS");
        }

        public static void Android()
        {
            Check(EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android &&
                Targets.Installed(BuildTarget.Android) && Targets.Installed(BuildTarget.StandaloneWindows64),
                "Mobile and desktop build support");
            Run();
            Debug.Log("ANDROID PASS");
        }

        // Run with a graphics device, without -nographics.
        public static void Capture()
        {
            Check(Application.isBatchMode && Application.dataPath.Contains("FaeyUploadCheck"), "Use a temporary test project");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var root = new GameObject("Test avatar");
            root.AddComponent<VRCAvatarDescriptor>();
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.transform.SetParent(root.transform);
            body.transform.localScale = new Vector3(.65f,1,.65f);
            var accessory = GameObject.CreatePrimitive(PrimitiveType.Cube);
            accessory.transform.SetParent(root.transform);
            accessory.transform.localScale = Vector3.one * .25f;
            accessory.transform.localPosition = new Vector3(1.9f,.4f,.2f);
            var hidden = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            hidden.transform.SetParent(root.transform);
            hidden.transform.localPosition = Vector3.up * 25;
            hidden.SetActive(false);
            var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.transform.localScale = new Vector3(20,20,.2f);
            blocker.transform.position = Vector3.forward;
            root.SetActive(false);
            root.transform.rotation = Quaternion.Euler(0,90,0);
            string path = "Assets/" + Guid.NewGuid().ToString("N");
            EditorSceneManager.SaveScene(scene,path + ".unity");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root,path + ".prefab");
            var row = new Row { source = prefab };
            var q = UploadQueue.instance;
            q.rows.Clear();
            q.rows.Add(row);
            Check(!q.HasSceneAvatar && Batch.Check(row) == "", "Prefab-only queue and automatic thumbnail");
            var prior = RenderTexture.active;
            var window = ScriptableObject.CreateInstance<StudioWindow>();
            try
            {
                window.TogglePreview(row);
                Check(window.PreviewOpen(row),"Preview opens");
                window.TogglePreview(row);
                Check(!window.PreviewOpen(row) && row.source == prefab && q.rows.Contains(row),"Preview closes independently");
                window.TogglePreview(row);
                Check(window.PreviewOpen(row),"Preview reopens");
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
            var oldSky = RenderSettings.skybox;
            var sky = new Material(Shader.Find("Skybox/Procedural"));
            try
            {
                RenderSettings.skybox = sky;
                var auto = AvatarThumbnail.Render(root,null);
                var top = auto.GetPixel(10,580);
                var bottom = auto.GetPixel(10,20);
                Debug.Log("Sky samples " + top + " / " + bottom);
                Check(top != bottom && RenderSettings.skybox == sky, "Scene skybox and unchanged environment");
                UnityEngine.Object.DestroyImmediate(auto);
                RenderSettings.skybox = null;
                var plain = AvatarThumbnail.Render(root,null);
                Check(plain.GetPixel(10,580) == plain.GetPixel(10,20), "Solid fallback without skybox");
                UnityEngine.Object.DestroyImmediate(plain);
            }
            finally
            {
                RenderSettings.skybox = oldSky;
                UnityEngine.Object.DestroyImmediate(sky);
            }
            string file;
            using (var image = new AvatarThumbnail(row,Color.blue))
            {
                file = image.FileName;
                var png = System.IO.File.ReadAllBytes(file);
                var texture = new Texture2D(2,2);
                Check(texture.LoadImage(png) && texture.width == 800 && texture.height == 600, "PNG dimensions");
                var pixels = texture.GetPixels32();
                var subject = Enumerable.Range(0,pixels.Length).Where(i => pixels[i].r > 30).ToArray();
                Check(pixels[0].b > 200 && subject.Length > 10000, "Background and foreground");
                Check(subject.Min(i => i%800) > 5 && subject.Max(i => i%800) < 795 &&
                    subject.Min(i => i/800) > 5 && subject.Max(i => i/800) < 595, "No clipping");
                Check(subject.Any(i => i%800 < 110) && subject.Any(i => i%800 > 690), "Accessory included");
                UnityEngine.Object.DestroyImmediate(texture);
                System.IO.File.WriteAllBytes(path + ".png",png);
            }
            Check(!System.IO.File.Exists(file), "Temporary PNG cleanup");
            row.framing = new Framing { Zoom = 1.4f, x = -.4f, y = .2f, yaw = 60, pitch = 15 };
            var framed = AvatarThumbnail.Render(prefab,Color.blue,row.framing);
            using (var image = new AvatarThumbnail(row,Color.blue))
            {
                var bytes = System.IO.File.ReadAllBytes(image.FileName);
                Check(bytes.SequenceEqual(framed.EncodeToPNG()),"Upload matches adjusted preview");
                Check(!bytes.SequenceEqual(System.IO.File.ReadAllBytes(path + ".png")),"Adjusted image differs");
            }
            UnityEngine.Object.DestroyImmediate(framed);
            row.framing = default;
            using (var image = new AvatarThumbnail(row,Color.blue))
                Check(System.IO.File.ReadAllBytes(image.FileName).SequenceEqual(System.IO.File.ReadAllBytes(path + ".png")),
                    "Reset restores full-body PNG");
            A.ImportAsset(path + ".png");
            row.image = A.AssetPathToGUID(path + ".png");
            using (var image = new AvatarThumbnail(row,Color.red))
                Check(image.FileName == System.IO.Path.GetFullPath(path + ".png"), "Manual override");
            Check(System.IO.File.Exists(path + ".png"), "Manual image preserved");
            row.image = Guid.NewGuid().ToString("N");
            Check(Batch.Check(row) == L10n.T("image"), "Missing override must not silently fall back");
            string id = "avtr_12345678-1234-1234-1234-123456789012";
            Batch.SetId(prefab,id);
            row.image = A.AssetPathToGUID(path + ".png");
            var original = System.IO.File.ReadAllBytes(path + ".png");
            row.SelectMode(id,ThumbnailMode.Custom);
            Check(Batch.Check(row) == "","Valid custom replacement");
            using (var custom = AvatarThumbnail.Prepare(row,null,row.Mode(id)))
                Check(System.IO.File.ReadAllBytes(custom.FileName).SequenceEqual(original),"Custom bytes");
            row.SelectMode(id,ThumbnailMode.Automatic);
            row.framing = new Framing { Zoom = 2, yaw = 35 };
            var expected = AvatarThumbnail.Render(prefab,Color.red,row.framing);
            using (var automatic = AvatarThumbnail.Prepare(row,Color.red,row.Mode(id)))
            {
                file = automatic.FileName;
                Check(System.IO.File.ReadAllBytes(file).SequenceEqual(expected.EncodeToPNG()),"Replacement matches preview");
            }
            UnityEngine.Object.DestroyImmediate(expected);
            new PlatformPlan.Item(row,id).Uploaded(row);
            Check(!System.IO.File.Exists(file) && row.Mode(id) == ThumbnailMode.Keep && row.framing.Zoom == 2 &&
                System.IO.File.ReadAllBytes(AvatarThumbnail.OverridePath(row.image)).SequenceEqual(original),"Cleanup and reuse");
            row.SelectMode(id,ThumbnailMode.Custom);
            var jpeg = path + ".jpg";
            var sample = new Texture2D(8,8);
            System.IO.File.WriteAllBytes(jpeg,sample.EncodeToJPG());
            UnityEngine.Object.DestroyImmediate(sample);
            A.ImportAsset(jpeg);
            row.image = A.AssetPathToGUID(jpeg);
            Check(Batch.Check(row) == "","JPEG replacement");
            var corrupt = path + "-corrupt.png";
            Check(A.CopyAsset(path + ".png",corrupt),"Copy synthetic image");
            row.image = A.AssetPathToGUID(corrupt);
            System.IO.File.WriteAllText(corrupt,"invalid");
            try { Check(Batch.Check(row) == L10n.T("image"),"Reject invalid bytes even with cached import"); }
            finally { A.DeleteAsset(corrupt); }
            row.image = A.AssetPathToGUID(path + ".prefab");
            Check(Batch.Check(row) == L10n.T("image"),"Unsupported extension");
            var preview = AvatarThumbnail.Render(root,Color.green);
            Check(preview.GetPixel(0,0).g > .8f && !root.activeSelf && !hidden.activeSelf &&
                RenderTexture.active == prior, "Scene state and background");
            UnityEngine.Object.DestroyImmediate(preview);
            var skinRoot = new GameObject("Skinned avatar");
            skinRoot.SetActive(false);
            var skin = skinRoot.AddComponent<SkinnedMeshRenderer>();
            var mesh = UnityEngine.Object.Instantiate(body.GetComponent<MeshFilter>().sharedMesh);
            mesh.bindposes = new[] { Matrix4x4.identity };
            mesh.boneWeights = Enumerable.Repeat(new BoneWeight { boneIndex0 = 0, weight0 = 1 },mesh.vertexCount).ToArray();
            skin.sharedMesh = mesh;
            skin.bones = new[] { skinRoot.transform };
            skin.rootBone = skinRoot.transform;
            skin.sharedMaterial = body.GetComponent<MeshRenderer>().sharedMaterial;
            var portrait = AvatarThumbnail.Render(skinRoot,Color.black);
            Check(portrait.GetPixel(400,300).r > .1f && portrait.GetPixel(400,8).r < .05f &&
                portrait.GetPixel(400,591).r < .05f, "Inactive skinned avatar with head and foot margins");
            UnityEngine.Object.DestroyImmediate(portrait);
            skin.enabled = false;
            try { AvatarThumbnail.Render(skinRoot,Color.black); Check(false,"Expected empty capture failure"); }
            catch (InvalidOperationException e) { Check(e.Message == L10n.T("capture.empty"),"Empty avatar"); }
            UnityEngine.Object.DestroyImmediate(skinRoot);
            UnityEngine.Object.DestroyImmediate(mesh);
            Debug.Log("CAPTURE PASS");
        }
    }
}
