using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Faey.Uploads
{
    internal static class L10n
    {
        const string Key = "com.faey.studio.uiLanguage";
        static readonly string[] Codes = { "", "en", "ja", "zh", "ko" };
        static readonly Dictionary<string,Dictionary<string,string>> Data = new();
        [Serializable] class Entry { public string key = null, value = null; }
        [Serializable] class Catalog { public Entry[] entries = null; }
        static int Choice => UploadQueue.instance.language switch
        {
            "zh" => 3, "ko" => 4,
            _ => EditorPrefs.GetString(Key) switch { "en" => 1, "ja" => 2, _ => 0 }
        };
        static int Auto => Application.systemLanguage == SystemLanguage.Japanese ? 2 : 1;

        public static void Selector()
        {
            string[] options = { Auto == 2 ? "Auto / 自動 (日本語)" : "Auto / 自動 (English)", "English", "日本語", "简体中文", "한국어" };
            int next = EditorGUILayout.Popup(Choice, options.Select(s => new GUIContent(s,
                "Language for all Faey Studios / すべてのFaey Studioの表示言語\n简体中文 · 한국어 — Upload Studio")).ToArray(),
                EditorStyles.toolbarPopup, GUILayout.Width(155));
            if (next == Choice) return;
            EditorApplication.delayCall += () =>
            {
                UploadQueue.instance.language = next > 2 ? Codes[next] : "";
                UploadQueue.instance.Store();
                if (next == 0) EditorPrefs.DeleteKey(Key);
                else if (next <= 2) EditorPrefs.SetString(Key, Codes[next]);
            };
        }

        internal static Dictionary<string,string> Load(string code)
        {
            if (Data.TryGetValue(code, out var result)) return result;
            var path = AssetDatabase.GUIDToAssetPath("58db873ab5d14591b8c01229920422a" + Array.IndexOf(Codes, code));
            var file = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            if (!file) return new();
            return Data[code] = JsonUtility.FromJson<Catalog>(file.text).entries.ToDictionary(e => e.key,e => e.value);
        }

        public static string T(string key, params object[] args)
        {
            var code = Codes[Choice == 0 ? Auto : Choice];
            if (!Load(code).TryGetValue("upload." + key, out var value) &&
                !Load("en").TryGetValue("upload." + key, out value)) return key;
            return args.Length == 0 ? value : string.Format(value, args);
        }
    }
}
