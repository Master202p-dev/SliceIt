using System;

namespace SliceItShared
{
    public static class UpdateConfig
    {
        public const string AppName = "SliceIt";
        public const string CurrentVersion = "2.4.0";

        // Updated automatically by release.ps1 once the GitHub repository is published.
        // Leave placeholder until GitHub repo owner is set; offline & local fallback works either way.
        public const string RepoOwner = "Master202p-dev";
        public const string RepoName = "SliceIt";

        public static bool IsOnlineConfigured
        {
            get
            {
                return !string.IsNullOrEmpty(RepoOwner) &&
                       !string.Equals(RepoOwner, "YOUR_GITHUB_USERNAME", StringComparison.OrdinalIgnoreCase);
            }
        }

        public static string RepoUrl
        {
            get { return "https://github.com/" + RepoOwner + "/" + RepoName; }
        }

        public static string SiteUrl
        {
            get { return "https://" + RepoOwner + ".github.io/" + RepoName + "/"; }
        }

        public static string ManifestUrl
        {
            get { return SiteUrl + "manifest.json"; }
        }

        public static string ReleasesUrl
        {
            get { return RepoUrl + "/releases/latest"; }
        }

        public static int CompareVersions(string a, string b)
        {
            Version va = ParseVer(a);
            Version vb = ParseVer(b);
            return va.CompareTo(vb);
        }

        private static Version ParseVer(string v)
        {
            try
            {
                string clean = (v ?? "0.0.0").Trim().TrimStart('v', 'V');
                int dash = clean.IndexOf('-');
                if (dash > 0) clean = clean.Substring(0, dash);
                Version parsed;
                if (Version.TryParse(clean, out parsed)) return parsed;
            }
            catch { }
            return new Version(0, 0, 0);
        }
    }
}
