using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace SliceItShared
{
    /// <summary>
    /// Lightweight bilingual localization helper (Russian primary/default, English secondary).
    /// Shared by SliceIt.exe, DateIcon.cs, and SliceItSetup.exe.
    /// </summary>
    public static class Loc
    {
        private static string _code = "ru";

        public static string Code
        {
            get { return _code; }
            set
            {
                _code = string.Equals(value, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";
            }
        }

        public static bool IsEn
        {
            get { return _code == "en"; }
        }

        public static string T(string ru, string en)
        {
            return IsEn ? en : ru;
        }

        public static string SettingsDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SliceIt"); }
        }

        public static string SettingsFile
        {
            get { return Path.Combine(SettingsDir, "settings.json"); }
        }

        public static string LoadSavedLanguage()
        {
            try
            {
                if (File.Exists(SettingsFile))
                {
                    JavaScriptSerializer js = new JavaScriptSerializer();
                    Dictionary<string, object> d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile, Encoding.UTF8));
                    if (d != null && d.ContainsKey("lang") && d["lang"] != null)
                    {
                        string v = Convert.ToString(d["lang"]);
                        return string.Equals(v, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";
                    }
                }
            }
            catch { }
            try
            {
                string iso = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                return string.Equals(iso, "ru", StringComparison.OrdinalIgnoreCase) ? "ru" : "en";
            }
            catch { }
            return "ru";
        }

        /// <summary>
        /// Safely updates ONLY the "lang" field in settings.json while preserving all other user settings.
        /// </summary>
        public static void SaveLanguagePreference(string lang)
        {
            try
            {
                string norm = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";
                Dictionary<string, object> d = null;
                JavaScriptSerializer js = new JavaScriptSerializer();
                if (File.Exists(SettingsFile))
                {
                    try { d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile, Encoding.UTF8)); }
                    catch { d = null; }
                }
                if (d == null)
                {
                    d = new Dictionary<string, object>();
                    d["maxGB"] = 3.5;
                    d["parts"] = 0;
                    d["gpu"] = false;
                    d["date"] = true;
                    d["topmost"] = false;
                    d["out"] = "";
                }
                d["lang"] = norm;
                Directory.CreateDirectory(SettingsDir);
                File.WriteAllText(SettingsFile, js.Serialize(d), Encoding.UTF8);
            }
            catch { }
        }
    }
}
