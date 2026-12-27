using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using Microsoft.Win32;

namespace SliceItShared
{
    /// <summary>
    /// Locates ffmpeg.exe / ffprobe.exe across local folder, %APPDATA%\SliceIt\bin,
    /// fresh Windows Registry PATH, WinGet Links/Packages, Scoop, Chocolatey, and common paths.
    /// Also provides a self-contained HTTPS zip downloader + extractor (zero winget dependency).
    /// </summary>
    public static class FfmpegHelper
    {
        private static readonly string[] DownloadUrls = new string[]
        {
            "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip",
            "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip"
        };

        public static string AppBinDir
        {
            get { return Path.Combine(Loc.SettingsDir, "bin"); }
        }

        public static string FindTool(string toolName)
        {
            string exe = toolName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? toolName : (toolName + ".exe");

            // 1. Next to current executable
            string local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, exe);
            if (File.Exists(local)) return local;

            // 2. User AppData\SliceIt\bin (writable without UAC/Admin)
            try
            {
                string appBin = Path.Combine(AppBinDir, exe);
                if (File.Exists(appBin)) return appBin;
            }
            catch { }

            // 3. Process PATH + fresh Registry User/Machine PATH (fixes stale PATH after winget/install!)
            HashSet<string> dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddPathEnv(dirs, Environment.GetEnvironmentVariable("PATH"));
            AddPathEnv(dirs, ReadRegPath(Registry.CurrentUser, @"Environment"));
            AddPathEnv(dirs, ReadRegPath(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment"));

            // 4. Common Windows locations & package manager shims
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string userProf = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

            AddDir(dirs, Path.Combine(localApp, @"Microsoft\WinGet\Links"));
            AddDir(dirs, Path.Combine(userProf, @"scoop\shims"));
            AddDir(dirs, Path.Combine(progData, @"chocolatey\bin"));
            AddDir(dirs, @"C:\ffmpeg\bin");
            AddDir(dirs, Path.Combine(progFiles, @"ffmpeg\bin"));
            AddDir(dirs, Path.Combine(progFiles, @"SliceIt"));

            foreach (string d in dirs)
            {
                try
                {
                    string cand = Path.Combine(d, exe);
                    if (File.Exists(cand)) return cand;
                }
                catch { }
            }

            // 5. WinGet packages directory (in case WinGet Links shim was not created or skipped under UAC)
            try
            {
                string wgPkgs = Path.Combine(localApp, @"Microsoft\WinGet\Packages");
                if (Directory.Exists(wgPkgs))
                {
                    string[] pkgDirs = Directory.GetDirectories(wgPkgs, "*FFmpeg*");
                    for (int i = 0; i < pkgDirs.Length; i++)
                    {
                        string found = FindExeShallow(pkgDirs[i], exe, 3);
                        if (!string.IsNullOrEmpty(found)) return found;
                    }
                }
            }
            catch { }

            return null;
        }

        private static string FindExeShallow(string dir, string exeName, int depth)
        {
            if (depth < 0) return null;
            try
            {
                string direct = Path.Combine(dir, exeName);
                if (File.Exists(direct)) return direct;
                if (depth == 0) return null;
                string[] subs = Directory.GetDirectories(dir);
                for (int i = 0; i < subs.Length; i++)
                {
                    string r = FindExeShallow(subs[i], exeName, depth - 1);
                    if (!string.IsNullOrEmpty(r)) return r;
                }
            }
            catch { }
            return null;
        }

        private static string ReadRegPath(RegistryKey root, string subKey)
        {
            try
            {
                using (RegistryKey k = root.OpenSubKey(subKey))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames);
                        if (v != null) return Environment.ExpandEnvironmentVariables(Convert.ToString(v));
                    }
                }
            }
            catch { }
            return null;
        }

        private static void AddPathEnv(HashSet<string> dirs, string pathVal)
        {
            if (string.IsNullOrEmpty(pathVal)) return;
            string[] parts = pathVal.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++) AddDir(dirs, parts[i]);
        }

        private static void AddDir(HashSet<string> dirs, string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            string clean = dir.Trim().Trim('"');
            if (clean.Length > 0) dirs.Add(clean);
        }

        public static bool IsDirWritable(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".sliceit_write_" + Guid.NewGuid().ToString("N").Substring(0, 6));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        public static string ChooseInstallBinDir()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            if (IsDirWritable(baseDir)) return baseDir;
            Directory.CreateDirectory(AppBinDir);
            return AppBinDir;
        }

        /// <summary>
        /// Downloads the official Windows static FFmpeg archive over HTTPS and extracts ffmpeg.exe + ffprobe.exe.
        /// Works on any Windows 10/11 PC without winget or external tools.
        /// </summary>
        public static string DownloadAndInstall(string destDir, Action<double, string> onProgress, Func<bool> isCancelled)
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls; } catch { }
            Directory.CreateDirectory(destDir);
            string tmpZip = Path.Combine(Path.GetTempPath(), "sliceit_ffmpeg_" + System.Diagnostics.Process.GetCurrentProcess().Id + ".zip");
            string lastErr = null;

            try
            {
                bool downloaded = false;
                for (int u = 0; u < DownloadUrls.Length; u++)
                {
                    if (isCancelled != null && isCancelled()) return "CANCEL";
                    string url = DownloadUrls[u];
                    try
                    {
                        if (File.Exists(tmpZip)) File.Delete(tmpZip);
                        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                        req.Timeout = 20000;
                        req.ReadWriteTimeout = 45000;
                        req.AllowAutoRedirect = true;
                        req.UserAgent = "SliceIt/" + UpdateConfig.CurrentVersion;

                        // Instant cancel watcher: aborts blocked HTTP connect/read immediately when cancelled
                        System.Threading.Timer cancelWatch = null;
                        if (isCancelled != null)
                        {
                            cancelWatch = new System.Threading.Timer(delegate
                            {
                                try { if (isCancelled()) req.Abort(); } catch { }
                            }, null, 200, 200);
                        }

                        try
                        {
                            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                            using (Stream rs = resp.GetResponseStream())
                            using (FileStream fs = new FileStream(tmpZip, FileMode.Create, FileAccess.Write, FileShare.None, 256 * 1024))
                            {
                                long total = resp.ContentLength;
                                byte[] buf = new byte[128 * 1024];
                                long got = 0;
                                DateTime lastUi = DateTime.MinValue;
                                int n;
                                while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                                {
                                    if (isCancelled != null && isCancelled()) return "CANCEL";
                                    fs.Write(buf, 0, n);
                                    got += n;
                                    if (onProgress != null && (DateTime.Now - lastUi).TotalMilliseconds >= 140)
                                    {
                                        lastUi = DateTime.Now;
                                        double mbGot = got / (1024.0 * 1024.0);
                                        if (total > 0)
                                        {
                                            double mbTot = total / (1024.0 * 1024.0);
                                            double frac = Math.Min(0.88, (double)got / total * 0.88);
                                            onProgress(frac, string.Format(
                                                Loc.T("Скачиваю FFmpeg: {0:N0}% ({1:N1} / {2:N0} МБ)…", "Downloading FFmpeg: {0:N0}% ({1:N1} / {2:N0} MB)…"),
                                                (double)got / total * 100.0, mbGot, mbTot));
                                        }
                                        else
                                        {
                                            onProgress(0.4, string.Format(
                                                Loc.T("Скачиваю FFmpeg: {0:N1} МБ…", "Downloading FFmpeg: {0:N1} MB…"), mbGot));
                                        }
                                    }
                                }
                            }
                        }
                        finally
                        {
                            if (cancelWatch != null) cancelWatch.Dispose();
                        }
                        if (isCancelled != null && isCancelled()) return "CANCEL";
                        downloaded = true;
                        break;
                    }
                    catch (Exception ex)
                    {
                        if (isCancelled != null && isCancelled()) return "CANCEL";
                        lastErr = ex.Message;
                    }
                }

                if (!downloaded)
                    return string.IsNullOrEmpty(lastErr)
                        ? Loc.T("Не удалось скачать FFmpeg (проверь интернет)", "Failed to download FFmpeg (check internet)")
                        : lastErr;

                if (isCancelled != null && isCancelled()) return "CANCEL";
                if (onProgress != null) onProgress(0.90, Loc.T("Распаковываю ffmpeg.exe и ffprobe.exe…", "Extracting ffmpeg.exe and ffprobe.exe…"));

                bool gotFfmpeg = false, gotFfprobe = false;
                using (ZipArchive zip = ZipFile.OpenRead(tmpZip))
                {
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        if (isCancelled != null && isCancelled()) return "CANCEL";
                        string name = entry.Name;
                        if (string.Equals(name, "ffmpeg.exe", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(name, "ffprobe.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            string target = Path.Combine(destDir, name.ToLowerInvariant());
                            string part = target + ".sliceit.part";
                            entry.ExtractToFile(part, true);
                            if (File.Exists(target)) File.Delete(target);
                            File.Move(part, target);
                            if (string.Equals(name, "ffmpeg.exe", StringComparison.OrdinalIgnoreCase)) gotFfmpeg = true;
                            if (string.Equals(name, "ffprobe.exe", StringComparison.OrdinalIgnoreCase)) gotFfprobe = true;
                            if (onProgress != null) onProgress(0.96, Loc.T("Извлечён ", "Extracted ") + name + " ✓");
                        }
                        if (gotFfmpeg && gotFfprobe) break;
                    }
                }

                if (!gotFfmpeg || !gotFfprobe)
                    return Loc.T("В архиве не найдены ffmpeg.exe / ffprobe.exe", "ffmpeg.exe / ffprobe.exe not found in archive");

                if (onProgress != null) onProgress(1.0, Loc.T("FFmpeg установлен и готов к работе ✓", "FFmpeg installed and ready ✓"));
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
            finally
            {
                try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
            }
        }
    }
}
