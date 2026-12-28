using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using SliceItShared;

[assembly: AssemblyTitle("SliceIt Setup")]
[assembly: AssemblyDescription("Умный установщик и апдейтер SliceIt (Open Source)")]
[assembly: AssemblyCompany("Master202p")]
[assembly: AssemblyProduct("SliceIt Setup")]
[assembly: AssemblyCopyright("Copyright © 2026 Master202p")]

namespace SliceItSetup
{
    public class ManifestFile
    {
        public string name { get; set; }
        public string sha256 { get; set; }
        public long size { get; set; }
        public string url { get; set; }
        public bool required { get; set; }
    }

    public class AppManifest
    {
        public string app { get; set; }
        public string version { get; set; }
        public string released { get; set; }
        public string siteUrl { get; set; }
        public string repoUrl { get; set; }
        public string installerUrl { get; set; }
        public long installerSize { get; set; }
        public string installerSha256 { get; set; }
        public List<string> notes { get; set; }
        public List<string> notes_en { get; set; }
        public List<ManifestFile> files { get; set; }
        public List<string> obsoleteFiles { get; set; }
        public List<string> obsoletePatterns { get; set; }

        public AppManifest()
        {
            app = UpdateConfig.AppName;
            version = UpdateConfig.CurrentVersion;
            notes = new List<string>();
            notes_en = new List<string>();
            files = new List<ManifestFile>();
            obsoleteFiles = new List<string>();
            obsoletePatterns = new List<string>();
        }
    }

    public enum FileDecision
    {
        UpToDate,
        InstallNew,
        UpdateChanged,
        KeepTool,
        ObsoleteDelete,
        ProtectedMedia,
        ProtectedDocument,
        ProtectedUnknown
    }

    public class AuditedFile
    {
        public string Name { get; set; }
        public string FullPath { get; set; }
        public long Size { get; set; }
        public FileDecision Decision { get; set; }
        public string Reason { get; set; }
        public ManifestFile ManifestEntry { get; set; }
    }

    public class ScanReport
    {
        public string TargetDir { get; set; }
        public bool FolderExists { get; set; }
        public bool IsOnlineManifest { get; set; }
        public string TargetVersion { get; set; }
        public List<AuditedFile> Items { get; set; }
        public int ProtectedSubfolders { get; set; }

        public ScanReport()
        {
            Items = new List<AuditedFile>();
        }

        public int UpToDateCount { get { return Items.Count(x => x.Decision == FileDecision.UpToDate); } }
        public int NeedInstallCount { get { return Items.Count(x => x.Decision == FileDecision.InstallNew || x.Decision == FileDecision.UpdateChanged); } }
        public int ObsoleteCount { get { return Items.Count(x => x.Decision == FileDecision.ObsoleteDelete); } }
        public int ProtectedUserCount
        {
            get
            {
                return Items.Count(x =>
                    x.Decision == FileDecision.ProtectedMedia ||
                    x.Decision == FileDecision.ProtectedDocument ||
                    x.Decision == FileDecision.ProtectedUnknown);
            }
        }
    }

    /// <summary>
    /// Open-source incremental updater & safety-first file classifier.
    /// Verifies SHA-256 of existing app files, downloads only missing/changed components,
    /// removes ONLY verified obsolete SliceIt artifacts, and NEVER touches user videos, photos, audio, docs, or subfolders.
    /// </summary>
    public static class SmartUpdater
    {
        private static readonly HashSet<string> MediaExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".mkv", ".mov", ".avi", ".ts", ".m2ts", ".mts", ".webm", ".flv", ".wmv",
            ".m4v", ".mpg", ".mpeg", ".3gp", ".vob", ".ogv", ".hevc", ".mxf",
            ".jpg", ".jpeg", ".png", ".webp", ".heic", ".heif", ".gif", ".bmp", ".tif", ".tiff",
            ".raw", ".cr2", ".nef", ".arw", ".dng", ".svg", ".psd", ".ai", ".ico",
            ".mp3", ".wav", ".flac", ".aac", ".ogg", ".m4a", ".opus", ".wma"
        };

        private static readonly HashSet<string> DocExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md", ".rtf", ".csv",
            ".zip", ".rar", ".7z", ".tar", ".gz", ".prproj", ".aep", ".drp", ".veg",
            ".srt", ".ass", ".vtt", ".lrc", ".xml", ".ini", ".json", ".log"
        };

        private static readonly HashSet<string> ToolFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Uninstall.exe", "ffmpeg.exe", "ffprobe.exe", "settings.json", "manifest.json"
        };

        private static readonly string[] DefaultObsoleteFiles = new string[]
        {
            "SliceIt.exe.old", "SliceIt.pdb", "SliceIt.exe.config", "SliceIt.vshost.exe",
            "SliceIt.vshost.exe.config", "SliceIt_old.exe", "sliceit_progress.txt", "update.tmp"
        };

        private static readonly string[] DefaultObsoletePatterns = new string[]
        {
            "SliceIt_*.exe", "SliceItSetup_*.exe", "*.sliceit.tmp", "*.sliceit.part", "*.sliceit.bak"
        };

        public static void EnableTls12()
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
            }
            catch { }
        }

        public static string ComputeSha256(string filePath)
        {
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1024 * 1024, FileOptions.SequentialScan))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static string ComputeSha256(Stream stream)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static AppManifest ParseManifestJson(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            AppManifest m = js.Deserialize<AppManifest>(json);
            if (m == null) m = new AppManifest();
            if (m.files == null) m.files = new List<ManifestFile>();
            if (m.notes == null) m.notes = new List<string>();
            if (m.obsoleteFiles == null) m.obsoleteFiles = new List<string>();
            if (m.obsoletePatterns == null) m.obsoletePatterns = new List<string>();
            return m;
        }

        public static AppManifest LoadEmbeddedManifest()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("manifest.json"))
                {
                    if (s != null)
                    {
                        using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                            return ParseManifestJson(sr.ReadToEnd());
                    }
                }
            }
            catch { }

            AppManifest fallback = new AppManifest();
            fallback.version = UpdateConfig.CurrentVersion;
            fallback.siteUrl = UpdateConfig.SiteUrl;
            fallback.repoUrl = UpdateConfig.RepoUrl;
            using (Stream exe = Assembly.GetExecutingAssembly().GetManifestResourceStream("SliceIt.exe"))
            {
                if (exe != null)
                {
                    long len = exe.Length;
                    string sha = ComputeSha256(exe);
                    fallback.files.Add(new ManifestFile
                    {
                        name = "SliceIt.exe",
                        sha256 = sha,
                        size = len,
                        url = "",
                        required = true
                    });
                }
            }
            return fallback;
        }

        /// <summary>
        /// Strictly validates manifest integrity: version format, targetVer match,
        /// every HTTP URL tag matching /releases/download/v<version>/, and 64-hex SHA-256.
        /// Prevents mixing binaries across releases.
        /// </summary>
        public static bool ValidateManifest(AppManifest m, string expectedTargetVer, bool requireOnlineUrls, out string error)
        {
            error = null;
            if (m == null || string.IsNullOrWhiteSpace(m.version))
            {
                error = Loc.T("Манифест пустой или не содержит версию", "Manifest is empty or missing version");
                return false;
            }
            int mj, mn, pt;
            if (!UpdateConfig.TryParseVersion(m.version, out mj, out mn, out pt))
            {
                error = Loc.T("Неверный формат версии в манифесте: " + m.version, "Invalid manifest version format: " + m.version);
                return false;
            }
            if (!string.IsNullOrEmpty(expectedTargetVer) && UpdateConfig.CompareVersions(m.version, expectedTargetVer) != 0)
            {
                error = Loc.T("Версия манифеста (" + m.version + ") не совпадает с целевой (" + expectedTargetVer + ")",
                              "Manifest version (" + m.version + ") does not match target (" + expectedTargetVer + ")");
                return false;
            }
            if (m.files == null || m.files.Count == 0)
            {
                error = Loc.T("Манифест не содержит списка файлов", "Manifest has no files list");
                return false;
            }
            if (!string.IsNullOrEmpty(m.installerUrl) &&
                (m.installerUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                 m.installerUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                if (!UpdateConfig.UrlMatchesVersionTag(m.installerUrl, m.version))
                {
                    error = Loc.T("Ссылка установщика не соответствует тегу v" + m.version, "Installer URL does not match tag v" + m.version);
                    return false;
                }
            }
            for (int i = 0; i < m.files.Count; i++)
            {
                ManifestFile f = m.files[i];
                if (f == null || string.IsNullOrWhiteSpace(f.name) || f.name.IndexOf("..") >= 0 || System.IO.Path.IsPathRooted(f.name))
                {
                    error = Loc.T("Некорректное имя файла в манифесте", "Invalid file name in manifest");
                    return false;
                }
                if (!UpdateConfig.IsValidSha256(f.sha256))
                {
                    error = Loc.T("Некорректный SHA-256 для " + f.name, "Invalid SHA-256 for " + f.name);
                    return false;
                }
                bool hasHttp = !string.IsNullOrEmpty(f.url) &&
                               (f.url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                                f.url.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
                if (requireOnlineUrls && !hasHttp)
                {
                    error = Loc.T("Отсутствует HTTPS-ссылка для " + f.name, "Missing HTTPS URL for " + f.name);
                    return false;
                }
                if (hasHttp && !UpdateConfig.UrlMatchesVersionTag(f.url, m.version))
                {
                    error = Loc.T("Смешанный тег версии в URL файла " + f.name + " (ожидался v" + m.version + ")",
                                  "Mixed version tag in URL for " + f.name + " (expected v" + m.version + ")");
                    return false;
                }
            }
            return true;
        }

        public static AppManifest TryFetchOnlineManifest(string urlOrPath, int timeoutMs)
        {
            if (string.IsNullOrEmpty(urlOrPath)) return null;
            try
            {
                string err;
                if (File.Exists(urlOrPath))
                {
                    AppManifest localMf = ParseManifestJson(File.ReadAllText(urlOrPath, Encoding.UTF8));
                    return ValidateManifest(localMf, null, false, out err) ? localMf : null;
                }
                if (!urlOrPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !urlOrPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    return null;

                string raw = UpdateConfig.FetchTextNoCache(urlOrPath, timeoutMs, null);
                AppManifest m = ParseManifestJson(raw);
                if (ValidateManifest(m, null, true, out err)) return m;
            }
            catch { }
            return null;
        }

        private static bool MatchesWildcard(string name, string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return false;
            string regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            return Regex.IsMatch(name, regex, RegexOptions.IgnoreCase);
        }

        private static bool IsSliceItBinary(string fullPath)
        {
            try
            {
                string ext = System.IO.Path.GetExtension(fullPath);
                if (!string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(ext, ".dll", StringComparison.OrdinalIgnoreCase))
                    return false;
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(fullPath);
                string prod = (fvi.ProductName ?? "").Trim();
                return string.Equals(prod, "SliceIt", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(prod, "SliceIt Setup", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static AuditedFile ClassifyExtraFile(string fullPath, AppManifest manifest)
        {
            string name = System.IO.Path.GetFileName(fullPath);
            string ext = System.IO.Path.GetExtension(name);
            long size = 0;
            try { size = new FileInfo(fullPath).Length; } catch { }

            if (ToolFiles.Contains(name))
                return new AuditedFile { Name = name, FullPath = fullPath, Size = size, Decision = FileDecision.KeepTool, Reason = Loc.T("Системный компонент", "System component") };

            if (MediaExt.Contains(ext))
                return new AuditedFile { Name = name, FullPath = fullPath, Size = size, Decision = FileDecision.ProtectedMedia, Reason = Loc.T("Медиафайл пользователя — защищён", "User media file — protected") };

            HashSet<string> obsExact = new HashSet<string>(DefaultObsoleteFiles, StringComparer.OrdinalIgnoreCase);
            if (manifest != null && manifest.obsoleteFiles != null)
            {
                for (int i = 0; i < manifest.obsoleteFiles.Count; i++)
                    if (!string.IsNullOrEmpty(manifest.obsoleteFiles[i])) obsExact.Add(manifest.obsoleteFiles[i]);
            }
            if (obsExact.Contains(name))
                return new AuditedFile { Name = name, FullPath = fullPath, Size = size, Decision = FileDecision.ObsoleteDelete, Reason = Loc.T("Устаревший файл SliceIt", "Obsolete SliceIt file") };

            List<string> patterns = new List<string>(DefaultObsoletePatterns);
            if (manifest != null && manifest.obsoletePatterns != null) patterns.AddRange(manifest.obsoletePatterns);
            for (int i = 0; i < patterns.Count; i++)
            {
                if (MatchesWildcard(name, patterns[i]))
                    return new AuditedFile { Name = name, FullPath = fullPath, Size = size, Decision = FileDecision.ObsoleteDelete, Reason = Loc.T("Временный/старый файл SliceIt", "Old/temp SliceIt file") };
            }

            if (DocExt.Contains(ext))
                return new AuditedFile { Name = name, FullPath = fullPath, Size = size, Decision = FileDecision.ProtectedDocument, Reason = Loc.T("Личный документ — защищён", "User document — protected") };

            if (IsSliceItBinary(fullPath))
                return new AuditedFile { Name = name, FullPath = fullPath, Size = size, Decision = FileDecision.ObsoleteDelete, Reason = Loc.T("Старый модуль SliceIt", "Old SliceIt module") };

            return new AuditedFile { Name = name, FullPath = fullPath, Size = size, Decision = FileDecision.ProtectedUnknown, Reason = Loc.T("Посторонний файл — сохранён", "Unknown file — preserved") };
        }

        public static ScanReport AnalyzeFolder(string targetDir, AppManifest manifest, bool isOnline)
        {
            ScanReport rep = new ScanReport();
            rep.TargetDir = targetDir;
            rep.IsOnlineManifest = isOnline;
            rep.TargetVersion = manifest != null ? manifest.version : UpdateConfig.CurrentVersion;
            rep.FolderExists = !string.IsNullOrEmpty(targetDir) && Directory.Exists(targetDir);

            HashSet<string> managedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (manifest != null && manifest.files != null)
            {
                for (int i = 0; i < manifest.files.Count; i++)
                {
                    ManifestFile mf = manifest.files[i];
                    if (mf == null || string.IsNullOrEmpty(mf.name)) continue;
                    managedNames.Add(mf.name);
                    string full = System.IO.Path.Combine(targetDir, mf.name);
                    if (rep.FolderExists && File.Exists(full))
                    {
                        string curSha = "";
                        long curSz = 0;
                        try
                        {
                            curSz = new FileInfo(full).Length;
                            curSha = ComputeSha256(full);
                        }
                        catch { }

                        bool match = !string.IsNullOrEmpty(mf.sha256) &&
                                     string.Equals(curSha, mf.sha256, StringComparison.OrdinalIgnoreCase);
                        rep.Items.Add(new AuditedFile
                        {
                            Name = mf.name,
                            FullPath = full,
                            Size = curSz,
                            Decision = match ? FileDecision.UpToDate : FileDecision.UpdateChanged,
                            Reason = match ? Loc.T("Актуален (SHA-256 совпал)", "Up to date (SHA-256 matched)") : Loc.T("Требуется обновление", "Update needed"),
                            ManifestEntry = mf
                        });
                    }
                    else
                    {
                        rep.Items.Add(new AuditedFile
                        {
                            Name = mf.name,
                            FullPath = full,
                            Size = mf.size,
                            Decision = FileDecision.InstallNew,
                            Reason = Loc.T("Будет установлен", "Will be installed"),
                            ManifestEntry = mf
                        });
                    }
                }
            }

            if (rep.FolderExists)
            {
                try
                {
                    string[] existing = Directory.GetFiles(targetDir);
                    for (int i = 0; i < existing.Length; i++)
                    {
                        string fn = System.IO.Path.GetFileName(existing[i]);
                        if (managedNames.Contains(fn)) continue;
                        rep.Items.Add(ClassifyExtraFile(existing[i], manifest));
                    }
                }
                catch { }
                try
                {
                    string[] subDirs = Directory.GetDirectories(targetDir);
                    int userDirCnt = 0;
                    for (int i = 0; i < subDirs.Length; i++)
                    {
                        string dn = System.IO.Path.GetFileName(subDirs[i]);
                        if (dn.StartsWith(".staging-", StringComparison.OrdinalIgnoreCase) ||
                            dn.StartsWith(".rollback-", StringComparison.OrdinalIgnoreCase))
                            continue;
                        userDirCnt++;
                    }
                    rep.ProtectedSubfolders = userDirCnt;
                }
                catch { }
            }
            return rep;
        }

        public static bool DownloadAndVerify(string url, string destPath, string expectedSha256, Action<double> onFraction)
        {
            if (string.IsNullOrEmpty(url)) return false;
            string partPath = destPath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".sliceit.part";
            try
            {
                if (File.Exists(partPath)) File.Delete(partPath);
                if (File.Exists(url))
                {
                    File.Copy(url, partPath, true);
                    if (onFraction != null) onFraction(1.0);
                }
                else if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                         url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    EnableTls12();
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Timeout = 15000;
                    req.ReadWriteTimeout = 30000;
                    req.AllowAutoRedirect = true;
                    req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                    req.Headers.Add("Cache-Control", "no-cache, no-store, max-age=0");
                    req.Headers.Add("Pragma", "no-cache");
                    req.UserAgent = "SliceIt-Updater/" + UpdateConfig.CurrentVersion;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream rs = resp.GetResponseStream())
                    using (FileStream fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 256 * 1024))
                    {
                        long total = resp.ContentLength;
                        byte[] buf = new byte[128 * 1024];
                        long got = 0;
                        int n;
                        while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                        {
                            fs.Write(buf, 0, n);
                            got += n;
                            if (onFraction != null && total > 0)
                                onFraction(Math.Min(1.0, (double)got / total));
                        }
                    }
                }
                else
                {
                    return false;
                }

                if (!string.IsNullOrEmpty(expectedSha256))
                {
                    string gotSha = ComputeSha256(partPath);
                    if (!string.Equals(gotSha, expectedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(partPath); } catch { }
                        return false;
                    }
                }

                if (File.Exists(destPath)) File.Delete(destPath);
                File.Move(partPath, destPath);
                return true;
            }
            catch
            {
                try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
                return false;
            }
        }

        public static int ApplyObsoleteCleanup(ScanReport report, Action<string> log)
        {
            int removed = 0;
            for (int i = 0; i < report.Items.Count; i++)
            {
                AuditedFile af = report.Items[i];
                if (af.Decision != FileDecision.ObsoleteDelete) continue;
                try
                {
                    if (File.Exists(af.FullPath))
                    {
                        File.SetAttributes(af.FullPath, FileAttributes.Normal);
                        File.Delete(af.FullPath);
                        removed++;
                        if (log != null) log(Loc.T("Удалён старый файл приложения: ", "Removed old app file: ") + af.Name);
                    }
                }
                catch (Exception ex)
                {
                    if (log != null) log(Loc.T("Не удалось удалить ", "Failed to remove ") + af.Name + ": " + ex.Message);
                }
            }
            return removed;
        }
    }

    static class Dwm
    {
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);

        [StructLayout(LayoutKind.Sequential)]
        public struct ACCENT { public int State; public int Flags; public int Color; public int Anim; }

        [StructLayout(LayoutKind.Sequential)]
        public struct WCAD { public int Attr; public IntPtr Data; public int Size; }

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr h, ref WCAD d);

        public static void Set(IntPtr h, int attr, int val) { DwmSetWindowAttribute(h, attr, ref val, 4); }

        public static void Acrylic(IntPtr h, int color)
        {
            ACCENT a = new ACCENT { State = 4, Flags = 2, Color = color };
            int sz = Marshal.SizeOf(a);
            IntPtr p = Marshal.AllocHGlobal(sz);
            try
            {
                Marshal.StructureToPtr(a, p, false);
                WCAD d = new WCAD { Attr = 19, Data = p, Size = sz };
                SetWindowCompositionAttribute(h, ref d);
            }
            finally { Marshal.FreeHGlobal(p); }
        }
    }

    static class FolderPick
    {
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FOD { }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr a, ref Guid b, ref Guid c, out IntPtr d);
            void GetParent(out IShellItem p);
            void GetDisplayName(uint s, out IntPtr n);
            void GetAttributes(uint m, out uint a);
            void Compare(IShellItem i, uint h, out int o);
        }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint c, IntPtr f);
            void SetFileTypeIndex(uint i);
            void GetFileTypeIndex(out uint i);
            void Advise(IntPtr e, out uint c);
            void Unadvise(uint c);
            void SetOptions(uint o);
            void GetOptions(out uint o);
            void SetDefaultFolder(IShellItem i);
            void SetFolder(IShellItem i);
            void GetFolder(out IShellItem i);
            void GetCurrentSelection(out IShellItem i);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string n);
            void GetFileName(out IntPtr n);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string t);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string l);
            void GetResult(out IShellItem i);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, out IShellItem item);

        public static string Pick(IntPtr owner, string title, string start)
        {
            IFileOpenDialog d = (IFileOpenDialog)new FOD();
            d.SetOptions(0x20u | 0x40u | 0x800u);
            d.SetTitle(title);
            d.SetOkButtonLabel(Loc.T("Выбрать", "Select"));
            if (!string.IsNullOrEmpty(start) && Directory.Exists(start))
            {
                try
                {
                    Guid g = typeof(IShellItem).GUID;
                    IShellItem si;
                    SHCreateItemFromParsingName(start, IntPtr.Zero, ref g, out si);
                    d.SetFolder(si);
                }
                catch { }
            }
            if (d.Show(owner) != 0) return null;
            IShellItem r;
            d.GetResult(out r);
            IntPtr p;
            r.GetDisplayName(0x80058000u, out p);
            string s = Marshal.PtrToStringUni(p);
            Marshal.FreeCoTaskMem(p);
            return s;
        }
    }

    static class Program
    {
        private const string AppName = UpdateConfig.AppName;
        private const string RegKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\SliceIt";

        private static readonly SolidColorBrush DotActive = Freeze(new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF)));
        private static readonly SolidColorBrush DotDone = Freeze(new SolidColorBrush(Color.FromRgb(0x34, 0xC7, 0x59)));
        private static readonly SolidColorBrush DotIdle = Freeze(new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)));
        private static readonly SolidColorBrush BrushBlue = Freeze(new SolidColorBrush(Color.FromRgb(0x5A, 0xC8, 0xFA)));
        private static readonly SolidColorBrush BrushGreen = Freeze(new SolidColorBrush(Color.FromRgb(0x7E, 0xE2, 0x9A)));
        private static readonly SolidColorBrush BrushAmber = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x0A)));
        private static readonly SolidColorBrush BrushRed = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x69, 0x61)));
        private static readonly SolidColorBrush CardSelBg = Freeze(new SolidColorBrush(Color.FromArgb(0x2E, 0x0A, 0x84, 0xFF)));
        private static readonly SolidColorBrush CardSelBd = Freeze(new SolidColorBrush(Color.FromRgb(0x3A, 0x9B, 0xFF)));
        private static readonly SolidColorBrush CardIdleBg = Freeze(new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)));
        private static readonly SolidColorBrush CardIdleBd = Freeze(new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)));
        private static readonly SolidColorBrush SegActiveBg = Freeze(new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF)));
        private static readonly SolidColorBrush SegIdleFg = Freeze(new SolidColorBrush(Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF)));
        private static readonly SolidColorBrush BadgeIdleBg = Freeze(new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)));

        private static Window _win;
        private static FunnelWindowAnimator _funnel;
        private static Grid _root, _titleBar;
        private static StackPanel _pageLang, _pageSetup, _pageProgress, _pageDone, _pageUninstall, _ffFoundRow, _stepDots;
        private static TextBox _txtDir;
        private static TextBlock _topTitle, _topVer, _langHint, _heroSub, _pill1, _pill2, _pill3, _lblInstallDir, _txtSpace;
        private static TextBlock _auditIcon, _auditTitle, _auditDetail, _ffFoundText, _ffMissTitle, _ffMissSub;
        private static TextBlock _progTitle, _progSub, _progStatus, _progPct, _progLog;
        private static TextBlock _doneTitle, _donePath, _doneSummary, _lblDesktopTitle, _lblDesktopSub, _lblLaunchTitle, _lblLaunchSub;
        private static TextBlock _unTitle, _unMsg, _unPath, _chkEnIcon;
        private static Border _chkRuBadge, _chkEnBadge, _langTopPill, _spotRu, _spotEn, _spotAction;
        private static ScrollViewer _logScroll;
        private static CheckBox _chkInstallFf, _chkDesktop, _chkLaunch;
        private static ProgressBar _progBar;
        private static Button _btnMin, _btnClose, _btnTopRu, _btnTopEn, _btnLangRu, _btnLangEn;
        private static Button _btnBrowse, _btnBack, _btnCancel, _btnAction, _btnUninst, _btnOpenSite;
        private static Ellipse _dot0, _dot1, _dot2, _dot3;
        private static Image _topLogo, _langLogo, _heroLogo, _progLogo;

        private static int _step = 0; // 0=Lang, 1=Setup, 2=Progress, 3=Done
        private static int _auditSeq = 0;
        private static bool _uninstallMode;
        private static bool _updateMode;
        private static bool _installing;
        private static string _customManifestUrl;
        private static string _argDir;
        private static string _argTargetVer;
        private static int _waitPid;
        private static string _updatedFromVer;
        private static string _installDir;
        private static bool _hasLocalFfmpeg;
        private static bool _hasSystemFfmpeg;
        private static AppManifest _manifest;
        private static bool _manifestOnline;
        private static ScanReport _lastScan;

        private static SolidColorBrush Freeze(SolidColorBrush b) { b.Freeze(); return b; }

        static int Dur(int ms)
        {
            try { return SystemParameters.ClientAreaAnimation ? ms : 1; }
            catch { return ms; }
        }

        static void ShakeElement(FrameworkElement el)
        {
            if (el == null) return;
            TranslateTransform tt = el.RenderTransform as TranslateTransform;
            if (tt == null) { tt = new TranslateTransform(); el.RenderTransform = tt; }
            DoubleAnimationUsingKeyFrames kf = new DoubleAnimationUsingKeyFrames();
            kf.Duration = new Duration(TimeSpan.FromMilliseconds(Dur(320)));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(-6, KeyTime.FromPercent(0.18)));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(6, KeyTime.FromPercent(0.38)));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(-4, KeyTime.FromPercent(0.60)));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(3, KeyTime.FromPercent(0.80)));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1.00)));
            tt.BeginAnimation(TranslateTransform.XProperty, kf);
        }

        [STAThread]
        static void Main(string[] args)
        {
            SmartUpdater.EnableTls12();
            Loc.Code = Loc.LoadSavedLanguage(); // auto-detects or loads saved preference

            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--uninstall", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], "/uninstall", StringComparison.OrdinalIgnoreCase))
                    _uninstallMode = true;
                else if (string.Equals(args[i], "--update", StringComparison.OrdinalIgnoreCase))
                    _updateMode = true;
                else if (string.Equals(args[i], "--manifest", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    _customManifestUrl = args[++i];
                else if (string.Equals(args[i], "--dir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    _argDir = args[++i];
                else if (string.Equals(args[i], "--target-ver", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    _argTargetVer = args[++i];
                else if (string.Equals(args[i], "--pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    int.TryParse(args[++i], out _waitPid);
                else if (string.Equals(args[i], "--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    Loc.Code = args[++i];
            }

            _manifest = SmartUpdater.LoadEmbeddedManifest();

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            try
            {
                BuildUI();
                app.Run(_win);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("Ошибка установщика:\n", "Installer error:\n") + ex.Message, "SliceIt Setup", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        static T Find<T>(string name) where T : class { return (T)_win.FindName(name); }

        static BitmapFrame LoadIconResource(string resName)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
            {
                if (s == null) return null;
                MemoryStream ms = new MemoryStream();
                s.CopyTo(ms);
                ms.Position = 0;
                BitmapDecoder dec = BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                BitmapFrame best = null;
                foreach (BitmapFrame fr in dec.Frames)
                {
                    if (best == null || fr.PixelWidth > best.PixelWidth) best = fr;
                }
                if (best != null) best.Freeze();
                return best;
            }
        }

        static void BuildUI()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Installer.xaml"))
            {
                _win = (Window)FunnelWindowAnimator.LoadXamlWithMotion(s);
            }

            _root = Find<Grid>("root");
            _titleBar = Find<Grid>("titleBar");
            _topLogo = Find<Image>("topLogo");
            _topTitle = Find<TextBlock>("topTitle");
            _topVer = Find<TextBlock>("topVer");
            _langLogo = Find<Image>("langLogo");
            _heroLogo = Find<Image>("heroLogo");
            _progLogo = Find<Image>("progLogo");
            _btnMin = Find<Button>("btnMin");
            _btnClose = Find<Button>("btnClose");
            _langTopPill = Find<Border>("langTopPill");
            _btnTopRu = Find<Button>("btnTopRu");
            _btnTopEn = Find<Button>("btnTopEn");
            _pageLang = Find<StackPanel>("pageLang");
            _pageSetup = Find<StackPanel>("pageSetup");
            _pageProgress = Find<StackPanel>("pageProgress");
            _pageDone = Find<StackPanel>("pageDone");
            _pageUninstall = Find<StackPanel>("pageUninstall");
            _btnLangRu = Find<Button>("btnLangRu");
            _btnLangEn = Find<Button>("btnLangEn");
            _chkRuBadge = Find<Border>("chkRuBadge");
            _chkEnBadge = Find<Border>("chkEnBadge");
            _chkEnIcon = Find<TextBlock>("chkEnIcon");
            _spotRu = Find<Border>("spotRu");
            _spotEn = Find<Border>("spotEn");
            _spotAction = Find<Border>("spotAction");
            _langHint = Find<TextBlock>("langHint");
            _heroSub = Find<TextBlock>("heroSub");
            _pill1 = Find<TextBlock>("pill1");
            _pill2 = Find<TextBlock>("pill2");
            _pill3 = Find<TextBlock>("pill3");
            _lblInstallDir = Find<TextBlock>("lblInstallDir");
            _txtDir = Find<TextBox>("txtDir");
            _btnBrowse = Find<Button>("btnBrowse");
            _txtSpace = Find<TextBlock>("txtSpace");
            _auditIcon = Find<TextBlock>("auditIcon");
            _auditTitle = Find<TextBlock>("auditTitle");
            _auditDetail = Find<TextBlock>("auditDetail");
            _ffFoundRow = Find<StackPanel>("ffFoundRow");
            _ffFoundText = Find<TextBlock>("ffFoundText");
            _chkInstallFf = Find<CheckBox>("chkInstallFf");
            _ffMissTitle = Find<TextBlock>("ffMissTitle");
            _ffMissSub = Find<TextBlock>("ffMissSub");
            _progTitle = Find<TextBlock>("progTitle");
            _progSub = Find<TextBlock>("progSub");
            _progBar = Find<ProgressBar>("progBar");
            _progStatus = Find<TextBlock>("progStatus");
            _progPct = Find<TextBlock>("progPct");
            _progLog = Find<TextBlock>("progLog");
            _logScroll = Find<ScrollViewer>("logScroll");
            _doneTitle = Find<TextBlock>("doneTitle");
            _donePath = Find<TextBlock>("donePath");
            _doneSummary = Find<TextBlock>("doneSummary");
            _lblDesktopTitle = Find<TextBlock>("lblDesktopTitle");
            _lblDesktopSub = Find<TextBlock>("lblDesktopSub");
            _lblLaunchTitle = Find<TextBlock>("lblLaunchTitle");
            _lblLaunchSub = Find<TextBlock>("lblLaunchSub");
            _btnOpenSite = Find<Button>("btnOpenSite");
            _chkDesktop = Find<CheckBox>("chkDesktop");
            _chkLaunch = Find<CheckBox>("chkLaunch");
            _unTitle = Find<TextBlock>("unTitle");
            _unMsg = Find<TextBlock>("unMsg");
            _unPath = Find<TextBlock>("unPath");
            _stepDots = Find<StackPanel>("stepDots");
            _dot0 = Find<Ellipse>("dot0");
            _dot1 = Find<Ellipse>("dot1");
            _dot2 = Find<Ellipse>("dot2");
            _dot3 = Find<Ellipse>("dot3");
            _btnBack = Find<Button>("btnBack");
            _btnCancel = Find<Button>("btnCancel");
            _btnAction = Find<Button>("btnAction");
            _btnUninst = Find<Button>("btnUninst");

            BitmapFrame appIco = LoadIconResource("icon.ico");
            BitmapFrame setupIco = LoadIconResource("setup.ico");
            if (setupIco != null) _win.Icon = setupIco;
            if (appIco != null)
            {
                _topLogo.Source = appIco;
                _langLogo.Source = appIco;
                _heroLogo.Source = appIco;
                _progLogo.Source = appIco;
            }

            _win.SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(_win).Handle;
                int build = 0;
                try
                {
                    object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", "0");
                    int.TryParse(Convert.ToString(v), out build);
                }
                catch { }
                Dwm.Set(h, 20, 1);
                if (build >= 22621) { Dwm.Set(h, 38, 3); Dwm.Set(h, 33, 2); }
                else { Dwm.Acrylic(h, unchecked((int)0x99181820)); }
            };

            FunnelWindowAnimator.AttachNativeDrag(_win, _titleBar, null);
            _funnel = new FunnelWindowAnimator(_win, _root, delegate { return !_installing; });
            FunnelWindowAnimator.AttachPointerSpotlight(_spotRu, _btnLangRu, 0.72);
            FunnelWindowAnimator.AttachPointerSpotlight(_spotEn, _btnLangEn, 0.72);
            FunnelWindowAnimator.AttachPointerSpotlight(_spotAction, _btnAction, 0.65);

            _btnMin.Click += delegate { _funnel.AnimateMinimize(380); };
            _btnClose.Click += delegate { if (!_installing) _funnel.AnimateClose(); };
            _btnCancel.Click += delegate { if (!_installing) _funnel.AnimateClose(); };
            _btnTopRu.Click += delegate { SetLanguage("ru"); };
            _btnTopEn.Click += delegate { SetLanguage("en"); };
            _btnLangRu.Click += delegate { SetLanguage("ru"); };
            _btnLangEn.Click += delegate { SetLanguage("en"); };
            _btnOpenSite.Click += delegate
            {
                string url = (_manifest != null && !string.IsNullOrEmpty(_manifest.siteUrl)) ? _manifest.siteUrl : UpdateConfig.SiteUrl;
                if (!string.IsNullOrEmpty(url) && url.IndexOf("YOUR_GITHUB_USERNAME", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    if (Loc.IsEn) url += (url.Contains("?") ? "&" : "?") + "lang=en";
                    try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
                }
            };

            if (_uninstallMode) SetupUninstallView();
            else SetupInstallView();

            ApplyLanguage(false);

            _win.Opacity = 0;
            _win.Loaded += delegate
            {
                _funnel.PlayOpen(380);
                if (!_uninstallMode) FetchOnlineManifestAsync();
            };
        }

        static void SetLanguage(string lang)
        {
            if (string.Equals(Loc.Code, lang, StringComparison.OrdinalIgnoreCase)) return;
            Loc.Code = lang;
            ApplyLanguage(true);
        }

        static void ApplyLanguage(bool animate)
        {
            bool en = Loc.IsEn;

            // Top mini RU/EN spring-sliding toggle
            _btnTopRu.Background = Brushes.Transparent;
            _btnTopRu.Foreground = en ? SegIdleFg : Brushes.White;
            _btnTopEn.Background = Brushes.Transparent;
            _btnTopEn.Foreground = en ? Brushes.White : SegIdleFg;
            if (_langTopPill != null)
            {
                TranslateTransform ltt = (TranslateTransform)_langTopPill.RenderTransform;
                double targetX = en ? 38.0 : 0.0;
                if (animate)
                {
                    BackEase sp = new BackEase(); sp.EasingMode = EasingMode.EaseOut; sp.Amplitude = 0.35;
                    DoubleAnimation da = new DoubleAnimation();
                    da.To = targetX;
                    da.Duration = new Duration(TimeSpan.FromMilliseconds(Dur(300)));
                    da.EasingFunction = sp;
                    ltt.BeginAnimation(TranslateTransform.XProperty, da);
                }
                else
                {
                    ltt.BeginAnimation(TranslateTransform.XProperty, null);
                    ltt.X = targetX;
                }
            }

            // Step 0 language cards
            _btnLangRu.Background = en ? CardIdleBg : CardSelBg;
            _btnLangRu.BorderBrush = en ? CardIdleBd : CardSelBd;
            _chkRuBadge.Background = en ? BadgeIdleBg : SegActiveBg;
            ((TextBlock)_chkRuBadge.Child).Opacity = en ? 0 : 1;

            _btnLangEn.Background = en ? CardSelBg : CardIdleBg;
            _btnLangEn.BorderBrush = en ? CardSelBd : CardIdleBd;
            _chkEnBadge.Background = en ? SegActiveBg : BadgeIdleBg;
            _chkEnIcon.Opacity = en ? 1 : 0;

            _btnClose.ToolTip = Loc.T("Закрыть", "Close");
            _btnMin.ToolTip = Loc.T("Свернуть", "Minimize");

            _win.Title = _uninstallMode ? Loc.T("Удаление SliceIt", "Uninstall SliceIt") : Loc.T("Установка SliceIt", "SliceIt Setup");
            _topTitle.Text = _uninstallMode ? Loc.T("Удаление SliceIt", "Uninstall SliceIt") : Loc.T("Установка SliceIt", "SliceIt Setup");

            _langHint.Text = Loc.T("Язык можно в любой момент переключить прямо внутри приложения SliceIt.", "You can switch the language anytime inside SliceIt.");
            _heroSub.Text = Loc.T("Умный установщик и апдейтер с открытым исходным кодом", "Smart open-source installer & incremental updater");
            _pill1.Text = Loc.T("SHA-256 сверка", "SHA-256 check");
            _pill2.Text = Loc.T("Защита медиа", "Media protected");
            _pill3.Text = Loc.T("Докачка дельт", "Delta updates");
            _lblInstallDir.Text = Loc.T("ПАПКА УСТАНОВКИ", "INSTALL FOLDER");
            _btnBrowse.Content = Loc.T("Изменить…", "Browse…");

            _ffMissTitle.Text = Loc.T("Установить FFmpeg автоматически", "Install FFmpeg automatically");
            UpdateFfmpegLabels();

            _progTitle.Text = Loc.T("Устанавливаю SliceIt…", "Installing SliceIt…");
            _progSub.Text = Loc.T("Проверяю целостность файлов и обновляю компоненты", "Verifying file integrity and updating components");
            _lblDesktopTitle.Text = Loc.T("Создать ярлык на рабочем столе", "Create desktop shortcut");
            _lblDesktopSub.Text = Loc.T("Быстрый запуск SliceIt прямо с рабочего стола", "Quickly launch SliceIt from your desktop");
            _lblLaunchTitle.Text = Loc.T("Запустить SliceIt после закрытия", "Launch SliceIt after closing");
            _lblLaunchSub.Text = Loc.T("Открыть приложение сразу после нажатия «Готово»", "Open the app immediately when you click Finish");
            _btnOpenSite.Content = Loc.T("Открыть сайт и влог обновлений →", "Open website & devlog →");

            _unTitle.Text = Loc.T("Удалить SliceIt?", "Uninstall SliceIt?");
            _unMsg.Text = Loc.T("Приложение, ярлыки и запись в списке программ будут удалены. Твои видео, фото и нарезанные папки не тронутся.", "The app, shortcuts and registry entry will be removed. Your videos, photos and output folders will remain untouched.");

            _btnBack.Content = Loc.T("Назад", "Back");
            _btnCancel.Content = Loc.T("Отмена", "Cancel");
            _btnUninst.Content = Loc.T("Удалить", "Uninstall");

            if (!_uninstallMode)
            {
                if (_step == 0)
                {
                    _btnAction.Content = Loc.T("Продолжить →", "Continue →");
                    _btnAction.IsEnabled = true;
                }
                else if (_step == 1)
                {
                    UpdateSpaceAndAudit();
                }
                else if (_step == 3)
                {
                    _doneTitle.Text = Loc.T("SliceIt " + _manifest.version + " готов к работе!", "SliceIt " + _manifest.version + " is ready!");
                    _btnAction.Content = Loc.T("Готово", "Finish");
                }
            }
        }

        static void UpdateFfmpegLabels()
        {
            if (_hasLocalFfmpeg)
            {
                _ffFoundRow.Visibility = Visibility.Visible;
                _ffFoundText.Text = Loc.T("FFmpeg рядом с установщиком — будет скопирован автоматически", "FFmpeg found next to installer — will be copied automatically");
                _chkInstallFf.Visibility = Visibility.Collapsed;
            }
            else if (_hasSystemFfmpeg)
            {
                _ffFoundRow.Visibility = Visibility.Visible;
                _ffFoundText.Text = Loc.T("FFmpeg найден в системе — всё готово к работе", "FFmpeg found in system PATH — ready to go");
                _chkInstallFf.Visibility = Visibility.Collapsed;
            }
            else
            {
                _ffFoundRow.Visibility = Visibility.Collapsed;
                _chkInstallFf.Visibility = Visibility.Visible;
                _chkInstallFf.IsEnabled = true;
                _ffMissSub.Text = Loc.T("Скачается напрямую (~114 МБ) прямо в папку SliceIt — winget не нужен", "Direct download (~114 MB) straight into SliceIt folder — no winget needed");
            }
        }

        static void FetchOnlineManifestAsync()
        {
            string url = !string.IsNullOrEmpty(_customManifestUrl)
                ? _customManifestUrl
                : (UpdateConfig.IsOnlineConfigured ? UpdateConfig.ManifestUrl : null);
            if (string.IsNullOrEmpty(url)) return;

            Task.Run(delegate
            {
                AppManifest online = SmartUpdater.TryFetchOnlineManifest(url, 8000);
                string valErr;
                bool okVer = online != null &&
                             SmartUpdater.ValidateManifest(online, _argTargetVer, true, out valErr) &&
                             UpdateConfig.CompareVersions(online.version, _manifest.version) >= 0;
                if (okVer)
                {
                    _manifest = online;
                    _manifestOnline = true;
                    _win.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _topVer.Text = "v" + _manifest.version;
                        if (_step == 1) ScheduleAudit();
                    }));
                }
            });
        }

        static bool CanWriteDir(string dir)
        {
            try
            {
                string check = dir;
                while (!string.IsNullOrEmpty(check) && !Directory.Exists(check))
                {
                    DirectoryInfo p = Directory.GetParent(check);
                    check = p != null ? p.FullName : null;
                }
                if (string.IsNullOrEmpty(check)) return false;
                string probe = System.IO.Path.Combine(check, ".sliceit_wcheck_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        static void SetupInstallView()
        {
            _topVer.Text = "v" + _manifest.version;
            string defaultDir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegKeyPath))
                {
                    if (k != null)
                    {
                        string prev = k.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(prev)) defaultDir = prev;
                    }
                }
            }
            catch { }
            if (string.Equals(defaultDir, System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName), StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(RegKeyPath))
                    {
                        if (k != null)
                        {
                            string prev = k.GetValue("InstallLocation") as string;
                            if (!string.IsNullOrEmpty(prev) && CanWriteDir(prev)) defaultDir = prev;
                        }
                    }
                }
                catch { }
            }
            if (!string.IsNullOrWhiteSpace(_argDir))
            {
                defaultDir = _argDir.Trim();
            }
            _txtDir.Text = defaultDir;
            _txtDir.TextChanged += delegate { if (_step == 1) UpdateSpaceAndAudit(); };

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _hasLocalFfmpeg = File.Exists(System.IO.Path.Combine(baseDir, "ffmpeg.exe")) &&
                              File.Exists(System.IO.Path.Combine(baseDir, "ffprobe.exe"));
            _hasSystemFfmpeg = !string.IsNullOrEmpty(FfmpegHelper.FindTool("ffmpeg")) &&
                               !string.IsNullOrEmpty(FfmpegHelper.FindTool("ffprobe"));
            UpdateFfmpegLabels();

            // If triggered from inside SliceIt via "--update", go straight to Step 1 (Setup/Update) using saved language;
            // otherwise show Step 0 (Language Picker) FIRST!
            if (_updateMode)
            {
                _step = 1;
                _pageLang.Visibility = Visibility.Collapsed;
                _pageSetup.Visibility = Visibility.Visible;
                _dot0.Fill = DotDone;
                _dot1.Fill = DotActive;
                _btnBack.Visibility = Visibility.Visible;
                UpdateSpaceAndAudit();
            }
            else
            {
                _step = 0;
                _pageLang.Visibility = Visibility.Visible;
                _pageSetup.Visibility = Visibility.Collapsed;
                _dot0.Fill = DotActive;
                _btnBack.Visibility = Visibility.Collapsed;
            }

            _btnBrowse.Click += delegate
            {
                IntPtr h = new WindowInteropHelper(_win).Handle;
                string start = _txtDir.Text.Trim();
                while (!string.IsNullOrEmpty(start) && !Directory.Exists(start))
                {
                    DirectoryInfo par = Directory.GetParent(start);
                    start = par != null ? par.FullName : null;
                }
                string picked = null;
                try { picked = FolderPick.Pick(h, Loc.T("Куда установить SliceIt", "Choose SliceIt install folder"), start); } catch { }
                if (!string.IsNullOrEmpty(picked))
                {
                    if (!string.Equals(new DirectoryInfo(picked).Name, AppName, StringComparison.OrdinalIgnoreCase))
                        picked = System.IO.Path.Combine(picked, AppName);
                    _txtDir.Text = picked;
                }
            };

            _btnBack.Click += delegate
            {
                if (_step == 1 && !_installing)
                {
                    _step = 0;
                    SwitchPage(_pageSetup, _pageLang, -1);
                    _dot0.Fill = DotActive;
                    _dot1.Fill = DotIdle;
                    _btnBack.Visibility = Visibility.Collapsed;
                    _btnAction.Content = Loc.T("Продолжить →", "Continue →");
                    _btnAction.IsEnabled = true;
                }
            };

            _btnAction.Click += delegate
            {
                if (_step == 0)
                {
                    _step = 1;
                    SwitchPage(_pageLang, _pageSetup, 1);
                    _dot0.Fill = DotDone;
                    _dot1.Fill = DotActive;
                    _btnBack.Visibility = Visibility.Visible;
                    UpdateSpaceAndAudit();
                }
                else if (_step == 1) StartInstall();
                else if (_step == 3) FinishInstall();
            };
        }

        static void SetupUninstallView()
        {
            _installDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            _unPath.Text = _installDir;
            _pageLang.Visibility = Visibility.Collapsed;
            _pageSetup.Visibility = Visibility.Collapsed;
            _pageUninstall.Visibility = Visibility.Visible;
            _stepDots.Visibility = Visibility.Collapsed;
            _btnBack.Visibility = Visibility.Collapsed;
            _btnAction.Visibility = Visibility.Collapsed;
            _btnUninst.Visibility = Visibility.Visible;

            _btnUninst.Click += delegate { RunUninstall(); };
        }

        static void UpdateSpaceAndAudit()
        {
            bool valid = false;
            try
            {
                string raw = (_txtDir.Text ?? "").Trim();
                if (!string.IsNullOrEmpty(raw))
                {
                    string root = System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(raw));
                    DriveInfo di = new DriveInfo(root);
                    if (di.IsReady)
                    {
                        double gb = di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                        _txtSpace.Text = Loc.IsEn
                            ? string.Format("Required: ~1 MB  ·  Free on {0} {1:N1} GB", root.TrimEnd('\\'), gb)
                            : string.Format("Требуется: ~1 МБ  ·  Свободно на {0} {1:N1} ГБ", root.TrimEnd('\\'), gb);
                        _txtSpace.Foreground = Brushes.White;
                        valid = true;
                    }
                }
            }
            catch { }

            if (!valid)
            {
                _txtSpace.Text = Loc.T("Проверь правильность пути установки", "Check the installation path");
                _txtSpace.Foreground = BrushRed;
                _btnAction.IsEnabled = false;
                return;
            }
            _btnAction.IsEnabled = true;
            ScheduleAudit();
        }

        static void ScheduleAudit()
        {
            string dir = (_txtDir.Text ?? "").Trim();
            if (string.IsNullOrEmpty(dir)) return;
            int seq = ++_auditSeq;
            AppManifest mf = _manifest;
            bool online = _manifestOnline;

            Task.Run(delegate
            {
                ScanReport rep = SmartUpdater.AnalyzeFolder(dir, mf, online);
                _win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (seq != _auditSeq || _step != 1) return;
                    _lastScan = rep;
                    RenderAuditPreview(rep);
                }));
            });
        }

        static void RenderAuditPreview(ScanReport rep)
        {
            string srcTag = rep.IsOnlineManifest ? Loc.T(" (онлайн-манифест)", " (online manifest)") : Loc.T(" (локальный пакет)", " (local bundle)");
            if (!rep.FolderExists)
            {
                _auditIcon.Text = "\uE896";
                _auditIcon.Foreground = BrushBlue;
                _auditTitle.Text = Loc.T("Чистая установка SliceIt v" + rep.TargetVersion + srcTag, "Clean install SliceIt v" + rep.TargetVersion + srcTag);
                _auditDetail.Text = Loc.IsEn
                    ? string.Format("Files to install: {0}. Every file is verified with SHA-256.", rep.NeedInstallCount)
                    : string.Format("Будет установлено файлов: {0}. Все файлы проверяются по SHA-256.", rep.NeedInstallCount);
                _btnAction.Content = Loc.T("Установить", "Install");
                return;
            }

            List<string> notes = new List<string>();
            if (rep.UpToDateCount > 0) notes.Add(Loc.T("актуально: ", "up to date: ") + rep.UpToDateCount);
            if (rep.NeedInstallCount > 0) notes.Add(Loc.T("обновить/скачать: ", "update/download: ") + rep.NeedInstallCount);
            if (rep.ObsoleteCount > 0) notes.Add(Loc.T("удалить старых файлов SliceIt: ", "clean old SliceIt files: ") + rep.ObsoleteCount);
            if (rep.ProtectedUserCount > 0 || rep.ProtectedSubfolders > 0)
            {
                notes.Add(Loc.T("защищено личных (видео/фото/папки): ", "protected user items (media/folders): ") + (rep.ProtectedUserCount + rep.ProtectedSubfolders));
            }

            if (rep.NeedInstallCount == 0 && rep.ObsoleteCount == 0)
            {
                _auditIcon.Text = "\uE73E";
                _auditIcon.Foreground = BrushGreen;
                _auditTitle.Text = Loc.T("Уже установлена актуальная v" + rep.TargetVersion + " (SHA-256 ✓)", "Already up to date: v" + rep.TargetVersion + " (SHA-256 ✓)");
                _auditDetail.Text = string.Join(" · ", notes.ToArray()) + Loc.T(". Лишнее скачивание не потребуется.", ". No redundant downloads needed.");
                _btnAction.Content = Loc.T("Проверить / восстановить", "Verify / Repair");
            }
            else if (rep.UpToDateCount > 0 || rep.Items.Any(x => x.Decision == FileDecision.UpdateChanged))
            {
                _auditIcon.Text = "\uE895";
                _auditIcon.Foreground = BrushAmber;
                _auditTitle.Text = Loc.T("Режим умного обновления до v" + rep.TargetVersion + srcTag, "Smart update mode to v" + rep.TargetVersion + srcTag);
                _auditDetail.Text = string.Join(" · ", notes.ToArray()) + Loc.T(". Личные медиафайлы не будут тронуты.", ". Personal media files are untouched.");
                _btnAction.Content = Loc.T("Обновить до " + rep.TargetVersion, "Update to " + rep.TargetVersion);
            }
            else
            {
                _auditIcon.Text = "\uE946";
                _auditIcon.Foreground = BrushBlue;
                _auditTitle.Text = Loc.T("Установка v" + rep.TargetVersion + " в существующую папку" + srcTag, "Install v" + rep.TargetVersion + " into existing folder" + srcTag);
                _auditDetail.Text = string.Join(" · ", notes.ToArray()) + Loc.T(". Личные видео и фото защищены.", ". Personal videos & photos are protected.");
                _btnAction.Content = Loc.T("Установить", "Install");
            }
        }

        static void SwitchPage(StackPanel hide, StackPanel show, int dir)
        {
            hide.BeginAnimation(UIElement.OpacityProperty, null);
            hide.Visibility = Visibility.Collapsed;
            show.BeginAnimation(UIElement.OpacityProperty, null);
            show.Opacity = 0;
            show.Visibility = Visibility.Visible;
            CubicEase ease = new CubicEase();
            ease.EasingMode = EasingMode.EaseOut;
            DoubleAnimation fa = new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(Dur(240))));
            fa.EasingFunction = ease;
            show.BeginAnimation(UIElement.OpacityProperty, fa);
            TranslateTransform tt = show.RenderTransform as TranslateTransform;
            if (tt != null)
            {
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                tt.BeginAnimation(TranslateTransform.YProperty, null);
                tt.Y = 0;
                double fromX = dir < 0 ? -24.0 : 24.0;
                DoubleAnimation sa = new DoubleAnimation(fromX, 0, new Duration(TimeSpan.FromMilliseconds(Dur(320))));
                sa.EasingFunction = ease;
                tt.BeginAnimation(TranslateTransform.XProperty, sa);
            }
        }

        static void SetProgress(double val, string msg)
        {
            _win.Dispatcher.BeginInvoke(new Action(delegate
            {
                CubicEase ease = new CubicEase();
                ease.EasingMode = EasingMode.EaseOut;
                DoubleAnimation a = new DoubleAnimation();
                a.To = val;
                a.Duration = new Duration(TimeSpan.FromMilliseconds(Dur(200)));
                a.EasingFunction = ease;
                _progBar.BeginAnimation(RangeBase.ValueProperty, a);
                _progPct.Text = string.Format("{0:N0}%", val);
                _progStatus.Text = msg;
            }));
        }

        static void AppendLog(string line)
        {
            _win.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!string.IsNullOrEmpty(_progLog.Text)) _progLog.Text += "\n";
                _progLog.Text += "• " + line;
                _logScroll.ScrollToEnd();
            }));
        }

        static void StartInstall()
        {
            string dir = (_txtDir.Text ?? "").Trim();
            if (string.IsNullOrEmpty(dir)) { ShakeElement(_txtDir); UpdateSpaceAndAudit(); return; }
            try { dir = System.IO.Path.GetFullPath(dir); }
            catch { ShakeElement(_txtDir); UpdateSpaceAndAudit(); return; }

            _installDir = dir;
            _installing = true;
            _step = 2;
            _progLog.Text = "";
            SwitchPage(_pageSetup, _pageProgress, 1);
            _dot1.Fill = DotDone;
            _dot2.Fill = DotActive;
            _btnBack.Visibility = Visibility.Collapsed;
            _btnCancel.IsEnabled = false;
            _btnAction.IsEnabled = false;
            _btnClose.IsEnabled = false;

            bool wantDownloadFf = (_chkInstallFf.Visibility == Visibility.Visible && _chkInstallFf.IsChecked == true);
            string setupExe = Assembly.GetExecutingAssembly().Location;
            string srcBase = AppDomain.CurrentDomain.BaseDirectory;
            AppManifest mf = _manifest;
            bool isOnline = _manifestOnline;
            string chosenLang = Loc.Code;

            Task.Run(delegate
            {
                string err = null;
                int skipped = 0, updated = 0, removedOld = 0, protectedCnt = 0, protectedDirs = 0;
                string stagingDir = null;
                try
                {
                    string valErr;
                    if (!SmartUpdater.ValidateManifest(mf, _argTargetVer, isOnline, out valErr))
                        throw new InvalidOperationException(valErr);

                    SetProgress(6, Loc.T("Жду завершения старого процесса SliceIt…", "Waiting for previous SliceIt process to exit…"));
                    if (_waitPid > 0) UpdateConfig.WaitForProcessExit(_waitPid, 15000);
                    KillRunningSliceIt();

                    SetProgress(12, Loc.T("Проверяю папку, версию и свободное место…", "Checking folder, version & free disk space…"));
                    Directory.CreateDirectory(dir);

                    // Detect existing installed version (for downgrade guard, rollback tag, and --updated-from)
                    string targetExePath = System.IO.Path.Combine(dir, "SliceIt.exe");
                    string existingVer = null;
                    if (File.Exists(targetExePath))
                    {
                        try
                        {
                            FileVersionInfo efvi = FileVersionInfo.GetVersionInfo(targetExePath);
                            existingVer = efvi.FileBuildPart > 0
                                ? string.Format("{0}.{1}.{2}", efvi.FileMajorPart, efvi.FileMinorPart, efvi.FileBuildPart)
                                : string.Format("{0}.{1}", efvi.FileMajorPart, efvi.FileMinorPart);
                        }
                        catch { }
                    }
                    _updatedFromVer = existingVer;

                    if (_updateMode && !string.IsNullOrEmpty(existingVer) && UpdateConfig.CompareVersions(mf.version, existingVer) < 0)
                    {
                        throw new InvalidOperationException(
                            Loc.T("Откат версии запрещён: установлена v" + existingVer + ", пакет v" + mf.version,
                                  "Downgrade blocked: installed v" + existingVer + ", package v" + mf.version));
                    }

                    long totalFilesBytes = 0;
                    for (int i = 0; i < mf.files.Count; i++) totalFilesBytes += Math.Max(0, mf.files[i].size);
                    long needBytes = Math.Max(5L * 1024 * 1024, (long)Math.Ceiling(2.5 * (totalFilesBytes + Math.Max(0, mf.installerSize))));
                    long availBytes;
                    if (!UpdateConfig.HasEnoughFreeSpace(dir, needBytes, out availBytes))
                    {
                        throw new IOException(Loc.T("Недостаточно свободного места на диске для безопасной установки.",
                                                    "Not enough free disk space for a safe installation."));
                    }

                    SetProgress(16, Loc.T("Проверяю SHA-256 существующих файлов…", "Checking SHA-256 of existing files…"));
                    ScanReport rep = SmartUpdater.AnalyzeFolder(dir, mf, isOnline);
                    protectedCnt = rep.ProtectedUserCount;
                    protectedDirs = rep.ProtectedSubfolders;

                    AppendLog(string.Format(Loc.T("Манифест v{0} ({1}) · Язык: {2}", "Manifest v{0} ({1}) · Language: {2}"),
                        rep.TargetVersion, isOnline ? Loc.T("онлайн", "online") : Loc.T("локальный пакет", "local bundle"), chosenLang.ToUpperInvariant()));
                    if (protectedCnt > 0 || protectedDirs > 0)
                        AppendLog(string.Format(Loc.T("Обнаружены личные файлы/папки ({0}) — защищены, не трогаем.", "Found personal files/folders ({0}) — protected, untouched."), protectedCnt + protectedDirs));

                    // Phase 1: Prepare ALL changed/new files strictly inside isolated .staging-v<ver> (NEVER touch live folder yet!)
                    stagingDir = System.IO.Path.Combine(dir, ".staging-v" + mf.version + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
                    List<string> stagedNames = new List<string>();
                    List<AuditedFile> managed = rep.Items.Where(x => x.ManifestEntry != null).ToList();
                    bool needStageDir = managed.Any(x => x.Decision != FileDecision.UpToDate);
                    if (needStageDir) Directory.CreateDirectory(stagingDir);

                    for (int i = 0; i < managed.Count; i++)
                    {
                        AuditedFile af = managed[i];
                        ManifestFile entry = af.ManifestEntry;
                        double basePct = 20.0 + (34.0 * i / Math.Max(1, managed.Count));
                        if (af.Decision == FileDecision.UpToDate)
                        {
                            skipped++;
                            SetProgress(basePct + 12, af.Name + Loc.T(" актуален — пропускаю скачивание", " is up to date — skipping download"));
                            AppendLog(af.Name + Loc.T(" — SHA-256 совпал, скачивание не требуется ✓", " — SHA-256 matched, skipped ✓"));
                            continue;
                        }

                        string stagedPath = System.IO.Path.Combine(stagingDir, af.Name);
                        bool gotOnline = false;
                        if (isOnline && !string.IsNullOrEmpty(entry.url))
                        {
                            SetProgress(basePct, Loc.T("Скачиваю в staging: ", "Staging download: ") + af.Name + "…");
                            AppendLog(Loc.T("Загрузка в .staging: ", "Downloading to .staging: ") + af.Name + "…");
                            gotOnline = SmartUpdater.DownloadAndVerify(entry.url, stagedPath, entry.sha256, delegate(double frac)
                            {
                                SetProgress(basePct + frac * (30.0 / Math.Max(1, managed.Count)),
                                    string.Format(Loc.T("Скачиваю {0} ({1:N0}%)…", "Downloading {0} ({1:N0}%)…"), af.Name, frac * 100.0));
                            });
                            if (gotOnline)
                            {
                                AppendLog(af.Name + Loc.T(" скачан в staging и прошёл SHA-256 ✓", " staged & SHA-256 verified ✓"));
                            }
                            else
                            {
                                AppendLog(Loc.T("Не удалось скачать ", "Failed to download ") + af.Name + Loc.T(" онлайн — проверяю встроенный пакет…", " online — checking bundled package…"));
                            }
                        }

                        if (!gotOnline)
                        {
                            // Only fall back to bundled resource if its version & SHA-256 match 100% (NEVER mix versions!)
                            if (UpdateConfig.CompareVersions(UpdateConfig.CurrentVersion, mf.version) != 0)
                                throw new InvalidOperationException(
                                    Loc.T("Не удалось скачать " + af.Name + " для v" + mf.version + " (смешивание со встроенной v" + UpdateConfig.CurrentVersion + " запрещено)",
                                          "Failed to download " + af.Name + " for v" + mf.version + " (mixing with bundled v" + UpdateConfig.CurrentVersion + " is blocked)"));

                            SetProgress(basePct + 10, Loc.T("Подготавливаю ", "Staging ") + af.Name + "…");
                            ExtractResource(af.Name, stagedPath);
                            string extSha = SmartUpdater.ComputeSha256(stagedPath);
                            if (!string.IsNullOrEmpty(entry.sha256) && !string.Equals(extSha, entry.sha256, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException(Loc.T("Не совпал SHA-256 встроенного файла " + af.Name, "Bundled SHA-256 mismatch for " + af.Name));
                            AppendLog(af.Name + Loc.T(" подготовлен из встроенного пакета (SHA-256 ✓)", " staged from bundled package (SHA-256 ✓)"));
                        }

                        stagedNames.Add(af.Name);
                        updated++;
                    }

                    // Phase 2: Atomic swap from .staging into live folder with full automatic .rollback on any error
                    if (stagedNames.Count > 0)
                    {
                        SetProgress(58, Loc.T("Атомарно применяю обновление (с автооткатом)…", "Applying atomic swap (with rollback guard)…"));
                        UpdateConfig.SwapWithRollback(dir, stagingDir, stagedNames.ToArray(), existingVer ?? "prev");
                        AppendLog(Loc.T("Файлы v" + mf.version + " атомарно установлены ✓", "v" + mf.version + " files atomically swapped ✓"));
                    }

                    // Phase 3: Post-swap SHA-256 & FileVersion verification on final SliceIt.exe
                    ManifestFile appEntry = mf.files.FirstOrDefault(x => string.Equals(x.name, "SliceIt.exe", StringComparison.OrdinalIgnoreCase));
                    if (appEntry != null)
                    {
                        string finalSha = SmartUpdater.ComputeSha256(targetExePath);
                        if (!string.Equals(finalSha, appEntry.sha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException(Loc.T("Итоговый SHA-256 SliceIt.exe не совпал после установки", "Final SliceIt.exe SHA-256 verification failed"));
                        if (!UpdateConfig.ExeMatchesVersion(targetExePath, mf.version))
                            throw new InvalidDataException(Loc.T("Версия итогового SliceIt.exe не совпала с v" + mf.version, "Final SliceIt.exe version mismatch for v" + mf.version));
                    }

                    if (rep.ObsoleteCount > 0)
                    {
                        SetProgress(62, Loc.T("Очищаю старые файлы прошлых версий SliceIt…", "Cleaning old SliceIt files…"));
                        removedOld = SmartUpdater.ApplyObsoleteCleanup(rep, AppendLog);
                    }

                    if (_hasLocalFfmpeg)
                    {
                        SetProgress(68, Loc.T("Проверяю локальный FFmpeg…", "Checking local FFmpeg…"));
                        CopyIfNeeded(System.IO.Path.Combine(srcBase, "ffmpeg.exe"), System.IO.Path.Combine(dir, "ffmpeg.exe"), "ffmpeg.exe");
                        CopyIfNeeded(System.IO.Path.Combine(srcBase, "ffprobe.exe"), System.IO.Path.Combine(dir, "ffprobe.exe"), "ffprobe.exe");
                    }
                    else if (wantDownloadFf)
                    {
                        SetProgress(66, Loc.T("Скачиваю FFmpeg напрямую…", "Downloading FFmpeg directly…"));
                        AppendLog(Loc.T("Загрузка FFmpeg (ffmpeg.exe + ffprobe.exe) в папку установки…", "Downloading FFmpeg (ffmpeg.exe + ffprobe.exe) into install folder…"));
                        string ffErr = FfmpegHelper.DownloadAndInstall(dir, delegate(double frac, string msg)
                        {
                            SetProgress(66.0 + frac * 14.0, msg);
                        }, null);
                        if (ffErr != null)
                        {
                            AppendLog(Loc.T("Предупреждение FFmpeg: ", "FFmpeg warning: ") + ffErr + Loc.T(" (можно докачать позже внутри SliceIt)", " (can retry inside SliceIt)"));
                        }
                        else
                        {
                            AppendLog(Loc.T("ffmpeg.exe и ffprobe.exe установлены ✓", "ffmpeg.exe & ffprobe.exe installed ✓"));
                        }
                    }

                    SetProgress(80, Loc.T("Сохраняю выбранный язык…", "Saving language preference…"));
                    Loc.SaveLanguagePreference(chosenLang);

                    SetProgress(85, Loc.T("Обновляю программу удаления/обновления…", "Updating uninstaller/updater…"));
                    string uninstExe = System.IO.Path.Combine(dir, "Uninstall.exe");
                    if (!string.Equals(System.IO.Path.GetFullPath(setupExe), System.IO.Path.GetFullPath(uninstExe), StringComparison.OrdinalIgnoreCase))
                    {
                        string uninstPart = uninstExe + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".sliceit.part";
                        try
                        {
                            File.Copy(setupExe, uninstPart, true);
                            UpdateConfig.MoveWithRetry(uninstPart, uninstExe, 8, 200);
                        }
                        finally { try { if (File.Exists(uninstPart)) File.Delete(uninstPart); } catch { } }
                    }

                    SetProgress(91, Loc.T("Создаю ярлык в меню «Пуск»…", "Creating Start Menu shortcut…"));
                    string targetExe = targetExePath;
                    string startMenu = System.IO.Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");
                    CreateShortcut(startMenu, targetExe, dir, Loc.T("SliceIt — нарезка и сортировка видео", "SliceIt — fast video splitter & organizer"));

                    SetProgress(96, Loc.T("Регистрирую версию " + mf.version + " в Windows…", "Registering v" + mf.version + " in Windows…"));
                    RegisterUninstall(dir, targetExe, uninstExe, mf.version);

                    SetProgress(100, Loc.T("Готово!", "Done!"));
                    AppendLog(Loc.T("Установка/обновление успешно завершено.", "Installation/update completed successfully."));
                    Thread.Sleep(250);
                }
                catch (UnauthorizedAccessException)
                {
                    err = Loc.T(
                        "Нет прав на запись в выбранную папку. Выбери папку пользователя (например, " +
                        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName) + ").",
                        "No write permission for the selected folder. Choose a user folder (e.g. " +
                        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName) + ").");
                }
                catch (Exception ex)
                {
                    err = ex.Message;
                }
                finally
                {
                    if (!string.IsNullOrEmpty(stagingDir))
                    {
                        try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true); } catch { }
                    }
                }

                _win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    _installing = false;
                    _btnClose.IsEnabled = true;
                    if (err != null)
                    {
                        _step = 1;
                        SwitchPage(_pageProgress, _pageSetup, -1);
                        _dot1.Fill = DotActive;
                        _dot2.Fill = DotIdle;
                        _btnBack.Visibility = Visibility.Visible;
                        _btnCancel.IsEnabled = true;
                        _btnAction.IsEnabled = true;
                        MessageBox.Show(Loc.T("Не удалось установить SliceIt:\n", "Failed to install SliceIt:\n") + err, "SliceIt Setup", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                    _step = 3;
                    SwitchPage(_pageProgress, _pageDone, 1);
                    _dot2.Fill = DotDone;
                    _dot3.Fill = DotActive;
                    _doneTitle.Text = Loc.T("SliceIt " + mf.version + " готов к работе!", "SliceIt " + mf.version + " is ready!");
                    _donePath.Text = dir;

                    List<string> sum = new List<string>();
                    if (updated > 0) sum.Add(Loc.T("Обновлено/установлено файлов: ", "Installed/updated files: ") + updated);
                    if (skipped > 0) sum.Add(Loc.T("Пропущено (уже актуальны по SHA-256): ", "Skipped (already up to date by SHA-256): ") + skipped);
                    if (removedOld > 0) sum.Add(Loc.T("Очищено старых файлов SliceIt: ", "Removed old SliceIt files: ") + removedOld);
                    if (protectedCnt > 0 || protectedDirs > 0)
                        sum.Add(Loc.T("Сохранено личных файлов/папок (видео, фото, документы): ", "Preserved personal files/folders (videos, photos, docs): ") + (protectedCnt + protectedDirs));
                    if (sum.Count == 0) sum.Add(Loc.T("Все компоненты актуальны.", "All components are up to date."));
                    _doneSummary.Text = string.Join("\n", sum.ToArray());

                    string site = !string.IsNullOrEmpty(mf.siteUrl) ? mf.siteUrl : UpdateConfig.SiteUrl;
                    if (!string.IsNullOrEmpty(site) && site.IndexOf("YOUR_GITHUB_USERNAME", StringComparison.OrdinalIgnoreCase) < 0)
                        _btnOpenSite.Visibility = Visibility.Visible;

                    _btnCancel.Visibility = Visibility.Collapsed;
                    _btnAction.Content = Loc.T("Готово", "Finish");
                    _btnAction.IsEnabled = true;
                }));
            });
        }

        static void CopyIfNeeded(string src, string dst, string label)
        {
            if (!File.Exists(src)) return;
            if (File.Exists(dst))
            {
                try
                {
                    if (new FileInfo(src).Length == new FileInfo(dst).Length &&
                        string.Equals(SmartUpdater.ComputeSha256(src), SmartUpdater.ComputeSha256(dst), StringComparison.OrdinalIgnoreCase))
                    {
                        AppendLog(label + Loc.T(" уже актуален — пропущен ✓", " is up to date — skipped ✓"));
                        return;
                    }
                }
                catch { }
            }
            File.Copy(src, dst, true);
            AppendLog(label + Loc.T(" скопирован ✓", " copied ✓"));
        }

        static void FinishInstall()
        {
            Loc.SaveLanguagePreference(Loc.Code);
            string targetExe = System.IO.Path.Combine(_installDir, "SliceIt.exe");
            if (_chkDesktop.IsChecked == true)
            {
                string desc = Loc.T("SliceIt — нарезка и сортировка видео", "SliceIt — fast video splitter & organizer");
                try
                {
                    string userDesk = System.IO.Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");
                    CreateShortcut(userDesk, targetExe, _installDir, desc);
                }
                catch { }
            }
            if (_chkLaunch.IsChecked == true && File.Exists(targetExe))
            {
                try
                {
                    string launchArgs = "--lang " + Loc.Code;
                    if (!string.IsNullOrEmpty(_updatedFromVer))
                        launchArgs += " --updated-from " + _updatedFromVer;
                    ProcessStartInfo psi = new ProcessStartInfo(targetExe, launchArgs);
                    psi.WorkingDirectory = _installDir;
                    Process.Start(psi);
                }
                catch { }
            }
            _win.Close();
        }

        static void RunUninstall()
        {
            _installing = true;
            _btnUninst.IsEnabled = false;
            _btnCancel.IsEnabled = false;
            _btnClose.IsEnabled = false;

            try
            {
                KillRunningSliceIt();

                string[] links = new string[]
                {
                    System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName + ".lnk"),
                    System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"),
                    System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), AppName + ".lnk"),
                    System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk")
                };
                for (int i = 0; i < links.Length; i++)
                {
                    try { if (File.Exists(links[i])) File.Delete(links[i]); } catch { }
                }

                try { Registry.CurrentUser.DeleteSubKeyTree(RegKeyPath, false); } catch { }
                try { Registry.LocalMachine.DeleteSubKeyTree(RegKeyPath, false); } catch { }

                string[] files = new string[] { "SliceIt.exe", "ffmpeg.exe", "ffprobe.exe" };
                for (int i = 0; i < files.Length; i++)
                {
                    string f = System.IO.Path.Combine(_installDir, files[i]);
                    try { if (File.Exists(f)) File.Delete(f); } catch { }
                }

                string cmd = string.Format("/C ping 127.0.0.1 -n 3 > nul & del /f /q \"{0}\" & rmdir \"{1}\"",
                    System.IO.Path.Combine(_installDir, "Uninstall.exe"), _installDir);
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmd);
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("Ошибка при удалении:\n", "Uninstall error:\n") + ex.Message, "SliceIt", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            _installing = false;
            _win.Close();
        }

        static void KillRunningSliceIt()
        {
            Process[] procs = Process.GetProcessesByName("SliceIt");
            for (int i = 0; i < procs.Length; i++)
            {
                try { procs[i].Kill(); procs[i].WaitForExit(3000); } catch { }
                try { procs[i].Dispose(); } catch { }
            }
        }

        static void ExtractResource(string resName, string destPath)
        {
            string partPath = destPath + ".sliceit.part";
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
                {
                    if (s == null) throw new InvalidOperationException(Loc.T("Встроенный ресурс не найден: ", "Embedded resource not found: ") + resName);
                    using (FileStream fs = File.Create(partPath)) { s.CopyTo(fs); }
                }
                if (File.Exists(destPath)) File.Delete(destPath);
                File.Move(partPath, destPath);
            }
            catch
            {
                try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
                throw;
            }
        }

        static void CreateShortcut(string lnkPath, string targetExe, string workDir, string desc)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            Type scType = shortcut.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetExe });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workDir });
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetExe + ",0" });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { desc });
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }

        static void RegisterUninstall(string dir, string targetExe, string uninstExe, string version)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegKeyPath))
            {
                if (k == null) return;
                k.SetValue("DisplayName", AppName);
                k.SetValue("DisplayVersion", version);
                k.SetValue("Publisher", "Master202p");
                k.SetValue("DisplayIcon", targetExe);
                k.SetValue("InstallLocation", dir);
                k.SetValue("UninstallString", "\"" + uninstExe + "\" --uninstall");
                k.SetValue("QuietUninstallString", "\"" + uninstExe + "\" --uninstall");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                try { k.SetValue("EstimatedSize", (int)(new FileInfo(targetExe).Length / 1024), RegistryValueKind.DWord); } catch { }
            }
        }
    }
}
