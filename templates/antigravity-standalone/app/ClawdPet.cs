// SPDX-License-Identifier: MIT-0
// Minimal, zero-jitter native WPF desktop pet for Google Antigravity (Windows .NET Framework 4.x).
// Default anchor: tracks the visible Antigravity window and perches right along its bottom input-box
// top rim (read-only OS window bounds; zero injection into Antigravity). Dragging vertically snaps
// and remembers your exact input-rim height in %USERPROFILE%\.clawd-pet\anchor.txt. Falls back cleanly
// to the Windows taskbar when Antigravity is minimized/closed, or switchable via right-click menu.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ClawdStandalonePet
{
    public class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            using (var mutex = new Mutex(true, "Local\\ClawdAntigravityStandalonePetMutex", out createdNew))
            {
                if (!createdNew) return;
                var app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var win = new ClawdWindow();
                win.Show();
                app.Run();
            }
        }
    }

    public class ClawdWindow : Window
    {
        private const int PORT = 47831;
        private const int FRAME_W = 144; // 36 * 4 native strip cell
        private const int FRAME_H = 128; // 32 * 4 native strip cell
        private const double WIN_W = 240.0;
        private const double WIN_H = 156.0;

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_ID = 0x434C;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_WIN = 0x0008;
        private const uint VK_C = 0x43;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT lpPoint);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        private readonly Dictionary<string, List<BitmapSource>> _strips = new Dictionary<string, List<BitmapSource>>();
        private readonly Canvas _root = new Canvas();
        private readonly Image _sprite = new Image();
        private readonly Border _chipBox = new Border();
        private readonly TextBlock _chipText = new TextBlock();
        private readonly ScaleTransform _flipScale = new ScaleTransform(1.0, 1.0);

        private readonly DispatcherTimer _animTimer = new DispatcherTimer();
        private readonly DispatcherTimer _moveTimer = new DispatcherTimer();
        private readonly DispatcherTimer _spinTimer = new DispatcherTimer();

        private HttpListener _listener;
        private Thread _httpThread;

        private string _agentState = "idle";
        private string _animPhase = "idle";
        private string _nextPhase = "idle";
        private string _statusLabel = "";
        private int _frameIdx = 0;
        private int _typingCycles = 0;
        private bool _hasLaptopOut = false;

        // Compact refined default scale: 2.0x -> 72x64 px (faithful to Claude Code Clawd)
        private double _scale = 2.0;
        private bool _patrolEnabled = true;
        private bool _showChip = true;
        private bool _autoHideFullscreen = true;
        private bool _userHidden = false;

        // Anchor mode: "input-rim" (default: Antigravity input-box top edge) | "taskbar"
        private string _anchorMode = "input-rim";
        private double _inputRimBottomOffset = 108.0; // px above Antigravity window bottom (auto-saved on vertical drag!)
        private double _inputRimRelX = 0.78;          // relative X along Antigravity chat input rim (0..1)
        private Rect _trackedAgyRect = Rect.Empty;
        private DateTime _lastTrackScan = DateTime.MinValue;
        private readonly string _anchorConfigPath;

        private int _patrolDir = 0;
        private int _patrolTicks = 28;
        private int _idleTicks = 0;
        private DateTime _lastMoveTime = DateTime.UtcNow;

        private bool _dragging = false;
        private Point _dragStartScreen;
        private double _dragStartLeft, _dragStartTop;
        private string _dockEdge = null; // null | "left" | "right"

        // Gaze anti-flicker hysteresis
        private int _lastLookIdx = -1;
        private DateTime _lastLookChange = DateTime.MinValue;

        private static readonly string[] SPINNER = { "\u00B7", "\u2722", "\u2733", "\u2736", "\u273B", "\u273D", "\u273D", "\u273B", "\u2736", "\u2733", "\u2722", "\u00B7" };
        private static readonly string[] VERBS = { "Clauding\u2026", "Tinkering\u2026", "Percolating\u2026", "Cogitating\u2026", "Brewing\u2026", "Simmering\u2026" };
        private int _spinIdx = 0;
        private int _verbIdx = 0;

        public ClawdWindow()
        {
            Title = "Clawd";
            Width = WIN_W;
            Height = WIN_H;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;

            string cfgDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".clawd-pet");
            _anchorConfigPath = Path.Combine(cfgDir, "anchor.txt");
            LoadAnchorPrefs();

            LoadAllStrips();
            BuildUi();
            BuildContextMenu();
            ScanAntigravityWindow();
            ApplyAnchorPosition();

            _animTimer.Interval = TimeSpan.FromMilliseconds(105);
            _animTimer.Tick += OnAnimTick;
            _animTimer.Start();

            _moveTimer.Interval = TimeSpan.FromMilliseconds(16);
            _moveTimer.Tick += OnMoveTick;
            _moveTimer.Start();

            _spinTimer.Interval = TimeSpan.FromMilliseconds(120);
            _spinTimer.Tick += OnSpinTick;
            _spinTimer.Start();

            StartHttpServer();
        }

        private void LoadAnchorPrefs()
        {
            try
            {
                if (!File.Exists(_anchorConfigPath)) return;
                string[] lines = File.ReadAllLines(_anchorConfigPath, Encoding.UTF8);
                foreach (string line in lines)
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    double dv;
                    if (k == "mode" && (v == "input-rim" || v == "taskbar")) _anchorMode = v;
                    else if (k == "rimOffset" && double.TryParse(v, out dv)) _inputRimBottomOffset = Math.Max(40.0, Math.Min(360.0, dv));
                    else if (k == "scale" && double.TryParse(v, out dv)) _scale = Math.Max(1.5, Math.Min(3.0, dv));
                }
            }
            catch { }
        }

        private void SaveAnchorPrefs()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_anchorConfigPath));
                File.WriteAllText(_anchorConfigPath,
                    string.Format("mode={0}\nrimOffset={1:0}\nscale={2:0.0}\n", _anchorMode, _inputRimBottomOffset, _scale),
                    Encoding.UTF8);
            }
            catch { }
        }

        private void LoadAllStrips()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string assetsDir = Path.Combine(baseDir, "assets");
            if (!Directory.Exists(assetsDir))
            {
                assetsDir = Path.Combine(Path.GetDirectoryName(baseDir.TrimEnd('\\')) ?? baseDir, "assets");
            }
            string[] names = {
                "idle", "enter_laptop", "typing", "typing_blink", "exit_laptop",
                "wave", "jump", "ready", "walk_right", "walk_left",
                "waiting", "blocked", "lurk", "snooze", "stretch", "look16"
            };
            foreach (string name in names)
            {
                var list = new List<BitmapSource>();
                string path = Path.Combine(assetsDir, name + ".png");
                if (File.Exists(path))
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(path, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();

                    int count = Math.Max(1, bmp.PixelWidth / FRAME_W);
                    for (int i = 0; i < count; i++)
                    {
                        int x = i * FRAME_W;
                        if (x + FRAME_W > bmp.PixelWidth) break;
                        var crop = new CroppedBitmap(bmp, new Int32Rect(x, 0, FRAME_W, Math.Min(FRAME_H, bmp.PixelHeight)));
                        crop.Freeze();
                        list.Add(crop);
                    }
                }
                _strips[name] = list;
            }
        }

        private void BuildUi()
        {
            _root.Width = WIN_W;
            _root.Height = WIN_H;
            _root.Background = Brushes.Transparent;

            _chipText.FontFamily = new FontFamily("Consolas");
            _chipText.FontSize = 11.5;
            _chipText.Foreground = new SolidColorBrush(Color.FromRgb(217, 119, 87));

            _chipBox.Background = new SolidColorBrush(Color.FromArgb(232, 22, 24, 30));
            _chipBox.BorderBrush = new SolidColorBrush(Color.FromArgb(115, 216, 118, 86));
            _chipBox.BorderThickness = new Thickness(1);
            _chipBox.CornerRadius = new CornerRadius(9);
            _chipBox.Padding = new Thickness(8, 3, 8, 3);
            _chipBox.Child = _chipText;
            _chipBox.Visibility = Visibility.Collapsed;
            _chipBox.IsHitTestVisible = false;

            var chipHost = new Grid { Width = WIN_W, IsHitTestVisible = false };
            _chipBox.HorizontalAlignment = HorizontalAlignment.Center;
            chipHost.Children.Add(_chipBox);
            Canvas.SetLeft(chipHost, 0);
            _root.Children.Add(chipHost);
            _chipBox.Tag = chipHost;

            RenderOptions.SetBitmapScalingMode(_sprite, BitmapScalingMode.NearestNeighbor);
            _sprite.RenderTransformOrigin = new Point(0.5, 0.5);
            _sprite.RenderTransform = _flipScale;
            _sprite.Cursor = Cursors.Hand;
            _sprite.MouseEnter += OnSpriteMouseEnter;
            _sprite.MouseLeftButtonDown += OnSpriteMouseDown;
            _sprite.MouseMove += OnSpriteMouseMove;
            _sprite.MouseLeftButtonUp += OnSpriteMouseUp;

            _root.Children.Add(_sprite);
            Content = _root;
            ApplyScale();
        }

        private void ApplyScale()
        {
            double sw = 36.0 * _scale;
            double sh = 32.0 * _scale;
            _sprite.Width = sw;
            _sprite.Height = sh;
            Canvas.SetLeft(_sprite, Math.Round((WIN_W - sw) * 0.5));
            Canvas.SetBottom(_sprite, 0);

            var chipHost = _chipBox.Tag as Grid;
            if (chipHost != null)
            {
                Canvas.SetBottom(chipHost, Math.Round(sh + 4));
            }
        }

        private void BuildContextMenu()
        {
            var menu = new ContextMenu();

            var mWork = new MenuItem { Header = "Preview: Pull-out & Type" };
            mWork.Click += (s, e) => ApplyExternalState("running", "Clauding\u2026");
            var mDone = new MenuItem { Header = "Preview: Stow & Ready (^ ^)" };
            mDone.Click += (s, e) => ApplyExternalState("ready", "Done");
            var mIdle = new MenuItem { Header = "Set Idle" };
            mIdle.Click += (s, e) => ApplyExternalState("idle", "");

            var mAnchor = new MenuItem { Header = "Anchor Position" };
            var mRim = new MenuItem { Header = "Antigravity Input Box Top Rim (Default)" };
            mRim.Click += (s, e) => { _anchorMode = "input-rim"; _dockEdge = null; SaveAnchorPrefs(); ScanAntigravityWindow(); ApplyAnchorPosition(); };
            var mBar = new MenuItem { Header = "Desktop Taskbar" };
            mBar.Click += (s, e) => { _anchorMode = "taskbar"; _dockEdge = null; SaveAnchorPrefs(); ApplyAnchorPosition(); };
            var mUp = new MenuItem { Header = "Nudge Input Rim Up 4px" };
            mUp.Click += (s, e) => { _inputRimBottomOffset = Math.Min(360.0, _inputRimBottomOffset + 4.0); SaveAnchorPrefs(); ApplyAnchorPosition(); };
            var mDown = new MenuItem { Header = "Nudge Input Rim Down 4px" };
            mDown.Click += (s, e) => { _inputRimBottomOffset = Math.Max(40.0, _inputRimBottomOffset - 4.0); SaveAnchorPrefs(); ApplyAnchorPosition(); };
            mAnchor.Items.Add(mRim);
            mAnchor.Items.Add(mBar);
            mAnchor.Items.Add(new Separator());
            mAnchor.Items.Add(mUp);
            mAnchor.Items.Add(mDown);

            var mSize = new MenuItem { Header = "Size" };
            foreach (double sc in new[] { 1.5, 2.0, 2.5, 3.0 })
            {
                double cap = sc;
                var mi = new MenuItem { Header = string.Format("{0:0.0}x ({1}x{2}px)", cap, (int)(36 * cap), (int)(32 * cap)) };
                mi.Click += (s, e) => { _scale = cap; ApplyScale(); SaveAnchorPrefs(); ApplyAnchorPosition(); };
                mSize.Items.Add(mi);
            }

            var mPatrol = new MenuItem { Header = "Calm Walking", IsCheckable = true, IsChecked = _patrolEnabled };
            mPatrol.Click += (s, e) => { _patrolEnabled = mPatrol.IsChecked; if (!_patrolEnabled) _patrolDir = 0; };

            var mChip = new MenuItem { Header = "Claude Code Status Chip", IsCheckable = true, IsChecked = _showChip };
            mChip.Click += (s, e) => { _showChip = mChip.IsChecked; UpdateChip(); };

            var mHide = new MenuItem { Header = "Hide (Win + Alt + C)" };
            mHide.Click += (s, e) => { _userHidden = true; Hide(); };

            var mQuit = new MenuItem { Header = "Quit Clawd" };
            mQuit.Click += (s, e) => ShutdownClean();

            menu.Items.Add(mWork);
            menu.Items.Add(mDone);
            menu.Items.Add(mIdle);
            menu.Items.Add(new Separator());
            menu.Items.Add(mAnchor);
            menu.Items.Add(mSize);
            menu.Items.Add(mPatrol);
            menu.Items.Add(mChip);
            menu.Items.Add(new Separator());
            menu.Items.Add(mHide);
            menu.Items.Add(mQuit);
            _sprite.ContextMenu = menu;
        }

        private void ScanAntigravityWindow()
        {
            _trackedAgyRect = Rect.Empty;
            try
            {
                var procs = Process.GetProcessesByName("Antigravity");
                IntPtr bestHwnd = IntPtr.Zero;
                double bestArea = 0;
                RECT bestRect = new RECT();

                foreach (var p in procs)
                {
                    try
                    {
                        IntPtr h = p.MainWindowHandle;
                        if (h == IntPtr.Zero || !IsWindowVisible(h) || IsIconic(h)) continue;
                        RECT r;
                        if (DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(RECT))) != 0)
                        {
                            if (!GetWindowRect(h, out r)) continue;
                        }
                        double area = (double)(r.Right - r.Left) * (r.Bottom - r.Top);
                        if (area > bestArea && (r.Right - r.Left) > 360 && (r.Bottom - r.Top) > 260)
                        {
                            bestArea = area;
                            bestHwnd = h;
                            bestRect = r;
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }

                if (bestHwnd != IntPtr.Zero)
                {
                    Point tl = new Point(bestRect.Left, bestRect.Top);
                    Point br = new Point(bestRect.Right, bestRect.Bottom);
                    var src = PresentationSource.FromVisual(this);
                    if (src != null && src.CompositionTarget != null)
                    {
                        tl = src.CompositionTarget.TransformFromDevice.Transform(tl);
                        br = src.CompositionTarget.TransformFromDevice.Transform(br);
                    }
                    _trackedAgyRect = new Rect(tl, br);
                }
            }
            catch { }
        }

        private void GetActiveTrackBounds(out double minLeft, out double maxLeft, out double targetTop)
        {
            var wa = SystemParameters.WorkArea;
            if (_anchorMode == "input-rim" && !_trackedAgyRect.IsEmpty && _trackedAgyRect.Width > 420)
            {
                // Chat composer spans right of left sidebar (~240px on wide window) with clean inner margin
                double sidebarW = _trackedAgyRect.Width > 840 ? 250.0 : 28.0;
                double trackLeft = _trackedAgyRect.Left + sidebarW + 24.0;
                double trackRight = _trackedAgyRect.Right - 36.0;
                if (trackRight - trackLeft < 120.0)
                {
                    trackLeft = _trackedAgyRect.Left + 24.0;
                    trackRight = _trackedAgyRect.Right - 24.0;
                }
                double halfPad = (WIN_W - 36.0 * _scale) * 0.5;
                minLeft = trackLeft - halfPad;
                maxLeft = Math.Max(minLeft, trackRight - 36.0 * _scale - halfPad);
                // Feet baseline (y=29 of 32 -> 2*scale above window bottom) lands directly on input rim!
                double rimY = _trackedAgyRect.Bottom - _inputRimBottomOffset;
                targetTop = Math.Round(rimY - WIN_H + 2.0 * _scale);
                return;
            }
            // Fallback: bottom desktop taskbar
            minLeft = wa.Left + 8.0;
            maxLeft = Math.Max(minLeft, wa.Right - WIN_W - 8.0);
            targetTop = Math.Round(wa.Bottom - WIN_H + 2.0 * _scale);
        }

        private void ApplyAnchorPosition()
        {
            if (_dragging || !string.IsNullOrEmpty(_dockEdge)) return;
            double minL, maxL, targetTop;
            GetActiveTrackBounds(out minL, out maxL, out targetTop);
            Left = Math.Round(minL + (maxL - minL) * Math.Max(0.0, Math.Min(1.0, _inputRimRelX)));
            Top = targetTop;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var helper = new WindowInteropHelper(this);
            int ex = GetWindowLong(helper.Handle, GWL_EXSTYLE);
            SetWindowLong(helper.Handle, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
            RegisterHotKey(helper.Handle, HOTKEY_ID, MOD_WIN | MOD_ALT, VK_C);
            var src = HwndSource.FromHwnd(helper.Handle);
            if (src != null) src.AddHook(WndProc);
            ScanAntigravityWindow();
            ApplyAnchorPosition();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
            {
                _userHidden = !_userHidden;
                if (_userHidden) Hide(); else Show();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void StartHttpServer()
        {
            try
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add(string.Format("http://127.0.0.1:{0}/", PORT));
                _listener.Start();
                _httpThread = new Thread(HttpLoop) { IsBackground = true };
                _httpThread.Start();
            }
            catch { }
        }

        private void HttpLoop()
        {
            while (_listener != null && _listener.IsListening)
            {
                try
                {
                    var ctx = _listener.GetContext();
                    string path = ctx.Request.Url.AbsolutePath.TrimEnd('/').ToLowerInvariant();
                    if (path == "/health")
                    {
                        WriteJson(ctx.Response, 200, "{\"ok\":true,\"pet\":\"clawd\",\"mode\":\"standalone\",\"anchor\":\"" + _anchorMode + "\"}");
                    }
                    else if (path == "/state" && ctx.Request.HttpMethod == "POST")
                    {
                        string body;
                        using (var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                            body = sr.ReadToEnd();
                        string st = ExtractJsonStr(body, "state") ?? "idle";
                        string lbl = ExtractJsonStr(body, "label") ?? "";
                        Dispatcher.BeginInvoke(new Action(() => ApplyExternalState(st, lbl)));
                        WriteJson(ctx.Response, 200, "{\"ok\":true}");
                    }
                    else if (path == "/quit")
                    {
                        WriteJson(ctx.Response, 200, "{\"ok\":true}");
                        Dispatcher.BeginInvoke(new Action(ShutdownClean));
                    }
                    else
                    {
                        WriteJson(ctx.Response, 404, "{\"ok\":false}");
                    }
                }
                catch { }
            }
        }

        private static string ExtractJsonStr(string json, string key)
        {
            var m = Regex.Match(json ?? "", "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static void WriteJson(HttpListenerResponse resp, int code, string json)
        {
            try
            {
                byte[] buf = Encoding.UTF8.GetBytes(json);
                resp.StatusCode = code;
                resp.ContentType = "application/json; charset=utf-8";
                resp.ContentLength64 = buf.Length;
                resp.OutputStream.Write(buf, 0, buf.Length);
                resp.Close();
            }
            catch { }
        }

        private void ApplyExternalState(string st, string label)
        {
            _idleTicks = 0;
            _statusLabel = label ?? "";
            if (st != "lurk") _dockEdge = null;
            bool wasWorking = _hasLaptopOut;
            _agentState = st;

            if (st == "running")
            {
                _patrolDir = 0;
                _verbIdx = (_verbIdx + 1) % VERBS.Length;
                if (_animPhase == "snooze")
                {
                    _animPhase = "stretch"; _nextPhase = "enter_laptop"; _frameIdx = 0;
                }
                else if (!_hasLaptopOut)
                {
                    _animPhase = "enter_laptop"; _frameIdx = 0; _hasLaptopOut = true;
                }
                else
                {
                    _animPhase = "typing";
                }
            }
            else if (st == "ready" || st == "needs_input" || st == "blocked" || st == "idle")
            {
                _patrolDir = 0;
                string target = st == "needs_input" ? "waiting" : st;
                if (wasWorking)
                {
                    _animPhase = "exit_laptop"; _nextPhase = target; _frameIdx = 0; _hasLaptopOut = false;
                }
                else
                {
                    _hasLaptopOut = false; _animPhase = target; _frameIdx = 0;
                }
            }
            UpdateChip();
        }

        private void UpdateChip()
        {
            if (!_showChip) { _chipBox.Visibility = Visibility.Collapsed; return; }
            if (_agentState == "running")
            {
                string verb = string.IsNullOrEmpty(_statusLabel) ? VERBS[_verbIdx % VERBS.Length] : _statusLabel;
                _chipText.Foreground = new SolidColorBrush(Color.FromRgb(217, 119, 87));
                _chipText.Text = SPINNER[_spinIdx % SPINNER.Length] + " " + verb;
                _chipBox.Visibility = Visibility.Visible;
            }
            else if (_agentState == "needs_input")
            {
                _chipText.Foreground = new SolidColorBrush(Color.FromRgb(242, 185, 75));
                _chipText.Text = "? Waiting for input";
                _chipBox.Visibility = Visibility.Visible;
            }
            else if (_agentState == "blocked")
            {
                _chipText.Foreground = new SolidColorBrush(Color.FromRgb(224, 82, 99));
                _chipText.Text = "\u23FA " + (string.IsNullOrEmpty(_statusLabel) ? "Blocked" : _statusLabel);
                _chipBox.Visibility = Visibility.Visible;
            }
            else if (_agentState == "ready")
            {
                _chipText.Foreground = new SolidColorBrush(Color.FromRgb(72, 199, 142));
                _chipText.Text = "\u2713 Done";
                _chipBox.Visibility = Visibility.Visible;
            }
            else
            {
                _chipBox.Visibility = Visibility.Collapsed;
            }
        }

        private void OnSpriteMouseEnter(object sender, MouseEventArgs e)
        {
            if (_dragging) return;
            _idleTicks = 0;
            if (_agentState == "snooze")
            {
                _agentState = "idle"; _animPhase = "stretch"; _nextPhase = "idle"; _frameIdx = 0;
                UpdateChip();
            }
            else if (_agentState == "idle" && (_animPhase == "idle" || _animPhase == "walk_left" || _animPhase == "walk_right"))
            {
                _patrolDir = 0; _animPhase = "wave"; _nextPhase = "idle"; _frameIdx = 0;
            }
        }

        private void OnSpriteMouseDown(object sender, MouseButtonEventArgs e)
        {
            _idleTicks = 0;
            if (e.ClickCount >= 2 && _agentState != "running")
            {
                _dockEdge = null; _patrolDir = 0; _agentState = "idle";
                _animPhase = "ready"; _nextPhase = "idle"; _frameIdx = 0;
                return;
            }
            _dragging = false;
            _dragStartScreen = PointToScreen(e.GetPosition(this));
            _dragStartLeft = Left;
            _dragStartTop = Top;
            _sprite.CaptureMouse();
        }

        private void OnSpriteMouseMove(object sender, MouseEventArgs e)
        {
            if (!_sprite.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
            Point cur = PointToScreen(e.GetPosition(this));
            double dx = cur.X - _dragStartScreen.X;
            double dy = cur.Y - _dragStartScreen.Y;
            if (!_dragging && Math.Sqrt(dx * dx + dy * dy) > 5.0)
            {
                _dragging = true;
                _dockEdge = null;
                _patrolDir = 0;
            }
            if (_dragging)
            {
                Left = Math.Round(_dragStartLeft + dx);
                Top = Math.Round(_dragStartTop + dy);
            }
        }

        private void OnSpriteMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_sprite.IsMouseCaptured) return;
            _sprite.ReleaseMouseCapture();
            if (_dragging)
            {
                _dragging = false;
                var wa = SystemParameters.WorkArea;
                double petCenter = Left + WIN_W * 0.5;
                if (petCenter < wa.Left + 44)
                {
                    _dockEdge = "left"; _agentState = "lurk"; _animPhase = "lurk"; _frameIdx = 0;
                    Left = Math.Round(wa.Left - (WIN_W - 36.0 * _scale) * 0.5);
                }
                else if (petCenter > wa.Right - 44)
                {
                    _dockEdge = "right"; _agentState = "lurk"; _animPhase = "lurk"; _frameIdx = 0;
                    Left = Math.Round(wa.Right - WIN_W + (WIN_W - 36.0 * _scale) * 0.5);
                }
                else
                {
                    ScanAntigravityWindow();
                    if (_anchorMode == "input-rim" && !_trackedAgyRect.IsEmpty)
                    {
                        // Remember user's exact dragged input-rim height if dropped inside Antigravity window!
                        double feetY = Top + WIN_H - 2.0 * _scale;
                        if (feetY >= _trackedAgyRect.Top + 80 && feetY <= _trackedAgyRect.Bottom - 30)
                        {
                            _inputRimBottomOffset = Math.Round(_trackedAgyRect.Bottom - feetY);
                            SaveAnchorPrefs();
                        }
                    }
                    double minL, maxL, targetTop;
                    GetActiveTrackBounds(out minL, out maxL, out targetTop);
                    _inputRimRelX = maxL > minL ? Math.Max(0.0, Math.Min(1.0, (Left - minL) / (maxL - minL))) : 0.5;
                    ApplyAnchorPosition();
                }
                return;
            }
            if (_agentState == "snooze")
            {
                _agentState = "idle"; _animPhase = "stretch"; _nextPhase = "idle"; _frameIdx = 0;
                UpdateChip();
            }
            else if (_agentState == "idle" || _agentState == "ready" || _agentState == "lurk")
            {
                _dockEdge = null; _patrolDir = 0; _agentState = "idle";
                _animPhase = "jump"; _nextPhase = "idle"; _frameIdx = 0;
                ApplyAnchorPosition();
            }
        }

        private void OnSpinTick(object sender, EventArgs e)
        {
            _spinIdx++;
            if (_agentState == "running") UpdateChip();
            CheckFullscreenHide();
        }

        private void CheckFullscreenHide()
        {
            if (!_autoHideFullscreen || _userHidden) return;
            try
            {
                IntPtr fg = GetForegroundWindow();
                var helper = new WindowInteropHelper(this);
                if (fg == IntPtr.Zero || fg == helper.Handle) return;
                RECT r;
                if (!GetWindowRect(fg, out r)) return;
                double sw = SystemParameters.PrimaryScreenWidth;
                double sh = SystemParameters.PrimaryScreenHeight;
                bool isFs = (r.Right - r.Left >= sw - 2) && (r.Bottom - r.Top >= sh - 2) && r.Left <= 2 && r.Top <= 2;
                if (isFs && IsVisible) Hide();
                else if (!isFs && !IsVisible) Show();
            }
            catch { }
        }

        private void OnMoveTick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double dt = Math.Min(0.05, (now - _lastMoveTime).TotalSeconds);
            _lastMoveTime = now;

            if (_dragging || !string.IsNullOrEmpty(_dockEdge)) return;

            // Periodically follow Antigravity window moves/resizes (~12Hz)
            if (_anchorMode == "input-rim" && (now - _lastTrackScan).TotalMilliseconds >= 80)
            {
                _lastTrackScan = now;
                ScanAntigravityWindow();
            }

            double minL, maxL, targetTop;
            GetActiveTrackBounds(out minL, out maxL, out targetTop);

            if (_agentState == "idle" && _patrolEnabled && (_animPhase == "walk_right" || _animPhase == "walk_left"))
            {
                double span = Math.Max(1.0, maxL - minL);
                double speed = 34.0;
                double curLeft = minL + span * _inputRimRelX;
                curLeft += (_animPhase == "walk_right" ? speed * dt : -speed * dt);
                if (curLeft <= minL) { curLeft = minL; _animPhase = "walk_right"; _patrolDir = 1; }
                if (curLeft >= maxL) { curLeft = maxL; _animPhase = "walk_left"; _patrolDir = -1; }
                _inputRimRelX = Math.Max(0.0, Math.Min(1.0, (curLeft - minL) / span));
            }

            Left = Math.Round(minL + (maxL - minL) * _inputRimRelX);
            Top = targetTop;
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            int ms = (_animPhase == "enter_laptop" || _animPhase == "exit_laptop") ? 92
                   : (_animPhase == "typing") ? 95
                   : (_animPhase == "idle") ? 220
                   : (_animPhase == "snooze" || _animPhase == "lurk") ? 230
                   : 110;
            if ((int)_animTimer.Interval.TotalMilliseconds != ms)
                _animTimer.Interval = TimeSpan.FromMilliseconds(ms);

            if (_dragging)
            {
                SetFrame("jump", 1 + (_frameIdx % 2), false);
                _frameIdx++;
                return;
            }

            if (_agentState == "idle" && (_animPhase == "idle" || _animPhase == "walk_left" || _animPhase == "walk_right"))
            {
                _idleTicks++;
                if (_patrolEnabled)
                {
                    _patrolTicks--;
                    if (_patrolTicks <= 0)
                    {
                        var rng = new Random(Environment.TickCount);
                        if (_patrolDir == 0)
                        {
                            _patrolDir = rng.Next(2) == 0 ? -1 : 1;
                            _animPhase = _patrolDir > 0 ? "walk_right" : "walk_left";
                            _patrolTicks = 18 + rng.Next(22);
                        }
                        else
                        {
                            _patrolDir = 0;
                            _animPhase = "idle";
                            _patrolTicks = 16 + rng.Next(20);
                        }
                    }
                }
                if (_idleTicks > 340 && _patrolDir == 0)
                {
                    _agentState = "snooze"; _animPhase = "snooze"; _frameIdx = 0; UpdateChip();
                }
            }

            bool flip = (_dockEdge == "right" && _animPhase == "lurk");

            if (_animPhase == "enter_laptop")
            {
                int n = CountOf("enter_laptop");
                SetFrame("enter_laptop", Math.Min(_frameIdx, n - 1), false);
                _frameIdx++;
                if (_frameIdx >= n) { _animPhase = "typing"; _frameIdx = 0; _typingCycles = 0; }
            }
            else if (_animPhase == "exit_laptop")
            {
                int n = CountOf("exit_laptop");
                SetFrame("exit_laptop", Math.Min(_frameIdx, n - 1), false);
                _frameIdx++;
                if (_frameIdx >= n) { _animPhase = _nextPhase; _frameIdx = 0; }
            }
            else if (_animPhase == "stretch" || _animPhase == "wave" || _animPhase == "jump")
            {
                int n = CountOf(_animPhase);
                SetFrame(_animPhase, Math.Min(_frameIdx, n - 1), false);
                _frameIdx++;
                if (_frameIdx >= n)
                {
                    _animPhase = _nextPhase;
                    if (_animPhase == "enter_laptop") _hasLaptopOut = true;
                    _frameIdx = 0;
                }
            }
            else if (_animPhase == "typing")
            {
                int n = CountOf("typing");
                int idx = _frameIdx % n;
                if (idx == 0 && _frameIdx > 0) _typingCycles++;
                if (_typingCycles > 0 && _typingCycles % 3 == 0 && idx == 4)
                    SetFrame("typing_blink", 0, false);
                else
                    SetFrame("typing", idx, false);
                _frameIdx++;
            }
            else if (_animPhase == "ready")
            {
                int n = CountOf("ready");
                SetFrame("ready", _frameIdx % n, false);
                _frameIdx++;
                if (_frameIdx >= n * 2 && _agentState == "ready")
                {
                    _agentState = "idle"; _animPhase = "idle"; _frameIdx = 0; UpdateChip();
                }
            }
            else if (_animPhase == "idle")
            {
                int li = GetGazeIndexWithHysteresis();
                if (li >= 0) SetFrame("look16", li, false);
                else { SetFrame("idle", _frameIdx % CountOf("idle"), false); _frameIdx++; }
            }
            else
            {
                int n = CountOf(_animPhase);
                SetFrame(_animPhase, _frameIdx % n, flip);
                _frameIdx++;
            }
        }

        private int GetGazeIndexWithHysteresis()
        {
            POINT pt;
            if (!GetCursorPos(out pt)) return -1;
            double mx = pt.X, my = pt.Y;
            var src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                Point logical = src.CompositionTarget.TransformFromDevice.Transform(new Point(mx, my));
                mx = logical.X; my = logical.Y;
            }
            double cx = Left + WIN_W * 0.5;
            double cy = Top + WIN_H - (32.0 * _scale * 0.45);
            double dx = mx - cx, dy = my - cy;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < 28.0 || dist > 400.0) { _lastLookIdx = -1; return -1; }

            double deg = Math.Atan2(dy, dx) * 180.0 / Math.PI;
            if (deg < 0) deg += 360.0;
            int cand = ((int)Math.Round(deg / 22.5)) % 16;

            if (_lastLookIdx >= 0 && cand != _lastLookIdx)
            {
                double prevCenter = _lastLookIdx * 22.5;
                double diff = Math.Abs(deg - prevCenter);
                if (diff > 180.0) diff = 360.0 - diff;
                if (diff < 16.25 || (DateTime.UtcNow - _lastLookChange).TotalMilliseconds < 60)
                    return _lastLookIdx;
            }
            if (cand != _lastLookIdx)
            {
                _lastLookIdx = cand;
                _lastLookChange = DateTime.UtcNow;
            }
            return _lastLookIdx;
        }

        private int CountOf(string name)
        {
            List<BitmapSource> list;
            return (_strips.TryGetValue(name, out list) && list.Count > 0) ? list.Count : 1;
        }

        private void SetFrame(string name, int idx, bool flipX)
        {
            List<BitmapSource> list;
            if (!_strips.TryGetValue(name, out list) || list.Count == 0)
                _strips.TryGetValue("idle", out list);
            if (list == null || list.Count == 0) return;
            _sprite.Source = list[Math.Max(0, idx % list.Count)];
            _flipScale.ScaleX = flipX ? -1.0 : 1.0;
        }

        private void ShutdownClean()
        {
            try
            {
                var helper = new WindowInteropHelper(this);
                UnregisterHotKey(helper.Handle, HOTKEY_ID);
            }
            catch { }
            try { if (_listener != null) _listener.Stop(); } catch { }
            Application.Current.Shutdown();
        }
    }
}
