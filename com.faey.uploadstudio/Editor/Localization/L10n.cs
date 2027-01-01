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
        const string Tip = "Language for all Faey Studios / すべてのFaey Studioの表示言語";
        static readonly GUIContent[] Options =
        {
            new("Auto / 自動",Tip), new("English",Tip), new("日本語",Tip)
        };
        static readonly Dictionary<string,Dictionary<string,string>> Data = new();
        [Serializable] class Entry { public string key = null, value = null; }
        [Serializable] class Catalog { public Entry[] entries = null; }
        internal static int Choice(string value) => value switch { "en" => 1, "ja" => 2, _ => 0 };
        internal static string Resolve(int choice, SystemLanguage system) =>
            choice == 2 || (choice == 0 && system == SystemLanguage.Japanese) ? "ja" : "en";
        static int Current => Choice(EditorPrefs.GetString(Key,""));

        public static void Selector()
        {
            int current = Current;
            Options[0].text = Application.systemLanguage == SystemLanguage.Japanese
                ? "Auto / 自動 (日本語)" : "Auto / 自動 (English)";
            bool changed = GUI.changed;
            int next = EditorGUILayout.Popup(current,Options,EditorStyles.toolbarPopup,GUILayout.Width(155));
            GUI.changed = changed;
            if (next == current) return;
            EditorApplication.delayCall += () =>
            {
                if (next == 0) EditorPrefs.DeleteKey(Key);
                else EditorPrefs.SetString(Key,next == 2 ? "ja" : "en");
            };
        }

        internal static Dictionary<string,string> Load(string code)
        {
            if (Data.TryGetValue(code, out var result)) return result;
            var path = AssetDatabase.GUIDToAssetPath(code == "ja"
                ? "58db873ab5d14591b8c01229920422a2" : "58db873ab5d14591b8c01229920422a1");
            var file = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            if (!file) return new();
            return Data[code] = JsonUtility.FromJson<Catalog>(file.text).entries.ToDictionary(e => e.key,e => e.value);
        }

        public static string T(string key, params object[] args)
        {
            var code = Resolve(Current,Application.systemLanguage);
            if (!Load(code).TryGetValue("upload." + key, out var value) &&
                !Load("en").TryGetValue("upload." + key, out value)) return key;
            return args.Length == 0 ? value : string.Format(value, args);
        }
    }
}
