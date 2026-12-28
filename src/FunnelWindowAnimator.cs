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
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace SliceItShared
{
    /// <summary>
    /// Native 1:1 window dragging (DragMove), GPU Funnel Warp minimize/restore/open animation
    /// (Viewport3D + MeshGeometry3D over DPI-aware RenderTargetBitmap with dark glass backing),
    /// smooth Alt+F4 / taskbar close, Pointer Spotlight, and XAML Reduced Motion loader.
    /// Strictly C# 5 compatible (.NET Framework 4.x).
    /// </summary>
    public sealed class FunnelWindowAnimator
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int MONITOR_DEFAULTTONEAREST = 2;

        private const int COLS = 16;
        private const int ROWS = 24;
        private const int DEFAULT_FUNNEL_MS = 380;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int idx);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int idx, int val);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hWnd, int flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFO mi);

        private static readonly Regex RxXamlDuration = new Regex("Duration=\"0:0:[0-9.]+\"", RegexOptions.Compiled);
        private static readonly Brush GlassBackingBrush = CreateFrozenBrush(0xEB, 0x14, 0x18, 0x26);

        private static Brush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        public static bool ReduceMotion
        {
            get
            {
                try { return !SystemParameters.ClientAreaAnimation; }
                catch { return false; }
            }
        }

        public static int Dur(int ms)
        {
            return ReduceMotion ? 1 : Math.Max(1, ms);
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

        /// <summary>
        /// Loads an embedded XAML stream while respecting Windows Reduced Motion (ClientAreaAnimation).
        /// When system animations are disabled, hardcoded ControlTemplate trigger durations collapse to 1 ms.
        /// </summary>
        public static object LoadXamlWithMotion(Stream stream)
        {
            return LoadXamlWithMotion(stream, ReduceMotion);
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
        /// Enables native 1:1 cursor-locked window dragging via DragMove(), ignoring interactive controls.
        /// </summary>
        public static void AttachNativeDrag(Window win, UIElement dragHandle, Action onDoubleClick)
        {
            if (win == null || dragHandle == null) return;
            dragHandle.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton != MouseButtonState.Pressed) return;
                if (IsInteractiveChild(e.OriginalSource as DependencyObject, dragHandle)) return;
                if (e.ClickCount == 2)
                {
                    if (onDoubleClick != null) onDoubleClick();
                    e.Handled = true;
                    return;
                }
                try { win.DragMove(); } catch { }
            };
        }

        private static bool IsInteractiveChild(DependencyObject src, DependencyObject root)
        {
            DependencyObject cur = src;
            while (cur != null && cur != root)
            {
                if (cur is ButtonBase || cur is TextBoxBase || cur is ScrollBar || cur is Thumb) return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        /// <summary>
        /// Attaches a smooth cursor-following radial light spotlight to a button or card overlay.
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
                if (ReduceMotion) return;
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
        private readonly FrameworkElement _visualRoot;
        private readonly Func<bool> _canClose;
        private readonly ScaleTransform _closeScale;
        private bool _animating;
        private bool _wasMinimized;
        private bool _closing;
        private bool _closeAnimDone;
        private Window _activeOverlay;
        private EventHandler _activeTick;

        public FunnelWindowAnimator(Window win, FrameworkElement visualRoot)
            : this(win, visualRoot, null)
        {
        }

        public FunnelWindowAnimator(Window win, FrameworkElement visualRoot, Func<bool> canClose)
        {
            _win = win;
            _visualRoot = visualRoot;
            _canClose = canClose;
            _closeScale = new ScaleTransform(1.0, 1.0);
            if (_visualRoot != null)
            {
                _visualRoot.RenderTransformOrigin = new Point(0.5, 0.5);
                _visualRoot.RenderTransform = _closeScale;
            }

            SessionEndingCancelEventHandler onSessionEnding = delegate
            {
                _closeAnimDone = true;
                CleanupOverlay();
            };
            if (Application.Current != null)
                Application.Current.SessionEnding += onSessionEnding;

            _win.StateChanged += OnStateChanged;
            _win.Closing += OnWindowClosing;
            _win.Closed += delegate
            {
                CleanupOverlay();
                if (Application.Current != null)
                    Application.Current.SessionEnding -= onSessionEnding;
            };
        }

        /// <summary>Funnel Warp open / restore animation emerging from the taskbar.</summary>
        public void PlayOpen()
        {
            PlayOpen(DEFAULT_FUNNEL_MS);
        }

        public void PlayOpen(int durationMs)
        {
            if (_closing) return;
            if (ReduceMotion || _animating)
            {
                SetWindowOpacityImmediate(1.0);
                return;
            }
            _win.UpdateLayout();
            RunFunnel(false, durationMs > 0 ? durationMs : DEFAULT_FUNNEL_MS, delegate
            {
                SetWindowOpacityImmediate(1.0);
            });
        }

        /// <summary>Funnel Warp minimize animation collapsing into the taskbar.</summary>
        public void AnimateMinimize()
        {
            AnimateMinimize(DEFAULT_FUNNEL_MS);
        }

        public void AnimateMinimize(int durationMs)
        {
            if (_animating || _closing) return;
            if (ReduceMotion)
            {
                _wasMinimized = true;
                _win.WindowState = WindowState.Minimized;
                return;
            }
            RunFunnel(true, durationMs > 0 ? durationMs : DEFAULT_FUNNEL_MS, delegate
            {
                _wasMinimized = true;
                _win.WindowState = WindowState.Minimized;
                SetWindowOpacityImmediate(1.0);
            });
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
            if (!_win.IsVisible || _win.WindowState == WindowState.Minimized || ReduceMotion)
            {
                _closeAnimDone = true;
                CleanupOverlay();
                return;
            }
            e.Cancel = true;
            AnimateClose();
        }

        /// <summary>Fast, gentle fade-out close (150 ms ease-in + scale 0.94).</summary>
        public void AnimateClose()
        {
            if (_closeAnimDone) return;
            if (_canClose != null && !_canClose()) return;
            if (_closing) return;
            _closing = true;
            CleanupOverlay();
            if (!_win.IsVisible || _win.WindowState == WindowState.Minimized || ReduceMotion)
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
            if (_visualRoot != null)
            {
                _closeScale.BeginAnimation(ScaleTransform.ScaleXProperty, MakeEase(null, 0.94, 150, EasingMode.EaseIn));
                _closeScale.BeginAnimation(ScaleTransform.ScaleYProperty, MakeEase(null, 0.94, 150, EasingMode.EaseIn));
            }
        }

        private void OnStateChanged(object sender, EventArgs e)
        {
            if (_win.WindowState == WindowState.Normal && _wasMinimized)
            {
                _wasMinimized = false;
                if (ReduceMotion)
                {
                    SetWindowOpacityImmediate(1.0);
                }
                else
                {
                    SetWindowOpacityImmediate(0.0);
                    _win.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(delegate
                    {
                        if (!_closing && _win.WindowState == WindowState.Normal)
                            PlayOpen(DEFAULT_FUNNEL_MS);
                    }));
                }
            }
            else if (_win.WindowState == WindowState.Minimized)
            {
                _wasMinimized = true;
            }
        }

        private void SetWindowOpacityImmediate(double value)
        {
            _win.BeginAnimation(UIElement.OpacityProperty, null);
            _win.Opacity = value;
        }

        private void CleanupOverlay()
        {
            if (_activeTick != null)
            {
                CompositionTarget.Rendering -= _activeTick;
                _activeTick = null;
            }
            if (_activeOverlay != null)
            {
                Window ov = _activeOverlay;
                _activeOverlay = null;
                try { ov.Close(); } catch { }
            }
            _animating = false;
        }

        private void RunFunnel(bool minimize, int durationMs, Action onDone)
        {
            IntPtr hwnd = new WindowInteropHelper(_win).Handle;
            if (hwnd == IntPtr.Zero || _visualRoot == null || _visualRoot.ActualWidth < 8 || _visualRoot.ActualHeight < 8)
            {
                if (onDone != null) onDone();
                return;
            }

            Point winOrigin;
            try { winOrigin = _visualRoot.PointToScreen(new Point(0, 0)); }
            catch
            {
                if (onDone != null) onDone();
                return;
            }
            if (winOrigin.X < -10000 || winOrigin.Y < -10000)
            {
                if (onDone != null) onDone();
                return;
            }

            // 1. Monitor bounds in DIP coordinates (accurate across 100-200% DPI scaling)
            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            GetMonitorInfo(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), ref mi);

            PresentationSource ps = PresentationSource.FromVisual(_win);
            Matrix toDip = ps != null && ps.CompositionTarget != null
                ? ps.CompositionTarget.TransformFromDevice
                : Matrix.Identity;

            Point mTopLeft = toDip.Transform(new Point(mi.rcMonitor.Left, mi.rcMonitor.Top));
            Point mBotRight = toDip.Transform(new Point(mi.rcMonitor.Right, mi.rcMonitor.Bottom));
            Point wBotRight = toDip.Transform(new Point(mi.rcWork.Right, mi.rcWork.Bottom));

            double monLeft = mTopLeft.X;
            double monTop = mTopLeft.Y;
            double monW = Math.Max(1, mBotRight.X - mTopLeft.X);
            double monH = Math.Max(1, mBotRight.Y - mTopLeft.Y);

            // 2. Capture crisp DPI-aware snapshot with dark rounded glass backing (matches Mica/Acrylic)
            double dpiX = 96.0, dpiY = 96.0;
            if (ps != null && ps.CompositionTarget != null)
            {
                dpiX = 96.0 * ps.CompositionTarget.TransformToDevice.M11;
                dpiY = 96.0 * ps.CompositionTarget.TransformToDevice.M22;
            }
            double visW = _visualRoot.ActualWidth;
            double visH = _visualRoot.ActualHeight;
            int pxW = Math.Max(1, (int)Math.Round(visW * dpiX / 96.0));
            int pxH = Math.Max(1, (int)Math.Round(visH * dpiY / 96.0));

            RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, dpiX, dpiY, PixelFormats.Pbgra32);
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                Rect bounds = new Rect(0, 0, visW, visH);
                RectangleGeometry clip = new RectangleGeometry(bounds, 8.0, 8.0);
                dc.PushClip(clip);
                dc.DrawRoundedRectangle(GlassBackingBrush, null, bounds, 8.0, 8.0);
                VisualBrush vb = new VisualBrush(_visualRoot);
                vb.Stretch = Stretch.None;
                dc.DrawRectangle(vb, null, bounds);
                dc.Pop();
            }
            rtb.Render(dv);
            rtb.Freeze();

            Point winDip = toDip.Transform(winOrigin);
            double wLeft = winDip.X - monLeft;
            double wTop = winDip.Y - monTop;
            double wRight = wLeft + visW;
            double wBot = wTop + visH;

            double targetX = Math.Max(60, Math.Min(monW - 60, (wLeft + wRight) * 0.5));
            double targetY = Math.Max(monH - 48, wBotRight.Y - monTop);

            // 3. Build GPU 16x24 mesh
            MeshGeometry3D mesh = new MeshGeometry3D();
            Point3DCollection positions = new Point3DCollection((COLS + 1) * (ROWS + 1));
            PointCollection uvs = new PointCollection((COLS + 1) * (ROWS + 1));
            for (int r = 0; r <= ROWS; r++)
            {
                double v = (double)r / ROWS;
                for (int c = 0; c <= COLS; c++)
                {
                    double u = (double)c / COLS;
                    positions.Add(new Point3D(0, 0, 0));
                    uvs.Add(new Point(u, v));
                }
            }
            for (int r = 0; r < ROWS; r++)
            {
                for (int c = 0; c < COLS; c++)
                {
                    int tl = r * (COLS + 1) + c;
                    int tr = tl + 1;
                    int bl = tl + (COLS + 1);
                    int br = bl + 1;
                    mesh.TriangleIndices.Add(tl); mesh.TriangleIndices.Add(bl); mesh.TriangleIndices.Add(br);
                    mesh.TriangleIndices.Add(tl); mesh.TriangleIndices.Add(br); mesh.TriangleIndices.Add(tr);
                }
            }
            mesh.Positions = positions;
            mesh.TextureCoordinates = uvs;

            ImageBrush brush = new ImageBrush(rtb);
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            DiffuseMaterial mat = new DiffuseMaterial(brush);
            mat.AmbientColor = Colors.White;
            GeometryModel3D model = new GeometryModel3D(mesh, mat);
            Model3DGroup grp = new Model3DGroup();
            grp.Children.Add(new AmbientLight(Colors.White));
            grp.Children.Add(model);

            Viewport3D vp = new Viewport3D();
            vp.Camera = new OrthographicCamera(
                new Point3D(monW * 0.5, -monH * 0.5, 100),
                new Vector3D(0, 0, -1),
                new Vector3D(0, 1, 0),
                monW);
            vp.Children.Add(new ModelVisual3D { Content = grp });

            Window overlay = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                ShowActivated = false,
                Topmost = true,
                IsHitTestVisible = false,
                Left = monLeft,
                Top = monTop,
                Width = monW,
                Height = monH,
                Content = vp
            };
            overlay.SourceInitialized += delegate
            {
                IntPtr oh = new WindowInteropHelper(overlay).Handle;
                int ex = GetWindowLong(oh, GWL_EXSTYLE);
                SetWindowLong(oh, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW);
            };

            double initT = minimize ? 0.0 : 1.0;
            UpdateFunnelMesh(mesh, initT, wLeft, wTop, wRight, wBot, targetX, targetY);
            vp.Opacity = minimize ? 1.0 : 0.0;

            CleanupOverlay();
            _animating = true;
            _activeOverlay = overlay;
            overlay.Show();
            SetWindowOpacityImmediate(0.0);

            Stopwatch sw = Stopwatch.StartNew();
            EventHandler tick = null;
            tick = delegate
            {
                double raw = sw.Elapsed.TotalMilliseconds / durationMs;
                if (raw >= 1.0)
                {
                    sw.Stop();
                    if (_activeTick != null)
                    {
                        CompositionTarget.Rendering -= _activeTick;
                        _activeTick = null;
                    }
                    _animating = false;
                    if (onDone != null) onDone();
                    if (_activeOverlay == overlay) _activeOverlay = null;
                    try { overlay.Close(); } catch { }
                    return;
                }
                double t = minimize ? raw : (1.0 - EaseOutCubic(raw));
                UpdateFunnelMesh(mesh, t, wLeft, wTop, wRight, wBot, targetX, targetY);
                vp.Opacity = t > 0.85 ? Math.Max(0.0, 1.0 - (t - 0.85) / 0.15) : 1.0;
            };
            _activeTick = tick;
            CompositionTarget.Rendering += tick;
        }

        private static void UpdateFunnelMesh(MeshGeometry3D mesh, double t,
            double wLeft, double wTop, double wRight, double wBot, double targetX, double targetY)
        {
            double pinch = EaseOutCubic(Math.Min(1.0, t * 1.45));
            double slide = EaseInOutCubic(Math.Max(0.0, (t - 0.12) / 0.88));
            double topY = Lerp(wTop, targetY - 12.0, Math.Pow(slide, 1.65));
            double botY = Lerp(wBot, targetY, Math.Pow(slide, 0.85));

            Point3DCollection pts = mesh.Positions;
            int idx = 0;
            for (int r = 0; r <= ROWS; r++)
            {
                double v = (double)r / ROWS;
                double sCurve = v * v * (3.0 - 2.0 * v);
                double rowPinch = Math.Min(1.0, pinch * (0.18 + 0.82 * sCurve) + Math.Pow(slide, 1.5) * 0.96);
                double rowLeft = Lerp(wLeft, targetX - 18.0, rowPinch);
                double rowRight = Lerp(wRight, targetX + 18.0, rowPinch);
                double y = Lerp(topY, botY, v);

                for (int c = 0; c <= COLS; c++)
                {
                    double u = (double)c / COLS;
                    pts[idx++] = new Point3D(Lerp(rowLeft, rowRight, u), -y, 0);
                }
            }
        }

        private static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        private static double EaseOutCubic(double t) { double k = 1.0 - t; return 1.0 - k * k * k; }
        private static double EaseInOutCubic(double t) { return t < 0.5 ? 4.0 * t * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 3.0) * 0.5; }
    }
}
