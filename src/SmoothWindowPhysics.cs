using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SliceItShared
{
    /// <summary>
    /// High-refresh-rate (144+ FPS) animation unlocker, Spring Follow window drag physics,
    /// smooth open/minimize/restore/close lifecycle, and cursor-tracking Pointer Spotlight.
    /// Strictly C# 5 compatible (.NET Framework 4.x).
    /// </summary>
    public sealed class SmoothWindowPhysics
    {
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const int ENUM_CURRENT_SETTINGS = -1;
        private const double STIFFNESS = 250.0;
        private const double DAMPING = 24.0;
        private const double SUB_STEP = 1.0 / 240.0;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT r);

        private static bool _fpsUnlocked;
        private static readonly Regex RxXamlDuration = new Regex("Duration=\"0:0:[0-9.]+\"", RegexOptions.Compiled);
        public static int TargetFps { get; private set; }

        /// <summary>
        /// Loads an embedded XAML stream while respecting Windows Reduced Motion (ClientAreaAnimation).
        /// When system animations are disabled, hardcoded trigger durations are collapsed to 1 ms.
        /// </summary>
        public static object LoadXamlWithMotion(Stream stream)
        {
            bool reduced = false;
            try { reduced = !SystemParameters.ClientAreaAnimation; } catch { }
            return LoadXamlWithMotion(stream, reduced);
        }

        public static object LoadXamlWithMotion(Stream stream, bool reducedMotion)
        {
            if (!reducedMotion) return XamlReader.Load(stream);
            string xaml;
            using (StreamReader sr = new StreamReader(stream, Encoding.UTF8, true))
                xaml = sr.ReadToEnd();
            xaml = RxXamlDuration.Replace(xaml, "Duration=\"0:0:0.001\"");
            using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(xaml)))
                return XamlReader.Load(ms);
        }

        /// <summary>
        /// Unlocks WPF's default 60 FPS Timeline cap to match the monitor refresh rate (minimum 144 FPS).
        /// Call once at startup before constructing windows or animations.
        /// </summary>
        public static void UnlockHighRefreshRate()
        {
            if (_fpsUnlocked) return;
            _fpsUnlocked = true;
            int hz = 144;
            try
            {
                DEVMODE dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmDisplayFrequency > hz)
                    hz = dm.dmDisplayFrequency;
            }
            catch { }
            TargetFps = Math.Max(144, hz);
            try
            {
                Timeline.DesiredFrameRateProperty.OverrideMetadata(
                    typeof(Timeline),
                    new FrameworkPropertyMetadata { DefaultValue = TargetFps });
            }
            catch { }
        }

        public static int Dur(int ms)
        {
            try { return SystemParameters.ClientAreaAnimation ? ms : 1; }
            catch { return ms; }
        }

        public static DoubleAnimation MakeEase(double? from, double to, int ms, EasingMode mode)
        {
            DoubleAnimation a = new DoubleAnimation();
            if (from.HasValue) a.From = from.Value;
            a.To = to;
            a.Duration = new Duration(TimeSpan.FromMilliseconds(Dur(ms)));
            CubicEase e = new CubicEase();
            e.EasingMode = mode;
            a.EasingFunction = e;
            return a;
        }

        public static DoubleAnimation MakeSpring(double? from, double to, int ms, double amplitude)
        {
            DoubleAnimation a = new DoubleAnimation();
            if (from.HasValue) a.From = from.Value;
            a.To = to;
            a.Duration = new Duration(TimeSpan.FromMilliseconds(Dur(ms)));
            BackEase e = new BackEase();
            e.EasingMode = EasingMode.EaseOut;
            e.Amplitude = amplitude;
            a.EasingFunction = e;
            return a;
        }

        /// <summary>
        /// Attaches a smooth 144+ FPS cursor-following radial light spotlight to a button or card overlay.
        /// </summary>
        public static void AttachPointerSpotlight(Border overlayLayer, FrameworkElement host, double radius)
        {
            if (overlayLayer == null || host == null) return;
            RadialGradientBrush brush = new RadialGradientBrush(
                Color.FromArgb(42, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255));
            brush.RadiusX = radius;
            brush.RadiusY = radius;
            overlayLayer.Background = brush;
            overlayLayer.Opacity = 0;
            overlayLayer.IsHitTestVisible = false;

            host.MouseEnter += delegate
            {
                if (!SystemParameters.ClientAreaAnimation) return;
                overlayLayer.BeginAnimation(UIElement.OpacityProperty, MakeEase(null, 1.0, 150, EasingMode.EaseOut));
            };
            host.MouseLeave += delegate
            {
                overlayLayer.BeginAnimation(UIElement.OpacityProperty, MakeEase(null, 0.0, 240, EasingMode.EaseOut));
            };
            host.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (host.ActualWidth < 1 || host.ActualHeight < 1) return;
                Point p = e.GetPosition(host);
                Point rel = new Point(p.X / host.ActualWidth, p.Y / host.ActualHeight);
                brush.Center = rel;
                brush.GradientOrigin = rel;
            };
        }

        private readonly Window _win;
        private readonly UIElement _dragHandle;
        private readonly FrameworkElement _animRoot;
        private readonly Func<bool> _canClose;
        private readonly ScaleTransform _rootScale;
        private readonly TranslateTransform _rootTrans;
        private readonly Stopwatch _sw = new Stopwatch();
        private IntPtr _hwnd;
        private bool _dragging, _loopActive, _isMinimizing, _wasMinimized, _closing, _closeAnimDone;
        private double _x, _y, _vx, _vy, _tx, _ty, _offX, _offY, _lastSec;

        public SmoothWindowPhysics(Window win, UIElement dragHandle, FrameworkElement animRoot)
            : this(win, dragHandle, animRoot, null)
        {
        }

        public SmoothWindowPhysics(Window win, UIElement dragHandle, FrameworkElement animRoot, Func<bool> canClose)
        {
            _win = win;
            _dragHandle = dragHandle;
            _animRoot = animRoot;
            _canClose = canClose;

            _rootScale = new ScaleTransform(1, 1);
            _rootTrans = new TranslateTransform(0, 0);
            if (_animRoot != null)
            {
                TransformGroup tg = new TransformGroup();
                tg.Children.Add(_rootScale);
                tg.Children.Add(_rootTrans);
                _animRoot.RenderTransformOrigin = new Point(0.5, 0.5);
                _animRoot.RenderTransform = tg;
            }

            SessionEndingCancelEventHandler onSessionEnding = delegate
            {
                _closeAnimDone = true;
                StopLoop();
            };
            if (Application.Current != null)
                Application.Current.SessionEnding += onSessionEnding;

            _win.SourceInitialized += delegate { _hwnd = new WindowInteropHelper(_win).Handle; };
            _win.StateChanged += OnStateChanged;
            _win.Closing += OnWindowClosing;
            _win.Closed += delegate
            {
                StopLoop();
                if (Application.Current != null)
                    Application.Current.SessionEnding -= onSessionEnding;
            };

            if (_dragHandle != null)
            {
                _dragHandle.PreviewMouseLeftButtonDown += OnDown;
                _dragHandle.MouseMove += OnMove;
                _dragHandle.MouseLeftButtonUp += OnUp;
                _dragHandle.LostMouseCapture += delegate { _dragging = false; };
            }
        }

        public void PlayOpen()
        {
            _win.BeginAnimation(UIElement.OpacityProperty, null);
            _win.BeginAnimation(UIElement.OpacityProperty, MakeEase(0, 1, 240, EasingMode.EaseOut));
            if (_animRoot != null)
            {
                _rootScale.BeginAnimation(ScaleTransform.ScaleXProperty, MakeSpring(0.91, 1.0, 310, 0.30));
                _rootScale.BeginAnimation(ScaleTransform.ScaleYProperty, MakeSpring(0.91, 1.0, 310, 0.30));
                _rootTrans.BeginAnimation(TranslateTransform.YProperty, MakeSpring(22.0, 0.0, 320, 0.28));
            }
        }

        public void AnimateMinimize()
        {
            if (_isMinimizing || _closing) return;
            StopLoop();
            if (!SystemParameters.ClientAreaAnimation)
            {
                _win.WindowState = WindowState.Minimized;
                return;
            }
            _isMinimizing = true;
            DoubleAnimation fade = MakeEase(null, 0.0, 165, EasingMode.EaseIn);
            fade.Completed += delegate
            {
                _isMinimizing = false;
                _wasMinimized = true;
                _win.WindowState = WindowState.Minimized;
            };
            _win.BeginAnimation(UIElement.OpacityProperty, fade);
            if (_animRoot != null)
            {
                _rootScale.BeginAnimation(ScaleTransform.ScaleXProperty, MakeEase(null, 0.86, 165, EasingMode.EaseIn));
                _rootScale.BeginAnimation(ScaleTransform.ScaleYProperty, MakeEase(null, 0.86, 165, EasingMode.EaseIn));
                _rootTrans.BeginAnimation(TranslateTransform.YProperty, MakeEase(null, 32.0, 165, EasingMode.EaseIn));
            }
        }

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            if (_closeAnimDone) return;
            if (_canClose != null && !_canClose())
            {
                e.Cancel = true;
                return;
            }
            if (_closing)
            {
                e.Cancel = true;
                return;
            }
            if (!_win.IsVisible || _win.WindowState == WindowState.Minimized || !SystemParameters.ClientAreaAnimation)
            {
                _closeAnimDone = true;
                StopLoop();
                return;
            }
            e.Cancel = true;
            AnimateClose();
        }

        public void AnimateClose()
        {
            if (_closeAnimDone) return;
            if (_canClose != null && !_canClose()) return;
            if (_closing) return;
            _closing = true;
            StopLoop();
            if (!_win.IsVisible || _win.WindowState == WindowState.Minimized || !SystemParameters.ClientAreaAnimation)
            {
                _closeAnimDone = true;
                try { _win.Close(); } catch { }
                return;
            }
            DoubleAnimation fade = MakeEase(null, 0.0, 150, EasingMode.EaseIn);
            fade.Completed += delegate
            {
                _closeAnimDone = true;
                try { _win.Close(); } catch { }
            };
            _win.BeginAnimation(UIElement.OpacityProperty, fade);
            if (_animRoot != null)
            {
                _rootScale.BeginAnimation(ScaleTransform.ScaleXProperty, MakeEase(null, 0.92, 150, EasingMode.EaseIn));
                _rootScale.BeginAnimation(ScaleTransform.ScaleYProperty, MakeEase(null, 0.92, 150, EasingMode.EaseIn));
            }
        }

        private void OnStateChanged(object sender, EventArgs e)
        {
            if (_win.WindowState == WindowState.Normal && _wasMinimized)
            {
                _wasMinimized = false;
                PlayOpen();
            }
            else if (_win.WindowState == WindowState.Minimized)
            {
                _wasMinimized = true;
            }
        }

        private bool IsInteractiveChild(DependencyObject src)
        {
            DependencyObject cur = src;
            while (cur != null && cur != _dragHandle)
            {
                if (cur is ButtonBase || cur is TextBoxBase) return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2 || e.LeftButton != MouseButtonState.Pressed) return;
            if (IsInteractiveChild(e.OriginalSource as DependencyObject)) return;

            if (!SystemParameters.ClientAreaAnimation)
            {
                try { _win.DragMove(); } catch { }
                return;
            }
            if (_hwnd == IntPtr.Zero) _hwnd = new WindowInteropHelper(_win).Handle;
            POINT pt;
            RECT rc;
            if (!GetCursorPos(out pt) || !GetWindowRect(_hwnd, out rc)) return;

            if (!_loopActive)
            {
                _x = rc.Left;
                _y = rc.Top;
                _vx = 0;
                _vy = 0;
            }
            _tx = rc.Left;
            _ty = rc.Top;
            _offX = pt.X - _tx;
            _offY = pt.Y - _ty;
            _dragging = true;
            _dragHandle.CaptureMouse();
            StartLoop();
            e.Handled = true;
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            POINT pt;
            if (GetCursorPos(out pt))
            {
                _tx = pt.X - _offX;
                _ty = pt.Y - _offY;
            }
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            if (_dragHandle.IsMouseCaptured) _dragHandle.ReleaseMouseCapture();
        }

        private void StartLoop()
        {
            if (_loopActive) return;
            _loopActive = true;
            _sw.Restart();
            _lastSec = 0;
            CompositionTarget.Rendering += OnRenderFrame;
        }

        private void StopLoop()
        {
            if (!_loopActive) return;
            _loopActive = false;
            CompositionTarget.Rendering -= OnRenderFrame;
            _sw.Stop();
        }

        private void OnRenderFrame(object sender, EventArgs e)
        {
            if (_hwnd == IntPtr.Zero) { StopLoop(); return; }
            double now = _sw.Elapsed.TotalSeconds;
            double rem = Math.Min(0.05, Math.Max(0.001, now - _lastSec));
            _lastSec = now;
            while (rem > 0)
            {
                double dt = Math.Min(SUB_STEP, rem);
                rem -= dt;
                double ax = (_tx - _x) * STIFFNESS - _vx * DAMPING;
                double ay = (_ty - _y) * STIFFNESS - _vy * DAMPING;
                _vx += ax * dt;
                _vy += ay * dt;
                _x += _vx * dt;
                _y += _vy * dt;
            }
            SetWindowPos(_hwnd, IntPtr.Zero, (int)Math.Round(_x), (int)Math.Round(_y), 0, 0,
                SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);

            if (!_dragging && Math.Abs(_tx - _x) < 0.35 && Math.Abs(_ty - _y) < 0.35
                && Math.Abs(_vx) < 2.0 && Math.Abs(_vy) < 2.0)
            {
                SetWindowPos(_hwnd, IntPtr.Zero, (int)Math.Round(_tx), (int)Math.Round(_ty), 0, 0,
                    SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                StopLoop();
            }
        }
    }
}
