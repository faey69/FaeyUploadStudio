using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VRC.SDKBase.Editor.Api;
using static Faey.Uploads.L10n;

namespace Faey.Uploads
{
    internal enum InfoMode { Keep, Defaults, Custom }
    internal enum Visibility { Keep, Private, Public }

    [Serializable]
    internal sealed class AvatarInfo
    {
        const string Prefix = "author_tag_";
        public const int Limit = 10;
        public static readonly string[] Warnings =
            { "content_sex","content_adult","content_violence","content_gore","content_horror" };
        public string description = "", primary = "", secondary = "";
        public List<string> tags = new(), warnings = new();
        [NonSerialized] public string draft;
        public AvatarInfo Copy() => new()
        {
            description = description, primary = primary, secondary = secondary,
            tags = new(tags), warnings = new(warnings)
        };

        public static AvatarInfo Read(VRCAvatar data)
        {
            var all = data.Tags ?? new();
            return new AvatarInfo
            {
                description = data.Description ?? "", primary = data.Styles.Primary ?? "",
                secondary = data.Styles.Secondary ?? "",
                tags = all.Where(IsAuthor).Select(t => t.Substring(Prefix.Length)).ToList(),
                warnings = Warnings.Where(all.Contains).ToList()
            };
        }

        static bool IsAuthor(string tag) => tag.StartsWith(Prefix,StringComparison.Ordinal);
        public static bool Locked(VRCAvatar data,string tag) =>
            data.Tags?.Contains("admin_content_reviewed") == true && data.Tags.Contains(tag);

        public static string Normalize(string tag) => (tag ?? "").Trim().ToLowerInvariant().Replace(' ','_');
        public bool CanAdd(string tag) => tags.Count < Limit && ValidTag(tag) && !tags.Contains(tag);
        static bool ValidTag(string tag) => !string.IsNullOrWhiteSpace(tag) &&
            !tag.Any(c => char.IsControl(c) || c == ',');
        public bool Valid => tags.Count <= Limit && tags.All(ValidTag) && tags.Distinct().Count() == tags.Count &&
            warnings.All(Warnings.Contains) && (secondary == "" || primary != "" && primary != secondary);

        public bool SameStyles(AvatarInfo other) => primary == other.primary && secondary == other.secondary;
        public bool SameFields(AvatarInfo other) => description == other.description &&
            tags.OrderBy(t => t).SequenceEqual(other.tags.OrderBy(t => t)) && warnings.SequenceEqual(other.warnings);

        public VRCAvatar Apply(VRCAvatar data)
        {
            data.Description = description;
            data.Styles = new VRCAvatar.AvatarStyles
            {
                Primary = primary == "" ? null : primary, Secondary = secondary == "" ? null : secondary
            };
            var wanted = tags.Select(t => Prefix + t).Concat(warnings).ToList();
            var original = data.Tags ?? new();
            var result = new List<string>();
            foreach (string tag in original)
                if ((!IsAuthor(tag) && !Warnings.Contains(tag)) || wanted.Contains(tag) || Locked(data,tag))
                    result.Add(tag);
            result.AddRange(wanted.Except(result).ToArray());
            data.Tags = result;
            return data;
        }

        public static string Labels(IEnumerable<string> warnings) =>
            string.Join(", ",warnings.Select(w => T("info." + w)));
        public string Summary() => T("info.summary",description == "" ? T("info.none") : description,
            primary == "" ? T("info.none") : primary + (secondary == "" ? "" : " / " + secondary),
            tags.Count == 0 ? T("info.none") : string.Join(", ",tags),
            warnings.Count == 0 ? T("info.none") : Labels(warnings));
    }

    // Store only the fields shown at review. The SDK avatar struct uses properties
    // which Unity does not serialize during a platform switch.
    [Serializable]
    internal sealed class InfoPlan
    {
        public AvatarInfo before, after;
        public string oldVisibility, release, name;
        public InfoMode mode;
        public bool reviewed, creating;
        public bool BlankOnCreation => creating && after.description == "";
        public bool Changed => !before.SameStyles(after) || !before.SameFields(after) || oldVisibility != release;
        public bool Publishing => release == "public" && oldVisibility != release;
        public string Removed => AvatarInfo.Labels(before.warnings.Except(after.warnings));
        public string Summary => T("info.mode" + (int)mode) + " · " + Status(release) + "\n" + after.Summary();
        public static string Status(string value) => value switch
        {
            "public" => T("info.public"), "private" => T("info.private"), _ => value
        };

        public static InfoPlan Create(Row row,VRCAvatar data,bool manual,bool matched,AvatarInfo defaults)
        {
            var mode = matched ? InfoMode.Keep : row.Information(data.ID,manual);
            var visibility = matched ? Visibility.Keep : row.Access(data.ID,manual);
            var info = mode == InfoMode.Custom ? row.customInfo : defaults;
            var before = AvatarInfo.Read(data);
            if (mode != InfoMode.Keep && !info.Valid) throw new InvalidOperationException(T("info.invalid"));
            return new InfoPlan
            {
                reviewed = true, creating = string.IsNullOrEmpty(data.ID), mode = mode, before = before, name = data.Name,
                after = mode == InfoMode.Keep ? before.Copy() : AvatarInfo.Read(info.Apply(data)),
                oldVisibility = data.ReleaseStatus,
                release = visibility == Visibility.Keep ? data.ReleaseStatus :
                    visibility == Visibility.Public ? "public" : "private"
            };
        }

        public VRCAvatar Apply(VRCAvatar data)
        {
            var current = AvatarInfo.Read(data);
            if (!reviewed || name != data.Name || oldVisibility != data.ReleaseStatus ||
                !before.SameFields(current) || !before.SameStyles(current))
                throw new InvalidOperationException(T("info.changed"));
            if (mode != InfoMode.Keep) data = after.Apply(data);
            if (!after.SameFields(AvatarInfo.Read(data))) throw new InvalidOperationException(T("info.changed"));
            data.ReleaseStatus = release;
            return data;
        }

        internal static List<VRCAvatarStyle> styles;
        public static async Task LoadStyles()
        {
            if (styles?.Count > 0) return;
            var list = await VRCApi.GetAvatarStyles();
            if (list == null || list.Count == 0) throw new InvalidOperationException(T("info.stylesError"));
            styles = list;
        }

        static string StyleId(string value)
        {
            if (value == "") return null;
            var id = styles?.FirstOrDefault(s => s.StyleName == value).ID;
            return !string.IsNullOrEmpty(id) ? id : throw new InvalidOperationException(T("info.stylesError"));
        }

        public async Task ValidateStyles()
        {
            if (!Changed || after.primary == "") return;
            await LoadStyles();
            StyleId(after.primary);
            StyleId(after.secondary);
        }

        // SDK 3.10.7 drops styles during reservation and ignores style-only
        // differences in ContentInfoEqual. Direct SDK updates require style IDs.
        public async Task VerifyStyles(string id,string owner,CancellationToken token)
        {
            if (!Changed || (before.primary == "" && after.primary == "")) return;
            var data = await VRCApi.GetAvatar(id,true,token);
            Batch.VerifyDestination(data,id,owner);
            if (after.SameStyles(AvatarInfo.Read(data))) return;
            if (VRC.Core.APIUser.CurrentUser?.id != owner) throw new InvalidOperationException(T("owner"));
            data = StyleCorrection(data);
            token.ThrowIfCancellationRequested();
            var saved = await VRCApi.UpdateAvatarInfo(id,data,token);
            Batch.VerifyDestination(saved,id,owner);
            if (!after.SameStyles(AvatarInfo.Read(saved))) throw new InvalidOperationException(T("info.stylesError"));
        }

        internal bool MatchesUploaded(VRCAvatar data)
        {
            if (!reviewed || data.Name != name || data.ReleaseStatus != release) return false;
            var actual = AvatarInfo.Read(data);
            // New uploads can come back with the avatar name as their blank
            // description. Normalize only the comparison copy, never the SDK record.
            if (BlankOnCreation && actual.description == name) actual.description = "";
            return after.SameFields(actual);
        }

        internal VRCAvatar StyleCorrection(VRCAvatar data)
        {
            if (!before.SameStyles(AvatarInfo.Read(data)) || !MatchesUploaded(data))
                throw new InvalidOperationException(T("info.changed"));
            data.Styles = new VRCAvatar.AvatarStyles
            {
                Primary = StyleId(after.primary), Secondary = StyleId(after.secondary)
            };
            return data;
        }
    }
}
