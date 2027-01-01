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
            public string key, sourceId, destination, name, image;
            public bool writeBack;
            public Platforms allowed;
            public bool Includes(BuildTarget target) => (allowed & Targets.Flag(target)) != 0;
            public Item(Row row,string id)
            {
                allowed = row.allowed;
                key = row.key;
                sourceId = row.Blueprint;
                destination = id ?? "";
                name = row.source.name;
                image = row.image ?? "";
                writeBack = row.writeBack;
            }

            public bool Matches(Row row) => row.key == key && row.allowed == allowed && row.Resolve() && row.source.name == name &&
                row.Blueprint == sourceId && (row.image ?? "") == image && row.writeBack == writeBack;

            public void Advance(Row row,bool manual)
            {
                if (string.IsNullOrEmpty(destination)) destination = row.createdId;
                if (string.IsNullOrEmpty(destination)) throw new Batch.UnconfirmedUploadException();
                if (!EditorUtility.IsPersistent(row.source) || (manual && writeBack))
                    sourceId = destination;
            }
        }

        public string owner;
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
