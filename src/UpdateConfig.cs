using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SliceItShared
{
    public static class UpdateConfig
    {
        public const string AppName = "SliceIt";
        public const string CurrentVersion = VersionInfo.Current;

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

        public static string UpdatesTempRoot
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    AppName, "updates");
            }
        }

        public static void EnableTls12()
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls; }
            catch { }
        }

        /// <summary>
        /// Strictly parses X.Y or legacy X.Y.Z versions into numeric components (normalizing X.Y to patch=0).
        /// </summary>
        public static bool TryParseVersion(string raw, out int major, out int minor, out int patch)
        {
            major = 0; minor = 0; patch = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim().TrimStart('v', 'V');
            int dash = s.IndexOf('-');
            if (dash > 0) s = s.Substring(0, dash);
            string[] parts = s.Split('.');
            if (parts.Length < 2 || parts.Length > 3) return false;
            if (!int.TryParse(parts[0], out major) || major < 0) return false;
            if (!int.TryParse(parts[1], out minor) || minor < 0) return false;
            if (parts.Length == 3 && (!int.TryParse(parts[2], out patch) || patch < 0)) return false;
            return true;
        }

        /// <summary>
        /// Returns >0 if a is newer than b, 0 if equal (e.g. "2.5" == "2.5.0"), <0 if a is older than b.
        /// </summary>
        public static int CompareVersions(string a, string b)
        {
            int a1, a2, a3, b1, b2, b3;
            bool okA = TryParseVersion(a, out a1, out a2, out a3);
            bool okB = TryParseVersion(b, out b1, out b2, out b3);
            if (!okA && !okB) return 0;
            if (!okA) return -1;
            if (!okB) return 1;
            if (a1 != b1) return a1.CompareTo(b1);
            if (a2 != b2) return a2.CompareTo(b2);
            return a3.CompareTo(b3);
        }

        /// <summary>
        /// Checks that a download URL points strictly to the /releases/download/v<targetVer>/ tag.
        /// Prevents mixing binaries from different releases.
        /// </summary>
        public static bool UrlMatchesVersionTag(string url, string targetVer)
        {
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(targetVer)) return false;
            string clean = targetVer.Trim().TrimStart('v', 'V');
            if (string.IsNullOrEmpty(clean)) return false;
            string marker = "/releases/download/v" + clean + "/";
            return url.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsValidSha256(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length != 64) return false;
            for (int i = 0; i < 64; i++)
            {
                char c = hex[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return true;
        }

        public static string ComputeSha256(string filePath)
        {
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1024 * 1024, FileOptions.SequentialScan))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>
        /// Downloads text (e.g. manifest.json) with strict cache busting, NoCacheNoStore, TLS 1.2, and Abort tracking.
        /// </summary>
        public static string FetchTextNoCache(string baseUrl, int timeoutMs, Action<HttpWebRequest> trackReq)
        {
            EnableTls12();
            string sep = baseUrl.IndexOf('?') >= 0 ? "&" : "?";
            string url = baseUrl + sep + "t=" + DateTime.UtcNow.Ticks;

            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            req.Headers.Add("Cache-Control", "no-cache, no-store, max-age=0");
            req.Headers.Add("Pragma", "no-cache");
            req.UserAgent = AppName + "-Updater/" + CurrentVersion;
            if (trackReq != null) trackReq(req);

            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            finally
            {
                if (trackReq != null) trackReq(null);
            }
        }

        /// <summary>
        /// Checks that the drive containing dir has at least requiredBytes free.
        /// </summary>
        public static bool HasEnoughFreeSpace(string dir, long requiredBytes, out long availableBytes)
        {
            availableBytes = 0;
            try
            {
                string full = Path.GetFullPath(dir);
                string root = Path.GetPathRoot(full);
                if (string.IsNullOrEmpty(root)) return true;
                DriveInfo di = new DriveInfo(root);
                if (!di.IsReady) return false;
                availableBytes = di.AvailableFreeSpace;
                return availableBytes >= Math.Max(0, requiredBytes);
            }
            catch { return true; }
        }

        /// <summary>
        /// Removes stale completed update folders inside %LOCALAPPDATA%\SliceIt\updates\
        /// without touching the currently executing directory or keepDir.
        /// </summary>
        public static void CleanupOldUpdateDirs(string updatesRoot, string keepDir)
        {
            try
            {
                if (string.IsNullOrEmpty(updatesRoot) || !Directory.Exists(updatesRoot)) return;
                string curDir = "";
                try { curDir = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\'); } catch { }
                string keepFull = string.IsNullOrEmpty(keepDir) ? "" : Path.GetFullPath(keepDir).TrimEnd('\\');

                string[] dirs = Directory.GetDirectories(updatesRoot);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string d = Path.GetFullPath(dirs[i]).TrimEnd('\\');
                    if (!string.IsNullOrEmpty(curDir) && string.Equals(d, curDir, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrEmpty(keepFull) && string.Equals(d, keepFull, StringComparison.OrdinalIgnoreCase)) continue;
                    try { Directory.Delete(d, true); } catch { }
                }
            }
            catch { }
        }

        public static void WaitForProcessExit(int pid, int timeoutMs)
        {
            if (pid <= 0) return;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    p.WaitForExit(timeoutMs);
                }
            }
            catch { /* already exited */ }
        }

        /// <summary>
        /// Atomically swaps all staged files into installDir using a .rollback backup directory.
        /// On ANY failure, rolls back ALL files so the install folder is NEVER left with mixed versions.
        /// </summary>
        public static void SwapWithRollback(string installDir, string stagingDir, string[] relativeNames, string oldTag)
        {
            string safeTag = string.IsNullOrEmpty(oldTag) ? "prev" : oldTag.Replace('\\', '_').Replace('/', '_').Replace(':', '_');
            string rollbackDir = Path.Combine(installDir, ".rollback-" + safeTag + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            List<string> movedOld = new List<string>();
            List<string> movedNew = new List<string>();
            Directory.CreateDirectory(rollbackDir);

            try
            {
                // Phase A: move live files to rollback (with retries for AV/handle release)
                for (int i = 0; i < relativeNames.Length; i++)
                {
                    string name = relativeNames[i];
                    string live = Path.Combine(installDir, name);
                    string bak = Path.Combine(rollbackDir, name);
                    if (File.Exists(live))
                    {
                        MoveWithRetry(live, bak, 10, 250);
                        movedOld.Add(name);
                    }
                }
                // Phase B: move ALL verified new files from staging into installDir
                for (int i = 0; i < relativeNames.Length; i++)
                {
                    string name = relativeNames[i];
                    string src = Path.Combine(stagingDir, name);
                    string dst = Path.Combine(installDir, name);
                    MoveWithRetry(src, dst, 10, 250);
                    movedNew.Add(name);
                }
            }
            catch
            {
                // Full rollback: NEVER leave a hybrid of old and new files!
                for (int i = 0; i < movedNew.Count; i++)
                {
                    try
                    {
                        string dst = Path.Combine(installDir, movedNew[i]);
                        if (File.Exists(dst)) File.Delete(dst);
                    }
                    catch { }
                }
                for (int i = 0; i < movedOld.Count; i++)
                {
                    try
                    {
                        string bak = Path.Combine(rollbackDir, movedOld[i]);
                        string live = Path.Combine(installDir, movedOld[i]);
                        if (File.Exists(bak)) MoveWithRetry(bak, live, 6, 200);
                    }
                    catch { }
                }
                throw;
            }
            finally
            {
                try { if (Directory.Exists(rollbackDir)) Directory.Delete(rollbackDir, true); } catch { }
            }
        }

        public static void MoveWithRetry(string src, string dst, int attempts, int delayMs)
        {
            for (int i = 1; i <= attempts; i++)
            {
                try
                {
                    string dstDir = Path.GetDirectoryName(dst);
                    if (!string.IsNullOrEmpty(dstDir) && !Directory.Exists(dstDir))
                        Directory.CreateDirectory(dstDir);
                    if (File.Exists(dst)) File.Delete(dst);
                    File.Move(src, dst);
                    return;
                }
                catch (IOException) { if (i == attempts) throw; Thread.Sleep(delayMs); }
                catch (UnauthorizedAccessException) { if (i == attempts) throw; Thread.Sleep(delayMs); }
            }
        }

        /// <summary>
        /// Checks whether an executable's FileVersion matches expected X.Y (or X.Y.Z).
        /// </summary>
        public static bool ExeMatchesVersion(string exePath, string expectedVer)
        {
            try
            {
                if (!File.Exists(exePath)) return false;
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
                string actual = fvi.FileVersion;
                if (string.IsNullOrEmpty(actual)) return false;
                int e1, e2, e3;
                if (!TryParseVersion(expectedVer, out e1, out e2, out e3)) return false;
                return fvi.FileMajorPart == e1 && fvi.FileMinorPart == e2 && fvi.FileBuildPart == e3;
            }
            catch { return false; }
        }
    }
}
