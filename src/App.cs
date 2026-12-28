using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using SliceItShared;

[assembly: AssemblyTitle("SliceIt")]
[assembly: AssemblyDescription("SliceIt — нарезка видео / fast video splitter")]
[assembly: AssemblyCompany("Master202p")]
[assembly: AssemblyProduct("SliceIt")]
[assembly: AssemblyCopyright("Copyright © 2026 Master202p")]

namespace SliceIt
{
    static class Dwm
    {
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);

        [StructLayout(LayoutKind.Sequential)]
        public struct ACCENT { public int State; public int Flags; public int Color; public int Anim; }

        [StructLayout(LayoutKind.Sequential)]
        public struct WCAD { public int Attr; public IntPtr Data; public int Size; }

        [StructLayout(LayoutKind.Sequential)]
        public struct FLASHWINFO
        {
            public uint cbSize;
            public IntPtr hwnd;
            public uint dwFlags;
            public uint uCount;
            public uint dwTimeout;
        }

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr h, ref WCAD d);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

        public static void Set(IntPtr h, int attr, int val)
        {
            DwmSetWindowAttribute(h, attr, ref val, 4);
        }

        public static void Acrylic(IntPtr h, int color)
        {
            ACCENT a = new ACCENT();
            a.State = 4;
            a.Flags = 2;
            a.Color = color;
            int sz = Marshal.SizeOf(a);
            IntPtr p = Marshal.AllocHGlobal(sz);
            try
            {
                Marshal.StructureToPtr(a, p, false);
                WCAD d = new WCAD();
                d.Attr = 19;
                d.Data = p;
                d.Size = sz;
                SetWindowCompositionAttribute(h, ref d);
            }
            finally
            {
                Marshal.FreeHGlobal(p);
            }
        }

        public static void FlashTaskbar(IntPtr h)
        {
            try
            {
                FLASHWINFO fi = new FLASHWINFO();
                fi.cbSize = (uint)Marshal.SizeOf(fi);
                fi.hwnd = h;
                fi.dwFlags = 2u | 12u;
                fi.uCount = 4;
                fi.dwTimeout = 0;
                FlashWindowEx(ref fi);
            }
            catch { }
        }
    }

    static class FolderPick
    {
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        class FOD { }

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

    public class Settings
    {
        public double maxGB { get; set; }
        public int parts { get; set; }
        public bool gpu { get; set; }
        public bool date { get; set; }
        public bool topmost { get; set; }
        public string @out { get; set; }
        public string lang { get; set; }

        public Settings()
        {
            maxGB = 3.5;
            parts = 0;
            gpu = false;
            date = true;
            topmost = false;
            @out = "";
            lang = "ru";
        }
    }

    public class VideoItem : INotifyPropertyChanged
    {
        private string _status;
        private string _kind;
        private string _info;
        private string _statusTip;
        private double _progress;

        public string Path { get; set; }
        public string Name { get; set; }
        public long Size { get; set; }
        public string SizeText { get; set; }
        public DateTime DateObj { get; set; }
        public string Date { get; set; }
        public double Dur { get; set; }
        public string DurText { get; set; }
        public int Parts { get; set; }
        public string OutputDir { get; set; }
        public string OutputFirstFile { get; set; }
        public int DoneCount { get; set; }
        public bool WasCopied { get; set; }

        public VideoItem()
        {
            _status = Loc.T("В очереди", "Queued");
            _kind = "";
            _info = "";
            _statusTip = null;
            _progress = 0;
        }

        public string Status
        {
            get { return _status; }
            set { if (_status != value) { _status = value; Notify("Status"); } }
        }

        public string Kind
        {
            get { return _kind; }
            set { if (_kind != value) { _kind = value; Notify("Kind"); } }
        }

        public string Info
        {
            get { return _info; }
            set { if (_info != value) { _info = value; Notify("Info"); } }
        }

        public string StatusTip
        {
            get { return _statusTip; }
            set { if (_statusTip != value) { _statusTip = value; Notify("StatusTip"); } }
        }

        public double Progress
        {
            get { return _progress; }
            set { if (Math.Abs(_progress - value) > 0.05) { _progress = value; Notify("Progress"); } }
        }

        public void SetState(string status, string kind, string tip)
        {
            Status = status;
            Kind = kind;
            StatusTip = string.IsNullOrEmpty(tip) ? null : tip;
        }

        private void Notify(string name)
        {
            PropertyChangedEventHandler h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(name));
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    public class PlaceItem
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public string Icon { get; set; }
        public string Sub { get; set; }
    }

    public class FolderItem
    {
        public string Name { get; set; }
        public string Path { get; set; }
    }

    class SplitState
    {
        public int RunId;
        public bool Greedy;
        public int Parts;
        public int Try;
        public long Limit;
        public bool Gpu;
        public bool UseHwAccel;
        public string Base;
        public string Ext;
        public string ProgressFile;
        public DateTime StartedAt;
        public int PartIndex;
        public int NextFileNum;
        public double Offset;
        public double ActualStart;
        public long SafeBytes;
        public int PartTry;
        public string CurrentPartPath;
        public int CreatedCount;
        public string FirstCreatedFile;
    }

    static class Program
    {
        private const int MaxFiles = 50;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly double[] Presets = new double[] { 0.5, 1, 2, 3.5, 4 };
        private static readonly HashSet<string> VideoExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".mkv", ".mov", ".avi", ".ts", ".m2ts", ".mts",
            ".webm", ".flv", ".wmv", ".m4v", ".mpg", ".mpeg", ".3gp"
        };

        private static readonly SolidColorBrush BrushBlue = Freeze(new SolidColorBrush(Color.FromRgb(0x4D, 0xA3, 0xFF)));
        private static readonly SolidColorBrush BrushRed = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x69, 0x61)));
        private static readonly SolidColorBrush BrushGreen = Freeze(new SolidColorBrush(Color.FromRgb(0x7E, 0xE2, 0x9A)));
        private static readonly SolidColorBrush BrushAmber = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x0A)));
        private static readonly SolidColorBrush BgGreen = Freeze(new SolidColorBrush(Color.FromArgb(0x18, 0x34, 0xC7, 0x59)));
        private static readonly SolidColorBrush BgAmber = Freeze(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xD6, 0x0A)));
        private static readonly SolidColorBrush BgRed = Freeze(new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0x45, 0x3A)));
        private static readonly SolidColorBrush DropBgIdle = Freeze(new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)));
        private static readonly SolidColorBrush DropBgHover = Freeze(new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)));
        private static readonly SolidColorBrush DropBgDrag = Freeze(new SolidColorBrush(Color.FromArgb(0x2E, 0x0A, 0x84, 0xFF)));
        private static readonly SolidColorBrush DropStrokeIdle = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)));
        private static readonly SolidColorBrush DropStrokeHover = Freeze(new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)));
        private static readonly SolidColorBrush DropStrokeDrag = Freeze(new SolidColorBrush(Color.FromRgb(0x4D, 0xA3, 0xFF)));
        private static readonly SolidColorBrush SegActiveBg = Freeze(new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF)));
        private static readonly SolidColorBrush SegIdleFg = Freeze(new SolidColorBrush(Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF)));

        private static string _cfgDir;
        private static string _cfgFile;
        private static Settings _cfg;
        private static string _ffmpeg;
        private static string _ffprobe;
        private static bool? _hasNvenc;
        private static List<string> _startupPaths = new List<string>();

        // Main window controls
        private static Window _win;
        private static FunnelWindowAnimator _funnel;
        private static Grid _root, _titleBar;
        private static Image _logo;
        private static StackPanel _content, _emptyHint, _diskRow;
        private static Button _btnMin, _btnClose, _btnZoom, _btnLangRu, _btnLangEn, _btnClear, _btnOut, _btnOutReset, _btnGo, _btnOpenOut, _btnCancel;
        private static Border _drop, _dropSpot, _btnGoSpot, _dropTile, _pinBadge, _langPill, _chipPill, _diskBg, _diskDim, _diskCard, _unDim, _unCard, _ffDim, _ffCard, _updDim, _updCard, _updGoSpot, _toast;
        private static Rectangle _dropRect;
        private static TextBlock _pinText, _dropTitle, _dropSub, _lblQueue, _stSize, _lblStatSize, _stDur, _lblStatTime, _stTime, _lblStatParts, _stParts;
        private static TextBlock _lblStatOrder, _lblStatOrderVal, _lblEmpty, _lblSecSize, _lblMaxPart, _lblUnitGb, _lblPartsPerVid, _lblZeroAuto;
        private static TextBlock _lblSecSave, _lblOutFolder, _lblDateTitle, _lblDateSub, _lblGpuTitle, _lblGpuSub, _lblSecAbout, _appVer, _lblLangRow;
        private static TextBlock _lblBtnGo, _lblFooterNote, _status, _pct;
        private static TextBlock _diskIcon, _diskText, _diskModalTitle, _diskModalMsg, _diskModalHint, _appPathHint, _ffHint;
        private static TextBlock _unModalTitle, _unModalDesc, _unTargetPath, _unChkCfgText, _ffModalTitle, _ffModalDesc, _ffModalStatus, _updModalTitle, _updModalMeta, _updModalNotes, _updModalStatus, _updModalErr, _toastIcon, _toastText;
        private static TextBox _txtMax, _txtParts, _txtOut;
        private static Grid _chipsHost, _spinner, _diskOverlay, _unOverlay, _ffOverlay, _updOverlay;
        private static StackPanel _ffModalProgWrap, _updModalProgWrap;
        private static UniformGrid _chips;
        private static CheckBox _chkDate, _chkGpu, _unChkCfg;
        private static ListBox _list;
        private static ProgressBar _bar, _ffModalBar, _updModalBar;
        private static Button _diskPickBtn, _diskOkBtn, _btnGetFf, _btnUpdate, _btnUninstall, _unCancelBtn, _unConfirmBtn, _ffDlBtn, _ffCancelBtn, _updGoBtn, _updCancelBtn;
        private static bool _downloadingFf;
        private static volatile bool _cancelFfDl;
        private static string[] _pendingAddPaths;
        private static string _updatedFromVer;

        // Picker controls
        private static Grid _pkOverlay, _pkNewRow;
        private static Border _pkDim, _pkCard;
        private static Button _pkX, _pkUp, _pkNewOk, _pkNewCancel, _pkNew, _pkExplorer, _pkCancel, _pkOk;
        private static TextBlock _pkTitle, _pkSub, _pkFavCap, _pkDrivesCap, _pkDblHint, _pkPath, _pkEmptyText, _pkFree, _pkFreeIcon;
        private static StackPanel _pkEmpty;
        private static ListBox _pkSide, _pkDrives, _pkList;
        private static TextBox _pkNewName;

        // State
        private static string _availableUpdateVer;
        private static string _availableSetupUrl;
        private static string _availableSetupSha256;
        private static long _availableSetupSize;
        private static long _availableFilesTotalSize;
        private static List<string> _availableNotesRu = new List<string>();
        private static List<string> _availableNotesEn = new List<string>();
        private static bool _updateBusy;
        private static bool _downloadingUpd;
        private static volatile bool _cancelUpdDl;
        private static readonly object _updReqLock = new object();
        private static HttpWebRequest _activeUpdReq;
        private static DispatcherTimer _updBtnResetTimer;
        private static ObservableCollection<VideoItem> _items = new ObservableCollection<VideoItem>();
        private static List<VideoItem> _queue = new List<VideoItem>();
        private static int _qi;
        private static int _runId;
        private static bool _running;
        private static bool _adding;
        private static bool _uiReady;
        private static bool _dragActive;
        private static VideoItem _cur;
        private static string _file;
        private static double _dur;
        private static Process _proc;
        private static readonly object _errLock = new object();
        private static List<string> _ffmpegErrLines = new List<string>();
        private static string _outDir;
        private static string _outRoot;
        private static string _lastOutDir;
        private static List<string> _currentRunFiles = new List<string>();
        private static volatile bool _cancelCopy;
        private static Task _activeCopyTask;
        private static SplitState _state;
        private static string _pickCur;
        private static long _queueTotalBytes;
        private static long _queueDoneBytes;
        private static DateTime _queueStartedAt;
        private static double _lastBarTarget = -1;
        private static int _lastChipIdx = -1;
        private static DispatcherTimer _timer;
        private static DispatcherTimer _debounceTimer;
        private static DispatcherTimer _toastTimer;

        private static SolidColorBrush Freeze(SolidColorBrush b) { b.Freeze(); return b; }

        [STAThread]
        static void Main(string[] args)
        {
            _cfgDir = Loc.SettingsDir;
            _cfgFile = Loc.SettingsFile;
            _cfg = LoadSettings();
            Loc.Code = _cfg.lang;

            bool langFromArg = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        Loc.Code = args[++i];
                        _cfg.lang = Loc.Code;
                        langFromArg = true;
                    }
                    else if (string.Equals(args[i], "--updated-from", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        _updatedFromVer = args[++i];
                    }
                    else if (!string.IsNullOrEmpty(args[i]) && !args[i].StartsWith("--"))
                    {
                        _startupPaths.Add(args[i]);
                    }
                }
            }
            if (langFromArg) SaveSettingsRaw();

            _ffmpeg = FindTool("ffmpeg");
            _ffprobe = FindTool("ffprobe");

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;

            try
            {
                BuildUI();
                app.Run(_win);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("Ошибка запуска SliceIt:\n", "Failed to start SliceIt:\n") + ex.Message, "SliceIt", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        static Settings LoadSettings()
        {
            Settings s = new Settings();
            s.lang = Loc.LoadSavedLanguage();
            try
            {
                if (File.Exists(_cfgFile))
                {
                    JavaScriptSerializer js = new JavaScriptSerializer();
                    Dictionary<string, object> d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(_cfgFile, Encoding.UTF8));
                    if (d != null)
                    {
                        if (d.ContainsKey("maxGB") && d["maxGB"] != null) s.maxGB = Convert.ToDouble(d["maxGB"], Inv);
                        if (d.ContainsKey("parts") && d["parts"] != null) s.parts = Math.Max(0, Convert.ToInt32(d["parts"], Inv));
                        if (d.ContainsKey("gpu") && d["gpu"] != null) s.gpu = Convert.ToBoolean(d["gpu"]);
                        if (d.ContainsKey("date") && d["date"] != null) s.date = Convert.ToBoolean(d["date"]);
                        if (d.ContainsKey("topmost") && d["topmost"] != null) s.topmost = Convert.ToBoolean(d["topmost"]);
                        if (d.ContainsKey("out") && d["out"] != null) s.@out = Convert.ToString(d["out"]);
                        if (d.ContainsKey("lang") && d["lang"] != null) s.lang = Convert.ToString(d["lang"]);
                    }
                }
            }
            catch { }
            return s;
        }

        static void SaveSettingsRaw()
        {
            try
            {
                Directory.CreateDirectory(_cfgDir);
                JavaScriptSerializer js = new JavaScriptSerializer();
                File.WriteAllText(_cfgFile, js.Serialize(_cfg), Encoding.UTF8);
            }
            catch { }
        }

        static void SaveSettings()
        {
            try
            {
                long? lim = GetLimitBytes();
                if (lim.HasValue) _cfg.maxGB = Math.Round(lim.Value / (1024.0 * 1024.0 * 1024.0), 4);
                int p = 0;
                if (_txtParts != null && int.TryParse((_txtParts.Text ?? "").Trim(), out p) && p >= 0 && p <= 500)
                    _cfg.parts = p;
                if (_chkGpu != null) _cfg.gpu = _chkGpu.IsChecked == true;
                if (_chkDate != null) _cfg.date = _chkDate.IsChecked == true;
                if (_win != null) _cfg.topmost = _win.Topmost;
                _cfg.@out = _outRoot ?? "";
                _cfg.lang = Loc.Code;
                SaveSettingsRaw();
            }
            catch { }
        }

        static string FindTool(string name)
        {
            return FfmpegHelper.FindTool(name);
        }

        static void RefreshFfmpegPaths()
        {
            _ffmpeg = FfmpegHelper.FindTool("ffmpeg");
            _ffprobe = FfmpegHelper.FindTool("ffprobe");
        }

        static T Find<T>(string name) where T : class
        {
            return (T)_win.FindName(name);
        }

        static void BuildUI()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream("MainWindow.xaml"))
            {
                _win = (Window)FunnelWindowAnimator.LoadXamlWithMotion(s);
            }
            _win.TaskbarItemInfo = new TaskbarItemInfo();

            _root = Find<Grid>("root");
            _titleBar = Find<Grid>("titleBar");
            _logo = Find<Image>("logo");
            _content = Find<StackPanel>("content");
            _btnClose = Find<Button>("btnClose");
            _btnMin = Find<Button>("btnMin");
            _btnZoom = Find<Button>("btnZoom");
            _pinBadge = Find<Border>("pinBadge");
            _pinText = Find<TextBlock>("pinText");
            _langPill = Find<Border>("langPill");
            _lblLangRow = Find<TextBlock>("lblLangRow");
            _btnLangRu = Find<Button>("btnLangRu");
            _btnLangEn = Find<Button>("btnLangEn");
            _drop = Find<Border>("drop");
            _dropSpot = Find<Border>("dropSpot");
            _btnGoSpot = Find<Border>("btnGoSpot");
            _dropRect = Find<Rectangle>("dropRect");
            _dropTile = Find<Border>("dropTile");
            _dropTitle = Find<TextBlock>("dropTitle");
            _dropSub = Find<TextBlock>("dropSub");
            _lblQueue = Find<TextBlock>("lblQueue");
            _stSize = Find<TextBlock>("stSize");
            _lblStatSize = Find<TextBlock>("lblStatSize");
            _stDur = Find<TextBlock>("stDur");
            _lblStatTime = Find<TextBlock>("lblStatTime");
            _stTime = Find<TextBlock>("stTime");
            _lblStatParts = Find<TextBlock>("lblStatParts");
            _stParts = Find<TextBlock>("stParts");
            _lblStatOrder = Find<TextBlock>("lblStatOrder");
            _lblStatOrderVal = Find<TextBlock>("lblStatOrderVal");
            _lblEmpty = Find<TextBlock>("lblEmpty");
            _lblSecSize = Find<TextBlock>("lblSecSize");
            _lblMaxPart = Find<TextBlock>("lblMaxPart");
            _lblUnitGb = Find<TextBlock>("lblUnitGb");
            _lblPartsPerVid = Find<TextBlock>("lblPartsPerVid");
            _lblZeroAuto = Find<TextBlock>("lblZeroAuto");
            _lblSecSave = Find<TextBlock>("lblSecSave");
            _lblOutFolder = Find<TextBlock>("lblOutFolder");
            _lblDateTitle = Find<TextBlock>("lblDateTitle");
            _lblDateSub = Find<TextBlock>("lblDateSub");
            _lblGpuTitle = Find<TextBlock>("lblGpuTitle");
            _lblGpuSub = Find<TextBlock>("lblGpuSub");
            _lblSecAbout = Find<TextBlock>("lblSecAbout");
            _appVer = Find<TextBlock>("appVer");
            _txtMax = Find<TextBox>("txtMax");
            _chipsHost = Find<Grid>("chipsHost");
            _chipPill = Find<Border>("chipPill");
            _chips = Find<UniformGrid>("chips");
            _txtParts = Find<TextBox>("txtParts");
            _chkDate = Find<CheckBox>("chkDate");
            _chkGpu = Find<CheckBox>("chkGpu");
            _txtOut = Find<TextBox>("txtOut");
            _btnOut = Find<Button>("btnOut");
            _btnOutReset = Find<Button>("btnOutReset");
            _list = Find<ListBox>("list");
            _emptyHint = Find<StackPanel>("emptyHint");
            _btnClear = Find<Button>("btnClear");
            _spinner = Find<Grid>("spinner");
            _bar = Find<ProgressBar>("bar");
            _status = Find<TextBlock>("status");
            _pct = Find<TextBlock>("pct");
            _btnGo = Find<Button>("btnGo");
            _lblBtnGo = Find<TextBlock>("lblBtnGo");
            _btnOpenOut = Find<Button>("btnOpenOut");
            _btnCancel = Find<Button>("btnCancel");
            _lblFooterNote = Find<TextBlock>("lblFooterNote");
            _diskRow = Find<StackPanel>("diskRow");
            _diskBg = Find<Border>("diskBg");
            _diskIcon = Find<TextBlock>("diskIcon");
            _diskText = Find<TextBlock>("diskText");
            _diskOverlay = Find<Grid>("diskOverlay");
            _diskDim = Find<Border>("diskDim");
            _diskCard = Find<Border>("diskCard");
            _diskModalTitle = Find<TextBlock>("diskModalTitle");
            _diskModalMsg = Find<TextBlock>("diskModalMsg");
            _diskModalHint = Find<TextBlock>("diskModalHint");
            _diskPickBtn = Find<Button>("diskPickBtn");
            _diskOkBtn = Find<Button>("diskOkBtn");
            _appPathHint = Find<TextBlock>("appPathHint");
            _ffHint = Find<TextBlock>("ffHint");
            _btnGetFf = Find<Button>("btnGetFf");
            _btnUpdate = Find<Button>("btnUpdate");
            _btnUninstall = Find<Button>("btnUninstall");
            _unOverlay = Find<Grid>("unOverlay");
            _unDim = Find<Border>("unDim");
            _unCard = Find<Border>("unCard");
            _unModalTitle = Find<TextBlock>("unModalTitle");
            _unModalDesc = Find<TextBlock>("unModalDesc");
            _unTargetPath = Find<TextBlock>("unTargetPath");
            _unChkCfg = Find<CheckBox>("unChkCfg");
            _unChkCfgText = Find<TextBlock>("unChkCfgText");
            _unCancelBtn = Find<Button>("unCancelBtn");
            _unConfirmBtn = Find<Button>("unConfirmBtn");
            _ffOverlay = Find<Grid>("ffOverlay");
            _ffDim = Find<Border>("ffDim");
            _ffCard = Find<Border>("ffCard");
            _ffModalTitle = Find<TextBlock>("ffModalTitle");
            _ffModalDesc = Find<TextBlock>("ffModalDesc");
            _ffModalProgWrap = Find<StackPanel>("ffModalProgWrap");
            _ffModalBar = Find<ProgressBar>("ffModalBar");
            _ffModalStatus = Find<TextBlock>("ffModalStatus");
            _ffDlBtn = Find<Button>("ffDlBtn");
            _ffCancelBtn = Find<Button>("ffCancelBtn");
            _updOverlay = Find<Grid>("updOverlay");
            _updDim = Find<Border>("updDim");
            _updCard = Find<Border>("updCard");
            _updModalTitle = Find<TextBlock>("updModalTitle");
            _updModalMeta = Find<TextBlock>("updModalMeta");
            _updModalNotes = Find<TextBlock>("updModalNotes");
            _updModalProgWrap = Find<StackPanel>("updModalProgWrap");
            _updModalBar = Find<ProgressBar>("updModalBar");
            _updModalStatus = Find<TextBlock>("updModalStatus");
            _updModalErr = Find<TextBlock>("updModalErr");
            _updGoBtn = Find<Button>("updGoBtn");
            _updGoSpot = Find<Border>("updGoSpot");
            _updCancelBtn = Find<Button>("updCancelBtn");
            _toast = Find<Border>("toast");
            _toastIcon = Find<TextBlock>("toastIcon");
            _toastText = Find<TextBlock>("toastText");

            _pkOverlay = Find<Grid>("pkOverlay");
            _pkDim = Find<Border>("pkDim");
            _pkCard = Find<Border>("pkCard");
            _pkTitle = Find<TextBlock>("pkTitle");
            _pkSub = Find<TextBlock>("pkSub");
            _pkFavCap = Find<TextBlock>("pkFavCap");
            _pkDrivesCap = Find<TextBlock>("pkDrivesCap");
            _pkDblHint = Find<TextBlock>("pkDblHint");
            _pkX = Find<Button>("pkX");
            _pkUp = Find<Button>("pkUp");
            _pkPath = Find<TextBlock>("pkPath");
            _pkSide = Find<ListBox>("pkSide");
            _pkDrives = Find<ListBox>("pkDrives");
            _pkEmpty = Find<StackPanel>("pkEmpty");
            _pkEmptyText = Find<TextBlock>("pkEmptyText");
            _pkList = Find<ListBox>("pkList");
            _pkFree = Find<TextBlock>("pkFree");
            _pkFreeIcon = Find<TextBlock>("pkFreeIcon");
            _pkNewRow = Find<Grid>("pkNewRow");
            _pkNewName = Find<TextBox>("pkNewName");
            _pkNewOk = Find<Button>("pkNewOk");
            _pkNewCancel = Find<Button>("pkNewCancel");
            _pkNew = Find<Button>("pkNew");
            _pkExplorer = Find<Button>("pkExplorer");
            _pkCancel = Find<Button>("pkCancel");
            _pkOk = Find<Button>("pkOk");

            try
            {
                string curExe = Assembly.GetExecutingAssembly().Location;
                _appPathHint.Text = System.IO.Path.GetDirectoryName(curExe);
            }
            catch { }

            using (Stream ico = asm.GetManifestResourceStream("icon.ico"))
            {
                if (ico != null)
                {
                    MemoryStream ms = new MemoryStream();
                    ico.CopyTo(ms);
                    ms.Position = 0;
                    BitmapDecoder dec = BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    BitmapFrame best = null;
                    foreach (BitmapFrame fr in dec.Frames)
                    {
                        if (best == null || fr.PixelWidth > best.PixelWidth) best = fr;
                    }
                    if (best != null)
                    {
                        best.Freeze();
                        _win.Icon = best;
                        _logo.Source = best;
                    }
                }
            }

            _win.Height = Math.Min(880, Math.Max(600, SystemParameters.WorkArea.Height - 24));
            _list.ItemsSource = _items;

            _txtMax.Text = _cfg.maxGB.ToString("0.##", Inv);
            _txtParts.Text = _cfg.parts.ToString(Inv);
            _chkGpu.IsChecked = _cfg.gpu;
            _chkDate.IsChecked = _cfg.date;
            if (!string.IsNullOrEmpty(_cfg.@out) && Directory.Exists(_cfg.@out))
                _outRoot = _cfg.@out;
            ApplyTopmost(_cfg.topmost, false);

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
                if (build >= 22621)
                {
                    Dwm.Set(h, 38, 3);
                    Dwm.Set(h, 33, 2);
                }
                else
                {
                    Dwm.Acrylic(h, unchecked((int)0x99181820));
                }
            };

            // Quick size segmented chips
            Style chipStyle = (Style)_win.FindResource("Chip");
            for (int i = 0; i < Presets.Length; i++)
            {
                string tag = Presets[i].ToString("0.##", Inv);
                Button b = new Button();
                b.Style = chipStyle;
                b.Tag = tag;
                b.Click += delegate(object sender, RoutedEventArgs e)
                {
                    if (_running) return;
                    _txtMax.Text = Convert.ToString(((Button)sender).Tag);
                    _debounceTimer.Stop();
                    RefreshInfo();
                    SaveSettings();
                };
                _chips.Children.Add(b);
            }
            _chipsHost.SizeChanged += delegate { RefreshChips(true); };

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(280);
            _timer.Tick += TimerTick;

            _debounceTimer = new DispatcherTimer();
            _debounceTimer.Interval = TimeSpan.FromMilliseconds(180);
            _debounceTimer.Tick += delegate
            {
                _debounceTimer.Stop();
                RefreshInfo();
                if (_uiReady) SaveSettings();
            };

            _toastTimer = new DispatcherTimer();
            _toastTimer.Interval = TimeSpan.FromMilliseconds(2600);
            _toastTimer.Tick += delegate
            {
                _toastTimer.Stop();
                HideToast();
            };

            // Language switcher
            _btnLangRu.Click += delegate { SwitchLanguage("ru"); };
            _btnLangEn.Click += delegate { SwitchLanguage("en"); };

            // Main UI events
            _txtMax.TextChanged += delegate
            {
                if (!_uiReady) return;
                RefreshChips(false);
                _debounceTimer.Stop();
                _debounceTimer.Start();
            };
            _txtParts.TextChanged += delegate
            {
                if (!_uiReady) return;
                _debounceTimer.Stop();
                _debounceTimer.Start();
            };
            _chkGpu.Checked += delegate { if (_uiReady) { RefreshInfo(); SaveSettings(); } };
            _chkGpu.Unchecked += delegate { if (_uiReady) { RefreshInfo(); SaveSettings(); } };
            _chkDate.Checked += delegate { if (_uiReady) { RefreshInfo(); SaveSettings(); } };
            _chkDate.Unchecked += delegate { if (_uiReady) { RefreshInfo(); SaveSettings(); } };

            FunnelWindowAnimator.AttachNativeDrag(_win, _titleBar, null);
            _funnel = new FunnelWindowAnimator(_win, _root);
            FunnelWindowAnimator.AttachPointerSpotlight(_dropSpot, _drop, 0.72);
            FunnelWindowAnimator.AttachPointerSpotlight(_btnGoSpot, _btnGo, 0.65);
            FunnelWindowAnimator.AttachPointerSpotlight(_updGoSpot, _updGoBtn, 0.65);

            _btnClose.Click += delegate { _funnel.AnimateClose(); };
            _btnMin.Click += delegate { _funnel.AnimateMinimize(380); };
            _btnZoom.Click += delegate
            {
                ApplyTopmost(!_win.Topmost, true);
                SaveSettings();
            };
            _btnGo.Click += BtnGoClick;
            _btnCancel.Click += BtnCancelClick;
            _btnOpenOut.Click += delegate { OpenOutputFolder(); };
            _btnClear.Click += delegate
            {
                if (_running || _adding) return;
                if (_items.Count == 0) return;
                _items.Clear();
                RefreshEmpty();
                RefreshInfo();
                SetBar(0, true);
                _pct.Text = "";
                _status.Text = Loc.T("Список очищен", "Queue cleared");
                ShowToast(Loc.T("Очередь очищена", "Queue cleared"), "info");
            };
            _btnOut.Click += delegate { PickOpen(); };
            _btnOutReset.Click += delegate
            {
                if (_running) return;
                _outRoot = null;
                ShowOut();
                RefreshInfo();
                SaveSettings();
                ShowToast(Loc.T("Сохранение рядом с оригиналами", "Saving next to originals"), "info");
            };

            _diskOkBtn.Click += delegate { CloseModal(_diskOverlay, _diskCard); };
            _diskDim.MouseLeftButtonDown += delegate { CloseModal(_diskOverlay, _diskCard); };
            _diskPickBtn.Click += delegate { CloseModal(_diskOverlay, _diskCard); PickOpen(); };
            _btnGetFf.Click += delegate { OpenFfmpegModal(null); };
            _ffDim.MouseLeftButtonDown += delegate { if (!_downloadingFf) CloseModal(_ffOverlay, _ffCard); };
            _ffCancelBtn.Click += delegate
            {
                if (_downloadingFf) { _cancelFfDl = true; _ffCancelBtn.IsEnabled = false; }
                else { _pendingAddPaths = null; CloseModal(_ffOverlay, _ffCard); }
            };
            _ffDlBtn.Click += delegate { StartFfmpegDownload(); };
            _btnUpdate.Click += delegate { CheckUpdatesAsync(false); };
            _updDim.MouseLeftButtonDown += delegate { if (!_downloadingUpd) CloseModal(_updOverlay, _updCard); };
            _updCancelBtn.Click += delegate
            {
                if (_downloadingUpd)
                {
                    _cancelUpdDl = true;
                    AbortActiveUpdateReq();
                    _updCancelBtn.IsEnabled = false;
                }
                else
                {
                    CloseModal(_updOverlay, _updCard);
                }
            };
            _updGoBtn.Click += delegate { StartUpdateDownload(); };
            _btnUninstall.Click += delegate { OnUninstallClick(); };
            _unCancelBtn.Click += delegate { CloseModal(_unOverlay, _unCard); };
            _unDim.MouseLeftButtonDown += delegate { CloseModal(_unOverlay, _unCard); };
            _unConfirmBtn.Click += delegate { RunPortableUninstall(); };

            _drop.MouseEnter += delegate
            {
                if (_running || _adding || _dragActive) return;
                _drop.Background = DropBgHover;
                _dropRect.Stroke = DropStrokeHover;
                AnimateDropTile(-3, 200);
            };
            _drop.MouseLeave += delegate
            {
                if (_dragActive) return;
                _drop.Background = DropBgIdle;
                _dropRect.Stroke = DropStrokeIdle;
                AnimateDropTile(0, 240);
            };
            _drop.MouseLeftButtonUp += delegate { if (!_running && !_adding) PickFiles(); };

            _list.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnListButtonClick));
            _list.MouseDoubleClick += OnListDoubleClick;
            _list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if ((e.Key == Key.Delete || e.Key == Key.Back) && !_running && !_adding)
                {
                    RemoveSelectedItems();
                    e.Handled = true;
                }
            };

            _win.DragEnter += delegate(object s, DragEventArgs e)
            {
                if (!_running && !_adding && !AnyModalOpen() && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    SetDragVisual(true);
                }
                else e.Effects = DragDropEffects.None;
                e.Handled = true;
            };
            _win.DragOver += delegate(object s, DragEventArgs e)
            {
                if (!_running && !_adding && !AnyModalOpen() && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    if (!_dragActive) SetDragVisual(true);
                }
                else e.Effects = DragDropEffects.None;
                e.Handled = true;
            };
            _win.DragLeave += delegate { SetDragVisual(false); };
            _win.Drop += delegate(object s, DragEventArgs e)
            {
                SetDragVisual(false);
                if (!_running && !_adding && !AnyModalOpen() && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (paths != null && paths.Length > 0) AddFilesAsync(paths);
                }
                e.Handled = true;
            };

            _win.Closing += delegate(object s, CancelEventArgs e)
            {
                if (e.Cancel) return;
                SaveSettings();
                _cancelFfDl = true;
                _cancelUpdDl = true;
                AbortActiveUpdateReq();
                if (_running)
                {
                    _runId++;
                    _cancelCopy = true;
                    _timer.Stop();
                    KillProc();
                    WaitActiveCopyCleanup();
                    CleanupOut();
                }
                CleanupProgressFile();
            };

            // Folder picker events
            _pkSide.SelectionChanged += delegate
            {
                PlaceItem p = _pkSide.SelectedItem as PlaceItem;
                if (p != null) { _pkDrives.SelectedIndex = -1; PickNav(p.Path); }
            };
            _pkDrives.SelectionChanged += delegate
            {
                PlaceItem p = _pkDrives.SelectedItem as PlaceItem;
                if (p != null) { _pkSide.SelectedIndex = -1; PickNav(p.Path); }
            };
            _pkList.MouseDoubleClick += delegate
            {
                FolderItem fi = _pkList.SelectedItem as FolderItem;
                if (fi != null) PickNav(fi.Path);
            };
            _pkList.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    FolderItem fi = _pkList.SelectedItem as FolderItem;
                    if (fi != null) { PickNav(fi.Path); e.Handled = true; }
                }
                else if (e.Key == Key.Back && _pkUp.IsEnabled && !string.IsNullOrEmpty(_pickCur))
                {
                    DirectoryInfo par = Directory.GetParent(_pickCur);
                    if (par != null) { PickNav(par.FullName); e.Handled = true; }
                }
            };
            _pkUp.Click += delegate
            {
                if (string.IsNullOrEmpty(_pickCur)) return;
                DirectoryInfo par = Directory.GetParent(_pickCur);
                if (par != null) PickNav(par.FullName);
            };
            _pkOk.Click += delegate
            {
                FolderItem fi = _pkList.SelectedItem as FolderItem;
                if (fi != null) PickAccept(fi.Path);
                else PickAccept(_pickCur);
            };
            _pkCancel.Click += delegate { PickClose(); };
            _pkX.Click += delegate { PickClose(); };
            _pkDim.MouseLeftButtonDown += delegate { PickClose(); };
            _pkNew.Click += delegate
            {
                _pkNewRow.Visibility = Visibility.Visible;
                _pkNewName.Text = Loc.T("Нарезка", "Sliced");
                _pkNewName.Focus();
                _pkNewName.SelectAll();
            };
            _pkNewCancel.Click += delegate { _pkNewRow.Visibility = Visibility.Collapsed; };
            _pkNewOk.Click += delegate { PickCreateFolder(); };
            _pkNewName.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { PickCreateFolder(); e.Handled = true; }
                else if (e.Key == Key.Escape) { _pkNewRow.Visibility = Visibility.Collapsed; e.Handled = true; }
            };
            _pkExplorer.Click += delegate
            {
                IntPtr h = new WindowInteropHelper(_win).Handle;
                string r = null;
                try { r = FolderPick.Pick(h, Loc.T("Куда сохранять нарезанные видео", "Output folder for sliced videos"), _pickCur); } catch { }
                if (!string.IsNullOrEmpty(r)) PickAccept(r);
            };

            _win.PreviewKeyDown += OnPreviewKeyDown;

            ApplyLanguage(false);

            _win.Opacity = 0;
            _win.Loaded += delegate
            {
                _uiReady = true;
                _funnel.PlayOpen(380);
                RefreshChips(true);
                ProbeNvencAsync();
                Task.Run(delegate { UpdateConfig.CleanupOldUpdateDirs(UpdateConfig.UpdatesTempRoot, null); });
                if (!string.IsNullOrEmpty(_updatedFromVer))
                {
                    if (UpdateConfig.CompareVersions(UpdateConfig.CurrentVersion, _updatedFromVer) > 0)
                        ShowToast(Loc.T("Обновлено до SliceIt " + UpdateConfig.CurrentVersion + " ✓", "Updated to SliceIt " + UpdateConfig.CurrentVersion + " ✓"), "ok");
                    else
                        ShowToast(Loc.T("Запущена версия SliceIt " + UpdateConfig.CurrentVersion, "Running SliceIt " + UpdateConfig.CurrentVersion), "info");
                }
                else if (UpdateConfig.IsOnlineConfigured) CheckUpdatesAsync(true);
                if (_startupPaths.Count > 0)
                {
                    List<string> valid = new List<string>();
                    for (int i = 0; i < _startupPaths.Count; i++)
                    {
                        if (File.Exists(_startupPaths[i]) || Directory.Exists(_startupPaths[i]))
                            valid.Add(_startupPaths[i]);
                    }
                    if (valid.Count > 0) AddFilesAsync(valid.ToArray());
                }
            };

            RefreshEmpty();
            RefreshInfo();
        }

        // ---------- Live Bilingual Localization ----------
        static void SwitchLanguage(string code)
        {
            if (string.Equals(Loc.Code, code, StringComparison.OrdinalIgnoreCase)) return;
            Loc.Code = code;
            ApplyLanguage(true);
            SaveSettings();
        }

        static void ApplyLanguage(bool notify)
        {
            bool en = Loc.IsEn;
            _btnLangRu.Background = Brushes.Transparent;
            _btnLangRu.Foreground = en ? SegIdleFg : Brushes.White;
            _btnLangEn.Background = Brushes.Transparent;
            _btnLangEn.Foreground = en ? Brushes.White : SegIdleFg;
            if (_langPill != null)
            {
                TranslateTransform ltt = (TranslateTransform)_langPill.RenderTransform;
                double targetX = en ? 78.0 : 0.0;
                if (notify && _uiReady)
                    ltt.BeginAnimation(TranslateTransform.XProperty, MakeSpring(null, targetX, 320, 0.35));
                else
                {
                    ltt.BeginAnimation(TranslateTransform.XProperty, null);
                    ltt.X = targetX;
                }
            }

            _btnClose.ToolTip = Loc.T("Закрыть", "Close");
            _btnMin.ToolTip = Loc.T("Свернуть", "Minimize");
            _btnZoom.ToolTip = Loc.T("Поверх всех окон", "Always on top");
            _pinText.Text = Loc.T("поверх окон", "pinned");

            _dropTitle.Text = _dragActive
                ? Loc.T("Отпусти, чтобы добавить", "Drop to add")
                : Loc.T("Перетащи видео или папку", "Drop videos or a folder");
            _dropSub.Text = Loc.T("или нажми, чтобы выбрать  ·  Ctrl+O  ·  Ctrl+V  ·  до 50 файлов",
                                  "or click to browse  ·  Ctrl+O  ·  Ctrl+V  ·  up to 50 files");

            _lblQueue.Text = Loc.T("Очередь", "Queue");
            _btnClear.Content = Loc.T("Очистить", "Clear");
            _lblStatSize.Text = Loc.T("ОБЪЁМ", "SIZE");
            _lblStatTime.Text = Loc.T("ДЛИТЕЛЬНОСТЬ", "DURATION");
            _lblStatParts.Text = Loc.T("ЧАСТЕЙ", "PARTS");
            _lblStatOrder.Text = Loc.T("ПОРЯДОК", "ORDER");
            _lblStatOrderVal.Text = Loc.T("старые → новые", "oldest → newest");
            _lblEmpty.Text = Loc.T("Здесь появятся видео", "Videos will appear here");

            _lblSecSize.Text = Loc.T("РАЗМЕР ЧАСТЕЙ", "PART SIZE");
            _lblMaxPart.Text = Loc.T("Максимум на часть", "Max per part");
            _lblUnitGb.Text = Loc.T("ГБ", "GB");
            string unit = Loc.T(" ГБ", " GB");
            for (int i = 0; i < _chips.Children.Count && i < Presets.Length; i++)
            {
                Button b = _chips.Children[i] as Button;
                if (b != null) b.Content = Presets[i].ToString("0.##", Inv) + unit;
            }
            _lblPartsPerVid.Text = Loc.T("Частей на видео", "Parts per video");
            _lblZeroAuto.Text = Loc.T("0 = авто", "0 = auto");

            _lblSecSave.Text = Loc.T("СОХРАНЕНИЕ", "OUTPUT");
            _lblOutFolder.Text = Loc.T("Папка", "Folder");
            _btnOut.Content = Loc.T("Выбрать", "Choose");
            _btnOutReset.ToolTip = Loc.T("Сохранять рядом с оригиналом", "Save next to each original");
            ShowOut();

            _lblDateTitle.Text = Loc.T("Папки по дате с иконкой", "Date folders with custom icon");
            _lblDateSub.Text = Loc.T("Папка 2026-03-05 · внутри 2026-03-05_001", "Folder 2026-03-05 · inside 2026-03-05_001");
            _lblGpuTitle.Text = Loc.T("Точная нарезка (GPU)", "Exact split (GPU NVENC)");
            _lblGpuSub.Text = Loc.T("Перекодирование на NVENC — ровные части, но медленнее", "Re-encode via NVENC — exact sizes, slower");

            _lblSecAbout.Text = Loc.T("О ПРИЛОЖЕНИИ", "ABOUT");
            _appVer.Text = "SliceIt " + UpdateConfig.CurrentVersion;
            if (_lblLangRow != null) _lblLangRow.Text = Loc.T("Язык интерфейса", "Interface language");
            _btnUpdate.ToolTip = Loc.T("Проверить обновления SliceIt", "Check for SliceIt updates");
            _btnUninstall.ToolTip = Loc.T("Удалить приложение", "Uninstall app");
            _btnUninstall.Content = Loc.T("Удалить", "Uninstall");
            if (!_updateBusy && !_downloadingUpd)
            {
                _btnUpdate.Content = !string.IsNullOrEmpty(_availableUpdateVer)
                    ? Loc.T("Обновить до " + _availableUpdateVer, "Update to " + _availableUpdateVer)
                    : Loc.T("Обновления", "Updates");
            }
            if (_updOverlay != null && _updOverlay.Visibility == Visibility.Visible) RefreshUpdateModalTexts();
            UpdateFfmpegHint(_hasNvenc);

            _lblBtnGo.Text = Loc.T("Разрезать", "Slice");
            _btnOpenOut.ToolTip = Loc.T("Открыть папку с результатом", "Open output folder");
            _btnCancel.Content = Loc.T("Отмена", "Cancel");
            _lblFooterNote.Text = Loc.T("Все видео (включая маленькие) сохраняются в папку. Оригиналы не изменяются.",
                                        "All videos (including small ones) are saved to the folder. Originals are never modified.");
            if (!_running && !_adding && _items.Count == 0)
                _status.Text = Loc.T("Выбери видео, чтобы начать", "Choose videos to get started");

            // Picker & Modals
            _pkTitle.Text = Loc.T("Куда сохранять", "Output Folder");
            _pkSub.Text = Loc.T("Выбери папку для нарезанных видео", "Choose a folder for sliced videos");
            _pkX.ToolTip = Loc.T("Закрыть", "Close");
            _pkUp.ToolTip = Loc.T("На уровень выше (Backspace)", "Go up (Backspace)");
            _pkFavCap.Text = Loc.T("ИЗБРАННОЕ", "FAVORITES");
            _pkDrivesCap.Text = Loc.T("ДИСКИ", "DRIVES");
            _pkEmptyText.Text = Loc.T("Здесь нет папок", "No subfolders here");
            _pkDblHint.Text = Loc.T("двойной клик — открыть", "double-click to open");
            _pkNewOk.Content = Loc.T("Создать", "Create");
            _pkNew.Content = Loc.T("+ Новая папка", "+ New folder");
            _pkExplorer.Content = Loc.T("Проводник…", "Explorer…");
            _pkCancel.Content = Loc.T("Отмена", "Cancel");
            _pkOk.Content = Loc.T("Выбрать", "Select");

            _diskModalTitle.Text = Loc.T("Недостаточно места на диске", "Not Enough Disk Space");
            _diskModalHint.Text = Loc.T("Нарезка не запущена. Оригиналы не тронуты — выбери другой диск или убери часть видео из очереди.",
                                        "Slicing was not started. Originals are untouched — choose another drive or remove some videos.");
            _diskPickBtn.Content = Loc.T("Выбрать диск", "Choose Drive");
            _diskOkBtn.Content = Loc.T("Понятно", "Got it");

            _unModalTitle.Text = Loc.T("Удалить SliceIt?", "Uninstall SliceIt?");
            _unModalDesc.Text = Loc.T("Приложение будет удалено с этого места. Твои видео и нарезанные папки не тронутся.",
                                      "The app will be removed from this location. Your videos and output folders will remain untouched.");
            _unChkCfgText.Text = Loc.T("Также удалить сохранённые настройки", "Also remove saved settings");
            _unCancelBtn.Content = Loc.T("Отмена", "Cancel");
            _unConfirmBtn.Content = Loc.T("Удалить", "Uninstall");

            _btnGetFf.Content = Loc.T("Скачать FFmpeg", "Download FFmpeg");
            _ffModalTitle.Text = Loc.T("Нужен FFmpeg для нарезки", "FFmpeg Required");
            _ffModalDesc.Text = Loc.T("SliceIt использует бесплатный FFmpeg (ffmpeg.exe и ffprobe.exe). Нажми «Скачать», и всё установится автоматически за ~15 секунд — без прав администратора.",
                                      "SliceIt uses free FFmpeg (ffmpeg.exe & ffprobe.exe). Click Download to install automatically in ~15 seconds — no admin rights needed.");
            if (!_downloadingFf) _ffDlBtn.Content = Loc.T("Скачать FFmpeg", "Download FFmpeg");
            _ffCancelBtn.Content = Loc.T("Отмена", "Cancel");

            // Relocalize existing queue items
            for (int i = 0; i < _items.Count; i++)
            {
                VideoItem it = _items[i];
                it.SizeText = FmtSize(it.Size);
                if (it.Kind == "") it.Status = Loc.T("В очереди", "Queued");
                else if (it.Kind == "done")
                {
                    it.Status = it.WasCopied
                        ? Loc.T("Скопировано", "Copied")
                        : Loc.T("Готово (" + it.DoneCount + ")", "Done (" + it.DoneCount + ")");
                }
                else if (it.Kind == "error")
                {
                    if (it.Status == "Ошибка" || it.Status == "Error") it.Status = Loc.T("Ошибка", "Error");
                    else if (it.Status == "Мало места" || it.Status == "Low space") it.Status = Loc.T("Мало места", "Low space");
                }
                else if (it.Kind == "warn")
                {
                    if (it.Status == "Отменено" || it.Status == "Cancelled") it.Status = Loc.T("Отменено", "Cancelled");
                    else if (it.Status == "Остановлено" || it.Status == "Stopped") it.Status = Loc.T("Остановлено", "Stopped");
                }
                else if (it.Kind == "work")
                {
                    if (it.Status == "Копирую…" || it.Status == "Copying…") it.Status = Loc.T("Копирую…", "Copying…");
                    else if (it.Status == "Нарезаю…" || it.Status == "Slicing…") it.Status = Loc.T("Нарезаю…", "Slicing…");
                }
            }
            RefreshInfo();
            if (_pkOverlay.Visibility == Visibility.Visible && !string.IsNullOrEmpty(_pickCur))
            {
                PickPlaces();
                PickNav(_pickCur);
            }
            if (notify)
                ShowToast(Loc.T("Язык: Русский", "Language: English"), "info");
        }

        // ---------- Animations & Visual Helpers ----------
        static int Dur(int ms)
        {
            try { return SystemParameters.ClientAreaAnimation ? ms : 1; }
            catch { return ms; }
        }

        static DoubleAnimation MakeEase(double? from, double to, int ms)
        {
            DoubleAnimation a = new DoubleAnimation();
            if (from.HasValue) a.From = from.Value;
            a.To = to;
            a.Duration = new Duration(TimeSpan.FromMilliseconds(Dur(ms)));
            CubicEase ease = new CubicEase();
            ease.EasingMode = EasingMode.EaseOut;
            a.EasingFunction = ease;
            return a;
        }

        static DoubleAnimation MakeEaseIn(double? from, double to, int ms)
        {
            DoubleAnimation a = new DoubleAnimation();
            if (from.HasValue) a.From = from.Value;
            a.To = to;
            a.Duration = new Duration(TimeSpan.FromMilliseconds(Dur(ms)));
            CubicEase ease = new CubicEase();
            ease.EasingMode = EasingMode.EaseIn;
            a.EasingFunction = ease;
            return a;
        }

        static DoubleAnimation MakeSpring(double? from, double to, int ms, double amp)
        {
            DoubleAnimation a = new DoubleAnimation();
            if (from.HasValue) a.From = from.Value;
            a.To = to;
            a.Duration = new Duration(TimeSpan.FromMilliseconds(Dur(ms)));
            BackEase ease = new BackEase();
            ease.EasingMode = EasingMode.EaseOut;
            ease.Amplitude = amp;
            a.EasingFunction = ease;
            return a;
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

        static void OpenModal(Grid overlay, Border card)
        {
            overlay.Tag = "open";
            overlay.BeginAnimation(UIElement.OpacityProperty, null);
            overlay.Visibility = Visibility.Visible;
            overlay.BeginAnimation(UIElement.OpacityProperty, MakeEase(0, 1, 180));
            ScaleTransform sc = (ScaleTransform)card.RenderTransform;
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeSpring(0.92, 1, 290, 0.35));
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeSpring(0.92, 1, 290, 0.35));
        }

        static void CloseModal(Grid overlay, Border card)
        {
            overlay.Tag = "closed";
            DoubleAnimation a = MakeEaseIn(null, 0, 145);
            a.Completed += delegate
            {
                if (string.Equals(overlay.Tag as string, "closed", StringComparison.Ordinal))
                    overlay.Visibility = Visibility.Collapsed;
            };
            overlay.BeginAnimation(UIElement.OpacityProperty, a);
            ScaleTransform sc = (ScaleTransform)card.RenderTransform;
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeEaseIn(null, 0.95, 145));
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeEaseIn(null, 0.95, 145));
        }

        static bool AnyModalOpen()
        {
            return _pkOverlay.Visibility == Visibility.Visible ||
                   _diskOverlay.Visibility == Visibility.Visible ||
                   _unOverlay.Visibility == Visibility.Visible ||
                   _ffOverlay.Visibility == Visibility.Visible ||
                   _updOverlay.Visibility == Visibility.Visible;
        }

        static void OpenFfmpegModal(string[] pendingPaths)
        {
            if (pendingPaths != null && pendingPaths.Length > 0) _pendingAddPaths = pendingPaths;
            _ffModalProgWrap.Visibility = Visibility.Collapsed;
            _ffModalBar.Value = 0;
            _ffModalStatus.Text = "";
            _ffDlBtn.IsEnabled = true;
            _ffDlBtn.Content = Loc.T("Скачать FFmpeg", "Download FFmpeg");
            _ffCancelBtn.IsEnabled = true;
            OpenModal(_ffOverlay, _ffCard);
        }

        static void StartFfmpegDownload()
        {
            if (_downloadingFf) return;
            _downloadingFf = true;
            _cancelFfDl = false;
            _ffDlBtn.IsEnabled = false;
            _ffDlBtn.Content = Loc.T("Загрузка…", "Downloading…");
            _ffModalProgWrap.Visibility = Visibility.Visible;
            _ffModalBar.Value = 4;
            _ffModalStatus.Text = Loc.T("Подключаюсь к серверу FFmpeg…", "Connecting to FFmpeg server…");

            Task.Run(delegate
            {
                string destDir = FfmpegHelper.ChooseInstallBinDir();
                string err = FfmpegHelper.DownloadAndInstall(destDir, delegate(double frac, string msg)
                {
                    _win.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _ffModalBar.Value = Math.Max(2, Math.Min(100, frac * 100.0));
                        _ffModalStatus.Text = msg;
                    }));
                }, delegate { return _cancelFfDl; });

                _win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    _downloadingFf = false;
                    _ffCancelBtn.IsEnabled = true;
                    if (err == "CANCEL")
                    {
                        _pendingAddPaths = null;
                        CloseModal(_ffOverlay, _ffCard);
                        ShowToast(Loc.T("Загрузка FFmpeg отменена", "FFmpeg download cancelled"), "warn");
                        return;
                    }
                    if (err != null)
                    {
                        _ffDlBtn.IsEnabled = true;
                        _ffDlBtn.Content = Loc.T("Повторить", "Retry");
                        _ffModalStatus.Text = Loc.T("Ошибка: ", "Error: ") + err;
                        ShowToast(Loc.T("Не удалось скачать FFmpeg", "Failed to download FFmpeg"), "error");
                        return;
                    }

                    RefreshFfmpegPaths();
                    UpdateFfmpegHint(null);
                    ProbeNvencAsync();
                    CloseModal(_ffOverlay, _ffCard);
                    ShowToast(Loc.T("FFmpeg установлен и готов к работе ✓", "FFmpeg installed and ready ✓"), "ok");
                    _status.Text = Loc.T("FFmpeg установлен — можно нарезать видео!", "FFmpeg installed — ready to slice!");

                    string[] queued = _pendingAddPaths;
                    _pendingAddPaths = null;
                    if (queued != null && queued.Length > 0) AddFilesAsync(queued);
                }));
            });
        }

        static void AnimateDropTile(double toY, int ms)
        {
            TranslateTransform tt = (TranslateTransform)_dropTile.RenderTransform;
            tt.BeginAnimation(TranslateTransform.YProperty, MakeEase(null, toY, ms));
        }

        static void SetDragVisual(bool active)
        {
            if (_dragActive == active) return;
            _dragActive = active;
            ScaleTransform sc = (ScaleTransform)_drop.RenderTransform;
            if (active)
            {
                _drop.Background = DropBgDrag;
                _dropRect.Stroke = DropStrokeDrag;
                _dropTitle.Text = Loc.T("Отпусти, чтобы добавить", "Drop to add");
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeSpring(null, 1.018, 220, 0.4));
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeSpring(null, 1.018, 220, 0.4));
                AnimateDropTile(-5, 220);
            }
            else
            {
                _drop.Background = DropBgIdle;
                _dropRect.Stroke = DropStrokeIdle;
                _dropTitle.Text = Loc.T("Перетащи видео или папку", "Drop videos or a folder");
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeSpring(null, 1.0, 260, 0.35));
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeSpring(null, 1.0, 260, 0.35));
                AnimateDropTile(0, 240);
            }
        }

        static void SetSpinner(bool active)
        {
            RotateTransform rt = (RotateTransform)_spinner.RenderTransform;
            if (active)
            {
                _spinner.Visibility = Visibility.Visible;
                DoubleAnimation spin = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromMilliseconds(850)));
                spin.RepeatBehavior = RepeatBehavior.Forever;
                rt.BeginAnimation(RotateTransform.AngleProperty, spin);
            }
            else
            {
                rt.BeginAnimation(RotateTransform.AngleProperty, null);
                _spinner.Visibility = Visibility.Collapsed;
            }
        }

        static void SetBar(double val, bool instant)
        {
            val = Math.Max(0, Math.Min(100, val));
            if (instant)
            {
                _bar.BeginAnimation(RangeBase.ValueProperty, null);
                _bar.Value = val;
                _lastBarTarget = val;
            }
            else if (Math.Abs(val - _lastBarTarget) >= 0.15)
            {
                _lastBarTarget = val;
                _bar.BeginAnimation(RangeBase.ValueProperty, MakeEase(null, val, 240));
            }

            if (_win != null && _win.TaskbarItemInfo != null)
            {
                if (_running)
                {
                    _win.TaskbarItemInfo.ProgressState = TaskbarItemProgressState.Normal;
                    _win.TaskbarItemInfo.ProgressValue = val / 100.0;
                }
                else
                {
                    _win.TaskbarItemInfo.ProgressState = TaskbarItemProgressState.None;
                    _win.TaskbarItemInfo.ProgressValue = 0;
                }
            }
        }

        static void ShowToast(string text, string kind)
        {
            _toastTimer.Stop();
            _toastText.Text = text;
            if (kind == "ok") { _toastIcon.Text = "\uE73E"; _toastIcon.Foreground = BrushGreen; }
            else if (kind == "error") { _toastIcon.Text = "\uE783"; _toastIcon.Foreground = BrushRed; }
            else if (kind == "warn") { _toastIcon.Text = "\uE7BA"; _toastIcon.Foreground = BrushAmber; }
            else { _toastIcon.Text = "\uE946"; _toastIcon.Foreground = BrushBlue; }

            _toast.Tag = "open";
            _toast.BeginAnimation(UIElement.OpacityProperty, null);
            _toast.Visibility = Visibility.Visible;
            _toast.BeginAnimation(UIElement.OpacityProperty, MakeEase(null, 1, 180));
            TranslateTransform tt = (TranslateTransform)_toast.RenderTransform;
            tt.BeginAnimation(TranslateTransform.YProperty, MakeSpring(-14, 6, 300, 0.45));
            _toastTimer.Start();
        }

        static void HideToast()
        {
            _toast.Tag = "closed";
            DoubleAnimation a = MakeEaseIn(null, 0, 190);
            a.Completed += delegate
            {
                if (string.Equals(_toast.Tag as string, "closed", StringComparison.Ordinal))
                    _toast.Visibility = Visibility.Collapsed;
            };
            _toast.BeginAnimation(UIElement.OpacityProperty, a);
            TranslateTransform tt = (TranslateTransform)_toast.RenderTransform;
            tt.BeginAnimation(TranslateTransform.YProperty, MakeEaseIn(null, -12, 190));
        }

        static void ApplyTopmost(bool on, bool notify)
        {
            _win.Topmost = on;
            if (_btnZoom != null) _btnZoom.Tag = on ? "pinned" : null;
            if (on)
            {
                _pinBadge.Tag = "open";
                _pinBadge.BeginAnimation(UIElement.OpacityProperty, null);
                _pinBadge.Visibility = Visibility.Visible;
                _pinBadge.BeginAnimation(UIElement.OpacityProperty, MakeEase(0, 1, 200));
            }
            else if (_pinBadge.Visibility == Visibility.Visible)
            {
                _pinBadge.Tag = "closed";
                DoubleAnimation a = MakeEaseIn(null, 0, 150);
                a.Completed += delegate
                {
                    if (string.Equals(_pinBadge.Tag as string, "closed", StringComparison.Ordinal))
                        _pinBadge.Visibility = Visibility.Collapsed;
                };
                _pinBadge.BeginAnimation(UIElement.OpacityProperty, a);
            }
            if (notify)
                ShowToast(on ? Loc.T("Окно закреплено поверх всех окон", "Window pinned always on top")
                             : Loc.T("Окно откреплено", "Window unpinned"), "info");
        }

        static void ShowOpenOutButton(bool show)
        {
            if (show && !string.IsNullOrEmpty(_lastOutDir) && Directory.Exists(_lastOutDir))
            {
                if (_btnOpenOut.Visibility != Visibility.Visible)
                {
                    _btnOpenOut.Visibility = Visibility.Visible;
                    ScaleTransform sc = (ScaleTransform)_btnOpenOut.RenderTransform;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeSpring(0.65, 1, 320, 0.5));
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeSpring(0.65, 1, 320, 0.5));
                }
            }
            else
            {
                _btnOpenOut.Visibility = Visibility.Collapsed;
            }
        }

        static void UpdateFfmpegHint(bool? hasNvenc)
        {
            _hasNvenc = hasNvenc;
            if (string.IsNullOrEmpty(_ffmpeg) || string.IsNullOrEmpty(_ffprobe))
            {
                _ffHint.Text = Loc.T("FFmpeg не найден", "FFmpeg not found");
                _ffHint.Foreground = BrushRed;
                _ffHint.Opacity = 0.9;
                if (_btnGetFf != null) _btnGetFf.Visibility = Visibility.Visible;
                return;
            }
            if (_btnGetFf != null) _btnGetFf.Visibility = Visibility.Collapsed;
            bool isLocal = _ffmpeg.StartsWith(AppDomain.CurrentDomain.BaseDirectory, StringComparison.OrdinalIgnoreCase) ||
                           _ffmpeg.StartsWith(FfmpegHelper.AppBinDir, StringComparison.OrdinalIgnoreCase);
            string where = isLocal ? Loc.T("локально", "local") : Loc.T("в системе", "system");
            string gpuInfo = hasNvenc.HasValue
                ? (hasNvenc.Value ? Loc.T(" · NVENC готов", " · NVENC ready") : Loc.T(" · только CPU", " · CPU only"))
                : "";
            _ffHint.Text = "FFmpeg (" + where + ")" + gpuInfo;
            _ffHint.Foreground = Brushes.White;
            _ffHint.Opacity = 0.45;
        }

        static void ProbeNvencAsync()
        {
            if (string.IsNullOrEmpty(_ffmpeg)) return;
            Task.Run(delegate
            {
                int code;
                string txt = RunCapture(_ffmpeg, "-hide_banner -encoders", 6000, out code);
                bool hasNvenc = code == 0 && txt != null && txt.IndexOf("h264_nvenc", StringComparison.OrdinalIgnoreCase) >= 0;
                _win.Dispatcher.BeginInvoke(new Action(delegate { UpdateFfmpegHint(hasNvenc); }));
            });
        }

        static void TrackActiveUpdateReq(HttpWebRequest req)
        {
            lock (_updReqLock) { _activeUpdReq = req; }
        }

        static void AbortActiveUpdateReq()
        {
            HttpWebRequest req;
            lock (_updReqLock) { req = _activeUpdReq; }
            if (req != null) { try { req.Abort(); } catch { } }
        }

        static void ResetUpdateButtonAfterDelay()
        {
            if (_updBtnResetTimer != null) _updBtnResetTimer.Stop();
            _updBtnResetTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
            _updBtnResetTimer.Tick += delegate
            {
                _updBtnResetTimer.Stop();
                if (!_updateBusy && !_downloadingUpd && string.IsNullOrEmpty(_availableUpdateVer))
                    _btnUpdate.Content = Loc.T("Обновления", "Updates");
            };
            _updBtnResetTimer.Start();
        }

        static void RefreshUpdateModalTexts()
        {
            if (string.IsNullOrEmpty(_availableUpdateVer)) return;
            _updModalTitle.Text = Loc.T("Доступна версия SliceIt " + _availableUpdateVer, "SliceIt " + _availableUpdateVer + " is available");
            string sizePart = _availableSetupSize > 0
                ? string.Format(" · ~{0:N0} {1}", Math.Max(1, _availableSetupSize / 1024), Loc.T("КБ", "KB"))
                : "";
            _updModalMeta.Text = Loc.T("Текущая: v", "Current: v") + UpdateConfig.CurrentVersion +
                                 " → v" + _availableUpdateVer + sizePart;

            List<string> notes = (Loc.IsEn && _availableNotesEn.Count > 0) ? _availableNotesEn : _availableNotesRu;
            if (notes.Count > 0)
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < notes.Count; i++)
                {
                    if (i > 0) sb.Append("\n");
                    sb.Append("— ").Append(notes[i]);
                }
                _updModalNotes.Text = sb.ToString();
            }
            else
            {
                _updModalNotes.Text = Loc.T("— Новая версия SliceIt готова к установке без потери настроек и файлов.",
                                            "— A new SliceIt release is ready to install while keeping your settings and files intact.");
            }

            if (!_downloadingUpd)
            {
                bool hasErr = _updModalErr.Visibility == Visibility.Visible && !string.IsNullOrEmpty(_updModalErr.Text);
                _updGoBtn.Content = hasErr
                    ? Loc.T("Повторить", "Retry")
                    : Loc.T("Обновить до " + _availableUpdateVer, "Update to " + _availableUpdateVer);
                _updCancelBtn.Content = Loc.T("Позже", "Later");
            }
            else
            {
                _updGoBtn.Content = Loc.T("Загрузка…", "Downloading…");
                _updCancelBtn.Content = Loc.T("Отмена", "Cancel");
            }
        }

        static void OpenUpdateModal()
        {
            if (_running) return;
            _updModalProgWrap.Visibility = Visibility.Collapsed;
            _updModalBar.BeginAnimation(RangeBase.ValueProperty, null);
            _updModalBar.Value = 0;
            _updModalStatus.Text = "";
            _updModalErr.Text = "";
            _updModalErr.Visibility = Visibility.Collapsed;
            _updGoBtn.IsEnabled = true;
            _updCancelBtn.IsEnabled = true;
            RefreshUpdateModalTexts();
            OpenModal(_updOverlay, _updCard);
        }

        static List<string> ExtractStringList(Dictionary<string, object> d, string key)
        {
            List<string> res = new List<string>();
            if (d == null || !d.ContainsKey(key) || d[key] == null) return res;
            object[] arr = d[key] as object[];
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                    if (arr[i] != null) res.Add(Convert.ToString(arr[i]));
                return res;
            }
            System.Collections.ArrayList al = d[key] as System.Collections.ArrayList;
            if (al != null)
            {
                for (int i = 0; i < al.Count; i++)
                    if (al[i] != null) res.Add(Convert.ToString(al[i]));
            }
            return res;
        }

        static void CheckUpdatesAsync(bool silent)
        {
            if (_updateBusy || _downloadingUpd) return;
            if (!string.IsNullOrEmpty(_availableUpdateVer) && !silent)
            {
                OpenUpdateModal();
                return;
            }
            if (!UpdateConfig.IsOnlineConfigured)
            {
                if (!silent) ShowToast(Loc.T("Установлена версия " + UpdateConfig.CurrentVersion, "Installed version " + UpdateConfig.CurrentVersion), "info");
                return;
            }

            if (_updBtnResetTimer != null) _updBtnResetTimer.Stop();
            _updateBusy = true;
            if (!silent)
            {
                _btnUpdate.IsEnabled = false;
                _btnUpdate.Content = Loc.T("Проверка…", "Checking…");
            }

            Task.Run(delegate
            {
                string latestVer = null;
                string setupUrl = null;
                string setupSha = null;
                long setupSize = 0;
                long filesTotalSize = 0;
                List<string> notesRu = new List<string>();
                List<string> notesEn = new List<string>();
                string err = null;
                bool manifestInvalid = false;

                try
                {
                    string raw = UpdateConfig.FetchTextNoCache(UpdateConfig.ManifestUrl, 8000, TrackActiveUpdateReq);
                    JavaScriptSerializer js = new JavaScriptSerializer();
                    Dictionary<string, object> d = js.Deserialize<Dictionary<string, object>>(raw);
                    if (d == null || !d.ContainsKey("version") || d["version"] == null)
                    {
                        err = Loc.T("Пустой манифест обновлений", "Empty update manifest");
                    }
                    else
                    {
                        latestVer = Convert.ToString(d["version"]).Trim();
                        if (d.ContainsKey("installerUrl") && d["installerUrl"] != null) setupUrl = Convert.ToString(d["installerUrl"]).Trim();
                        if (d.ContainsKey("installerSha256") && d["installerSha256"] != null) setupSha = Convert.ToString(d["installerSha256"]).Trim();
                        if (d.ContainsKey("installerSize") && d["installerSize"] != null) long.TryParse(Convert.ToString(d["installerSize"]), out setupSize);
                        notesRu = ExtractStringList(d, "notes");
                        notesEn = ExtractStringList(d, "notes_en");

                        // Strict 3-way manifest consistency check (never allow mixed-version URLs!)
                        if (UpdateConfig.CompareVersions(latestVer, UpdateConfig.CurrentVersion) > 0)
                        {
                            if (!UpdateConfig.UrlMatchesVersionTag(setupUrl, latestVer) || !UpdateConfig.IsValidSha256(setupSha))
                            {
                                manifestInvalid = true;
                                err = Loc.T("Манифест повреждён: ссылка установщика или SHA-256 не совпадает с версией v" + latestVer,
                                            "Invalid manifest: installer URL tag or SHA-256 does not match v" + latestVer);
                            }
                            else if (d.ContainsKey("files") && d["files"] != null)
                            {
                                System.Collections.IEnumerable flist = d["files"] as System.Collections.IEnumerable;
                                if (flist != null)
                                {
                                    foreach (object item in flist)
                                    {
                                        Dictionary<string, object> fd = item as Dictionary<string, object>;
                                        if (fd == null) continue;
                                        string furl = fd.ContainsKey("url") && fd["url"] != null ? Convert.ToString(fd["url"]) : "";
                                        string fsha = fd.ContainsKey("sha256") && fd["sha256"] != null ? Convert.ToString(fd["sha256"]) : "";
                                        long fsz = 0;
                                        if (fd.ContainsKey("size") && fd["size"] != null) long.TryParse(Convert.ToString(fd["size"]), out fsz);
                                        filesTotalSize += Math.Max(0, fsz);
                                        if (!UpdateConfig.UrlMatchesVersionTag(furl, latestVer) || !UpdateConfig.IsValidSha256(fsha))
                                        {
                                            manifestInvalid = true;
                                            err = Loc.T("Манифест повреждён: смешаны теги версий в списке файлов",
                                                        "Invalid manifest: mixed version tags detected in files list");
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch (WebException)
                {
                    err = Loc.T("Нет связи с сервером обновлений", "Could not reach update server");
                }
                catch (Exception ex)
                {
                    err = ex.Message;
                }

                _win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    _updateBusy = false;
                    _btnUpdate.IsEnabled = !_running;
                    if (err != null || string.IsNullOrEmpty(latestVer))
                    {
                        _btnUpdate.Content = Loc.T("Обновления", "Updates");
                        if (!silent)
                            ShowToast(manifestInvalid ? err : Loc.T("Не удалось проверить обновления: ", "Update check failed: ") + (err ?? ""), "warn");
                        return;
                    }
                    if (UpdateConfig.CompareVersions(latestVer, UpdateConfig.CurrentVersion) > 0)
                    {
                        _availableUpdateVer = latestVer;
                        _availableSetupUrl = setupUrl;
                        _availableSetupSha256 = setupSha;
                        _availableSetupSize = setupSize;
                        _availableFilesTotalSize = filesTotalSize;
                        _availableNotesRu = notesRu;
                        _availableNotesEn = notesEn;
                        _btnUpdate.Content = Loc.T("Обновить до " + latestVer, "Update to " + latestVer);
                        if (!silent) OpenUpdateModal();
                        else ShowToast(Loc.T("Доступна новая версия SliceIt " + latestVer + "!", "New SliceIt " + latestVer + " is available!"), "ok");
                    }
                    else
                    {
                        _availableUpdateVer = null;
                        if (!silent)
                        {
                            _btnUpdate.Content = Loc.T("✓ Версия " + UpdateConfig.CurrentVersion + " актуальна",
                                                       "✓ v" + UpdateConfig.CurrentVersion + " up to date");
                            ShowToast(Loc.T("Установлена последняя версия " + UpdateConfig.CurrentVersion + " ✓",
                                            "You're on the latest version " + UpdateConfig.CurrentVersion + " ✓"), "ok");
                            ResetUpdateButtonAfterDelay();
                        }
                        else
                        {
                            _btnUpdate.Content = Loc.T("Обновления", "Updates");
                        }
                    }
                }));
            });
        }

        static void StartUpdateDownload()
        {
            if (_downloadingUpd || _running || string.IsNullOrEmpty(_availableUpdateVer)) return;

            string targetVer = _availableUpdateVer;
            string setupUrl = _availableSetupUrl;
            string expectedSha = _availableSetupSha256;
            long expectedSize = _availableSetupSize;
            long requiredBytes = Math.Max(5L * 1024 * 1024, (long)Math.Ceiling(2.5 * (Math.Max(0, expectedSize) + Math.Max(0, _availableFilesTotalSize))));
            string installDir = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);

            // Re-verify strict manifest invariants right before download
            if (!UpdateConfig.UrlMatchesVersionTag(setupUrl, targetVer) || !UpdateConfig.IsValidSha256(expectedSha))
            {
                _updModalErr.Text = Loc.T("Ошибка безопасности: URL или SHA-256 не соответствуют версии v" + targetVer,
                                          "Security error: URL tag or SHA-256 mismatch for v" + targetVer);
                _updModalErr.Visibility = Visibility.Visible;
                RefreshUpdateModalTexts();
                return;
            }

            long availTemp, availInstall;
            if (!UpdateConfig.HasEnoughFreeSpace(UpdateConfig.UpdatesTempRoot, requiredBytes, out availTemp) ||
                !UpdateConfig.HasEnoughFreeSpace(installDir, requiredBytes, out availInstall))
            {
                _updModalErr.Text = Loc.T("Недостаточно свободного места на диске для безопасного обновления.",
                                          "Not enough free disk space for a safe update.");
                _updModalErr.Visibility = Visibility.Visible;
                RefreshUpdateModalTexts();
                return;
            }

            _downloadingUpd = true;
            _cancelUpdDl = false;
            _updModalErr.Text = "";
            _updModalErr.Visibility = Visibility.Collapsed;
            _updModalProgWrap.Visibility = Visibility.Visible;
            _updModalBar.BeginAnimation(RangeBase.ValueProperty, null);
            _updModalBar.Value = 0;
            _updModalStatus.Text = Loc.T("Подготовка изолированной папки…", "Preparing isolated update folder…");
            _updGoBtn.IsEnabled = false;
            _updCancelBtn.IsEnabled = true;
            _btnUpdate.IsEnabled = false;
            RefreshUpdateModalTexts();

            string langCode = Loc.Code;
            int myPid = Process.GetCurrentProcess().Id;

            Task.Run(delegate
            {
                string workDir = System.IO.Path.Combine(
                    UpdateConfig.UpdatesTempRoot,
                    "v" + targetVer + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
                string partPath = System.IO.Path.Combine(workDir, "SliceItSetup." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part");
                string setupPath = System.IO.Path.Combine(workDir, "SliceItSetup.exe");
                string err = null;
                bool cancelled = false;

                try
                {
                    UpdateConfig.CleanupOldUpdateDirs(UpdateConfig.UpdatesTempRoot, workDir);
                    Directory.CreateDirectory(workDir);
                    UpdateConfig.EnableTls12();

                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(setupUrl);
                    req.Method = "GET";
                    req.Timeout = 15000;
                    req.ReadWriteTimeout = 30000;
                    req.AllowAutoRedirect = true;
                    req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                    req.Headers.Add("Cache-Control", "no-cache, no-store, max-age=0");
                    req.Headers.Add("Pragma", "no-cache");
                    req.UserAgent = "SliceIt/" + UpdateConfig.CurrentVersion;
                    TrackActiveUpdateReq(req);

                    Stopwatch sw = Stopwatch.StartNew();
                    long lastUiMs = -200;

                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream rs = resp.GetResponseStream())
                    using (FileStream fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 256 * 1024))
                    {
                        long total = resp.ContentLength > 0 ? resp.ContentLength : expectedSize;
                        byte[] buf = new byte[64 * 1024];
                        long got = 0;
                        int n;
                        while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (_cancelUpdDl) { cancelled = true; break; }
                            fs.Write(buf, 0, n);
                            got += n;
                            long nowMs = sw.ElapsedMilliseconds;
                            if (nowMs - lastUiMs >= 120)
                            {
                                lastUiMs = nowMs;
                                double pct = total > 0 ? Math.Min(96.0, got * 96.0 / total) : 50.0;
                                long gotKb = got / 1024;
                                long totKb = total > 0 ? total / 1024 : 0;
                                _win.Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    _updModalBar.Value = pct;
                                    _updModalStatus.Text = totKb > 0
                                        ? string.Format(Loc.T("Скачиваю SliceItSetup.exe… {0:N0}% ({1:N0} / {2:N0} КБ)",
                                                              "Downloading SliceItSetup.exe… {0:N0}% ({1:N0} / {2:N0} KB)"), pct, gotKb, totKb)
                                        : string.Format(Loc.T("Скачиваю SliceItSetup.exe… {0:N0} КБ", "Downloading SliceItSetup.exe… {0:N0} KB"), gotKb);
                                }));
                            }
                        }
                    }

                    TrackActiveUpdateReq(null);
                    if (_cancelUpdDl) cancelled = true;
                    if (!cancelled)
                    {
                        _win.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _updModalBar.Value = 98;
                            _updModalStatus.Text = Loc.T("Проверяю SHA-256 и целостность…", "Verifying SHA-256 integrity…");
                        }));

                        long actualSize = new FileInfo(partPath).Length;
                        if (expectedSize > 0 && actualSize != expectedSize)
                            throw new InvalidDataException(Loc.T("Размер файла не совпадает с манифестом", "Downloaded size does not match manifest"));

                        string gotSha = UpdateConfig.ComputeSha256(partPath);
                        if (!string.Equals(gotSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException(Loc.T("Не совпал SHA-256 — файл повреждён или подменён", "SHA-256 mismatch — file is corrupted or tampered"));

                        if (File.Exists(setupPath)) File.Delete(setupPath);
                        File.Move(partPath, setupPath);
                    }
                }
                catch (WebException)
                {
                    if (_cancelUpdDl) cancelled = true;
                    else err = Loc.T("Обрыв сети при скачивании обновления", "Network error while downloading update");
                }
                catch (Exception ex)
                {
                    if (_cancelUpdDl) cancelled = true;
                    else err = ex.Message;
                }
                finally
                {
                    TrackActiveUpdateReq(null);
                    try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
                    if (cancelled || err != null)
                    {
                        try { if (Directory.Exists(workDir)) Directory.Delete(workDir, true); } catch { }
                    }
                }

                _win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    _downloadingUpd = false;
                    _btnUpdate.IsEnabled = !_running;
                    if (cancelled)
                    {
                        _updModalProgWrap.Visibility = Visibility.Collapsed;
                        _updModalErr.Text = Loc.T("Загрузка отменена.", "Download cancelled.");
                        _updModalErr.Visibility = Visibility.Visible;
                        _updGoBtn.IsEnabled = true;
                        _updCancelBtn.IsEnabled = true;
                        RefreshUpdateModalTexts();
                        return;
                    }
                    if (err != null)
                    {
                        _updModalProgWrap.Visibility = Visibility.Collapsed;
                        _updModalErr.Text = err;
                        _updModalErr.Visibility = Visibility.Visible;
                        _updGoBtn.IsEnabled = true;
                        _updCancelBtn.IsEnabled = true;
                        RefreshUpdateModalTexts();
                        return;
                    }

                    try
                    {
                        _updModalBar.Value = 100;
                        _updModalStatus.Text = Loc.T("Запускаю установщик v" + targetVer + "…", "Launching v" + targetVer + " updater…");
                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = setupPath;
                        psi.Arguments = string.Format(
                            "--update --dir \"{0}\" --pid {1} --target-ver \"{2}\" --lang \"{3}\"",
                            (installDir ?? "").TrimEnd('\\'), myPid, targetVer, langCode);
                        psi.WorkingDirectory = workDir;
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                        _funnel.AnimateClose();
                    }
                    catch (Exception ex)
                    {
                        _updModalProgWrap.Visibility = Visibility.Collapsed;
                        _updModalErr.Text = Loc.T("Не удалось запустить установщик: ", "Failed to launch updater: ") + ex.Message;
                        _updModalErr.Visibility = Visibility.Visible;
                        _updGoBtn.IsEnabled = true;
                        _updCancelBtn.IsEnabled = true;
                        RefreshUpdateModalTexts();
                    }
                }));
            });
        }

        // ---------- Keyboard & List Events ----------
        static void OnPreviewKeyDown(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (_updOverlay.Visibility == Visibility.Visible) { if (!_downloadingUpd) CloseModal(_updOverlay, _updCard); e.Handled = true; }
                else if (_ffOverlay.Visibility == Visibility.Visible) { if (!_downloadingFf) { _pendingAddPaths = null; CloseModal(_ffOverlay, _ffCard); } e.Handled = true; }
                else if (_unOverlay.Visibility == Visibility.Visible) { CloseModal(_unOverlay, _unCard); e.Handled = true; }
                else if (_diskOverlay.Visibility == Visibility.Visible) { CloseModal(_diskOverlay, _diskCard); e.Handled = true; }
                else if (_pkOverlay.Visibility == Visibility.Visible)
                {
                    if (_pkNewRow.Visibility == Visibility.Visible) _pkNewRow.Visibility = Visibility.Collapsed;
                    else PickClose();
                    e.Handled = true;
                }
                return;
            }

            if (AnyModalOpen()) return;

            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (e.Key == Key.O && !_running && !_adding) { PickFiles(); e.Handled = true; }
                else if (e.Key == Key.V && !_running && !_adding && !(Keyboard.FocusedElement is TextBoxBase))
                {
                    TryPasteFilesFromClipboard();
                    e.Handled = true;
                }
                else if (e.Key == Key.Enter)
                {
                    if (_btnGo.IsEnabled)
                    {
                        BtnGoClick(_btnGo, new RoutedEventArgs());
                        e.Handled = true;
                    }
                    else if (!_running && !_adding && _items.Count > 0 && !GetLimitBytes().HasValue)
                    {
                        ShakeElement(_txtMax);
                        ShowToast(Loc.T("Размер части должен быть от 0.05 до 1000 ГБ", "Part size must be between 0.05 and 1000 GB"), "warn");
                        e.Handled = true;
                    }
                }
            }
        }

        static void TryPasteFilesFromClipboard()
        {
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    StringCollection col = Clipboard.GetFileDropList();
                    if (col != null && col.Count > 0)
                    {
                        string[] paths = new string[col.Count];
                        col.CopyTo(paths, 0);
                        AddFilesAsync(paths);
                        return;
                    }
                }
                if (Clipboard.ContainsText())
                {
                    string raw = (Clipboard.GetText() ?? "").Trim();
                    string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    List<string> paths = new List<string>();
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string p = lines[i].Trim().Trim('"');
                        if (File.Exists(p) || Directory.Exists(p)) paths.Add(p);
                    }
                    if (paths.Count > 0) AddFilesAsync(paths.ToArray());
                }
            }
            catch { }
        }

        static void OnListButtonClick(object sender, RoutedEventArgs e)
        {
            if (_running || _adding) return;
            DependencyObject src = e.OriginalSource as DependencyObject;
            Button btn = FindParent<Button>(src);
            if (btn != null && string.Equals(Convert.ToString(btn.Tag), "remove", StringComparison.Ordinal))
            {
                VideoItem it = btn.DataContext as VideoItem;
                if (it != null)
                {
                    _items.Remove(it);
                    RefreshEmpty();
                    RefreshInfo();
                }
                e.Handled = true;
            }
        }

        static void OnListDoubleClick(object sender, MouseButtonEventArgs e)
        {
            DependencyObject src = e.OriginalSource as DependencyObject;
            if (FindParent<Button>(src) != null) return;
            ListBoxItem row = FindParent<ListBoxItem>(src);
            if (row == null) return;
            VideoItem it = row.DataContext as VideoItem;
            if (it == null) return;

            string target = (!string.IsNullOrEmpty(it.OutputFirstFile) && File.Exists(it.OutputFirstFile))
                ? it.OutputFirstFile
                : it.Path;
            RevealInExplorer(target);
        }

        static void RemoveSelectedItems()
        {
            List<VideoItem> sel = _list.SelectedItems.Cast<VideoItem>().ToList();
            if (sel.Count == 0) return;
            for (int i = 0; i < sel.Count; i++) _items.Remove(sel[i]);
            RefreshEmpty();
            RefreshInfo();
        }

        static T FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null)
            {
                T match = d as T;
                if (match != null) return match;
                d = VisualTreeHelper.GetParent(d);
            }
            return null;
        }

        static void RevealInExplorer(string filePath)
        {
            try
            {
                if (string.IsNullOrEmpty(filePath)) return;
                if (File.Exists(filePath)) Process.Start("explorer.exe", "/select,\"" + filePath + "\"");
                else if (Directory.Exists(filePath)) Process.Start("explorer.exe", "\"" + filePath + "\"");
            }
            catch { }
        }

        static void OpenOutputFolder()
        {
            try
            {
                string dir = _lastOutDir;
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = _outRoot;
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch { }
        }

        // ---------- Formatting & Info ----------
        static void ShowOut()
        {
            _txtOut.Text = string.IsNullOrEmpty(_outRoot)
                ? Loc.T("Рядом с каждым оригиналом", "Next to each original")
                : _outRoot;
        }

        static string FmtTime(double sec)
        {
            TimeSpan ts = TimeSpan.FromSeconds(Math.Max(0, Math.Round(sec)));
            if (ts.TotalHours >= 1.0)
                return string.Format("{0}:{1:D2}:{2:D2}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            return string.Format("{0:D2}:{1:D2}", ts.Minutes, ts.Seconds);
        }

        static string FmtGB(long bytes)
        {
            double tb = 1024.0 * 1024.0 * 1024.0 * 1024.0;
            double gb = 1024.0 * 1024.0 * 1024.0;
            if (bytes >= tb) return string.Format(Loc.T("{0:N1} ТБ", "{0:N1} TB"), bytes / tb);
            return string.Format(Loc.T("{0:N0} ГБ", "{0:N0} GB"), bytes / gb);
        }

        static string FmtSize(long bytes)
        {
            double tb = 1024.0 * 1024.0 * 1024.0 * 1024.0;
            double gb = 1024.0 * 1024.0 * 1024.0;
            double mb = 1024.0 * 1024.0;
            if (bytes >= tb) return string.Format(Loc.T("{0:N2} ТБ", "{0:N2} TB"), bytes / tb);
            if (bytes >= gb) return string.Format(Loc.T("{0:N2} ГБ", "{0:N2} GB"), bytes / gb);
            if (bytes >= mb) return string.Format(Loc.T("{0:N0} МБ", "{0:N0} MB"), Math.Max(1, bytes / mb));
            return string.Format(Loc.T("{0:N0} КБ", "{0:N0} KB"), Math.Max(1, bytes / 1024.0));
        }

        static long? GetLimitBytes()
        {
            string t = (_txtMax.Text ?? "").Trim().Replace(',', '.');
            double v;
            if (double.TryParse(t, NumberStyles.Float, Inv, out v) && v >= 0.05 && v <= 1000.0)
                return (long)(v * 1024.0 * 1024.0 * 1024.0);
            return null;
        }

        static bool IsDone(VideoItem it)
        {
            return it != null && it.Kind == "done";
        }

        static int ItemParts(VideoItem it, long lim)
        {
            int custom = 0;
            int.TryParse((_txtParts.Text ?? "").Trim(), out custom);
            if (custom > 0)
            {
                int minEq = Math.Max(1, (int)Math.Ceiling(it.Size / (lim * 0.96)));
                return Math.Max(minEq, Math.Min(500, custom));
            }
            if (it.Size <= lim) return 1;
            return Math.Max(2, (int)Math.Ceiling(it.Size / (lim * 0.97)));
        }

        static void RefreshEmpty()
        {
            _emptyHint.Visibility = _items.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        static void RefreshChips(bool instant)
        {
            string cur = (_txtMax.Text ?? "").Trim().Replace(',', '.');
            double curVal;
            bool hasVal = double.TryParse(cur, NumberStyles.Float, Inv, out curVal);
            int matchIdx = -1;

            for (int i = 0; i < _chips.Children.Count; i++)
            {
                Button b = _chips.Children[i] as Button;
                if (b == null) continue;
                bool active = hasVal && Math.Abs(Presets[i] - curVal) < 0.001;
                if (active) matchIdx = i;
                b.FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium;
                b.Opacity = active ? 1.0 : 0.72;
            }

            double hostW = _chipsHost.ActualWidth;
            double hostH = _chipsHost.ActualHeight;
            if (hostW <= 0 || _chips.Children.Count == 0) return;

            double slotW = hostW / _chips.Children.Count;
            _chipPill.Width = slotW;
            if (hostH > 0) _chipPill.Height = hostH;
            TranslateTransform tt = (TranslateTransform)_chipPill.RenderTransform;

            if (matchIdx >= 0)
            {
                double targetX = matchIdx * slotW;
                if (instant || _lastChipIdx < 0)
                {
                    tt.BeginAnimation(TranslateTransform.XProperty, null);
                    tt.X = targetX;
                    _chipPill.BeginAnimation(UIElement.OpacityProperty, null);
                    _chipPill.Opacity = 1;
                }
                else
                {
                    tt.BeginAnimation(TranslateTransform.XProperty, MakeSpring(null, targetX, 340, 0.35));
                    _chipPill.BeginAnimation(UIElement.OpacityProperty, MakeEase(null, 1, 160));
                }
            }
            else
            {
                if (instant)
                {
                    _chipPill.BeginAnimation(UIElement.OpacityProperty, null);
                    _chipPill.Opacity = 0;
                }
                else
                {
                    _chipPill.BeginAnimation(UIElement.OpacityProperty, MakeEase(null, 0, 160));
                }
            }
            _lastChipIdx = matchIdx;
        }

        class DriveCheck
        {
            public string Root;
            public string Label;
            public long Need;
            public long Free;
        }

        static double GetSpaceMargin()
        {
            return (_chkGpu.IsChecked == true) ? 1.15 : 1.05;
        }

        static List<DriveCheck> CheckDiskSpace(IEnumerable<VideoItem> list)
        {
            double margin = GetSpaceMargin();
            Dictionary<string, long> byDrive = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            long? lim = GetLimitBytes();
            foreach (VideoItem it in list)
            {
                string dir = !string.IsNullOrEmpty(_outRoot) ? _outRoot : System.IO.Path.GetDirectoryName(it.Path);
                if (string.IsNullOrEmpty(dir)) continue;
                string root;
                try { root = System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(dir)); }
                catch { continue; }
                if (string.IsNullOrEmpty(root)) continue;
                bool willCopy = lim.HasValue && ItemParts(it, lim.Value) <= 1;
                long add = (long)Math.Ceiling(it.Size * (willCopy ? 1.01 : margin));
                if (byDrive.ContainsKey(root)) byDrive[root] += add;
                else byDrive[root] = add;
            }

            List<DriveCheck> res = new List<DriveCheck>();
            foreach (KeyValuePair<string, long> kv in byDrive.OrderBy(x => x.Key))
            {
                try
                {
                    DriveInfo di = new DriveInfo(kv.Key);
                    if (!di.IsReady) continue;
                    res.Add(new DriveCheck
                    {
                        Root = kv.Key,
                        Label = kv.Key.TrimEnd('\\'),
                        Need = kv.Value,
                        Free = di.AvailableFreeSpace
                    });
                }
                catch { }
            }
            return res;
        }

        static void RefreshDiskBar(List<VideoItem> toSplit)
        {
            if (toSplit == null || toSplit.Count == 0)
            {
                _diskRow.Visibility = Visibility.Collapsed;
                return;
            }
            List<DriveCheck> checks = CheckDiskSpace(toSplit);
            if (checks.Count == 0)
            {
                _diskRow.Visibility = Visibility.Collapsed;
                return;
            }

            long twoGB = 2L * 1024L * 1024L * 1024L;
            List<DriveCheck> lack = checks.Where(c => c.Free < c.Need).ToList();
            List<DriveCheck> tight = checks.Where(c => c.Free >= c.Need && (c.Free - c.Need) < twoGB).ToList();

            _diskRow.Visibility = Visibility.Visible;
            if (lack.Count > 0)
            {
                string parts = string.Join(" · ", lack.Select(c =>
                    string.Format(Loc.T("{0} нужно ~{1}, свободно {2} (−{3})", "{0} needs ~{1}, free {2} (−{3})"),
                        c.Label, FmtSize(c.Need), FmtSize(c.Free), FmtSize(c.Need - c.Free))));
                _diskBg.Background = BgRed;
                _diskIcon.Text = "\uE7BA";
                _diskIcon.Foreground = BrushRed;
                _diskText.Foreground = BrushRed;
                _diskText.Text = Loc.T("Мало места: ", "Low space: ") + parts;
            }
            else if (tight.Count > 0)
            {
                string parts = string.Join(" · ", tight.Select(c =>
                    string.Format(Loc.T("{0} останется ~{1} (нужно ~{2} из {3})", "{0} ~{1} left (needs ~{2} of {3})"),
                        c.Label, FmtSize(c.Free - c.Need), FmtSize(c.Need), FmtSize(c.Free))));
                _diskBg.Background = BgAmber;
                _diskIcon.Text = "\uE7BA";
                _diskIcon.Foreground = BrushAmber;
                _diskText.Foreground = BrushAmber;
                _diskText.Text = Loc.T("Впритык: ", "Tight space: ") + parts;
            }
            else
            {
                string parts = string.Join(" · ", checks.Select(c =>
                    string.Format(Loc.T("{0} нужно ~{1} из {2}", "{0} needs ~{1} of {2}"), c.Label, FmtSize(c.Need), FmtSize(c.Free))));
                if (_chkGpu.IsChecked == true) parts += Loc.T(" (оценка GPU)", " (GPU est.)");
                _diskBg.Background = BgGreen;
                _diskIcon.Text = "\uEDA2";
                _diskIcon.Foreground = BrushGreen;
                _diskText.Foreground = BrushGreen;
                _diskText.Text = Loc.T("Места хватает · ", "Enough space · ") + parts;
            }
        }

        static void RefreshInfo()
        {
            RefreshChips(false);
            int n = _items.Count;
            _stSize.Text = n.ToString(Inv);
            long totSize = 0;
            double totDur = 0;
            for (int i = 0; i < n; i++)
            {
                totSize += _items[i].Size;
                totDur += _items[i].Dur;
            }
            _stDur.Text = n > 0 ? FmtSize(totSize) : "—";
            _stTime.Text = n > 0 ? FmtTime(totDur) : "—";

            long? lim = GetLimitBytes();
            int parts = 0;
            bool any = false;
            List<VideoItem> toProcess = new List<VideoItem>();
            for (int i = 0; i < n; i++)
            {
                VideoItem it = _items[i];
                string partsTag = "";
                if (lim.HasValue)
                {
                    int p = ItemParts(it, lim.Value);
                    parts += p;
                    partsTag = p <= 1 ? Loc.T(" · копия", " · copy") : string.Format(Loc.T(" · ~{0} ч.", " · ~{0} parts"), p);
                    if (!IsDone(it))
                    {
                        any = true;
                        toProcess.Add(it);
                    }
                }
                it.Info = string.Format("{0} · {1} · {2}{3}", it.Date, it.SizeText, it.DurText, partsTag);
            }
            _stParts.Text = (n > 0 && lim.HasValue) ? parts.ToString(Inv) : "—";
            _btnGo.IsEnabled = any && !_running && !_adding;
            _btnClear.IsEnabled = n > 0 && !_running && !_adding;
            RefreshDiskBar(toProcess);
        }

        // ---------- Uninstall ----------
        static void OnUninstallClick()
        {
            if (_running || _adding) return;
            string curExe = Assembly.GetExecutingAssembly().Location;
            string curDir = System.IO.Path.GetDirectoryName(curExe);
            string uninstExe = System.IO.Path.Combine(curDir, "Uninstall.exe");

            if (File.Exists(uninstExe))
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(uninstExe, "--uninstall --lang " + Loc.Code);
                    psi.WorkingDirectory = curDir;
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    _win.Close();
                    return;
                }
                catch { }
            }

            _unTargetPath.Text = curExe;
            _unChkCfg.IsChecked = false;
            OpenModal(_unOverlay, _unCard);
        }

        static void RunPortableUninstall()
        {
            try
            {
                string curExe = Assembly.GetExecutingAssembly().Location;
                if (_unChkCfg.IsChecked == true && !string.IsNullOrEmpty(_cfgDir) && Directory.Exists(_cfgDir))
                {
                    try { Directory.Delete(_cfgDir, true); } catch { }
                }
                string cmd = string.Format("/C ping 127.0.0.1 -n 3 > nul & del /f /q \"{0}\"", curExe);
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmd);
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("Не удалось удалить SliceIt:\n", "Failed to remove SliceIt:\n") + ex.Message, "SliceIt", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            _win.Close();
        }

        // ---------- Process & Probing Helpers ----------
        static string QuoteArg(string arg)
        {
            if (string.IsNullOrEmpty(arg)) return "\"\"";
            if (arg.IndexOfAny(new char[] { ' ', '\t', '"', '\n', '\v' }) < 0)
                return arg;
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int bs = 0;
            for (int i = 0; i < arg.Length; i++)
            {
                char c = arg[i];
                if (c == '\\') bs++;
                else if (c == '"') { sb.Append('\\', bs * 2 + 1); sb.Append('"'); bs = 0; }
                else { if (bs > 0) { sb.Append('\\', bs); bs = 0; } sb.Append(c); }
            }
            if (bs > 0) sb.Append('\\', bs * 2);
            sb.Append('"');
            return sb.ToString();
        }

        static string RunCapture(string exe, string args, int timeoutMs, out int exitCode)
        {
            exitCode = -1;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.Arguments = args;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;

                StringBuilder outSb = new StringBuilder();
                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) { lock (outSb) { outSb.AppendLine(e.Data); } }
                    };
                    p.ErrorDataReceived += delegate { };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        try { p.WaitForExit(2000); } catch { }
                        return null;
                    }
                    p.WaitForExit();
                    exitCode = p.ExitCode;
                    lock (outSb) { return outSb.ToString(); }
                }
            }
            catch { return null; }
        }

        static VideoItem ProbeItem(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists || fi.Length <= 0) return null;
                int code;
                string outStr = RunCapture(_ffprobe, "-v error -show_entries format=duration -of csv=p=0 " + QuoteArg(path), 12000, out code);
                if (outStr == null) return null;
                string first = outStr.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                double dv;
                if (first == null || !double.TryParse(first.Trim(), NumberStyles.Float, Inv, out dv) || dv <= 0)
                    return null;

                DateTime dt = fi.CreationTime <= fi.LastWriteTime ? fi.CreationTime : fi.LastWriteTime;
                VideoItem it = new VideoItem();
                it.Path = fi.FullName;
                it.Name = fi.Name;
                it.Size = fi.Length;
                it.SizeText = FmtSize(fi.Length);
                it.DateObj = dt;
                it.Date = dt.ToString("yyyy-MM-dd");
                it.Dur = dv;
                it.DurText = FmtTime(dv);
                it.SetState(Loc.T("В очереди", "Queued"), "", null);
                return it;
            }
            catch { return null; }
        }

        static void CollectVideosSafe(string rootDir, List<string> dest)
        {
            Stack<string> stack = new Stack<string>();
            stack.Push(rootDir);
            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                try
                {
                    foreach (string f in Directory.EnumerateFiles(dir))
                    {
                        try { if (VideoExt.Contains(System.IO.Path.GetExtension(f))) dest.Add(f); }
                        catch { }
                    }
                }
                catch { }
                try
                {
                    foreach (string sub in Directory.EnumerateDirectories(dir))
                    {
                        try
                        {
                            FileAttributes attr = File.GetAttributes(sub);
                            if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                            stack.Push(sub);
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        static void AddFilesAsync(string[] paths)
        {
            if (_running || _adding) return;
            if (string.IsNullOrEmpty(_ffprobe) || string.IsNullOrEmpty(_ffmpeg))
            {
                RefreshFfmpegPaths();
                UpdateFfmpegHint(_hasNvenc);
            }
            if (string.IsNullOrEmpty(_ffprobe) || string.IsNullOrEmpty(_ffmpeg))
            {
                _status.Text = Loc.T("Нужен FFmpeg — нажми «Скачать FFmpeg» в открывшемся окне",
                                     "FFmpeg required — click Download FFmpeg in the dialog");
                OpenFfmpegModal(paths);
                return;
            }

            _adding = true;
            _list.Tag = "busy";
            _btnGo.IsEnabled = false;
            _btnClear.IsEnabled = false;
            SetSpinner(true);
            _status.Text = Loc.T("Сканирую файлы…", "Scanning files…");

            HashSet<string> existing = new HashSet<string>(_items.Select(x => x.Path), StringComparer.OrdinalIgnoreCase);
            int curCount = _items.Count;

            Task.Run(delegate
            {
                List<VideoItem> newItems = new List<VideoItem>();
                int added = 0, over = 0, bad = 0;
                string fatalErr = null;
                try
                {
                    List<string> all = new List<string>();
                    for (int i = 0; i < paths.Length; i++)
                    {
                        string p = paths[i];
                        try
                        {
                            if (Directory.Exists(p)) CollectVideosSafe(p, all);
                            else if (File.Exists(p)) all.Add(p);
                        }
                        catch { }
                    }

                    List<string> candidates = new List<string>();
                    for (int i = 0; i < all.Count; i++)
                    {
                        string p = all[i];
                        if (existing.Add(p)) candidates.Add(p);
                    }

                    int remaining = Math.Max(0, MaxFiles - curCount);
                    if (candidates.Count > remaining)
                    {
                        over = candidates.Count - remaining;
                        candidates = candidates.Take(remaining).ToList();
                    }

                    int totalCand = candidates.Count;
                    int doneCand = 0;
                    object listLock = new object();
                    DateTime lastUi = DateTime.MinValue;

                    if (totalCand > 0)
                    {
                        ParallelOptions po = new ParallelOptions();
                        po.MaxDegreeOfParallelism = Math.Min(4, Math.Max(2, Environment.ProcessorCount));
                        Parallel.ForEach(candidates, po, delegate(string p)
                        {
                            VideoItem it = ProbeItem(p);
                            int d = Interlocked.Increment(ref doneCand);
                            lock (listLock)
                            {
                                if (it != null) { newItems.Add(it); added++; }
                                else bad++;
                                if (totalCand > 3 && (DateTime.Now - lastUi).TotalMilliseconds >= 120)
                                {
                                    lastUi = DateTime.Now;
                                    string progMsg = string.Format(Loc.T("Анализирую видео: {0} из {1}…", "Analyzing videos: {0} of {1}…"), d, totalCand);
                                    _win.Dispatcher.BeginInvoke(new Action(delegate { if (_adding) _status.Text = progMsg; }));
                                }
                            }
                        });
                    }
                }
                catch (Exception ex) { fatalErr = ex.Message; }
                finally
                {
                    _win.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (newItems.Count > 0)
                        {
                            newItems.Sort(delegate(VideoItem a, VideoItem b)
                            {
                                int c = a.DateObj.CompareTo(b.DateObj);
                                return c != 0 ? c : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
                            });
                            for (int i = 0; i < newItems.Count; i++)
                            {
                                VideoItem ni = newItems[i];
                                int pos = _items.Count;
                                for (int j = 0; j < _items.Count; j++)
                                {
                                    int cmp = ni.DateObj.CompareTo(_items[j].DateObj);
                                    if (cmp == 0) cmp = StringComparer.OrdinalIgnoreCase.Compare(ni.Name, _items[j].Name);
                                    if (cmp < 0) { pos = j; break; }
                                }
                                _items.Insert(pos, ni);
                            }
                        }
                        _adding = false;
                        _list.Tag = _running ? "busy" : "idle";
                        SetSpinner(_running);
                        RefreshEmpty();
                        RefreshInfo();

                        if (fatalErr != null)
                        {
                            _status.Text = Loc.T("Ошибка чтения файлов: ", "Error reading files: ") + fatalErr;
                            ShowToast(Loc.T("Ошибка при добавлении файлов", "Error adding files"), "error");
                        }
                        else
                        {
                            string msg = string.Format(Loc.T("Добавлено: {0}, всего в очереди: {1}", "Added: {0}, total in queue: {1}"), added, _items.Count);
                            if (over > 0) msg += Loc.T(" · лимит " + MaxFiles + " (пропущено " + over + ")", " · limit " + MaxFiles + " (skipped " + over + ")");
                            if (bad > 0) msg += Loc.T(" · не видео: " + bad, " · unreadable: " + bad);
                            _status.Text = msg;
                            if (added > 0) ShowToast(Loc.T("Добавлено видео: ", "Videos added: ") + added, "ok");
                            else if (over > 0) ShowToast(Loc.T("Достигнут лимит " + MaxFiles + " файлов", "Limit of " + MaxFiles + " files reached"), "warn");
                            else if (bad > 0) ShowToast(Loc.T("Не удалось прочитать выбранные файлы", "Could not read selected files"), "warn");
                            else ShowToast(Loc.T("Эти видео уже в очереди", "Already in queue"), "info");
                        }
                    }));
                }
            });
        }

        static void PickFiles()
        {
            OpenFileDialog d = new OpenFileDialog();
            d.Multiselect = true;
            d.Filter = Loc.T(
                "Видео|*.mp4;*.mkv;*.mov;*.avi;*.ts;*.m2ts;*.mts;*.webm;*.flv;*.wmv;*.m4v;*.mpg;*.mpeg;*.3gp|Все файлы|*.*",
                "Videos|*.mp4;*.mkv;*.mov;*.avi;*.ts;*.m2ts;*.mts;*.webm;*.flv;*.wmv;*.m4v;*.mpg;*.mpeg;*.3gp|All files|*.*");
            if (d.ShowDialog(_win) == true) AddFilesAsync(d.FileNames);
        }

        static void SetBusy(bool b)
        {
            _running = b;
            _list.Tag = (b || _adding) ? "busy" : "idle";
            SetSpinner(b || _adding);
            _btnCancel.IsEnabled = b;
            _txtMax.IsEnabled = !b;
            _txtParts.IsEnabled = !b;
            _chkGpu.IsEnabled = !b;
            _chkDate.IsEnabled = !b;
            _btnOut.IsEnabled = !b;
            _btnOutReset.IsEnabled = !b;
            _btnClear.IsEnabled = !b && _items.Count > 0;
            _btnUpdate.IsEnabled = !b;
            _btnUninstall.IsEnabled = !b;
            foreach (UIElement el in _chips.Children) el.IsEnabled = !b;
            if (b)
            {
                _btnGo.IsEnabled = false;
                ShowOpenOutButton(false);
            }
        }

        static string GetProgressFilePath(int runId)
        {
            return System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                string.Format("sliceit_progress_{0}_{1}.txt", Process.GetCurrentProcess().Id, runId));
        }

        static void CleanupProgressFile()
        {
            try
            {
                if (_state != null && !string.IsNullOrEmpty(_state.ProgressFile) && File.Exists(_state.ProgressFile))
                    File.Delete(_state.ProgressFile);
            }
            catch { }
        }

        static void WaitActiveCopyCleanup()
        {
            Task t = _activeCopyTask;
            if (t != null && !t.IsCompleted)
            {
                try { t.Wait(1800); } catch { }
            }
            _activeCopyTask = null;
        }

        static void CleanupOut()
        {
            for (int i = 0; i < _currentRunFiles.Count; i++)
            {
                try { if (File.Exists(_currentRunFiles[i])) File.Delete(_currentRunFiles[i]); } catch { }
            }
            _currentRunFiles.Clear();
            if (!string.IsNullOrEmpty(_outDir) && _state != null && !_state.Greedy && Directory.Exists(_outDir))
            {
                try
                {
                    string segPattern = "^" + Regex.Escape(_state.Base) + @"_(\d+)\.[^.]+$";
                    string[] files = Directory.GetFiles(_outDir);
                    for (int i = 0; i < files.Length; i++)
                    {
                        Match m = Regex.Match(System.IO.Path.GetFileName(files[i]), segPattern, RegexOptions.IgnoreCase);
                        int num;
                        if (m.Success && int.TryParse(m.Groups[1].Value, out num) && num >= _state.NextFileNum)
                        {
                            try { File.Delete(files[i]); } catch { }
                        }
                    }
                }
                catch { }
            }
            CleanupProgressFile();
            if (!string.IsNullOrEmpty(_outDir)) DateIcon.DeleteEmptyMetaFolder(_outDir);
            _outDir = null;
            _state = null;
        }

        static int FindNextNumber(string dir, string prefix)
        {
            int maxNum = 0;
            try
            {
                if (!Directory.Exists(dir)) return 1;
                string pattern = "^" + Regex.Escape(prefix) + @"_(\d+)\.[^.]+$";
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    string name = System.IO.Path.GetFileName(files[i]);
                    Match m = Regex.Match(name, pattern, RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        int v;
                        if (int.TryParse(m.Groups[1].Value, out v) && v > maxNum) maxNum = v;
                    }
                }
            }
            catch { }
            return maxNum + 1;
        }

        static void KillProc()
        {
            Process p = _proc;
            _proc = null;
            if (p != null)
            {
                try { if (!p.HasExited) { p.Kill(); p.WaitForExit(3000); } } catch { }
                try { p.Dispose(); } catch { }
            }
        }

        static string GetLastFfmpegError()
        {
            lock (_errLock)
            {
                for (int i = _ffmpegErrLines.Count - 1; i >= 0; i--)
                {
                    string s = (_ffmpegErrLines[i] ?? "").Trim();
                    if (s.Length > 0) return s;
                }
            }
            return null;
        }

        static string GetFfmpegErrorDump()
        {
            lock (_errLock)
            {
                if (_ffmpegErrLines.Count == 0) return null;
                return string.Join("\n", _ffmpegErrLines.ToArray());
            }
        }

        // ---------- Processing Pipeline ----------
        static void BtnGoClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_ffmpeg) || string.IsNullOrEmpty(_ffprobe))
            {
                RefreshFfmpegPaths();
                UpdateFfmpegHint(_hasNvenc);
            }
            if (string.IsNullOrEmpty(_ffmpeg) || string.IsNullOrEmpty(_ffprobe))
            {
                OpenFfmpegModal(null);
                return;
            }
            long? lim = GetLimitBytes();
            if (!lim.HasValue)
            {
                ShakeElement(_txtMax);
                _status.Text = Loc.T("Укажи макс. размер от 0.05 до 1000 ГБ", "Specify max part size from 0.05 to 1000 GB");
                ShowToast(Loc.T("Размер части должен быть от 0.05 до 1000 ГБ", "Part size must be between 0.05 and 1000 GB"), "warn");
                return;
            }

            SaveSettings();

            List<VideoItem> q = new List<VideoItem>();
            long totBytes = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                VideoItem it = _items[i];
                if (IsDone(it)) continue;
                it.Parts = ItemParts(it, lim.Value);
                it.Progress = 0;
                it.SetState(Loc.T("В очереди", "Queued"), "", null);
                q.Add(it);
                totBytes += Math.Max(1, it.Size);
            }
            if (q.Count == 0)
            {
                _status.Text = Loc.T("Нет видео для обработки", "No videos to process");
                return;
            }

            List<DriveCheck> lack = CheckDiskSpace(q).Where(c => c.Free < c.Need).ToList();
            if (lack.Count > 0)
            {
                string msg = string.Join("\n", lack.Select(c =>
                    string.Format(Loc.T("Диск {0} — нужно ~{1}, свободно {2}\n(не хватает примерно {3})",
                                        "Drive {0} — needs ~{1}, free {2}\n(short by about {3})"),
                        c.Label, FmtSize(c.Need), FmtSize(c.Free), FmtSize(c.Need - c.Free))));
                _status.Text = Loc.T("Недостаточно места на диске — обработка не запущена.", "Not enough disk space — processing not started.");
                _diskModalMsg.Text = msg;
                OpenModal(_diskOverlay, _diskCard);
                return;
            }

            _runId++;
            int myRun = _runId;
            _cancelCopy = false;
            _state = null;
            _queue = q;
            _queueTotalBytes = Math.Max(1, totBytes);
            _queueDoneBytes = 0;
            _queueStartedAt = DateTime.Now;
            _qi = -1;
            _lastOutDir = null;
            SetBar(0, true);
            _pct.Text = "0%";
            SetBusy(true);
            NextItem(lim.Value, myRun);
        }

        static void BtnCancelClick(object sender, RoutedEventArgs e)
        {
            if (!_running) return;
            _runId++;
            _cancelCopy = true;
            _timer.Stop();
            KillProc();
            if (_activeCopyTask == null || _activeCopyTask.IsCompleted) CleanupOut();
            else { _state = null; _currentRunFiles.Clear(); _outDir = null; }

            SetBar(0, true);
            _pct.Text = "";
            for (int i = 0; i < _queue.Count; i++)
            {
                VideoItem it = _queue[i];
                if (!IsDone(it) && it.Kind != "error")
                {
                    it.Progress = 0;
                    it.SetState(Loc.T("Отменено", "Cancelled"), "warn", null);
                }
            }
            SetBusy(false);
            RefreshInfo();
            ShowOpenOutButton(!string.IsNullOrEmpty(_lastOutDir));
            _status.Text = Loc.T("Отменено. Оригиналы не тронуты, недоделанные файлы удалены.",
                                 "Cancelled. Originals untouched, unfinished files removed.");
            ShowToast(Loc.T("Обработка отменена", "Processing cancelled"), "warn");
        }

        static void AllDone()
        {
            _timer.Stop();
            CleanupProgressFile();
            _state = null;
            _outDir = null;
            _currentRunFiles.Clear();
            SetBusy(false);
            SetBar(100, false);
            _pct.Text = "100%";

            int ok = _queue.Count(x => IsDone(x));
            int err = _queue.Count(x => x.Kind == "error");
            double secs = (DateTime.Now - _queueStartedAt).TotalSeconds;
            string durStr = secs >= 1.5 ? (Loc.T(" за ", " in ") + FmtTime(secs)) : "";
            _status.Text = string.Format(Loc.T("Готово{0}! Обработано файлов: {1} из {2}", "Done{0}! Processed: {1} of {2}"), durStr, ok, _queue.Count);

            if (ok > 0 && !string.IsNullOrEmpty(_lastOutDir)) ShowOpenOutButton(true);
            RefreshInfo();

            if (ok > 0 && err == 0)
            {
                ShowToast(string.Format(Loc.T("Готово! Обработано: {0}", "Done! Processed: {0}"), ok), "ok");
                try { SystemSounds.Asterisk.Play(); } catch { }
            }
            else if (ok > 0 && err > 0)
            {
                ShowToast(string.Format(Loc.T("Готово: {0}, с ошибкой: {1}", "Done: {0}, errors: {1}"), ok, err), "warn");
                try { SystemSounds.Exclamation.Play(); } catch { }
            }
            else
            {
                ShowToast(Loc.T("Обработка завершилась с ошибками", "Processing finished with errors"), "error");
                if (_win.TaskbarItemInfo != null) _win.TaskbarItemInfo.ProgressState = TaskbarItemProgressState.Error;
            }

            if (!_win.IsActive) Dwm.FlashTaskbar(new WindowInteropHelper(_win).Handle);
        }

        static double ProbeDuration(string path)
        {
            int code;
            string outStr = RunCapture(_ffprobe, "-v error -show_entries format=duration -of csv=p=0 " + QuoteArg(path), 12000, out code);
            if (outStr == null) return 0;
            string first = outStr.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            double dv;
            if (first != null && double.TryParse(first.Trim(), NumberStyles.Float, Inv, out dv) && dv > 0) return dv;
            return 0;
        }

        static double FindKeyframeAtOrBefore(string file, double target)
        {
            if (target <= 0.05) return 0.0;
            double[] lookbacks = new double[] { 15.0, 60.0 };
            for (int l = 0; l < lookbacks.Length; l++)
            {
                double winStart = Math.Max(0.0, target - lookbacks[l]);
                double winLen = lookbacks[l] + 5.0;
                string interval = winStart.ToString("0.000", Inv) + "%+" + winLen.ToString("0.000", Inv);
                int code;
                string args = "-v error -select_streams v:0 -skip_frame nokey -read_intervals " + interval +
                              " -show_entries frame=pts_time -of csv=p=0 " + QuoteArg(file);
                string outStr = RunCapture(_ffprobe, args, 15000, out code);
                if (outStr == null) continue;
                string[] lines = outStr.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                double best = -1;
                for (int i = 0; i < lines.Length; i++)
                {
                    double v;
                    if (double.TryParse(lines[i].Trim(), NumberStyles.Float, Inv, out v))
                        if (v <= target + 0.02 && v > best) best = v;
                }
                if (best >= 0) return best;
            }
            return target;
        }

        static void CopySingleItem(VideoItem it, string targetDir, string baseName, string ext, int startNum, long limit, int runId)
        {
            string dst = System.IO.Path.Combine(targetDir, string.Format("{0}_{1:D3}{2}", baseName, startNum, ext));
            while (File.Exists(dst))
            {
                startNum++;
                dst = System.IO.Path.Combine(targetDir, string.Format("{0}_{1:D3}{2}", baseName, startNum, ext));
            }
            string partDst = dst + ".sliceit." + runId + ".part";

            _currentRunFiles.Clear();
            _currentRunFiles.Add(partDst);
            it.Progress = 0;
            it.SetState(Loc.T("Копирую…", "Copying…"), "work", null);
            _status.Text = string.Format(Loc.T("Файл {0} из {1}: копирую {2}", "File {0} of {1}: copying {2}"), _qi + 1, _queue.Count, it.Name);
            DateTime t0 = DateTime.Now;
            string src = it.Path;
            long total = Math.Max(1, it.Size);
            int qi = _qi;
            int qCount = _queue.Count;
            long doneBefore = _queueDoneBytes;

            _activeCopyTask = Task.Run(delegate
            {
                string err = null;
                bool cancelled = false;
                bool completed = false;
                try
                {
                    byte[] buf = new byte[4 * 1024 * 1024];
                    long copied = 0;
                    DateTime lastUi = DateTime.MinValue;
                    using (FileStream fsIn = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.SequentialScan))
                    using (FileStream fsOut = new FileStream(partDst, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024))
                    {
                        try { if (fsIn.Length > 0) fsOut.SetLength(fsIn.Length); } catch { }
                        int read;
                        while ((read = fsIn.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (_cancelCopy || runId != _runId) { cancelled = true; break; }
                            fsOut.Write(buf, 0, read);
                            copied += read;
                            if ((DateTime.Now - lastUi).TotalMilliseconds >= 140)
                            {
                                lastUi = DateTime.Now;
                                double frac = Math.Min(0.99, (double)copied / total);
                                double elapsed = (DateTime.Now - t0).TotalSeconds;
                                double overallPct = (doneBefore + copied) / (double)_queueTotalBytes * 100.0;
                                string stMsg;
                                if (copied > 0 && elapsed > 0.6)
                                {
                                    double rate = copied / elapsed;
                                    double mbps = rate / (1024.0 * 1024.0);
                                    double eta = (total - copied) / Math.Max(1, rate);
                                    stMsg = string.Format(Loc.T("Файл {0}/{1} · копирую {2:N0}% · {3:N0} МБ/с · ~{4} · {5}",
                                                                "File {0}/{1} · copying {2:N0}% · {3:N0} MB/s · ~{4} · {5}"),
                                        qi + 1, qCount, frac * 100.0, mbps, FmtTime(eta), it.Name);
                                }
                                else
                                {
                                    stMsg = string.Format(Loc.T("Файл {0}/{1} · копирую {2:N0}% · {3}", "File {0}/{1} · copying {2:N0}% · {3}"),
                                        qi + 1, qCount, frac * 100.0, it.Name);
                                }
                                double itemPct = frac * 100.0;
                                _win.Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    if (runId == _runId && !_cancelCopy && _running)
                                    {
                                        it.Progress = itemPct;
                                        SetBar(overallPct, false);
                                        _pct.Text = string.Format("{0:N0}%", overallPct);
                                        _status.Text = stMsg;
                                    }
                                }));
                            }
                        }
                    }
                    if (!cancelled && runId == _runId && !_cancelCopy)
                    {
                        while (File.Exists(dst))
                        {
                            startNum++;
                            dst = System.IO.Path.Combine(targetDir, string.Format("{0}_{1:D3}{2}", baseName, startNum, ext));
                        }
                        File.Move(partDst, dst);
                        completed = true;
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                finally
                {
                    if (!completed)
                    {
                        try { if (File.Exists(partDst)) File.Delete(partDst); } catch { }
                        DateIcon.DeleteEmptyMetaFolder(targetDir);
                    }
                }

                _win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (runId != _runId || _cancelCopy || cancelled) return;
                    _activeCopyTask = null;
                    _currentRunFiles.Clear();
                    _outDir = null;
                    _queueDoneBytes += Math.Max(1, it.Size);

                    if (err != null)
                    {
                        it.Progress = 0;
                        it.SetState(Loc.T("Ошибка", "Error"), "error", err);
                        _status.Text = it.Name + ": " + err;
                        NextItem(limit, runId);
                        return;
                    }
                    it.Progress = 100;
                    it.WasCopied = true;
                    it.DoneCount = 1;
                    it.OutputDir = targetDir;
                    it.OutputFirstFile = dst;
                    _lastOutDir = !string.IsNullOrEmpty(_outRoot) ? _outRoot : targetDir;
                    it.SetState(Loc.T("Скопировано", "Copied"), "done", dst);
                    NextItem(limit, runId);
                }));
            });
        }

        static string SafeBaseName(string raw)
        {
            string s = (raw ?? "").Trim().TrimEnd('.');
            if (string.IsNullOrEmpty(s)) s = "video";
            return s;
        }

        static void NextItem(long limit, int runId)
        {
            if (runId != _runId || _cancelCopy) return;
            _state = null;
            _qi++;
            if (_qi >= _queue.Count) { AllDone(); return; }
            VideoItem it = _queue[_qi];
            _cur = it;
            _file = it.Path;
            _dur = it.Dur;
            _list.ScrollIntoView(it);

            bool useDateFolders = (_chkDate.IsChecked == true);
            string baseName = useDateFolders ? it.Date : SafeBaseName(System.IO.Path.GetFileNameWithoutExtension(it.Path));
            string rootDir = !string.IsNullOrEmpty(_outRoot) ? _outRoot : System.IO.Path.GetDirectoryName(it.Path);

            try
            {
                DriveInfo di = new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(rootDir)));
                double margin = (it.Parts <= 1) ? 1.01 : GetSpaceMargin();
                long needOne = (long)Math.Ceiling(it.Size * margin);
                if (di.IsReady && di.AvailableFreeSpace < needOne)
                {
                    it.SetState(Loc.T("Мало места", "Low space"), "error", null);
                    for (int j = _qi + 1; j < _queue.Count; j++) _queue[j].SetState(Loc.T("Остановлено", "Stopped"), "warn", null);
                    _timer.Stop();
                    SetBusy(false);
                    RefreshInfo();
                    string m = string.Format(
                        Loc.T("Перед обработкой «{0}» на диске {1} осталось {2}, а нужно ~{3}.\nГотовые файлы сохранены, оригиналы не тронуты.",
                              "Before processing \"{0}\", drive {1} has {2} free, while ~{3} is needed.\nCompleted files are saved, originals untouched."),
                        it.Name, di.Name.TrimEnd('\\'), FmtSize(di.AvailableFreeSpace), FmtSize(needOne));
                    _status.Text = Loc.T("Остановлено: недостаточно места на диске.", "Stopped: not enough disk space.");
                    _diskModalMsg.Text = m;
                    OpenModal(_diskOverlay, _diskCard);
                    return;
                }
            }
            catch { }

            string outPath = System.IO.Path.Combine(rootDir, baseName);
            try
            {
                Directory.CreateDirectory(outPath);
                if (useDateFolders) DateIcon.ApplyToFolder(outPath, it.DateObj, Loc.IsEn);
            }
            catch (Exception ex)
            {
                _queueDoneBytes += Math.Max(1, it.Size);
                it.SetState(Loc.T("Ошибка", "Error"), "error", ex.Message);
                _status.Text = it.Name + ": " + ex.Message;
                NextItem(limit, runId);
                return;
            }

            _outDir = outPath;
            _currentRunFiles.Clear();
            int startNum = FindNextNumber(outPath, baseName);

            if (it.Parts <= 1)
            {
                CopySingleItem(it, outPath, baseName, System.IO.Path.GetExtension(it.Path), startNum, limit, runId);
                return;
            }

            int customParts = 0;
            int.TryParse((_txtParts.Text ?? "").Trim(), out customParts);

            SplitState st = new SplitState();
            st.RunId = runId;
            st.Greedy = (customParts <= 0);
            st.Parts = it.Parts;
            st.Try = 0;
            st.Limit = limit;
            st.Gpu = _chkGpu.IsChecked == true;
            st.UseHwAccel = st.Gpu;
            st.Base = baseName;
            st.Ext = System.IO.Path.GetExtension(it.Path);
            st.PartIndex = 0;
            st.NextFileNum = startNum;
            st.Offset = 0.0;
            st.ActualStart = 0.0;
            st.SafeBytes = (long)(limit * 0.97);
            st.PartTry = 0;
            st.CreatedCount = 0;
            _state = st;

            it.Progress = 0;
            it.SetState(Loc.T("Нарезаю…", "Slicing…"), "work", null);
            if (st.Greedy) StartGreedyPartAsync(st);
            else StartSegmentAttempt(st);
        }

        static void FailItem(SplitState st, string msg, string detail)
        {
            _timer.Stop();
            KillProc();
            CleanupOut();
            _queueDoneBytes += Math.Max(1, _cur.Size);
            _cur.Progress = 0;
            _cur.SetState(Loc.T("Ошибка", "Error"), "error", string.IsNullOrEmpty(detail) ? msg : detail);
            _status.Text = _cur.Name + ": " + msg;
            NextItem(st.Limit, st.RunId);
        }

        static void LaunchFfmpeg(List<string> args)
        {
            lock (_errLock) { _ffmpegErrLines.Clear(); }
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = _ffmpeg;
            psi.Arguments = string.Join(" ", args.Select(QuoteArg).ToArray());
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardError = true;
            psi.StandardErrorEncoding = Encoding.UTF8;

            Process p = new Process();
            p.StartInfo = psi;
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    lock (_errLock)
                    {
                        _ffmpegErrLines.Add(e.Data);
                        if (_ffmpegErrLines.Count > 10) _ffmpegErrLines.RemoveAt(0);
                    }
                }
            };
            p.Start();
            p.BeginErrorReadLine();
            _proc = p;
        }

        static void StartGreedyPartAsync(SplitState st)
        {
            if (st.RunId != _runId || _cancelCopy) return;
            if (st.PartIndex >= 500) { FailItem(st, Loc.T("слишком много частей (>500)", "too many parts (>500)"), null); return; }
            st.PartTry++;
            if (st.PartTry > 5) { FailItem(st, Loc.T("не удалось уложиться в лимит размера части", "could not fit part within size limit"), null); return; }

            if (st.PartTry == 1 && !st.Gpu && st.Offset > 0.05)
            {
                string srcFile = _file;
                double offset = st.Offset;
                _status.Text = string.Format(Loc.T("Файл {0}/{1} · ищу ключевой кадр для части {2}…", "File {0}/{1} · finding keyframe for part {2}…"),
                    _qi + 1, _queue.Count, st.PartIndex + 1);
                Task.Run(delegate
                {
                    double kf = FindKeyframeAtOrBefore(srcFile, offset);
                    _win.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (st.RunId != _runId || _cancelCopy || !_running) return;
                        st.ActualStart = kf;
                        LaunchGreedyFfmpeg(st);
                    }));
                });
                return;
            }

            if (st.PartTry == 1) st.ActualStart = st.Offset;
            LaunchGreedyFfmpeg(st);
        }

        static void LaunchGreedyFfmpeg(SplitState st)
        {
            if (st.RunId != _runId || _cancelCopy) return;

            if (st.PartTry == 1)
            {
                while (File.Exists(System.IO.Path.Combine(_outDir, string.Format("{0}_{1:D3}{2}", st.Base, st.NextFileNum, st.Ext))))
                    st.NextFileNum++;
            }

            string partName = string.Format("{0}_{1:D3}{2}", st.Base, st.NextFileNum, st.Ext);
            string partPath = System.IO.Path.Combine(_outDir, partName);
            st.CurrentPartPath = partPath;
            try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
            if (!_currentRunFiles.Contains(partPath)) _currentRunFiles.Add(partPath);

            string pf = GetProgressFilePath(st.RunId);
            try { if (File.Exists(pf)) File.Delete(pf); } catch { }
            st.ProgressFile = pf;

            string ssS = st.ActualStart.ToString("0.000", Inv);
            List<string> args = new List<string>();
            args.AddRange(new string[] { "-y", "-hide_banner", "-loglevel", "error", "-nostdin", "-progress", pf });
            if (st.Gpu && st.UseHwAccel) args.AddRange(new string[] { "-hwaccel", "auto" });
            args.AddRange(new string[] { "-ss", ssS, "-i", _file, "-map", "0", "-ignore_unknown" });
            if (st.Gpu)
                args.AddRange(new string[] { "-c:v", "h264_nvenc", "-preset", "p5", "-cq", "19", "-b:v", "0", "-pix_fmt", "yuv420p", "-c:a", "copy", "-c:s", "copy" });
            else
                args.AddRange(new string[] { "-c", "copy", "-avoid_negative_ts", "make_zero" });
            args.AddRange(new string[] { "-fs", st.SafeBytes.ToString(Inv), partPath });

            try { LaunchFfmpeg(args); }
            catch (Exception ex) { FailItem(st, Loc.T("не удалось запустить ffmpeg: ", "failed to launch ffmpeg: ") + ex.Message, ex.Message); return; }

            if (st.StartedAt == DateTime.MinValue) st.StartedAt = DateTime.Now;
            _cur.SetState(string.Format(Loc.T("Часть {0}…", "Part {0}…"), st.PartIndex + 1), "work", null);
            _status.Text = string.Format(Loc.T("Файл {0}/{1} · часть {2}{3} · {4}", "File {0}/{1} · part {2}{3} · {4}"),
                _qi + 1, _queue.Count, st.PartIndex + 1,
                st.PartTry > 1 ? Loc.T(" (подгоняю размер)", " (adjusting size)") : "", _cur.Name);
            _timer.Start();
        }

        static void StartSegmentAttempt(SplitState st)
        {
            if (st.RunId != _runId || _cancelCopy) return;
            st.Try++;
            if (st.Try > 6) { FailItem(st, Loc.T("не удалось уложиться в лимит размера", "could not fit within size limit"), null); return; }

            for (int i = 0; i < _currentRunFiles.Count; i++)
            {
                try { if (File.Exists(_currentRunFiles[i])) File.Delete(_currentRunFiles[i]); } catch { }
            }
            _currentRunFiles.Clear();

            double seg = Math.Floor(_dur / st.Parts * 100.0) / 100.0 + 0.01;
            string segS = seg.ToString("0.00", Inv);
            string pf = GetProgressFilePath(st.RunId);
            try { if (File.Exists(pf)) File.Delete(pf); } catch { }
            st.ProgressFile = pf;

            List<string> args = new List<string>();
            args.AddRange(new string[] { "-y", "-hide_banner", "-loglevel", "error", "-nostdin", "-progress", pf });
            if (st.Gpu && st.UseHwAccel) args.AddRange(new string[] { "-hwaccel", "auto" });
            args.AddRange(new string[] { "-i", _file, "-map", "0", "-ignore_unknown" });
            if (st.Gpu)
                args.AddRange(new string[] { "-c:v", "h264_nvenc", "-preset", "p5", "-cq", "19", "-b:v", "0", "-pix_fmt", "yuv420p", "-c:a", "copy", "-c:s", "copy", "-force_key_frames", "expr:gte(t,n_forced*" + segS + ")" });
            else
                args.AddRange(new string[] { "-c", "copy" });
            args.AddRange(new string[] { "-f", "segment", "-segment_time", segS, "-segment_start_number", st.NextFileNum.ToString(Inv), "-reset_timestamps", "1", System.IO.Path.Combine(_outDir, st.Base + "_%03d" + st.Ext) });

            try { LaunchFfmpeg(args); }
            catch (Exception ex) { FailItem(st, Loc.T("не удалось запустить ffmpeg: ", "failed to launch ffmpeg: ") + ex.Message, ex.Message); return; }

            st.StartedAt = DateTime.Now;
            _cur.SetState(Loc.T("Нарезаю…", "Slicing…"), "work", null);
            _status.Text = string.Format(Loc.T("Файл {0}/{1}: {2}{3}", "File {0}/{1}: {2}{3}"),
                _qi + 1, _queue.Count, _cur.Name,
                st.Try > 1 ? Loc.T(" (попытка " + st.Try + ": часть вышла больше лимита)", " (retry " + st.Try + ": part exceeded limit)") : "");
            _timer.Start();
        }

        static void TimerTick(object sender, EventArgs e)
        {
            if (_proc == null || _state == null) return;
            SplitState st = _state;
            int n = _queue.Count;

            if (!_proc.HasExited)
            {
                try
                {
                    if (File.Exists(st.ProgressFile))
                    {
                        using (FileStream fs = new FileStream(st.ProgressFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        {
                            long start = Math.Max(0, fs.Length - 700);
                            fs.Seek(start, SeekOrigin.Begin);
                            using (StreamReader sr = new StreamReader(fs))
                            {
                                string txt = sr.ReadToEnd();
                                MatchCollection mc = Regex.Matches(txt, @"out_time_us=(\d+)");
                                if (mc.Count > 0)
                                {
                                    double curPart = double.Parse(mc[mc.Count - 1].Groups[1].Value, Inv) / 1e6;
                                    double cur = st.Greedy ? (st.ActualStart + curPart) : curPart;
                                    double frac = Math.Max(0, Math.Min(0.99, cur / Math.Max(0.1, _dur)));
                                    double overallPct = (_queueDoneBytes + frac * Math.Max(1, _cur.Size)) / (double)_queueTotalBytes * 100.0;
                                    _cur.Progress = frac * 100.0;
                                    SetBar(overallPct, false);
                                    _pct.Text = string.Format("{0:N0}%", overallPct);

                                    double elapsed = (DateTime.Now - st.StartedAt).TotalSeconds;
                                    if (cur > 1.0 && elapsed > 1.5)
                                    {
                                        double speedX = cur / elapsed;
                                        double eta = Math.Max(0, (_dur - cur) / Math.Max(0.01, speedX));
                                        string spd = speedX >= 1.0 ? string.Format("{0:N1}×", speedX) : string.Format("{0:N2}×", speedX);
                                        if (st.Greedy)
                                        {
                                            _status.Text = string.Format(Loc.T("Файл {0}/{1} · часть {2} · {3:N0}% · {4} · ~{5} · {6}",
                                                                               "File {0}/{1} · part {2} · {3:N0}% · {4} · ~{5} · {6}"),
                                                _qi + 1, n, st.PartIndex + 1, frac * 100.0, spd, FmtTime(eta), _cur.Name);
                                        }
                                        else
                                        {
                                            _status.Text = string.Format(Loc.T("Файл {0}/{1} · {2:N0}% · {3} · ~{4} · {5}",
                                                                               "File {0}/{1} · {2:N0}% · {3} · ~{4} · {5}"),
                                                _qi + 1, n, frac * 100.0, spd, FmtTime(eta), _cur.Name);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
                return;
            }

            _timer.Stop();
            int code = _proc.ExitCode;
            try { _proc.WaitForExit(); } catch { }
            try { _proc.Dispose(); } catch { }
            _proc = null;

            if (code != 0)
            {
                if (st.Gpu && st.UseHwAccel)
                {
                    st.UseHwAccel = false;
                    if (st.Greedy) { st.PartTry--; StartGreedyPartAsync(st); }
                    else { st.Try--; StartSegmentAttempt(st); }
                    return;
                }
                string errLine = GetLastFfmpegError() ?? Loc.T("ffmpeg завершился с кодом ", "ffmpeg exited with code ") + code;
                FailItem(st, errLine, GetFfmpegErrorDump());
                return;
            }

            if (st.Greedy)
            {
                FileInfo pfi = new FileInfo(st.CurrentPartPath);
                if (!pfi.Exists || pfi.Length == 0)
                {
                    FailItem(st, Loc.T("ffmpeg не создал файл части", "ffmpeg did not create output part"), GetFfmpegErrorDump());
                    return;
                }
                if (pfi.Length > st.Limit)
                {
                    long overshoot = pfi.Length - st.Limit;
                    long cushion = Math.Max(2L * 1024L * 1024L, (long)(st.Limit * 0.01));
                    long nextSafe = Math.Min((long)(st.SafeBytes * 0.95), st.SafeBytes - overshoot - cushion);
                    if (nextSafe < 1024L * 1024L) nextSafe = (long)(st.Limit * 0.85);
                    st.SafeBytes = nextSafe;
                    StartGreedyPartAsync(st);
                    return;
                }

                if (string.IsNullOrEmpty(st.FirstCreatedFile)) st.FirstCreatedFile = st.CurrentPartPath;

                string partPath = st.CurrentPartPath;
                Task.Run(delegate
                {
                    double pd = ProbeDuration(partPath);
                    _win.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (st.RunId != _runId || _cancelCopy || !_running) return;
                        st.CreatedCount++;
                        double nextOffset = st.ActualStart + pd;
                        if (pd <= 0.1 || nextOffset >= _dur - 0.5 || nextOffset <= st.Offset + 0.25)
                        {
                            CleanupProgressFile();
                            _queueDoneBytes += Math.Max(1, _cur.Size);
                            _cur.Progress = 100;
                            _cur.WasCopied = false;
                            _cur.DoneCount = st.CreatedCount;
                            _cur.OutputDir = _outDir;
                            _cur.OutputFirstFile = st.FirstCreatedFile;
                            _lastOutDir = !string.IsNullOrEmpty(_outRoot) ? _outRoot : _outDir;
                            _cur.SetState(Loc.T("Готово (" + st.CreatedCount + ")", "Done (" + st.CreatedCount + ")"), "done", _outDir);
                            _currentRunFiles.Clear();
                            _outDir = null;
                            _state = null;
                            NextItem(st.Limit, st.RunId);
                            return;
                        }

                        st.Offset = nextOffset;
                        st.PartIndex++;
                        st.NextFileNum++;
                        st.PartTry = 0;
                        st.SafeBytes = Math.Min((long)(st.Limit * 0.97), Math.Max(st.SafeBytes, (long)(st.Limit * 0.95)));
                        StartGreedyPartAsync(st);
                    }));
                });
                return;
            }

            string segPattern = "^" + Regex.Escape(st.Base) + @"_(\d+)\.[^.]+$";
            FileInfo[] files = new DirectoryInfo(_outDir).GetFiles()
                .Where(f =>
                {
                    Match m = Regex.Match(f.Name, segPattern, RegexOptions.IgnoreCase);
                    int num;
                    return m.Success && int.TryParse(m.Groups[1].Value, out num) && num >= st.NextFileNum;
                })
                .OrderBy(f => f.Name)
                .ToArray();
            _currentRunFiles.Clear();
            for (int i = 0; i < files.Length; i++) _currentRunFiles.Add(files[i].FullName);

            bool tooBig = files.Any(f => f.Length > st.Limit);
            if (!tooBig && files.Length > 0)
            {
                CleanupProgressFile();
                _queueDoneBytes += Math.Max(1, _cur.Size);
                _cur.Progress = 100;
                _cur.WasCopied = false;
                _cur.DoneCount = files.Length;
                _cur.OutputDir = _outDir;
                _cur.OutputFirstFile = files[0].FullName;
                _lastOutDir = !string.IsNullOrEmpty(_outRoot) ? _outRoot : _outDir;
                _cur.SetState(Loc.T("Готово (" + files.Length + ")", "Done (" + files.Length + ")"), "done", _outDir);
                _currentRunFiles.Clear();
                _outDir = null;
                _state = null;
                NextItem(st.Limit, st.RunId);
                return;
            }
            st.Parts = (int)Math.Ceiling(st.Parts * 1.15) + 1;
            StartSegmentAttempt(st);
        }

        // ---------- Custom Folder Picker ----------
        static void PickPlaces()
        {
            List<PlaceItem> places = new List<PlaceItem>
            {
                new PlaceItem { Name = Loc.T("Рабочий стол", "Desktop"), Path = Environment.GetFolderPath(Environment.SpecialFolder.Desktop), Icon = "\uE7F4", Sub = "" },
                new PlaceItem { Name = Loc.T("Загрузки", "Downloads"), Path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), Icon = "\uE896", Sub = "" },
                new PlaceItem { Name = Loc.T("Видео", "Videos"), Path = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), Icon = "\uE714", Sub = "" },
                new PlaceItem { Name = Loc.T("Документы", "Documents"), Path = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Icon = "\uE8A5", Sub = "" },
                new PlaceItem { Name = Loc.T("Пользователь", "Home"), Path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Icon = "\uE77B", Sub = "" }
            };
            _pkSide.ItemsSource = places.Where(p => !string.IsNullOrEmpty(p.Path) && Directory.Exists(p.Path)).ToList();

            List<PlaceItem> drives = new List<PlaceItem>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable && d.DriveType != DriveType.Network) continue;
                    string lbl = string.IsNullOrEmpty(d.VolumeLabel) ? Loc.T("Диск", "Drive") : d.VolumeLabel;
                    string ic = d.DriveType == DriveType.Removable ? "\uE88E" : (d.DriveType == DriveType.Network ? "\uE8CE" : "\uEDA2");
                    drives.Add(new PlaceItem
                    {
                        Name = lbl + " (" + d.Name.TrimEnd('\\') + ")",
                        Path = d.RootDirectory.FullName,
                        Icon = ic,
                        Sub = FmtGB(d.AvailableFreeSpace) + Loc.T(" свободно", " free")
                    });
                }
                catch { }
            }
            _pkDrives.ItemsSource = drives;
        }

        static void PickNav(string path)
        {
            List<FolderItem> dirs;
            try
            {
                DirectoryInfo di = new DirectoryInfo(path);
                dirs = di.GetDirectories()
                    .Where(x => (x.Attributes & FileAttributes.Hidden) == 0 && (x.Attributes & FileAttributes.System) == 0)
                    .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(x => new FolderItem { Name = x.Name, Path = x.FullName })
                    .ToList();
                _pickCur = di.FullName;
            }
            catch
            {
                _pkFree.Text = Loc.T("Нет доступа к этой папке", "Access denied");
                _pkFree.Foreground = BrushRed;
                _pkFreeIcon.Foreground = BrushRed;
                return;
            }

            _pkList.ItemsSource = dirs;
            _pkEmpty.Visibility = dirs.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            string[] parts = _pickCur.TrimEnd('\\').Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            _pkPath.Text = string.Join("   ›   ", parts);
            _pkUp.IsEnabled = Directory.GetParent(_pickCur) != null;

            try
            {
                DriveInfo drv = new DriveInfo(System.IO.Path.GetPathRoot(_pickCur));
                long free = drv.AvailableFreeSpace;
                long need = 0;
                for (int i = 0; i < _items.Count; i++)
                {
                    VideoItem it = _items[i];
                    if (!IsDone(it)) need += it.Size;
                }
                double margin = GetSpaceMargin();
                if (need > 0 && free < (long)(need * margin))
                {
                    long req = (long)(need * margin);
                    _pkFree.Text = Loc.T("Свободно " + FmtSize(free) + " — мало (нужно ~" + FmtSize(req) + ")",
                                         "Free " + FmtSize(free) + " — low (needs ~" + FmtSize(req) + ")");
                    _pkFree.Foreground = BrushRed;
                    _pkFreeIcon.Foreground = BrushRed;
                }
                else
                {
                    string t = Loc.T("Свободно на диске: ", "Free on drive: ") + FmtSize(free);
                    if (need > 0) t += Loc.T("  ·  нужно ~", "  ·  needs ~") + FmtSize((long)(need * margin));
                    _pkFree.Text = t;
                    _pkFree.Foreground = BrushGreen;
                    _pkFreeIcon.Foreground = BrushGreen;
                }
            }
            catch { _pkFree.Text = ""; }
        }

        static void PickOpen()
        {
            if (_running || _adding) return;
            _pkCard.Height = Math.Min(630, Math.Max(440, _win.ActualHeight - 52));
            PickPlaces();
            string start = _outRoot;
            if (string.IsNullOrEmpty(start) && _items.Count > 0) start = System.IO.Path.GetDirectoryName(_items[0].Path);
            if (string.IsNullOrEmpty(start) || !Directory.Exists(start)) start = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (string.IsNullOrEmpty(start) || !Directory.Exists(start)) start = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            _pkNewRow.Visibility = Visibility.Collapsed;
            _pkSide.SelectedIndex = -1;
            _pkDrives.SelectedIndex = -1;
            PickNav(start);
            OpenModal(_pkOverlay, _pkCard);
            _pkList.Focus();
        }

        static void PickClose()
        {
            CloseModal(_pkOverlay, _pkCard);
        }

        static void PickAccept(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
            _outRoot = path;
            ShowOut();
            PickClose();
            RefreshInfo();
            SaveSettings();
            _status.Text = Loc.T("Папка для сохранения: ", "Output folder: ") + path;
            ShowToast(Loc.T("Папка сохранения обновлена", "Output folder updated"), "ok");
        }

        static void PickCreateFolder()
        {
            string name = (_pkNewName.Text ?? "").Trim();
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
            {
                ShakeElement(_pkNewName);
                _pkFree.Text = Loc.T("Недопустимое имя папки", "Invalid folder name");
                _pkFree.Foreground = BrushRed;
                _pkFreeIcon.Foreground = BrushRed;
                return;
            }
            string p = System.IO.Path.Combine(_pickCur, name);
            try { Directory.CreateDirectory(p); }
            catch
            {
                _pkFree.Text = Loc.T("Не удалось создать папку", "Could not create folder");
                _pkFree.Foreground = BrushRed;
                _pkFreeIcon.Foreground = BrushRed;
                return;
            }
            _pkNewRow.Visibility = Visibility.Collapsed;
            PickNav(_pickCur);
            List<FolderItem> list = _pkList.ItemsSource as List<FolderItem>;
            if (list != null)
            {
                FolderItem sel = list.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                if (sel != null) { _pkList.SelectedItem = sel; _pkList.ScrollIntoView(sel); }
            }
        }
    }
}
