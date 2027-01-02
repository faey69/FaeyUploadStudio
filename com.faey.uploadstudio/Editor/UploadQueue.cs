using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.Core;
using VRC.SDK3.Avatars.Components;
using A = UnityEditor.AssetDatabase;

namespace Faey.Uploads
{
    internal enum ErrorAction { Continue, Pause, Stop }

    internal enum ThumbnailMode { Keep, Automatic, Custom }

    [Serializable]
    internal class Row
    {
        public bool needsId, writeBack;
        public string manualId, createdId, creationOwner;
        public bool creationConfirmed;
        public bool HasResult => needsId || status is "failed" or "success" or "uploadedWarning" or "skipped" or "interrupted" ||
            !string.IsNullOrEmpty(uploadFailure);

        public bool CanRetryNew(string owner) => needsId && source && Blueprint == "" &&
            !creationConfirmed && completed == Platforms.None && status is not ("success" or "uploadedWarning") &&
            string.IsNullOrWhiteSpace(manualId) && !string.IsNullOrEmpty(owner) &&
            (string.IsNullOrEmpty(creationOwner) || owner == creationOwner);

        public string SourceKey => !source ? "missing" : EditorUtility.IsPersistent(source)
            ? PrefabUtility.GetPrefabAssetType(source) == PrefabAssetType.Variant ? "source.variant" : "source.prefab"
            : PrefabUtility.IsPartOfPrefabInstance(source) ? "source.instance" : "source.scene";
        public string key, label, image, error, remote, remoteId;
        public AvatarInfo customInfo = new();
        [NonSerialized] public VRC.SDKBase.Editor.Api.VRCAvatar online;
        [SerializeField] bool customCreation, publicCreation, manualInfo;
        [SerializeField] string infoId;
        [SerializeField] InfoMode updateInfo;
        [SerializeField] Visibility updateVisibility;

        public InfoMode Information(string id,bool manual = false) => string.IsNullOrEmpty(id)
            ? customCreation ? InfoMode.Custom : InfoMode.Defaults
            : id == infoId && manual == manualInfo ? updateInfo : InfoMode.Keep;
        public Visibility Access(string id,bool manual = false) => string.IsNullOrEmpty(id)
            ? publicCreation ? Visibility.Public : Visibility.Private
            : id == infoId && manual == manualInfo ? updateVisibility : Visibility.Keep;
        public void SelectInfo(string id,bool manual,InfoMode mode,Visibility access)
        {
            if (string.IsNullOrEmpty(id))
            {
                customCreation = mode == InfoMode.Custom;
                publicCreation = access == Visibility.Public;
                return;
            }
            infoId = id;
            manualInfo = manual;
            updateInfo = mode;
            updateVisibility = access;
        }

        public string customName;
        public string UploadName => string.IsNullOrWhiteSpace(customName) ? source.name : customName.Trim();
        [NonSerialized] public NameCheck.Choice nameChoice;
        public string uploadFailure;
        public string FailureLog => string.IsNullOrEmpty(uploadFailure) ? error : uploadFailure;
        public Framing framing;
        // A legacy image GUID is a creation preference only. Replacements require
        // an explicit selection for the exact ID and upload route.
        [SerializeField] ThumbnailMode creation, replacement;
        [SerializeField] string replacementId;
        [SerializeField] bool manualReplacement;

        public ThumbnailMode Mode(string id,bool manual = false)
        {
            if (string.IsNullOrEmpty(id))
                return creation != ThumbnailMode.Keep ? creation :
                    string.IsNullOrEmpty(image) ? ThumbnailMode.Automatic : ThumbnailMode.Custom;
            return manual == manualReplacement && replacementId == id ? replacement : ThumbnailMode.Keep;
        }

        public void SelectMode(string id,ThumbnailMode mode,bool manual = false)
        {
            if (string.IsNullOrEmpty(id)) creation = mode;
            else
            {
                if (creation == ThumbnailMode.Keep) creation = Mode("");
                replacementId = id;
                manualReplacement = manual;
                replacement = mode;
            }
            hiddenImage = null;
        }

        public bool ReconcileDestination()
        {
            bool reset = !string.IsNullOrEmpty(infoId) && infoId != (manualInfo ? manualId?.Trim() : Blueprint);
            if (reset) infoId = null;
            if (replacement == ThumbnailMode.Keep || !source ||
                replacementId == (manualReplacement ? manualId?.Trim() : Blueprint)) return reset;
            replacement = ThumbnailMode.Keep;
            return true;
        }

        public bool included = true;
        public double seconds;
        public Platforms completed;
        public Platforms allowed = Platforms.Unset;
        public int attempt;
        public string status = "ready";
        [NonSerialized] public bool expanded;
        [NonSerialized] public string hiddenWarning, hiddenImage;
        [NonSerialized] public bool errorHidden;
        public void ShowNotices()
        {
            hiddenWarning = hiddenImage = null;
            errorHidden = false;
        }
        [NonSerialized] public GameObject source, problem;
        [NonSerialized] public Texture2D preview;

        public GameObject Resolve()
        {
            if (!source && GlobalObjectId.TryParse(key, out var id))
                source = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as GameObject;
            return source;
        }

        public string Blueprint => source && source.TryGetComponent<PipelineManager>(out var pm)
            ? pm.blueprintId?.Trim() ?? "" : "";

        public void DisposePreview()
        {
            if (preview) UnityEngine.Object.DestroyImmediate(preview);
            preview = null;
        }
    }

    [FilePath("UserSettings/FaeyUploadStudio.asset", FilePathAttribute.Location.ProjectFolder)]
    internal class UploadQueue : ScriptableSingleton<UploadQueue>
    {
        public AvatarInfo defaultInfo = new();
        public string folder;
        [SerializeField] int selection = -1;
        public Platforms platforms
        {
            get => selection < 0 ? Targets.Flag(EditorUserBuildSettings.activeBuildTarget) : (Platforms)selection;
            set => selection = (int)value;
        }
        public bool saveNewPrefabIds;
        public bool hide, beep = true, restoreTarget = true;

        public void InitializeTargets()
        {
            bool changed = false;
            foreach (var row in rows.Where(r => r.allowed == Platforms.Unset))
            {
                row.allowed = Targets.Flag(EditorUserBuildSettings.activeBuildTarget);
                changed = true;
            }
            if (changed) Store();
        }
        static readonly Color PreviousDefault = new Color(.35f,.43f,.56f,1f);
        public Color background = PreviousDefault;
        enum BackgroundMode { Unset, Scene, Solid }
        [SerializeField] BackgroundMode backgroundMode;
        public bool SceneBackground
        {
            get => backgroundMode == BackgroundMode.Scene ||
                (backgroundMode == BackgroundMode.Unset && background == PreviousDefault);
            set => backgroundMode = value ? BackgroundMode.Scene : BackgroundMode.Solid;
        }
        public Color? SolidBackground => SceneBackground ? null : background;
        const int DefaultDelay = 5, DefaultRetries = 0;
        public int delay = DefaultDelay, retries = DefaultRetries;
        public ErrorAction onError = ErrorAction.Continue;
        public bool freeMemory = true;
        public List<Row> rows = new();
        public void Store() => Save(true);

        public void ResetSettings()
        {
            platforms = Targets.Flag(EditorUserBuildSettings.activeBuildTarget);
            delay = DefaultDelay;
            retries = DefaultRetries;
            onError = ErrorAction.Continue;
            freeMemory = true;
            background = PreviousDefault;
            SceneBackground = true;
            saveNewPrefabIds = false;
            hide = false;
            restoreTarget = true;
            beep = true;
            Batch.Hook = "";
            Store();
        }

        public static bool Valid(GameObject g)
        {
            if (!g || !g.GetComponent<VRCAvatarDescriptor>()) return false;
            if (EditorUtility.IsPersistent(g))
            {
                var path = A.GetAssetPath(g);
                return path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) && A.IsMainAsset(g);
            }
            return g.scene.isLoaded && !EditorSceneManager.IsPreviewScene(g.scene)
                && !string.IsNullOrEmpty(g.scene.path);
        }

        public int Append(IEnumerable<GameObject> objects)
        {
            var keys = new HashSet<string>(rows.Select(r => r.key));
            int before = rows.Count;
            foreach (var g in objects.Where(Valid))
            {
                var id = GlobalObjectId.GetGlobalObjectIdSlow(g);
                if (id.targetObjectId == 0 || !keys.Add(id.ToString())) continue;
                rows.Add(new Row { key = id.ToString(), source = g, label = g.name,
                    allowed = Targets.Flag(EditorUserBuildSettings.activeBuildTarget) });
            }
            Store();
            return rows.Count - before;
        }

        public string Path => A.GUIDToAssetPath(folder ?? "");
        public static bool Folder(string p) => (p == "Assets" || p.StartsWith("Assets/")) && A.IsValidFolder(p);

        public int Refresh()
        {
            var root = Path;
            if (!Folder(root)) return 0;
            return Append(A.FindAssets("t:Prefab", new[] { root }).Select(A.GUIDToAssetPath)
                .Where(p => p.StartsWith(root + "/", StringComparison.Ordinal) &&
                    p.LastIndexOf('/') == root.Length)
                .OrderBy(p => p, StringComparer.Ordinal).Select(A.LoadAssetAtPath<GameObject>));
        }

        public static IEnumerable<GameObject> SceneAvatars()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded || EditorSceneManager.IsPreviewScene(scene)) continue;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var avatar in root.GetComponentsInChildren<VRCAvatarDescriptor>(true))
                        yield return avatar.gameObject;
            }
        }

        public bool HasSceneAvatar => rows.Any(r => r.source && !EditorUtility.IsPersistent(r.source));

        public void Move(Row row,int index)
        {
            if (index < 0 || index >= rows.Count || !rows.Remove(row)) return;
            rows.Insert(index,row);
            Store();
        }

        public void Sort()
        {
            var order = SceneAvatars().Select((g,i) => (g,i)).ToDictionary(x => x.g,x => x.i);
            rows = rows.OrderBy(r => r.Resolve() && order.TryGetValue(r.source, out int i) ? i : int.MaxValue).ToList();
            Store();
        }

        public bool Duplicate(Row r) => r.Blueprint.Length > 0 &&
            rows.Any(other => other != r && other.Blueprint == r.Blueprint);

        public static GameObject Missing(GameObject g) => g.GetComponentsInChildren<Transform>(true)
            .Select(t => t.gameObject).FirstOrDefault(o => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(o) > 0);
    }
}
