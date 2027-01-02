using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Faey.Uploads.L10n;

namespace Faey.Uploads
{
    [Flags]
    internal enum Platforms { Unset = -1, None = 0, PC = 1, Android = 2, IOS = 4 }

    internal static class Targets
    {
        public static readonly BuildTarget[] Order = {
            BuildTarget.StandaloneWindows64, BuildTarget.Android, BuildTarget.iOS
        };

        public static Platforms Flag(BuildTarget target) => target switch
        {
            BuildTarget.StandaloneWindows64 => Platforms.PC,
            BuildTarget.Android => Platforms.Android,
            BuildTarget.iOS => Platforms.IOS,
            _ => Platforms.None
        };

        public static string Name(BuildTarget target) => target switch
        {
            BuildTarget.StandaloneWindows64 => "PC",
            BuildTarget.Android => "Android (Quest)",
            BuildTarget.iOS => "iOS",
            _ => target.ToString()
        };

        public static BuildTarget[] Selected(Platforms mask) =>
            Order.Where(t => (mask & Flag(t)) != 0).ToArray();

        public static string Names(IEnumerable<BuildTarget> targets) => string.Join(", ",targets.Select(Name));
        public static bool Installed(BuildTarget target) =>
            BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(target),target);

        public static string Issue(Platforms mask)
        {
            if (mask == Platforms.None) return T("platform.none");
            foreach (var target in Selected(mask))
                if (!Installed(target)) return T("platform.missing",Name(target));
            return "";
        }
    }

    // A snapshot of the reviewed destinations. Only save between passes, never mid-upload.
    [Serializable]
    internal sealed class PlatformPlan
    {
        [Serializable]
        internal sealed class Item
        {
            public string key, sourceId, destination, name, uploadName, image;
            public bool writeBack, manual, saveNewId, matched;
            public InfoPlan info;
            public ThumbnailMode thumbnail;
            public Platforms allowed;
            public bool Includes(BuildTarget target) => (allowed & Targets.Flag(target)) != 0;
            public Item(Row row,string id,bool manual = false,bool matched = false)
            {
                allowed = row.allowed;
                key = row.key;
                sourceId = row.Blueprint;
                destination = id ?? "";
                this.matched = matched;
                this.manual = manual || matched;
                thumbnail = matched ? ThumbnailMode.Keep : row.Mode(destination,manual);
                uploadName = row.UploadName;
                name = row.source.name;
                image = row.image ?? "";
                writeBack = row.writeBack;
                saveNewId = !manual && destination == "" && sourceId == "" &&
                    EditorUtility.IsPersistent(row.source) && UploadQueue.instance.saveNewPrefabIds;
            }

            public bool Matches(Row row) => row.key == key && row.allowed == allowed && row.Resolve() && row.source.name == name &&
                row.UploadName == uploadName && row.Blueprint == sourceId &&
                (!manual || matched || row.manualId?.Trim() == destination) &&
                (matched ? thumbnail == ThumbnailMode.Keep : row.Mode(destination,manual) == thumbnail) && (row.image ?? "") == image && row.writeBack == writeBack;

            // A bundle failure can follow a successful image update. Require
            // a new review if the remote image changed between attempts.
            [NonSerialized] string originalImage;
            public void CheckImage(string url,bool retry)
            {
                if (thumbnail == ThumbnailMode.Keep || destination == "") return;
                if (retry && originalImage != url) throw new InvalidOperationException(T("thumbnail.changed"));
                originalImage = url;
            }

            public void Uploaded(Row row)
            {
                if (!matched)
                {
                    row.SelectInfo(destination,manual,row.Information(destination,manual) == InfoMode.Custom && destination == ""
                        ? InfoMode.Custom : InfoMode.Keep,Visibility.Keep);
                    row.online = default;
                }
                if (destination != "" && thumbnail != ThumbnailMode.Keep)
                {
                    row.SelectMode(destination,ThumbnailMode.Keep,manual);
                    row.DisposePreview();
                    UploadQueue.instance.Store();
                }
                thumbnail = ThumbnailMode.Keep;
            }

            public void Advance(Row row,bool finalManual)
            {
                if (string.IsNullOrEmpty(destination)) destination = row.createdId;
                if (string.IsNullOrEmpty(destination)) throw new Batch.UnconfirmedUploadException();
                if (!EditorUtility.IsPersistent(row.source) || (finalManual && writeBack) || (saveNewId && row.Blueprint == destination))
                    sourceId = destination;
            }
        }

        public string owner, previousId;
        public bool retryNew;
        public string[] keys;
        public BuildTarget[] targets;
        public BuildTarget original;
        public int index;
        public double start;
        public bool manual;
        public List<Item> items = new();
        public BuildTarget Target => targets[index];
        public bool FirstFor(Item item) => !targets.Take(index).Any(item.Includes);
        public bool LastFor(Item item) => !targets.Skip(index + 1).Any(item.Includes);
        public int NextIndex() => Array.FindIndex(targets,index + 1,t => items.Any(item => item.Includes(t)));
        public bool Valid(string user,BuildTarget active) => !string.IsNullOrEmpty(owner) && owner == user &&
            active == Target && Targets.Flag(Target) != Platforms.None && !EditorApplication.isPlayingOrWillChangePlaymode;
    }
}
