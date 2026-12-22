// SPDX-License-Identifier: MIT-0
// Clawd Standalone Desktop Pet v2.2.0 for Google Antigravity (Windows .NET Framework 4.x WPF).
// - Pixel-perfect anchoring onto Antigravity's real composer card (`surface-composer`) via read-only
//   Windows UI Automation on a background thread (auto-adapts to sidebar toggle, split panes,
//   multi-line input growth, HiDPI, and dark/light theme; hides cleanly when covered by other apps).
// - Unified 60fps CompositionTarget.Rendering VSync loop with DSH-parity animation cadence.
// - Full-screen click-through pixel particle overlay (twin jetpack 1.2s dotted smoke trails,
//   cloud entrance puffs, and landing/hop dust bursts — never clipped by the pet window).
// - Authentic 8-bit stepped pixel status bar (2px cutout corners, drop shadow, pixel tail,
//   exact DSH pastel palettes for dark/light themes, centered on torso x=22 with dynamic lift).
// - 1:1 DSH Newtonian drag & release physics: free dragging anywhere (including below the input box),
//   short_fall -> ballistic parabolic hops, rim_drop -> hop_pause -> hop_arc, and freefall ->
//   parachute / twin jetpack (2-stage cruise->approach->brake) / aviator-goggle wings.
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
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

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

    internal class PixelParticle
    {
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public double Age;
        public double MaxAge;
        public Rectangle Visual;
    }

    /// <summary>
    /// Full-screen click-through transparent overlay for pixel particles (jetpack smoke trails,
    /// cloud puffs, landing dust). Auto-hides whenever zero particles are alive.
    /// </summary>
    internal class ParticleOverlayWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        private readonly Canvas _canvas = new Canvas();
        private readonly List<PixelParticle> _particles = new List<PixelParticle>();
        private double _originX;
        private double _originY;

        public bool HasParticles { get { return _particles.Count > 0; } }

        public ParticleOverlayWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            IsHitTestVisible = false;
            Focusable = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            SyncScreenBounds();
            _canvas.Background = Brushes.Transparent;
            _canvas.IsHitTestVisible = false;
            Content = _canvas;
        }

        private void SyncScreenBounds()
        {
            _originX = SystemParameters.VirtualScreenLeft;
            _originY = SystemParameters.VirtualScreenTop;
            Left = _originX;
            Top = _originY;
            Width = Math.Max(320.0, SystemParameters.VirtualScreenWidth);
            Height = Math.Max(240.0, SystemParameters.VirtualScreenHeight);
            _canvas.Width = Width;
            _canvas.Height = Height;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var helper = new WindowInteropHelper(this);
            int ex = GetWindowLong(helper.Handle, GWL_EXSTYLE);
            SetWindowLong(helper.Handle, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        }

        public void Spawn(double screenX, double screenY, double size, Color color, double maxAge, double vx, double vy)
        {
            if (_particles.Count == 0)
            {
                SyncScreenBounds();
                if (!IsVisible) Show();
            }
            if (_particles.Count >= 90)
            {
                _canvas.Children.Remove(_particles[0].Visual);
                _particles.RemoveAt(0);
            }
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            var rect = new Rectangle
            {
                Width = size,
                Height = size,
                Fill = brush,
                SnapsToDevicePixels = true,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(rect, Math.Round(screenX - _originX));
            Canvas.SetTop(rect, Math.Round(screenY - _originY));
            _canvas.Children.Add(rect);
            _particles.Add(new PixelParticle
            {
                X = screenX,
                Y = screenY,
                Vx = vx,
                Vy = vy,
                Age = 0.0,
                MaxAge = maxAge,
                Visual = rect
            });
        }

        public void Step(double dt)
        {
            if (_particles.Count == 0) return;
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                PixelParticle p = _particles[i];
                p.Age += dt;
                if (p.Age >= p.MaxAge)
                {
                    _canvas.Children.Remove(p.Visual);
                    _particles.RemoveAt(i);
                    continue;
                }
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
                p.Visual.Opacity = Math.Max(0.0, 1.0 - p.Age / p.MaxAge) * 0.90;
                Canvas.SetLeft(p.Visual, Math.Round(p.X - _originX));
                Canvas.SetTop(p.Visual, Math.Round(p.Y - _originY));
            }
            if (_particles.Count == 0 && IsVisible) Hide();
        }

        public void ClearAll()
        {
            _canvas.Children.Clear();
            _particles.Clear();
            if (IsVisible) Hide();
        }
    }

    public class ClawdWindow : Window
    {
        private const int PORT = 47831;
        private const string VERSION = "2.2.0";
        private const double GRID_W = 48.0;
        private const double GRID_H = 44.0;
        private const double FEET_Y = 36.0;
        private const int FRAME_W = 192; // 48 * 4 native strip cell
        private const int FRAME_H = 176; // 44 * 4 native strip cell
        private const double WIN_W = 280.0;
        private const double WIN_H = 220.0;

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_ID = 0x434C;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_WIN = 0x0008;
        private const uint VK_C = 0x43;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const uint GA_ROOT = 2;

        private static readonly int[] READY_LIFT = { 0, 8, 9, 8, 0, 0 };
        private static readonly int[] JUMP_LIFT = { 0, 8, 9, 4, 0 };

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private struct DragSample
        {
            public double X;
            public double Y;
            public double TMs;
        }

        private class BallisticHop
        {
            public double Sx, Sy, Ex, Ey;
            public double Vx, Vy, G;
            public double T, Dur;
        }

        private class FlightState
        {
            public string Mode; // cloud | rim_drop | short_fall | hop_pause | hop_arc | freefall | parachute | jetpack | jetpack_brake | wings
            public string Phase; // cruise | approach
            public double X, Y;
            public double Vx, Vy;
            public double StartX, StartY;
            public double Elapsed;
            public double Duration;
            public double PauseDur;
            public double BrakeDur;
            public double SmokeAccum;
            public double WindPhase;
            public double Tilt;
            public string ForcedKind; // "" | "parachute" | "jetpack" | "wings"
            public BallisticHop Hop;
        }

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT lpPoint);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT pt);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        private readonly Dictionary<string, List<BitmapSource>> _strips = new Dictionary<string, List<BitmapSource>>();
        private readonly Canvas _root = new Canvas();
        private readonly Image _sprite = new Image();
        private readonly Rectangle _hitbox = new Rectangle();

        // Authentic 8-bit stepped pixel status bar (3x4 Grid with 2px cutout corners + pixel drop shadow + tail)
        private readonly Grid _chipHost = new Grid();
        private readonly Grid _chipGrid = new Grid();
        private readonly Rectangle _chipTopBar = new Rectangle();
        private readonly Rectangle _chipLeftBar = new Rectangle();
        private readonly Rectangle _chipRightBar = new Rectangle();
        private readonly Border _chipBodyBg = new Border();
        private readonly TextBlock _chipText = new TextBlock();
        private readonly Rectangle _chipBotBar = new Rectangle();
        private readonly Rectangle _chipTailFill = new Rectangle();
        private readonly Rectangle _chipShadowBar = new Rectangle();
        private readonly Rectangle _chipTailTip = new Rectangle();

        private readonly ScaleTransform _flipScale = new ScaleTransform(1.0, 1.0);
        private readonly RotateTransform _tiltRot = new RotateTransform(0.0);
        private readonly TranslateTransform _chipLift = new TranslateTransform(0.0, 0.0);

        private readonly ParticleOverlayWindow _particles = new ParticleOverlayWindow();
        private readonly DispatcherTimer _propBeatTimer = new DispatcherTimer();
        private readonly DispatcherTimer _resumeTimer = new DispatcherTimer();
        private readonly Random _rng = new Random();
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        private HttpListener _listener;
        private Thread _httpThread;
        private Thread _uiaThread;
        private volatile bool _shuttingDown = false;
        private IntPtr _myHwnd = IntPtr.Zero;

        // Background UIA shared state (physical pixels, protected by _uiaLock)
        private readonly object _uiaLock = new object();
        private IntPtr _uiaAgyHwnd = IntPtr.Zero;
        private uint _uiaAgyPid = 0;
        private RECT _uiaAgyWinPx;
        private bool _uiaHasAgyWin = false;
        private RECT _uiaComposerPx;
        private bool _uiaHasComposer = false;
        private bool _uiaThemeDetected = false;
        private bool _uiaLightTheme = false;
        private bool _uiaOccluded = false;
        private volatile bool _uiaPaused = false;

        // Cached logical rects on UI thread
        private Rect _trackedAgyRect = Rect.Empty;
        private Rect _trackedComposerRect = Rect.Empty;
        private bool _hasRealComposer = false;
        private bool _occludedByOtherApp = false;

        // Core agent & prop state machine
        private readonly Dictionary<string, DateTime> _activeSessions = new Dictionary<string, DateTime>();
        private volatile int _sessionCount = 0;
        private string _agentState = "idle"; // idle | running | ready | needs_input | blocked | compacting | snooze | lurk
        private string _statusLabel = "";
        private bool _compacting = false;
        private string _compactProp = "broom"; // broom | headphones
        private bool _wantIdleHeadphones = false;
        private string _activeProp = "none";   // none | laptop | juggle | broom | headphones
        private bool _propBeatPending = false;

        private string _animPhase = "cloud_ride";
        private string _nextPhase = "idle";
        private int _frameIdx = 0;
        private int _forcedJumpFrame = -1;
        private bool _manualCelebrate = false;
        private int _typingCycles = 0;
        private int _chillTicks = 0;
        private double _mouseStillSec = 0.0;
        private int _idleShowsInWindow = 0;
        private int _lastCursorX = int.MinValue;
        private int _lastCursorY = int.MinValue;
        private double _lastCursorPollSec = 0.0;

        // Unified 60fps VSync loop clocks
        private double _lastRenderSec = 0.0;
        private double _lastAnimSec = 0.0;
        private double _lastSpinSec = 0.0;
        private double _lastFsSec = 0.0;

        // Visual preferences
        private double _scale = 2.0;
        private bool _patrolEnabled = true;
        private bool _showChip = true;
        private bool _autoHideFullscreen = true;
        private bool _userHidden = false;
        private bool _lightTheme = false;

        // Anchor & strict input-box roaming (default home = top-right corner relX = 1.0)
        private string _anchorMode = "input-rim"; // input-rim | taskbar
        private double _inputRimBottomOffset = 108.0; // fallback only when UIA composer unavailable
        private double _inputRimRightBias = 0.0;      // fallback only when UIA composer unavailable
        private double _uiaNudgeX = 0.0;              // optional Shift+Drag / Nudge offset on top of exact UIA rect
        private double _uiaNudgeY = 0.0;
        private double _inputRimRelX = 1.0;
        private string _roamState = "home"; // home | scoot_left | stroll_out | stroll_pause | return_home
        private double _strollTargetRel = 1.0;
        private double _midStopRel = -1.0;
        private string _midStopMode = "";
        private double _nextBeatSec = 15.0;
        private bool _didFirstBeat = false;
        private bool _didStrollShow = false;
        private string _pendingIdleShow = "";
        private string _lastIdleShow = "";
        private int _codingLoops = 0;
        private readonly string _anchorConfigPath;

        // Drag, inertia tilt, Newtonian flight & post-drag resume
        private bool _dragging = false;
        private bool _shiftCalibrating = false;
        private Point _dragStartScreen;
        private double _dragStartLeft, _dragStartTop;
        private double _lastDragX;
        private double _dragTilt = 0.0;
        private double _targetTilt = 0.0;
        private readonly List<DragSample> _dragSamples = new List<DragSample>();
        private FlightState _flight = null;
        private int _highFlightCount = 0;
        private int _lowFlightCount = 0;
        private bool _suspendedWork = false;
        private string _dockEdge = null; // null | "left" | "right"

        // Gaze anti-flicker hysteresis
        private int _lastLookIdx = -1;
        private DateTime _lastLookChange = DateTime.MinValue;

        private static readonly string[] SPINNER = { "\u00B7", "\u2722", "\u2733", "\u2736", "\u273B", "\u273D", "\u273B", "\u2736", "\u2733", "\u2722" };
        private static readonly string[] VERBS = { "Thinking\u2026", "Cogitating\u2026", "Clauding\u2026", "Baking\u2026", "Mulling\u2026", "Pondering\u2026" };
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
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            string cfgDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".clawd-pet");
            _anchorConfigPath = System.IO.Path.Combine(cfgDir, "anchor.txt");
            LoadAnchorPrefs();
            DetectSystemTheme();

            LoadAllStrips();
            BuildUi();
            BuildContextMenu();

            _propBeatTimer.Interval = TimeSpan.FromMilliseconds(300);
            _propBeatTimer.Tick += OnPropBeatTick;

            _resumeTimer.Interval = TimeSpan.FromMilliseconds(700);
            _resumeTimer.Tick += OnResumeTimerTick;

            StartUiaTrackerThread();
            StartHttpServer();
        }

        private void DetectSystemTheme()
        {
            try
            {
                object val = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 0);
                if (val is int) _lightTheme = ((int)val) != 0;
            }
            catch { _lightTheme = false; }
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
                    else if (k == "rimOffset" && double.TryParse(v, out dv)) _inputRimBottomOffset = Clamp(dv, 36.0, 420.0);
                    else if (k == "rimRightBias" && double.TryParse(v, out dv)) _inputRimRightBias = Clamp(dv, -360.0, 360.0);
                    else if (k == "uiaNudgeX" && double.TryParse(v, out dv)) _uiaNudgeX = Clamp(dv, -240.0, 240.0);
                    else if (k == "uiaNudgeY" && double.TryParse(v, out dv)) _uiaNudgeY = Clamp(dv, -160.0, 160.0);
                    else if (k == "scale" && double.TryParse(v, out dv)) _scale = Clamp(dv, 1.5, 3.0);
                    else if (k == "compactStyle" && (v == "broom" || v == "headphones")) _compactProp = v;
                }
            }
            catch { }
        }

        private void SaveAnchorPrefs()
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_anchorConfigPath));
                File.WriteAllText(_anchorConfigPath,
                    string.Format("mode={0}\nrimOffset={1:0}\nrimRightBias={2:0}\nuiaNudgeX={3:0}\nuiaNudgeY={4:0}\nscale={5:0.0}\ncompactStyle={6}\n",
                        _anchorMode, _inputRimBottomOffset, _inputRimRightBias, _uiaNudgeX, _uiaNudgeY, _scale, _compactProp),
                    Encoding.UTF8);
            }
            catch { }
        }

        private void LoadAllStrips()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string assetsDir = System.IO.Path.Combine(baseDir, "assets");
            if (!Directory.Exists(assetsDir))
            {
                string parent = System.IO.Path.GetDirectoryName(baseDir.TrimEnd('\\'));
                if (!string.IsNullOrEmpty(parent)) assetsDir = System.IO.Path.Combine(parent, "assets");
            }
            string[] names = {
                "idle", "enter_laptop", "typing", "typing_blink", "exit_laptop",
                "wave", "jump", "ready", "walk_right", "walk_left",
                "waiting", "blocked", "lurk", "snooze", "stretch", "look16",
                "cloud_ride", "cloud_hop", "parachute", "parachute_land",
                "jetpack", "jetpack_brake", "jetpack_land", "wings", "weights",
                "drag_dangle", "freefall", "land_dust", "ta_da", "rim_duck",
                "enter_headphones", "headphones", "exit_headphones",
                "enter_sweep", "sweep", "exit_sweep",
                "enter_juggle", "juggle", "exit_juggle",
                "build_snowman", "christmas_gift",
                "enter_laptop_coding", "laptop_coding", "exit_laptop_coding"
            };
            foreach (string name in names)
            {
                var list = new List<BitmapSource>();
                string path = System.IO.Path.Combine(assetsDir, name + ".png");
                if (File.Exists(path))
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(path, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();

                    int fw = bmp.PixelHeight >= FRAME_H ? FRAME_W : 144;
                    int fh = bmp.PixelHeight >= FRAME_H ? FRAME_H : Math.Min(128, bmp.PixelHeight);
                    int count = Math.Max(1, bmp.PixelWidth / fw);
                    for (int i = 0; i < count; i++)
                    {
                        int x = i * fw;
                        if (x + fw > bmp.PixelWidth) break;
                        var crop = new CroppedBitmap(bmp, new Int32Rect(x, 0, fw, fh));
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
            _root.UseLayoutRounding = true;

            // Authentic 8-bit stepped pixel status bar (2px cutout corners, drop shadow, centered pixel tail)
            _chipGrid.HorizontalAlignment = HorizontalAlignment.Center;
            _chipGrid.UseLayoutRounding = true;
            _chipGrid.SnapsToDevicePixels = true;
            _chipGrid.IsHitTestVisible = false;
            _chipGrid.Visibility = Visibility.Collapsed;

            _chipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });
            _chipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _chipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });

            _chipGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2) }); // Row 0: top border
            _chipGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });  // Row 1: body
            _chipGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2) }); // Row 2: bottom border + inner tail cut
            _chipGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2) }); // Row 3: pixel shadow + tail tip

            _chipTopBar.Height = 2;
            _chipTopBar.SnapsToDevicePixels = true;
            Grid.SetRow(_chipTopBar, 0);
            Grid.SetColumn(_chipTopBar, 1);
            _chipGrid.Children.Add(_chipTopBar);

            _chipLeftBar.Width = 2;
            _chipLeftBar.SnapsToDevicePixels = true;
            Grid.SetRow(_chipLeftBar, 1);
            Grid.SetColumn(_chipLeftBar, 0);
            _chipGrid.Children.Add(_chipLeftBar);

            _chipRightBar.Width = 2;
            _chipRightBar.SnapsToDevicePixels = true;
            Grid.SetRow(_chipRightBar, 1);
            Grid.SetColumn(_chipRightBar, 2);
            _chipGrid.Children.Add(_chipRightBar);

            _chipText.FontFamily = new FontFamily("Consolas");
            _chipText.FontSize = 11.0;
            _chipText.FontWeight = FontWeights.Bold;
            TextOptions.SetTextFormattingMode(_chipText, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(_chipText, TextRenderingMode.ClearType);

            _chipBodyBg.Padding = new Thickness(7, 2, 7, 2);
            _chipBodyBg.SnapsToDevicePixels = true;
            _chipBodyBg.Child = _chipText;
            Grid.SetRow(_chipBodyBg, 1);
            Grid.SetColumn(_chipBodyBg, 1);
            _chipGrid.Children.Add(_chipBodyBg);

            _chipBotBar.Height = 2;
            _chipBotBar.SnapsToDevicePixels = true;
            Grid.SetRow(_chipBotBar, 2);
            Grid.SetColumn(_chipBotBar, 1);
            _chipGrid.Children.Add(_chipBotBar);

            _chipTailFill.Width = 4;
            _chipTailFill.Height = 2;
            _chipTailFill.HorizontalAlignment = HorizontalAlignment.Center;
            _chipTailFill.SnapsToDevicePixels = true;
            Grid.SetRow(_chipTailFill, 2);
            Grid.SetColumn(_chipTailFill, 1);
            _chipGrid.Children.Add(_chipTailFill);

            _chipShadowBar.Height = 2;
            _chipShadowBar.SnapsToDevicePixels = true;
            Grid.SetRow(_chipShadowBar, 3);
            Grid.SetColumn(_chipShadowBar, 1);
            _chipGrid.Children.Add(_chipShadowBar);

            _chipTailTip.Width = 4;
            _chipTailTip.Height = 2;
            _chipTailTip.HorizontalAlignment = HorizontalAlignment.Center;
            _chipTailTip.SnapsToDevicePixels = true;
            Grid.SetRow(_chipTailTip, 3);
            Grid.SetColumn(_chipTailTip, 1);
            _chipGrid.Children.Add(_chipTailTip);

            _chipHost.Width = WIN_W;
            _chipHost.IsHitTestVisible = false;
            _chipHost.RenderTransform = _chipLift;
            _chipHost.Children.Add(_chipGrid);
            _root.Children.Add(_chipHost);

            var tg = new TransformGroup();
            tg.Children.Add(_flipScale);
            tg.Children.Add(_tiltRot);

            RenderOptions.SetBitmapScalingMode(_sprite, BitmapScalingMode.NearestNeighbor);
            _sprite.SnapsToDevicePixels = true;
            _sprite.RenderTransformOrigin = new Point(0.5, 0.45);
            _sprite.RenderTransform = tg;
            _sprite.IsHitTestVisible = false;
            _root.Children.Add(_sprite);

            // Tight body-only hitbox so empty transparent canvas never intercepts Antigravity clicks!
            _hitbox.Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            _hitbox.Cursor = Cursors.Hand;
            _hitbox.MouseEnter += OnSpriteMouseEnter;
            _hitbox.MouseLeftButtonDown += OnSpriteMouseDown;
            _hitbox.MouseMove += OnSpriteMouseMove;
            _hitbox.MouseLeftButtonUp += OnSpriteMouseUp;
            _hitbox.LostMouseCapture += OnSpriteLostMouseCapture;
            _hitbox.MouseDown += OnSpriteMiddleClick;
            _root.Children.Add(_hitbox);

            Content = _root;
            ApplyScale();
        }

        private void ApplyScale()
        {
            double sw = GRID_W * _scale;
            double sh = GRID_H * _scale;
            double sprLeft = Math.Round((WIN_W - sw) * 0.5);

            _sprite.Width = sw;
            _sprite.Height = sh;
            Canvas.SetLeft(_sprite, sprLeft);
            Canvas.SetBottom(_sprite, 0);

            // Tight hitbox around Clawd's torso (x=10..38, y=18..40)
            _hitbox.Width = Math.Round(28.0 * _scale);
            _hitbox.Height = Math.Round(22.0 * _scale);
            Canvas.SetLeft(_hitbox, Math.Round(sprLeft + 10.0 * _scale));
            Canvas.SetBottom(_hitbox, Math.Round(4.0 * _scale));

            // Center pixel status bar dead-on torso visual center x=22 (-2*scale from sprite center 24)
            // Snug 7px above head top (matching DSH's HEAD_TOP_Y - 7px gap!)
            Canvas.SetLeft(_chipHost, Math.Round(-2.0 * _scale));
            Canvas.SetBottom(_chipHost, Math.Round((GRID_H - 22.0) * _scale + 7.0));
        }

        private void BuildContextMenu()
        {
            var menu = new ContextMenu();

            var mDuck = new MenuItem { Header = "Peek-a-Boo (Rim Duck)" };
            mDuck.Click += (s, e) => TriggerRimDuck();

            var mCloud = new MenuItem { Header = "Replay Cloud Entrance" };
            mCloud.Click += (s, e) => StartCloudEntrance();

            var mWork = new MenuItem { Header = "Preview: Laptop Typing (1 Session)" };
            mWork.Click += (s, e) => { _activeSessions.Clear(); ApplyExternalState("running", "", "demo-1"); };

            var mJuggle = new MenuItem { Header = "Preview: Multi-Project Juggle (2 Sessions)" };
            mJuggle.Click += (s, e) =>
            {
                _activeSessions["demo-1"] = DateTime.UtcNow;
                ApplyExternalState("running", "", "demo-2");
            };

            var mCompact = new MenuItem { Header = "Preview: Context Cleanup" };
            mCompact.Click += (s, e) => ApplyExternalState("compacting", "", "demo-1");

            var mChill = new MenuItem { Header = "Toggle Chill Headphones" };
            mChill.Click += (s, e) =>
            {
                _activeSessions.Clear();
                _compacting = false;
                _agentState = "idle";
                CancelIdleShow();
                _wantIdleHeadphones = !_wantIdleHeadphones;
                _chillTicks = 0;
                ReconcileProp();
                UpdateChip();
            };

            var mIdleShows = new MenuItem { Header = "Preview Idle Animations" };
            var mSnow = new MenuItem { Header = "Build Snowman (In Place)" };
            mSnow.Click += (s, e) => TriggerIdlePreview("build_snowman");
            var mXmas = new MenuItem { Header = "Christmas Gift Mini-Clawd" };
            mXmas.Click += (s, e) => TriggerIdlePreview("christmas_gift");
            var mCodeIdle = new MenuItem { Header = "Laptop Coding" };
            mCodeIdle.Click += (s, e) => TriggerIdlePreview("laptop_coding");
            var mWeights = new MenuItem { Header = "Mini Weights" };
            mWeights.Click += (s, e) => TriggerIdlePreview("weights");
            var mSnooze = new MenuItem { Header = "Snooze (Z z z)" };
            mSnooze.Click += (s, e) =>
            {
                if (_dragging || _flight != null) return;
                _activeSessions.Clear(); _sessionCount = 0; _compacting = false; _wantIdleHeadphones = false;
                _activeProp = "none"; CancelPropBeat(); CancelIdleShow();
                _agentState = "snooze"; _animPhase = "snooze"; _frameIdx = 0;
                UpdateChip();
            };
            mIdleShows.Items.Add(mSnow);
            mIdleShows.Items.Add(mXmas);
            mIdleShows.Items.Add(mCodeIdle);
            mIdleShows.Items.Add(mWeights);
            mIdleShows.Items.Add(mSnooze);

            var mDone = new MenuItem { Header = "Preview: Stow & Cheer (^ ^)" };
            mDone.Click += (s, e) => { _activeSessions.Clear(); _compacting = false; ApplyExternalState("ready", "", "demo-1"); };

            var mIdle = new MenuItem { Header = "Set Idle" };
            mIdle.Click += (s, e) => { _activeSessions.Clear(); _compacting = false; _wantIdleHeadphones = false; CancelIdleShow(); ApplyExternalState("idle", "", "demo-1"); };

            var mFlights = new MenuItem { Header = "Preview Recovery Flights" };
            var mChute = new MenuItem { Header = "Parachute Drop" };
            mChute.Click += (s, e) => TriggerDemoFlight("parachute");
            var mJet = new MenuItem { Header = "Twin Jetpack Return" };
            mJet.Click += (s, e) => TriggerDemoFlight("jetpack");
            var mWings = new MenuItem { Header = "Goggle Wings Glide" };
            mWings.Click += (s, e) => TriggerDemoFlight("wings");
            mFlights.Items.Add(mChute);
            mFlights.Items.Add(mJet);
            mFlights.Items.Add(mWings);

            var mCompactStyle = new MenuItem { Header = "Context Cleanup Style" };
            var mBroom = new MenuItem { Header = "Mini Broom (Default)", IsCheckable = true, IsChecked = (_compactProp == "broom") };
            var mPhones = new MenuItem { Header = "Headphones Groove", IsCheckable = true, IsChecked = (_compactProp == "headphones") };
            mBroom.Click += (s, e) => { _compactProp = "broom"; mBroom.IsChecked = true; mPhones.IsChecked = false; SaveAnchorPrefs(); ReconcileProp(); };
            mPhones.Click += (s, e) => { _compactProp = "headphones"; mBroom.IsChecked = false; mPhones.IsChecked = true; SaveAnchorPrefs(); ReconcileProp(); };
            mCompactStyle.Items.Add(mBroom);
            mCompactStyle.Items.Add(mPhones);

            var mAnchor = new MenuItem { Header = "Anchor Position (Auto-Tracked; Shift+Drag to Nudge)" };
            var mRim = new MenuItem { Header = "Antigravity Input Box Top-Right (Default)" };
            mRim.Click += (s, e) => { _anchorMode = "input-rim"; _dockEdge = null; _inputRimRelX = 1.0; _roamState = "home"; SaveAnchorPrefs(); SyncTrackedRectsFromUia(); ApplyAnchorPosition(); };
            var mBar = new MenuItem { Header = "Desktop Taskbar" };
            mBar.Click += (s, e) => { _anchorMode = "taskbar"; _dockEdge = null; _inputRimRelX = 1.0; _roamState = "home"; SaveAnchorPrefs(); ApplyAnchorPosition(); };
            var mUp = new MenuItem { Header = "Nudge Input Rim Up 2px" };
            mUp.Click += (s, e) =>
            {
                if (_hasRealComposer) _uiaNudgeY = Clamp(_uiaNudgeY - 2.0, -160.0, 160.0);
                else _inputRimBottomOffset = Math.Min(420.0, _inputRimBottomOffset + 2.0);
                SaveAnchorPrefs(); ApplyAnchorPosition();
            };
            var mDown = new MenuItem { Header = "Nudge Input Rim Down 2px" };
            mDown.Click += (s, e) =>
            {
                if (_hasRealComposer) _uiaNudgeY = Clamp(_uiaNudgeY + 2.0, -160.0, 160.0);
                else _inputRimBottomOffset = Math.Max(36.0, _inputRimBottomOffset - 2.0);
                SaveAnchorPrefs(); ApplyAnchorPosition();
            };
            var mResetCal = new MenuItem { Header = "Reset Rim Calibration" };
            mResetCal.Click += (s, e) =>
            {
                _inputRimBottomOffset = 108.0;
                _inputRimRightBias = 0.0;
                _uiaNudgeX = 0.0;
                _uiaNudgeY = 0.0;
                _inputRimRelX = 1.0;
                SaveAnchorPrefs();
                ApplyAnchorPosition();
            };
            mAnchor.Items.Add(mRim);
            mAnchor.Items.Add(mBar);
            mAnchor.Items.Add(new Separator());
            mAnchor.Items.Add(mUp);
            mAnchor.Items.Add(mDown);
            mAnchor.Items.Add(mResetCal);

            var mSize = new MenuItem { Header = "Size" };
            foreach (double sc in new[] { 1.5, 2.0, 2.5, 3.0 })
            {
                double cap = sc;
                var mi = new MenuItem { Header = string.Format("{0:0.0}x ({1}x{2}px)", cap, (int)(GRID_W * cap), (int)(GRID_H * cap)) };
                mi.Click += (s, e) => { _scale = cap; ApplyScale(); SaveAnchorPrefs(); ApplyAnchorPosition(); };
                mSize.Items.Add(mi);
            }

            var mPatrol = new MenuItem { Header = "Stroll Inside Input Rim", IsCheckable = true, IsChecked = _patrolEnabled };
            mPatrol.Click += (s, e) => { _patrolEnabled = mPatrol.IsChecked; if (!_patrolEnabled) { _roamState = "home"; _inputRimRelX = 1.0; } };

            var mChip = new MenuItem { Header = "Pixel Status Bar", IsCheckable = true, IsChecked = _showChip };
            mChip.Click += (s, e) => { _showChip = mChip.IsChecked; UpdateChip(); };

            var mHide = new MenuItem { Header = "Hide (Win + Alt + C)" };
            mHide.Click += (s, e) => { _userHidden = true; Hide(); _particles.ClearAll(); };

            var mQuit = new MenuItem { Header = "Quit Clawd" };
            mQuit.Click += (s, e) => ShutdownClean();

            menu.Items.Add(mDuck);
            menu.Items.Add(mCloud);
            menu.Items.Add(new Separator());
            menu.Items.Add(mWork);
            menu.Items.Add(mJuggle);
            menu.Items.Add(mCompact);
            menu.Items.Add(mChill);
            menu.Items.Add(mIdleShows);
            menu.Items.Add(mDone);
            menu.Items.Add(mIdle);
            menu.Items.Add(mFlights);
            menu.Items.Add(new Separator());
            menu.Items.Add(mCompactStyle);
            menu.Items.Add(mAnchor);
            menu.Items.Add(mSize);
            menu.Items.Add(mPatrol);
            menu.Items.Add(mChip);
            menu.Items.Add(new Separator());
            menu.Items.Add(mHide);
            menu.Items.Add(mQuit);
            _hitbox.ContextMenu = menu;
        }

        // -------------------------------------------------------------------------
        // Background Windows UI Automation tracker (real Antigravity surface-composer)
        // -------------------------------------------------------------------------
        private void StartUiaTrackerThread()
        {
            _uiaThread = new Thread(UiaTrackerLoop) { IsBackground = true, Name = "ClawdUiaTracker" };
            _uiaThread.SetApartmentState(ApartmentState.MTA);
            _uiaThread.Start();
        }

        private static bool FindBestAntigravityWindow(out IntPtr bestHwnd, out uint bestPid, out RECT bestRect)
        {
            bestHwnd = IntPtr.Zero;
            bestPid = 0;
            bestRect = new RECT();
            double bestArea = 0;
            try
            {
                var procs = Process.GetProcessesByName("Antigravity");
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
                            bestPid = (uint)p.Id;
                            bestRect = r;
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            return bestHwnd != IntPtr.Zero;
        }

        private static AutomationElement FindComposerCardElement(AutomationElement root, RECT winRect, out bool themeFound, out bool isLight)
        {
            themeFound = false;
            isLight = false;
            try
            {
                // Detect live Antigravity theme (theme-standalone dark/light)
                var grpCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group);
                var groups = root.FindAll(TreeScope.Descendants, grpCond);
                if (groups != null)
                {
                    int limit = Math.Min(groups.Count, 24);
                    for (int i = 0; i < limit; i++)
                    {
                        try
                        {
                            string cls = groups[i].Current.ClassName ?? "";
                            if (cls.IndexOf("theme-standalone", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                themeFound = true;
                                isLight = cls.IndexOf("light", StringComparison.OrdinalIgnoreCase) >= 0
                                    && cls.IndexOf("dark", StringComparison.OrdinalIgnoreCase) < 0;
                                break;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }

            AutomationElement inputEl = null;
            try
            {
                var nameCond = new PropertyCondition(AutomationElement.NameProperty, "Message input");
                inputEl = root.FindFirst(TreeScope.Descendants, nameCond);
            }
            catch { }

            if (inputEl == null)
            {
                // Fallback: look for a visible editable ComboBox/Edit in the lower portion of the Antigravity window
                try
                {
                    var editOrCombo = new OrCondition(
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox),
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)
                    );
                    var cands = root.FindAll(TreeScope.Descendants, editOrCombo);
                    double bestBottom = 0;
                    if (cands != null)
                    {
                        for (int i = 0; i < cands.Count; i++)
                        {
                            try
                            {
                                var cur = cands[i].Current;
                                if (cur.IsOffscreen) continue;
                                Rect br = cur.BoundingRectangle;
                                if (br.IsEmpty || br.Width < 200 || br.Height < 20 || br.Height > 420) continue;
                                string cls = cur.ClassName ?? "";
                                bool looksLikeChat = cls.IndexOf("cursor-text", StringComparison.OrdinalIgnoreCase) >= 0
                                    || cls.IndexOf("max-h-", StringComparison.OrdinalIgnoreCase) >= 0;
                                if (looksLikeChat && br.Bottom > bestBottom && br.Top > winRect.Top + (winRect.Bottom - winRect.Top) * 0.35)
                                {
                                    bestBottom = br.Bottom;
                                    inputEl = cands[i];
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }

            if (inputEl == null) return null;

            try
            {
                Rect inpRect = inputEl.Current.BoundingRectangle;
                var walker = TreeWalker.RawViewWalker;
                AutomationElement cur = inputEl;
                AutomationElement fallbackCard = null;
                for (int lvl = 0; lvl < 10 && cur != null; lvl++)
                {
                    string cls = "";
                    Rect br = Rect.Empty;
                    try
                    {
                        cls = cur.Current.ClassName ?? "";
                        br = cur.Current.BoundingRectangle;
                    }
                    catch { break; }

                    if (cls.IndexOf("surface-composer", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        // Prefer outer `surface-composer ` border wrapper over inner `surface-composer-card`
                        if (cls.IndexOf("surface-composer-card", StringComparison.OrdinalIgnoreCase) < 0)
                            return cur;
                        fallbackCard = cur;
                    }
                    else if (fallbackCard == null && lvl >= 2 && !br.IsEmpty
                        && br.Width >= inpRect.Width && br.Width <= inpRect.Width + 90
                        && br.Height >= inpRect.Height + 24 && br.Height <= 560)
                    {
                        fallbackCard = cur;
                    }
                    cur = walker.GetParent(cur);
                }
                return fallbackCard ?? inputEl;
            }
            catch { return null; }
        }

        private bool IsComposerOccluded(IntPtr agyHwnd, uint agyPid, RECT compPx, bool hasComp)
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                if (fg == agyHwnd || (_myHwnd != IntPtr.Zero && fg == _myHwnd)) return false;
                uint fgPid = 0;
                GetWindowThreadProcessId(fg, out fgPid);
                if (fgPid == agyPid) return false;

                if (!hasComp) return true;

                // Sample 2 points inside the composer card safely below Clawd's window bottom (y + 42px)
                int sampleY = Math.Min(compPx.Bottom - 8, compPx.Top + 42);
                if (sampleY < compPx.Top + 4) sampleY = (compPx.Top + compPx.Bottom) / 2;
                POINT[] pts = {
                    new POINT { X = (compPx.Left + compPx.Right) / 2, Y = sampleY },
                    new POINT { X = Math.Max(compPx.Left + 24, compPx.Right - 48), Y = sampleY }
                };
                foreach (POINT pt in pts)
                {
                    IntPtr hit = WindowFromPoint(pt);
                    if (hit == IntPtr.Zero) continue;
                    IntPtr rootHit = GetAncestor(hit, GA_ROOT);
                    if (rootHit == IntPtr.Zero) rootHit = hit;
                    if (rootHit == agyHwnd) return false;
                    uint hitPid = 0;
                    GetWindowThreadProcessId(rootHit, out hitPid);
                    if (hitPid == agyPid) return false;
                }
                return true;
            }
            catch { return false; }
        }

        private void UiaTrackerLoop()
        {
            AutomationElement cachedComposer = null;
            IntPtr cachedHwnd = IntPtr.Zero;
            DateTime lastFullScan = DateTime.MinValue;

            while (!_shuttingDown)
            {
                try
                {
                    if (_uiaPaused)
                    {
                        Thread.Sleep(120);
                        continue;
                    }

                    IntPtr agyHwnd;
                    uint agyPid;
                    RECT agyWinPx;
                    bool hasWin = FindBestAntigravityWindow(out agyHwnd, out agyPid, out agyWinPx);

                    if (!hasWin)
                    {
                        cachedComposer = null;
                        cachedHwnd = IntPtr.Zero;
                        lock (_uiaLock)
                        {
                            _uiaHasAgyWin = false;
                            _uiaHasComposer = false;
                            _uiaAgyHwnd = IntPtr.Zero;
                            _uiaAgyPid = 0;
                            _uiaOccluded = false;
                        }
                        Thread.Sleep(320);
                        continue;
                    }

                    if (cachedHwnd != agyHwnd)
                    {
                        cachedComposer = null;
                        cachedHwnd = agyHwnd;
                    }

                    bool hasComp = false;
                    RECT compPx = new RECT();
                    bool themeFound = false;
                    bool isLight = false;

                    // Fast path (<1ms): read cached surface-composer element directly
                    if (cachedComposer != null)
                    {
                        try
                        {
                            bool offscreen = cachedComposer.Current.IsOffscreen;
                            Rect br = cachedComposer.Current.BoundingRectangle;
                            if (!offscreen && !br.IsEmpty && br.Width >= 140 && br.Height >= 36
                                && br.Left >= agyWinPx.Left - 24 && br.Right <= agyWinPx.Right + 24
                                && br.Top >= agyWinPx.Top && br.Bottom <= agyWinPx.Bottom + 24)
                            {
                                compPx.Left = (int)Math.Round(br.Left);
                                compPx.Top = (int)Math.Round(br.Top);
                                compPx.Right = (int)Math.Round(br.Right);
                                compPx.Bottom = (int)Math.Round(br.Bottom);
                                hasComp = true;
                            }
                            else
                            {
                                cachedComposer = null;
                            }
                        }
                        catch
                        {
                            cachedComposer = null;
                        }
                    }

                    // Slow path (throttled every 550ms when cache empty)
                    if (!hasComp && (DateTime.UtcNow - lastFullScan).TotalMilliseconds >= 550)
                    {
                        lastFullScan = DateTime.UtcNow;
                        try
                        {
                            AutomationElement root = AutomationElement.FromHandle(agyHwnd);
                            if (root != null)
                            {
                                AutomationElement found = FindComposerCardElement(root, agyWinPx, out themeFound, out isLight);
                                if (found != null)
                                {
                                    Rect br = found.Current.BoundingRectangle;
                                    if (!br.IsEmpty && br.Width >= 140 && br.Height >= 36)
                                    {
                                        cachedComposer = found;
                                        compPx.Left = (int)Math.Round(br.Left);
                                        compPx.Top = (int)Math.Round(br.Top);
                                        compPx.Right = (int)Math.Round(br.Right);
                                        compPx.Bottom = (int)Math.Round(br.Bottom);
                                        hasComp = true;
                                    }
                                }
                            }
                        }
                        catch { cachedComposer = null; }
                    }

                    bool occluded = IsComposerOccluded(agyHwnd, agyPid, compPx, hasComp);

                    lock (_uiaLock)
                    {
                        _uiaHasAgyWin = true;
                        _uiaAgyHwnd = agyHwnd;
                        _uiaAgyPid = agyPid;
                        _uiaAgyWinPx = agyWinPx;
                        _uiaHasComposer = hasComp;
                        _uiaComposerPx = compPx;
                        _uiaOccluded = occluded;
                        if (themeFound)
                        {
                            _uiaThemeDetected = true;
                            _uiaLightTheme = isLight;
                        }
                    }
                }
                catch { }

                Thread.Sleep(110);
            }
        }

        private Rect DeviceRectToLogical(RECT r)
        {
            Point tl = new Point(r.Left, r.Top);
            Point br = new Point(r.Right, r.Bottom);
            var src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                tl = src.CompositionTarget.TransformFromDevice.Transform(tl);
                br = src.CompositionTarget.TransformFromDevice.Transform(br);
            }
            return new Rect(tl, br);
        }

        private void SyncTrackedRectsFromUia()
        {
            bool hasWin, hasComp, themeDet, lightVal, occ;
            RECT winPx, compPx;
            lock (_uiaLock)
            {
                hasWin = _uiaHasAgyWin;
                winPx = _uiaAgyWinPx;
                hasComp = _uiaHasComposer;
                compPx = _uiaComposerPx;
                themeDet = _uiaThemeDetected;
                lightVal = _uiaLightTheme;
                occ = _uiaOccluded;
            }

            _trackedAgyRect = hasWin ? DeviceRectToLogical(winPx) : Rect.Empty;
            _hasRealComposer = hasWin && hasComp;
            _trackedComposerRect = _hasRealComposer ? DeviceRectToLogical(compPx) : Rect.Empty;
            _occludedByOtherApp = hasWin && occ;

            if (themeDet && lightVal != _lightTheme)
            {
                _lightTheme = lightVal;
                UpdateChip();
            }
        }

        private void GetActiveTrackBounds(out double minLeft, out double maxLeft, out double targetTop)
        {
            var wa = SystemParameters.WorkArea;
            double sprLeftInWin = (WIN_W - GRID_W * _scale) * 0.5;
            double feetFromWinBottom = (GRID_H - FEET_Y) * _scale; // 8 * scale

            if (_anchorMode == "input-rim" && _hasRealComposer && !_trackedComposerRect.IsEmpty && _trackedComposerRect.Width > 100)
            {
                // Pixel-exact lock onto Antigravity's real `surface-composer` rounded card!
                double cardLeft = _trackedComposerRect.Left + _uiaNudgeX;
                double cardRight = _trackedComposerRect.Right + _uiaNudgeX;
                double cardTop = _trackedComposerRect.Top + _uiaNudgeY;

                const double cornerInset = 22.0; // strictly inside rounded-2xl corners!
                minLeft = Math.Round(cardLeft + cornerInset - sprLeftInWin - 14.0 * _scale);
                maxLeft = Math.Max(minLeft, Math.Round(cardRight - (cornerInset + 2.0) - sprLeftInWin - 30.0 * _scale));
                targetTop = Math.Round(cardTop - WIN_H + feetFromWinBottom + 1.0);
                return;
            }

            if (_anchorMode == "input-rim" && !_trackedAgyRect.IsEmpty && _trackedAgyRect.Width > 420)
            {
                // Graceful fallback only if UIA couldn't locate `surface-composer`
                double sidebarW = _trackedAgyRect.Width > 840 ? 256.0 : 20.0;
                double paneLeft = _trackedAgyRect.Left + sidebarW;
                double paneW = Math.Max(220.0, _trackedAgyRect.Right - paneLeft);
                double composerW = Math.Min(paneW - 48.0, 768.0);
                double trackLeft = paneLeft + (paneW - composerW) * 0.5 + _inputRimRightBias;
                double trackRight = trackLeft + composerW;
                trackLeft = Clamp(trackLeft, _trackedAgyRect.Left + 24.0, _trackedAgyRect.Right - 160.0);
                trackRight = Clamp(trackRight, trackLeft + 140.0, _trackedAgyRect.Right - 20.0);

                minLeft = Math.Round(trackLeft + 22.0 - sprLeftInWin - 14.0 * _scale);
                maxLeft = Math.Max(minLeft, Math.Round(trackRight - 24.0 - sprLeftInWin - 30.0 * _scale));
                double rimY = _trackedAgyRect.Bottom - _inputRimBottomOffset;
                targetTop = Math.Round(rimY - WIN_H + feetFromWinBottom + 1.0);
                return;
            }

            minLeft = Math.Round(wa.Left + 8.0);
            maxLeft = Math.Max(minLeft, Math.Round(wa.Right - WIN_W - 8.0));
            targetTop = Math.Round(wa.Bottom - WIN_H + feetFromWinBottom);
        }

        private void ApplyAnchorPosition()
        {
            if (_dragging || _flight != null || !string.IsNullOrEmpty(_dockEdge)) return;
            double minL, maxL, targetTop;
            GetActiveTrackBounds(out minL, out maxL, out targetTop);
            Left = Math.Round(minL + (maxL - minL) * Clamp(_inputRimRelX, 0.0, 1.0));
            Top = targetTop;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var helper = new WindowInteropHelper(this);
            _myHwnd = helper.Handle;
            int ex = GetWindowLong(_myHwnd, GWL_EXSTYLE);
            SetWindowLong(_myHwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
            RegisterHotKey(_myHwnd, HOTKEY_ID, MOD_WIN | MOD_ALT, VK_C);
            var src = HwndSource.FromHwnd(_myHwnd);
            if (src != null) src.AddHook(WndProc);

            // Give UIA thread a brief head-start so cloud entrance aims directly at the real composer card!
            for (int i = 0; i < 12; i++)
            {
                SyncTrackedRectsFromUia();
                if (_hasRealComposer) break;
                Thread.Sleep(30);
            }
            ApplyAnchorPosition();
            StartCloudEntrance();

            _lastRenderSec = _clock.Elapsed.TotalSeconds;
            _lastAnimSec = _lastRenderSec;
            _lastSpinSec = _lastRenderSec;
            _lastFsSec = _lastRenderSec;
            CompositionTarget.Rendering += OnCompositionRendering;
        }

        private void StartCloudEntrance()
        {
            CancelPropBeat();
            CancelIdleShow();
            _particles.ClearAll();
            _dockEdge = null;
            _roamState = "home";
            _didStrollShow = false;
            _inputRimRelX = 1.0;
            _wantIdleHeadphones = false;
            _activeProp = "none";

            SyncTrackedRectsFromUia();
            double minL, maxL, targetTop;
            GetActiveTrackBounds(out minL, out maxL, out targetTop);
            double homeX = maxL;
            double homeY = targetTop;

            double sx = Math.Max(SystemParameters.VirtualScreenLeft + 16.0, homeX - 220.0);
            double sy = Math.Max(SystemParameters.VirtualScreenTop + 40.0, homeY - 140.0);
            _flight = new FlightState
            {
                Mode = "cloud",
                StartX = sx,
                StartY = sy,
                X = sx,
                Y = sy,
                Elapsed = 0.0,
                Duration = 1.75,
                SmokeAccum = 0.0,
                Tilt = 0.0
            };
            Left = Math.Round(sx);
            Top = Math.Round(sy);
            _animPhase = "cloud_ride";
            _nextPhase = "idle";
            _frameIdx = 0;
            UpdateChip();
        }

        private void TriggerDemoFlight(string kind)
        {
            if (_dragging) return;
            CancelPropBeat();
            CancelIdleShow();
            _particles.ClearAll();
            _dockEdge = null;
            SyncTrackedRectsFromUia();
            double minL, maxL, targetTop;
            GetActiveTrackBounds(out minL, out maxL, out targetTop);
            double homeX = maxL;
            double homeY = targetTop;

            if (HasWorkActive())
            {
                _suspendedWork = true;
                _activeProp = "none";
                _resumeTimer.Stop();
            }

            double startX = kind == "parachute" ? homeX - 42.0 : (kind == "jetpack" ? homeX - 140.0 : homeX - 120.0);
            double startY = kind == "parachute" ? homeY - 175.0 : (kind == "jetpack" ? homeY + 115.0 : homeY - 82.0);
            double vx = kind == "parachute" ? -18.0 : 32.0;
            double vy = kind == "jetpack" ? 45.0 : -30.0;

            _flight = new FlightState
            {
                Mode = "freefall",
                Phase = "cruise",
                X = startX,
                Y = startY,
                Vx = vx,
                Vy = vy,
                Elapsed = 0.0,
                Duration = 0.21,
                WindPhase = _rng.NextDouble() * Math.PI * 2.0,
                ForcedKind = kind
            };
            Left = Math.Round(startX);
            Top = Math.Round(startY);
            _animPhase = "freefall";
            _nextPhase = "idle";
            _frameIdx = 0;
            UpdateChip();
        }

        private void TriggerRimDuck()
        {
            if (_dragging || _flight != null) return;
            if (_activeProp != "none" || HasWorkActive()) return;
            CancelIdleShow();
            _animPhase = "rim_duck";
            _nextPhase = "idle";
            _frameIdx = 0;
        }

        private void TriggerIdlePreview(string kind)
        {
            if (_dragging || _flight != null) return;
            _activeSessions.Clear();
            _sessionCount = 0;
            _compacting = false;
            _wantIdleHeadphones = false;
            _activeProp = "none";
            _agentState = "idle";
            _mouseStillSec = 0.0;
            _idleShowsInWindow = 0;
            _dockEdge = null;
            CancelPropBeat();
            CancelIdleShow();
            StartIdleShow(kind);
            UpdateChip();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
            {
                _userHidden = !_userHidden;
                if (_userHidden) { Hide(); _particles.ClearAll(); }
                else Show();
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
                        bool hasUia;
                        RECT compPx;
                        lock (_uiaLock)
                        {
                            hasUia = _uiaHasComposer;
                            compPx = _uiaComposerPx;
                        }
                        string resp = string.Format(
                            "{{\"ok\":true,\"pet\":\"clawd\",\"version\":\"{0}\",\"mode\":\"standalone\",\"anchor\":\"{1}\",\"uia\":{2},\"composerPx\":[{3},{4},{5},{6}],\"sessions\":{7}}}",
                            VERSION, _anchorMode, hasUia ? "true" : "false",
                            compPx.Left, compPx.Top, compPx.Right, compPx.Bottom, _sessionCount);
                        WriteJson(ctx.Response, 200, resp);
                    }
                    else if (path == "/state" && ctx.Request.HttpMethod == "POST")
                    {
                        string body;
                        using (var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                            body = sr.ReadToEnd();
                        string st = ExtractJsonStr(body, "state") ?? "idle";
                        string lbl = ExtractJsonStr(body, "label") ?? "";
                        string sid = ExtractJsonStr(body, "session_id") ?? "default";
                        Dispatcher.BeginInvoke(new Action(() => ApplyExternalState(st, lbl, sid)));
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

        private bool HasWorkActive()
        {
            return _compacting || _activeSessions.Count > 0 || _agentState == "needs_input" || _agentState == "blocked";
        }

        private bool HasStrip(string name)
        {
            List<BitmapSource> list;
            return _strips.TryGetValue(name, out list) && list != null && list.Count > 0;
        }

        private void ScheduleNextBeat(string kind)
        {
            // Balanced rhythm tuned so >= 3 idle shows naturally fit inside the 120s mouse-stillness window
            // while still preserving calm perched rest time between beats!
            if (kind == "pause")
                _nextBeatSec = 8.0 + _rng.NextDouble() * 6.0; // 8-14s peaceful stop away from home
            else if (kind == "first" || !_didFirstBeat)
                _nextBeatSec = 12.0 + _rng.NextDouble() * 6.0; // 12-18s first lively beat
            else
                _nextBeatSec = 18.0 + _rng.NextDouble() * 12.0; // 18-30s calm companion cadence
        }

        private void CancelIdleShow()
        {
            _pendingIdleShow = "";
            _midStopRel = -1.0;
            _midStopMode = "";
            _codingLoops = 0;
            _manualCelebrate = false;
            if (_roamState == "scoot_left" || _roamState == "stroll_out" || _roamState == "return_home")
            {
                _roamState = _inputRimRelX >= 0.985 ? "home" : "stroll_pause";
                if (_nextBeatSec <= 0.0)
                    ScheduleNextBeat(_roamState == "home" ? "steady" : "pause");
            }
        }

        private double PickShortStrollTarget(double curRel, bool preferLeft)
        {
            // Balanced single-walk distance: 13%..40% of input-box width (never crosses edge-to-edge!)
            double dist = 0.13 + _rng.NextDouble() * 0.27;
            int dir = preferLeft ? -1 : (_rng.NextDouble() < 0.5 ? -1 : 1);
            if (curRel >= 0.92) dir = -1;
            else if (curRel <= 0.22) dir = 1;
            double tgt = Clamp(curRel + dir * dist, 0.10, 0.95);
            if (Math.Abs(tgt - curRel) < 0.11) tgt = Clamp(curRel - dir * dist, 0.10, 0.95);
            return tgt;
        }

        private void StartShortWalk(double targetRel, string nextState, bool allowMidStop)
        {
            _strollTargetRel = Clamp(targetRel, 0.08, 1.0);
            // Cap any single walk leg strictly to <= 40% of composer width
            if (Math.Abs(_strollTargetRel - _inputRimRelX) > 0.40)
            {
                double sign = _strollTargetRel > _inputRimRelX ? 1.0 : -1.0;
                _strollTargetRel = Clamp(_inputRimRelX + sign * 0.36, 0.08, 1.0);
            }
            _midStopRel = -1.0;
            _midStopMode = "";
            if (allowMidStop && Math.Abs(_strollTargetRel - _inputRimRelX) >= 0.15 && _rng.NextDouble() < 0.35)
            {
                double frac = 0.42 + _rng.NextDouble() * 0.20;
                _midStopRel = _inputRimRelX + (_strollTargetRel - _inputRimRelX) * frac;
                // Halfway stop: ~50% play an in-place idle animation, ~50% simply stop & chill quietly!
                _midStopMode = (!_didStrollShow && _rng.NextDouble() < 0.50) ? "show" : "rest";
            }
            _roamState = nextState;
            _animPhase = _strollTargetRel < _inputRimRelX ? "walk_left" : "walk_right";
            _frameIdx = 0;
        }

        private string PickIdleShow(bool inPlaceOnly = false)
        {
            var pool = new List<KeyValuePair<string, int>>();
            if (HasStrip("build_snowman")) pool.Add(new KeyValuePair<string, int>("build_snowman", 26));
            if ((!inPlaceOnly || _inputRimRelX <= 0.755) && HasStrip("laptop_coding") && HasStrip("enter_laptop_coding") && HasStrip("exit_laptop_coding"))
                pool.Add(new KeyValuePair<string, int>("laptop_coding", 23));
            if ((!inPlaceOnly || _inputRimRelX <= 0.725) && HasStrip("christmas_gift")) pool.Add(new KeyValuePair<string, int>("christmas_gift", 21));
            if (HasStrip("headphones")) pool.Add(new KeyValuePair<string, int>("headphones", 18));
            if (HasStrip("weights")) pool.Add(new KeyValuePair<string, int>("weights", 12));
            if (pool.Count == 0) return "";

            var list = new List<KeyValuePair<string, int>>();
            if (pool.Count > 1)
            {
                foreach (var kv in pool)
                    if (kv.Key != _lastIdleShow) list.Add(kv);
            }
            if (list.Count == 0) list = pool;

            int total = 0;
            foreach (var kv in list) total += kv.Value;
            double r = _rng.NextDouble() * total;
            foreach (var kv in list)
            {
                r -= kv.Value;
                if (r <= 0.0) return kv.Key;
            }
            return list[0].Key;
        }

        private bool StartIdleShow(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return false;
            _lastIdleShow = kind;
            _didFirstBeat = true;
            _idleShowsInWindow++;
            _midStopRel = -1.0;
            _midStopMode = "";

            if (kind == "headphones")
            {
                _wantIdleHeadphones = true;
                _chillTicks = 0;
                ReconcileProp();
                return true;
            }
            if (kind == "weights")
            {
                _animPhase = "weights";
                _nextPhase = "idle";
                _frameIdx = 0;
                return true;
            }
            if (kind == "build_snowman")
            {
                // Plays directly IN PLACE at any position on the input box — zero walk-left needed!
                _pendingIdleShow = "";
                _animPhase = "build_snowman";
                _nextPhase = "idle";
                _frameIdx = 0;
                return true;
            }
            if (kind == "christmas_gift" || kind == "laptop_coding")
            {
                double safeRel = kind == "christmas_gift" ? 0.72 : 0.75;
                if (_anchorMode == "input-rim" && _inputRimRelX > safeRel + 0.015)
                {
                    _pendingIdleShow = kind;
                    _strollTargetRel = safeRel;
                    _didStrollShow = true;
                    _roamState = "scoot_left";
                    _animPhase = "walk_left";
                    _frameIdx = 0;
                    return true;
                }
                _pendingIdleShow = "";
                _codingLoops = 0;
                _animPhase = kind == "christmas_gift" ? "christmas_gift" : "enter_laptop_coding";
                _nextPhase = "idle";
                _frameIdx = 0;
                return true;
            }
            return false;
        }

        private string DesiredProp()
        {
            if (_compacting) return _compactProp;
            if (_activeSessions.Count >= 2) return "juggle";
            if (_activeSessions.Count == 1) return "laptop";
            if (_agentState == "idle" && _wantIdleHeadphones && (_roamState == "home" || _roamState == "stroll_pause")) return "headphones";
            return "none";
        }

        private string PropEnterAnim(string prop)
        {
            if (prop == "laptop") return "enter_laptop";
            if (prop == "juggle") return "enter_juggle";
            if (prop == "broom") return "enter_sweep";
            if (prop == "headphones") return "enter_headphones";
            return "idle";
        }

        private string PropLoopAnim(string prop)
        {
            if (prop == "laptop") return "typing";
            if (prop == "juggle") return "juggle";
            if (prop == "broom") return "sweep";
            if (prop == "headphones") return "headphones";
            return "idle";
        }

        private string PropExitAnim(string prop)
        {
            if (prop == "laptop") return "exit_laptop";
            if (prop == "juggle") return "exit_juggle";
            if (prop == "broom") return "exit_sweep";
            if (prop == "headphones") return "exit_headphones";
            return "idle";
        }

        private void CancelPropBeat()
        {
            _propBeatTimer.Stop();
            _propBeatPending = false;
        }

        private void ApplyExternalState(string st, string label, string sessionId)
        {
            _mouseStillSec = 0.0;
            _idleShowsInWindow = 0;
            _manualCelebrate = false;
            if (st != "idle") { _didFirstBeat = false; ScheduleNextBeat("first"); }
            _statusLabel = label ?? "";
            if (st != "lurk") _dockEdge = null;
            string sid = string.IsNullOrEmpty(sessionId) ? "default" : sessionId;

            if (st == "compacting")
            {
                _compacting = true;
                _wantIdleHeadphones = false;
                _agentState = "compacting";
            }
            else if (st == "running")
            {
                _compacting = false;
                _wantIdleHeadphones = false;
                _activeSessions[sid] = DateTime.UtcNow;
                _sessionCount = _activeSessions.Count;
                _agentState = "running";
                _verbIdx = (_verbIdx + 1) % VERBS.Length;
            }
            else
            {
                _compacting = false;
                _activeSessions.Remove(sid);
                _sessionCount = _activeSessions.Count;
                if (_activeSessions.Count > 0)
                {
                    _agentState = "running";
                }
                else
                {
                    _agentState = st;
                    if (st != "idle") _wantIdleHeadphones = false;
                }
            }

            if (_dragging || _flight != null)
            {
                if (HasWorkActive()) _suspendedWork = true;
                UpdateChip();
                return;
            }

            _suspendedWork = false;
            _resumeTimer.Stop();
            ReconcileProp();
            UpdateChip();
        }

        private void ReconcileProp()
        {
            if (_dragging || _flight != null) return;
            string want = DesiredProp();

            if (_activeProp == want)
            {
                if (want == "none")
                {
                    string target = TargetBareAnim();
                    if (target != "idle") CancelIdleShow();
                    bool keepManualReady = (target == "idle" && _animPhase == "ready" && _manualCelebrate);
                    if (_animPhase != target && !keepManualReady && !(target == "idle" && IsOneShot(_animPhase)))
                    {
                        _animPhase = target;
                        _frameIdx = 0;
                    }
                }
                else
                {
                    CancelIdleShow();
                    string enterA = PropEnterAnim(want);
                    string loopA = PropLoopAnim(want);
                    if (_animPhase != enterA && _animPhase != loopA)
                    {
                        _animPhase = loopA;
                        _frameIdx = 0;
                    }
                }
                return;
            }

            CancelIdleShow();

            if (_activeProp != "none")
            {
                string exitA = PropExitAnim(_activeProp);
                if (_animPhase != exitA)
                {
                    CancelPropBeat();
                    _animPhase = exitA;
                    _nextPhase = (want != "none") ? "__prop_beat__" : TargetBareAnim();
                    _frameIdx = 0;
                }
                else
                {
                    _nextPhase = (want != "none") ? "__prop_beat__" : TargetBareAnim();
                }
                return;
            }

            if (_animPhase == "snooze")
            {
                _animPhase = "stretch";
                _nextPhase = "__prop_enter__";
                _frameIdx = 0;
                return;
            }

            BeginEnterDesiredProp();
        }

        private void BeginEnterDesiredProp()
        {
            string want = DesiredProp();
            if (want == "none")
            {
                _animPhase = TargetBareAnim();
                _frameIdx = 0;
                return;
            }
            _activeProp = want;
            _animPhase = PropEnterAnim(want);
            _nextPhase = PropLoopAnim(want);
            _frameIdx = 0;
            _typingCycles = 0;
            UpdateChip();
        }

        private void OnPropBeatTick(object sender, EventArgs e)
        {
            _propBeatTimer.Stop();
            _propBeatPending = false;
            if (_dragging || _flight != null) return;
            BeginEnterDesiredProp();
        }

        private void ScheduleWorkResume()
        {
            if (!_suspendedWork && !HasWorkActive()) return;
            _resumeTimer.Stop();
            _resumeTimer.Start();
        }

        private void OnResumeTimerTick(object sender, EventArgs e)
        {
            _resumeTimer.Stop();
            if (_dragging || _flight != null) return;
            _suspendedWork = false;
            // Let cloud_hop finish naturally before pulling out work props; StepAnimationFrame reconciles at its end.
            if (_animPhase == "cloud_hop")
            {
                _nextPhase = "idle";
                return;
            }
            ReconcileProp();
            UpdateChip();
        }

        private string TargetBareAnim()
        {
            if (_agentState == "needs_input") return "waiting";
            if (_agentState == "blocked") return "blocked";
            if (_agentState == "ready") return "ready";
            if (_agentState == "snooze") return "snooze";
            if (_agentState == "lurk") return "lurk";
            return "idle";
        }

        private static bool IsOneShot(string ph)
        {
            return ph == "enter_laptop" || ph == "exit_laptop"
                || ph == "enter_juggle" || ph == "exit_juggle"
                || ph == "enter_sweep" || ph == "exit_sweep"
                || ph == "enter_headphones" || ph == "exit_headphones"
                || ph == "cloud_hop" || ph == "parachute_land" || ph == "jetpack_land"
                || ph == "ta_da" || ph == "land_dust" || ph == "rim_duck"
                || ph == "stretch" || ph == "wave" || ph == "jump" || ph == "weights"
                || ph == "build_snowman" || ph == "christmas_gift"
                || ph == "enter_laptop_coding" || ph == "laptop_coding" || ph == "exit_laptop_coding";
        }

        // Exact DSH pastel 8-bit pixel palettes for both Dark & Light themes!
        private void ApplyChipTone(string tone)
        {
            Color bg, bd, fg, sh;
            if (!_lightTheme)
            {
                sh = Color.FromArgb(72, 0, 0, 0);
                if (tone == "green") { bg = Color.FromRgb(0x22, 0x32, 0x2A); bd = Color.FromRgb(0x8E, 0xC9, 0xA7); fg = Color.FromRgb(0xAD, 0xE2, 0xC3); }
                else if (tone == "red") { bg = Color.FromRgb(0x36, 0x23, 0x27); bd = Color.FromRgb(0xDF, 0x98, 0xA3); fg = Color.FromRgb(0xF1, 0xB3, 0xBD); }
                else if (tone == "amber") { bg = Color.FromRgb(0x34, 0x2E, 0x21); bd = Color.FromRgb(0xDE, 0xC0, 0x84); fg = Color.FromRgb(0xF0, 0xD6, 0xA0); }
                else { bg = Color.FromRgb(0x36, 0x27, 0x23); bd = Color.FromRgb(0xD9, 0x99, 0x82); fg = Color.FromRgb(0xF1, 0xB7, 0xA2); }
            }
            else
            {
                if (tone == "green") { bg = Color.FromRgb(0xEF, 0xF9, 0xF2); bd = Color.FromRgb(0x97, 0xCF, 0xAF); fg = Color.FromRgb(0x3F, 0x88, 0x60); sh = Color.FromArgb(31, 0x3F, 0x88, 0x60); }
                else if (tone == "red") { bg = Color.FromRgb(0xFD, 0xF0, 0xF2); bd = Color.FromRgb(0xE6, 0xA0, 0xAB); fg = Color.FromRgb(0xBE, 0x56, 0x65); sh = Color.FromArgb(31, 0xBE, 0x56, 0x65); }
                else if (tone == "amber") { bg = Color.FromRgb(0xFE, 0xF7, 0xE8); bd = Color.FromRgb(0xE3, 0xC2, 0x80); fg = Color.FromRgb(0xA3, 0x72, 0x24); sh = Color.FromArgb(31, 0xA3, 0x72, 0x24); }
                else { bg = Color.FromRgb(0xFE, 0xF3, 0xED); bd = Color.FromRgb(0xE8, 0xA6, 0x8F); fg = Color.FromRgb(0xC5, 0x6B, 0x4E); sh = Color.FromArgb(31, 0xD8, 0x76, 0x56); }
            }
            var bgB = new SolidColorBrush(bg); bgB.Freeze();
            var bdB = new SolidColorBrush(bd); bdB.Freeze();
            var fgB = new SolidColorBrush(fg); fgB.Freeze();
            var shB = new SolidColorBrush(sh); shB.Freeze();

            _chipTopBar.Fill = bdB;
            _chipLeftBar.Fill = bdB;
            _chipRightBar.Fill = bdB;
            _chipBodyBg.Background = bgB;
            _chipText.Foreground = fgB;
            _chipBotBar.Fill = bdB;
            _chipTailFill.Fill = bgB;
            _chipShadowBar.Fill = shB;
            _chipTailTip.Fill = bdB;
        }

        private void UpdateChip()
        {
            if (!_showChip || _dragging || _flight != null || _suspendedWork)
            {
                _chipGrid.Visibility = Visibility.Collapsed;
                return;
            }

            if (_compacting)
            {
                ApplyChipTone("green");
                _chipText.Text = SPINNER[_spinIdx % SPINNER.Length] + " Compacting\u2026";
                _chipGrid.Visibility = Visibility.Visible;
            }
            else if (_agentState == "needs_input")
            {
                ApplyChipTone("amber");
                _chipText.Text = "? Waiting";
                _chipGrid.Visibility = Visibility.Visible;
            }
            else if (_agentState == "blocked")
            {
                ApplyChipTone("red");
                _chipText.Text = "\u25AA " + (string.IsNullOrEmpty(_statusLabel) ? "Error" : _statusLabel);
                _chipGrid.Visibility = Visibility.Visible;
            }
            else if (_agentState == "ready")
            {
                ApplyChipTone("green");
                _chipText.Text = "\u25AA Done";
                _chipGrid.Visibility = Visibility.Visible;
            }
            else if (_activeSessions.Count >= 2)
            {
                ApplyChipTone("coral");
                _chipText.Text = string.Format("{0} Juggling \u00B7 {1}", SPINNER[_spinIdx % SPINNER.Length], _activeSessions.Count);
                _chipGrid.Visibility = Visibility.Visible;
            }
            else if (_agentState == "running" || _activeSessions.Count == 1)
            {
                ApplyChipTone("coral");
                string verb = string.IsNullOrEmpty(_statusLabel) ? VERBS[_verbIdx % VERBS.Length] : _statusLabel;
                _chipText.Text = SPINNER[_spinIdx % SPINNER.Length] + " " + verb;
                _chipGrid.Visibility = Visibility.Visible;
            }
            else
            {
                _chipGrid.Visibility = Visibility.Collapsed;
            }
        }

        private void UpdateChipLift(string shownAnim, int shownIdx)
        {
            double lift = 0.0;
            if (shownAnim == "ready") lift = READY_LIFT[shownIdx % READY_LIFT.Length] * _scale;
            else if (shownAnim == "jump") lift = JUMP_LIFT[shownIdx % JUMP_LIFT.Length] * _scale;
            else if (shownAnim == "juggle" || shownAnim == "enter_juggle") lift = 14.0 * _scale;
            else if (shownAnim == "exit_juggle") lift = 8.0 * _scale;
            else if (shownAnim == "enter_laptop" && shownIdx == 7) lift = 5.0 * _scale;
            else if ((shownAnim == "headphones" || shownAnim == "enter_headphones") && _compacting) lift = 3.0 * _scale;
            _chipLift.Y = -Math.Round(lift);
        }

        // -------------------------------------------------------------------------
        // Pixel Particle Emitters (DSH parity: cloud puffs, landing dust, twin jetpack smoke)
        // -------------------------------------------------------------------------
        private Color SmokeColor()
        {
            return _lightTheme ? Color.FromRgb(0x9C, 0xA3, 0xAF) : Color.FromRgb(0xAE, 0xB5, 0xC2);
        }

        private Color CloudColor()
        {
            return _lightTheme ? Color.FromRgb(0xDC, 0xD6, 0xCC) : Color.FromRgb(0xEA, 0xE5, 0xDC);
        }

        private void EmitCloudPuff(double winLeft, double winTop)
        {
            double sprLeft = (WIN_W - GRID_W * _scale) * 0.5;
            double sprTop = WIN_H - GRID_H * _scale;
            double sz = Math.Max(3.0, Math.Round(2.0 * _scale));
            _particles.Spawn(
                winLeft + sprLeft + 10.0 * _scale,
                winTop + sprTop + 37.0 * _scale + (_rng.NextDouble() - 0.5) * 4.0,
                sz, CloudColor(), 0.65, -18.0, 4.0);
        }

        private void EmitLandingDust(double winLeft, double winTop)
        {
            double sprLeft = (WIN_W - GRID_W * _scale) * 0.5;
            double sprTop = WIN_H - GRID_H * _scale;
            double sz = Math.Max(3.0, Math.Round(1.6 * _scale));
            Color c = SmokeColor();
            _particles.Spawn(winLeft + sprLeft + 11.0 * _scale, winTop + sprTop + 35.0 * _scale, sz, c, 0.34, -26.0, -12.0);
            _particles.Spawn(winLeft + sprLeft + 32.0 * _scale, winTop + sprTop + 35.0 * _scale, sz, c, 0.34, 26.0, -12.0);
        }

        private void EmitJetpackSmoke(double winLeft, double winTop, double vx)
        {
            double sprLeft = (WIN_W - GRID_W * _scale) * 0.5;
            double sprTop = WIN_H - GRID_H * _scale;
            double sz = Math.Max(3.0, Math.Round(1.8 * _scale));
            Color c = SmokeColor();
            // Exact DSH twin parallel nozzles at x=12 and x=31, y=37, 1.2s lifetime!
            _particles.Spawn(winLeft + sprLeft + 12.0 * _scale - sz * 0.5, winTop + sprTop + 37.0 * _scale, sz, c, 1.2, -vx * 0.04, 5.0);
            _particles.Spawn(winLeft + sprLeft + 31.0 * _scale - sz * 0.5, winTop + sprTop + 37.0 * _scale, sz, c, 1.2, -vx * 0.04, 5.0);
        }

        // -------------------------------------------------------------------------
        // Mouse & Drag Interaction
        // -------------------------------------------------------------------------
        private void OnSpriteMouseEnter(object sender, MouseEventArgs e)
        {
            if (_dragging || _flight != null) return;
            _mouseStillSec = 0.0;
            _idleShowsInWindow = 0;
            if (_agentState == "snooze")
            {
                _agentState = "idle"; _animPhase = "stretch"; _nextPhase = "idle"; _frameIdx = 0;
                _didFirstBeat = false; ScheduleNextBeat("first");
                UpdateChip();
            }
            else if (_agentState == "idle" && _activeProp == "none" && (_animPhase == "idle" || _animPhase == "walk_left" || _animPhase == "walk_right"))
            {
                if (_animPhase == "walk_left" || _animPhase == "walk_right") CancelIdleShow();
                _animPhase = "wave"; _nextPhase = "idle"; _frameIdx = 0;
            }
        }

        private void OnSpriteMiddleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                TriggerRimDuck();
                e.Handled = true;
            }
        }

        private Point GetLogicalCursor()
        {
            // OS-global GetCursorPos (independent of Window.Left/Top) eliminates WPF drag feedback oscillation!
            POINT pt;
            Point dev = GetCursorPos(out pt) ? new Point(pt.X, pt.Y) : new Point(0, 0);
            var src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                return src.CompositionTarget.TransformFromDevice.Transform(dev);
            }
            return dev;
        }

        private void OnSpriteMouseDown(object sender, MouseButtonEventArgs e)
        {
            _mouseStillSec = 0.0;
            _idleShowsInWindow = 0;

            if (e.ClickCount >= 2 && _flight == null && !HasWorkActive() && _activeProp == "none")
            {
                CancelIdleShow();
                _dockEdge = null;
                if (_agentState == "snooze") _agentState = "idle";
                _manualCelebrate = true;
                _animPhase = "ready"; _nextPhase = "idle"; _frameIdx = 0;
                return;
            }

            _shiftCalibrating = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            _dragStartScreen = GetLogicalCursor();
            _dragStartLeft = Left;
            _dragStartTop = Top;
            _lastDragX = Left;
            _dragSamples.Clear();
            _dragSamples.Add(new DragSample { X = Left, Y = Top, TMs = _clock.Elapsed.TotalMilliseconds });

            if (_flight != null)
            {
                // Catch cleanly out of mid-air!
                _flight = null;
                _forcedJumpFrame = -1;
                _dragging = true;
                _animPhase = "drag_dangle";
                _frameIdx = 0;
                UpdateChip();
            }
            else
            {
                _dragging = false;
            }
            _hitbox.CaptureMouse();
        }

        private void OnSpriteMouseMove(object sender, MouseEventArgs e)
        {
            if (!_hitbox.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
            Point cur = GetLogicalCursor();
            double dx = cur.X - _dragStartScreen.X;
            double dy = cur.Y - _dragStartScreen.Y;
            if (!_dragging && Math.Sqrt(dx * dx + dy * dy) > 5.0)
            {
                _dragging = true;
                _dockEdge = null;
                CancelPropBeat();
                CancelIdleShow();
                _resumeTimer.Stop();
                if (HasWorkActive()) _suspendedWork = true;
                if (_agentState == "snooze") _agentState = "idle";
                _activeProp = "none";
                _wantIdleHeadphones = false;
                _animPhase = "drag_dangle";
                _frameIdx = 0;
                UpdateChip();
            }
            if (_dragging)
            {
                double nx = Math.Round(_dragStartLeft + dx);
                double ny = Math.Round(_dragStartTop + dy);
                double stepDx = nx - _lastDragX;
                _lastDragX = nx;
                // Exact DSH plushie inertia tilt direction (-stepDx)
                _targetTilt = Clamp(-stepDx * 1.15, -18.0, 18.0);
                Left = nx;
                Top = ny;

                double nowMs = _clock.Elapsed.TotalMilliseconds;
                _dragSamples.Add(new DragSample { X = nx, Y = ny, TMs = nowMs });
                while (_dragSamples.Count > 2 && (nowMs - _dragSamples[0].TMs) > 85.0)
                    _dragSamples.RemoveAt(0);
            }
        }

        private void OnSpriteLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                _shiftCalibrating = false;
                _targetTilt = 0.0;
                LaunchReleasePhysics(true);
            }
        }

        private void OnSpriteMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_hitbox.IsMouseCaptured) return;
            bool wasDragging = _dragging;
            _dragging = false;
            _hitbox.ReleaseMouseCapture();

            if (wasDragging)
            {
                _targetTilt = 0.0;

                // Shift + Drag nudges/calibrates Antigravity input-rim position & saves it
                if (_shiftCalibrating && _anchorMode == "input-rim")
                {
                    _shiftCalibrating = false;
                    SyncTrackedRectsFromUia();
                    if (_hasRealComposer && !_trackedComposerRect.IsEmpty)
                    {
                        double prevX = _uiaNudgeX, prevY = _uiaNudgeY;
                        _uiaNudgeX = 0.0; _uiaNudgeY = 0.0;
                        double defMin, defMax, defTop;
                        GetActiveTrackBounds(out defMin, out defMax, out defTop);
                        _uiaNudgeX = Clamp(Math.Round(Left - defMax), -240.0, 240.0);
                        _uiaNudgeY = Clamp(Math.Round(Top - defTop), -160.0, 160.0);
                        if (Math.Abs(_uiaNudgeX) < 6.0) _uiaNudgeX = 0.0;
                        if (Math.Abs(_uiaNudgeY) < 4.0) _uiaNudgeY = 0.0;
                        if (double.IsNaN(_uiaNudgeX) || double.IsNaN(_uiaNudgeY)) { _uiaNudgeX = prevX; _uiaNudgeY = prevY; }
                        SaveAnchorPrefs();
                    }
                    else if (!_trackedAgyRect.IsEmpty)
                    {
                        double feetY = Top + WIN_H - (GRID_H - FEET_Y) * _scale;
                        if (feetY >= _trackedAgyRect.Top + 60 && feetY <= _trackedAgyRect.Bottom - 24)
                            _inputRimBottomOffset = Math.Round(_trackedAgyRect.Bottom - feetY);
                        _inputRimRightBias = 0.0;
                        double defMin, defMax, defTop;
                        GetActiveTrackBounds(out defMin, out defMax, out defTop);
                        _inputRimRightBias = Clamp(Math.Round(Left - defMax), -360.0, 360.0);
                        if (Math.Abs(_inputRimRightBias) < 8.0) _inputRimRightBias = 0.0;
                        SaveAnchorPrefs();
                    }
                    _inputRimRelX = 1.0;
                    _roamState = "home";
                    _animPhase = "idle";
                    _frameIdx = 0;
                    ApplyAnchorPosition();
                    ScheduleWorkResume();
                    return;
                }
                _shiftCalibrating = false;

                // Taskbar edge lurk check
                var wa = SystemParameters.WorkArea;
                double petCenter = Left + WIN_W * 0.5;
                if (_anchorMode == "taskbar" && petCenter < wa.Left + 44)
                {
                    _dockEdge = "left"; _agentState = "lurk"; _animPhase = "lurk"; _frameIdx = 0;
                    Left = Math.Round(wa.Left - (WIN_W - GRID_W * _scale) * 0.5);
                    return;
                }
                if (_anchorMode == "taskbar" && petCenter > wa.Right - 44)
                {
                    _dockEdge = "right"; _agentState = "lurk"; _animPhase = "lurk"; _frameIdx = 0;
                    Left = Math.Round(wa.Right - WIN_W + (WIN_W - GRID_W * _scale) * 0.5);
                    return;
                }

                LaunchReleasePhysics(false);
                return;
            }

            // Simple click (not drag)
            if (_agentState == "snooze")
            {
                _agentState = "idle"; _animPhase = "stretch"; _nextPhase = "idle"; _frameIdx = 0;
                UpdateChip();
            }
            else if (!HasWorkActive() && _activeProp == "none")
            {
                CancelIdleShow();
                _dockEdge = null; _agentState = "idle";
                _animPhase = "jump"; _nextPhase = "idle"; _frameIdx = 0;
                ApplyAnchorPosition();
            }
        }

        // -------------------------------------------------------------------------
        // 1:1 DSH Newtonian Release Physics (Ballistic Hops, Parachute, Twin Jetpack, Wings)
        // -------------------------------------------------------------------------
        private static BallisticHop MakeBallisticHop(double sx, double sy, double ex, double ey, double g)
        {
            double grav = g > 0 ? g : 1180.0;
            double dx = ex - sx;
            double dy = ey - sy;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double dur = Clamp(0.32 + dist / 460.0, 0.32, 0.56);
            double vy0 = (dy - 0.5 * grav * dur * dur) / dur;
            double minPeakY = Math.Min(sy, ey) - Clamp(26.0 + dist * 0.14, 26.0, 56.0);
            double reqVyUp = -Math.Sqrt(Math.Max(0.0, 2.0 * grav * (sy - minPeakY)));
            if (vy0 > reqVyUp)
            {
                double tUp = -reqVyUp / grav;
                double tDown = Math.Sqrt(Math.Max(0.01, (2.0 * (ey - minPeakY)) / grav));
                double totalT = Clamp(tUp + tDown, 0.34, 0.68);
                return new BallisticHop { Sx = sx, Sy = sy, Ex = ex, Ey = ey, Vx = dx / totalT, Vy = reqVyUp, G = grav, T = 0.0, Dur = totalT };
            }
            return new BallisticHop { Sx = sx, Sy = sy, Ex = ex, Ey = ey, Vx = dx / dur, Vy = vy0, G = grav, T = 0.0, Dur = dur };
        }

        private void LaunchReleasePhysics(bool cancelled)
        {
            SyncTrackedRectsFromUia();
            double minL, maxL, targetTop;
            GetActiveTrackBounds(out minL, out maxL, out targetTop);

            double vx = 0.0, vy = 0.0;
            double nowMs = _clock.Elapsed.TotalMilliseconds;
            if (!cancelled && _dragSamples.Count >= 2)
            {
                DragSample first = _dragSamples[0];
                DragSample last = _dragSamples[_dragSamples.Count - 1];
                double dtS = (last.TMs - first.TMs) / 1000.0;
                if (dtS >= 0.008 && (nowMs - last.TMs) <= 65.0)
                {
                    vx = Clamp(((last.X - first.X) / dtS) * 0.44, -320.0, 320.0);
                    vy = Clamp(((last.Y - first.Y) / dtS) * 0.44, -340.0, 260.0);
                }
            }

            double curX = Left;
            double curY = Top;
            double homeX = maxL;
            double distHome = Math.Sqrt((curX - homeX) * (curX - homeX) + (curY - targetTop) * (curY - targetTop));
            bool overRim = (curX >= minL - 20.0 && curX <= maxL + 20.0);
            double speed = Math.Sqrt(vx * vx + vy * vy);

            // Exact 3-way DSH release dispatch — NEVER teleports upward from below the dialog box!
            if (overRim && curY <= targetTop + 14.0 && curY >= targetTop - 125.0 && distHome <= 200.0 && speed < 320.0)
            {
                _flight = new FlightState
                {
                    Mode = "rim_drop",
                    X = curX,
                    Y = curY,
                    Vx = vx,
                    Vy = vy,
                    Elapsed = 0.0,
                    SmokeAccum = 0.0,
                    Tilt = 0.0
                };
            }
            else if (distHome <= 165.0 && curY >= targetTop - 125.0 && curY <= targetTop + 95.0 && speed < 340.0)
            {
                // Short distance (including slightly BELOW or beside the input box!):
                // brief gravity drop (0.10s) -> genuine upward ballistic parabolic hop back onto rim!
                _flight = new FlightState
                {
                    Mode = "short_fall",
                    X = curX,
                    Y = curY,
                    Vx = vx,
                    Vy = vy,
                    Elapsed = 0.0,
                    Duration = 0.10,
                    SmokeAccum = 0.0,
                    Tilt = 0.0
                };
            }
            else
            {
                // Far, high, fast-thrown, or dragged BELOW the dialog box:
                // natural freefall preserving throw momentum -> parachute / twin jetpack / wings!
                _flight = new FlightState
                {
                    Mode = "freefall",
                    Phase = "cruise",
                    X = curX,
                    Y = curY,
                    Vx = vx,
                    Vy = vy,
                    Elapsed = 0.0,
                    Duration = 0.28,
                    SmokeAccum = 0.0,
                    WindPhase = _rng.NextDouble() * Math.PI * 2.0,
                    Tilt = 0.0,
                    ForcedKind = ""
                };
            }
            _animPhase = "freefall";
            _nextPhase = "idle";
            _frameIdx = 0;
            _forcedJumpFrame = -1;
            UpdateChip();
        }

        private void FinishFlight(string kind, double landX, double minL, double maxL, double targetTop)
        {
            _flight = null;
            _forcedJumpFrame = -1;
            _targetTilt = 0.0;
            double fx = Clamp(landX, minL, maxL);
            double span = Math.Max(1.0, maxL - minL);
            _inputRimRelX = Clamp((fx - minL) / span, 0.0, 1.0);
            if (Math.Abs(fx - maxL) > 16.0)
            {
                _roamState = "stroll_pause";
                _didStrollShow = false;
                ScheduleNextBeat("pause");
            }
            else
            {
                _inputRimRelX = 1.0;
                _roamState = "home";
                _didStrollShow = false;
                _didFirstBeat = false;
                ScheduleNextBeat("first");
            }
            CancelIdleShow();
            _mouseStillSec = 0.0;
            _idleShowsInWindow = 0;
            Left = Math.Round(fx);
            Top = targetTop;

            if (kind == "cloud")
            {
                _animPhase = "cloud_hop";
                _nextPhase = "idle";
                _frameIdx = 0;
                if (_suspendedWork) ScheduleWorkResume();
            }
            else if (kind == "short_hop")
            {
                _animPhase = "land_dust";
                _nextPhase = "idle";
                _frameIdx = 0;
                if (_suspendedWork) ScheduleWorkResume();
            }
            else if (kind == "parachute")
            {
                _animPhase = "parachute_land";
                _nextPhase = "idle";
                _frameIdx = 0;
                if (_suspendedWork) ScheduleWorkResume();
            }
            else if (kind == "jetpack")
            {
                _animPhase = "jetpack_land";
                _nextPhase = "idle";
                _frameIdx = 0;
                if (_suspendedWork) ScheduleWorkResume();
            }
            else
            {
                _animPhase = "ta_da";
                _nextPhase = "idle";
                _frameIdx = 0;
                if (_suspendedWork) ScheduleWorkResume();
            }
            UpdateChip();
        }

        private void StepFlight(double dt, double minL, double maxL, double targetTop)
        {
            FlightState fl = _flight;
            if (fl == null) return;
            double homeX = maxL;
            double vsLeft = SystemParameters.VirtualScreenLeft;
            double vsTop = SystemParameters.VirtualScreenTop;
            double vsRight = vsLeft + SystemParameters.VirtualScreenWidth;
            double vsBottom = vsTop + SystemParameters.VirtualScreenHeight;
            double sprPadX = (WIN_W - GRID_W * _scale) * 0.5;
            double minWinX = vsLeft - sprPadX + 4.0;
            double maxWinX = vsRight - WIN_W + sprPadX - 4.0;
            double minWinY = vsTop - (WIN_H - GRID_H * _scale) + 4.0;
            double maxWinY = vsBottom - WIN_H - 4.0;

            fl.Elapsed += dt;

            if (fl.Mode == "cloud")
            {
                double p = Math.Min(1.0, fl.Elapsed / fl.Duration);
                double e = 1.0 - Math.Pow(1.0 - p, 3.0);
                fl.X = fl.StartX + (homeX - fl.StartX) * e;
                fl.Y = fl.StartY + (targetTop - 4.0 - fl.StartY) * e + Math.Sin(p * Math.PI * 3.0) * 5.0 * (1.0 - p);
                fl.Tilt = 0.0;
                fl.SmokeAccum += dt;
                if (fl.SmokeAccum >= 0.085)
                {
                    fl.SmokeAccum = 0.0;
                    EmitCloudPuff(fl.X, fl.Y);
                }
                _animPhase = "cloud_ride";
                _forcedJumpFrame = -1;
                Left = Math.Round(fl.X);
                Top = Math.Round(fl.Y);
                if (p >= 1.0) FinishFlight("cloud", homeX, minL, maxL, targetTop);
                return;
            }

            if (fl.Mode == "rim_drop")
            {
                fl.Vy += 1320.0 * dt;
                fl.Vx *= Math.Pow(0.035, dt);
                fl.X = Clamp(fl.X + fl.Vx * dt, minL - 18.0, maxL + 18.0);
                fl.Y += fl.Vy * dt;
                fl.Tilt = Clamp(fl.Vx * 0.03, -10.0, 10.0);
                _animPhase = fl.Y < targetTop - 6.0 ? "freefall" : "land_dust";
                _forcedJumpFrame = -1;
                Left = Math.Round(fl.X);
                Top = Math.Round(fl.Y);
                if (fl.Y >= targetTop)
                {
                    fl.Y = targetTop;
                    fl.X = Clamp(fl.X, minL, maxL);
                    fl.Vx = 0.0; fl.Vy = 0.0; fl.Tilt = 0.0;
                    Left = Math.Round(fl.X);
                    Top = targetTop;
                    EmitLandingDust(fl.X, fl.Y);
                    if (Math.Abs(fl.X - homeX) <= 14.0)
                    {
                        FinishFlight("short_hop", fl.X, minL, maxL, targetTop);
                    }
                    else
                    {
                        fl.Mode = "hop_pause";
                        fl.Elapsed = 0.0;
                        fl.PauseDur = 0.16;
                    }
                }
                return;
            }

            if (fl.Mode == "short_fall")
            {
                fl.Vy += 1100.0 * dt;
                fl.X = Clamp(fl.X + fl.Vx * dt, minWinX, maxWinX);
                fl.Y = Clamp(fl.Y + fl.Vy * dt, minWinY, maxWinY);
                fl.Tilt = Clamp(fl.Vx * 0.03, -12.0, 12.0);
                _animPhase = "freefall";
                _forcedJumpFrame = -1;
                Left = Math.Round(fl.X);
                Top = Math.Round(fl.Y);
                if (fl.Elapsed >= fl.Duration)
                {
                    fl.Mode = "hop_arc";
                    fl.Elapsed = 0.0;
                    fl.Hop = MakeBallisticHop(fl.X, fl.Y, homeX, targetTop, 1220.0);
                    _animPhase = "jump";
                    _forcedJumpFrame = 0;
                }
                return;
            }

            if (fl.Mode == "hop_pause")
            {
                fl.Tilt = 0.0;
                _animPhase = "land_dust";
                _forcedJumpFrame = -1;
                if (fl.Elapsed >= fl.PauseDur)
                {
                    double rem = homeX - fl.X;
                    double stepX = Math.Abs(rem) > 110.0
                        ? fl.X + Math.Sign(rem) * Math.Min(92.0, Math.Abs(rem) * 0.52)
                        : homeX;
                    fl.Mode = "hop_arc";
                    fl.Elapsed = 0.0;
                    fl.Hop = MakeBallisticHop(fl.X, fl.Y, stepX, targetTop, 1220.0);
                    _animPhase = "jump";
                    _forcedJumpFrame = 0;
                }
                return;
            }

            if (fl.Mode == "hop_arc")
            {
                BallisticHop hop = fl.Hop;
                hop.T += dt;
                double tC = Math.Min(hop.T, hop.Dur);
                fl.X = hop.Sx + hop.Vx * tC;
                fl.Y = hop.Sy + hop.Vy * tC + 0.5 * hop.G * tC * tC;
                double u = tC / hop.Dur;
                _animPhase = "jump";
                _forcedJumpFrame = u < 0.14 ? 0 : (u < 0.45 ? 1 : (u < 0.68 ? 2 : (u < 0.92 ? 3 : 4)));
                fl.Tilt = Clamp(hop.Vx * 0.025, -8.0, 8.0) * (1.0 - u * 0.5);
                Left = Math.Round(fl.X);
                Top = Math.Round(fl.Y);
                if (hop.T >= hop.Dur)
                {
                    fl.X = hop.Ex; fl.Y = hop.Ey; fl.Tilt = 0.0;
                    Left = Math.Round(fl.X);
                    Top = Math.Round(fl.Y);
                    EmitLandingDust(fl.X, fl.Y);
                    if (Math.Abs(fl.X - homeX) > 12.0)
                    {
                        fl.Mode = "hop_pause";
                        fl.Elapsed = 0.0;
                        fl.PauseDur = 0.13;
                    }
                    else
                    {
                        FinishFlight("short_hop", homeX, minL, maxL, targetTop);
                    }
                }
                return;
            }

            if (fl.Mode == "freefall")
            {
                fl.Vy += 1040.0 * dt;
                fl.Vx *= Math.Pow(0.28, dt);
                fl.X += fl.Vx * dt;
                fl.Y += fl.Vy * dt;
                if (fl.X < minWinX) { fl.X = minWinX; fl.Vx = Math.Abs(fl.Vx) * 0.4; }
                if (fl.X > maxWinX) { fl.X = maxWinX; fl.Vx = -Math.Abs(fl.Vx) * 0.4; }
                if (fl.Y < minWinY) { fl.Y = minWinY; fl.Vy = Math.Abs(fl.Vy) * 0.3; }
                if (fl.Y > maxWinY) { fl.Y = maxWinY; fl.Vy = -Math.Abs(fl.Vy) * 0.25; }
                fl.Tilt = Clamp(fl.Vx * 0.04, -14.0, 14.0);
                _animPhase = "freefall";
                _forcedJumpFrame = -1;
                Left = Math.Round(fl.X);
                Top = Math.Round(fl.Y);

                // ONLY catch the rim when crossing DOWNWARD through the 26px top rim band!
                // NEVER snaps upward when released below the dialog box!
                bool overRim = (fl.X >= minL - 18.0 && fl.X <= maxL + 18.0);
                if (overRim && fl.Vy > 0.0 && fl.Y >= targetTop && fl.Y <= targetTop + 26.0 && string.IsNullOrEmpty(fl.ForcedKind))
                {
                    fl.Y = targetTop;
                    fl.X = Clamp(fl.X, minL, maxL);
                    fl.Vx = 0.0; fl.Vy = 0.0; fl.Tilt = 0.0;
                    Left = Math.Round(fl.X);
                    Top = targetTop;
                    EmitLandingDust(fl.X, fl.Y);
                    if (Math.Abs(fl.X - homeX) <= 14.0) FinishFlight("short_hop", fl.X, minL, maxL, targetTop);
                    else { fl.Mode = "hop_pause"; fl.Elapsed = 0.0; fl.PauseDur = 0.16; }
                    return;
                }

                if (fl.Elapsed >= 0.19 && (fl.Vy >= 25.0 || fl.Elapsed >= 0.28))
                {
                    string pick = fl.ForcedKind;
                    if (string.IsNullOrEmpty(pick))
                    {
                        bool strictlyHigh = fl.Y < targetTop - 58.0;
                        if (strictlyHigh)
                        {
                            string[] hi = { "parachute", "wings", "jetpack" };
                            pick = hi[_highFlightCount++ % 3];
                        }
                        else
                        {
                            string[] lo = { "jetpack", "wings" };
                            pick = lo[_lowFlightCount++ % 2];
                        }
                    }
                    else if (pick == "parachute" && fl.Y >= targetTop - 58.0)
                    {
                        pick = "jetpack"; // safety invariant: parachute NEVER rises!
                    }
                    fl.Mode = pick;
                    fl.Phase = "cruise";
                    fl.Elapsed = 0.0;
                    fl.SmokeAccum = 0.0;
                    if (pick == "parachute") fl.Vy = Math.Min(fl.Vy, 110.0);
                    _animPhase = pick;
                    _frameIdx = 0;
                }
                return;
            }

            if (fl.Mode == "parachute")
            {
                fl.Vy += (86.0 - fl.Vy) * Math.Min(1.0, dt * 7.5);
                if (fl.Vy < 24.0) fl.Vy = 24.0;
                double dx = homeX - fl.X;
                double steerGain = fl.Elapsed > 2.8 ? 2.3 : 1.35;
                double targetVx = Clamp(dx * steerGain, -125.0, 125.0) + Math.Sin(fl.Elapsed * 3.6 + fl.WindPhase) * 24.0;
                fl.Vx += (targetVx - fl.Vx) * Math.Min(1.0, dt * 4.6);
                fl.X = Clamp(fl.X + fl.Vx * dt, minWinX, maxWinX);
                fl.Y += fl.Vy * dt;
                fl.Tilt = Clamp(-fl.Vx * 0.075, -10.0, 10.0);
                _animPhase = "parachute";
                _forcedJumpFrame = -1;
                Left = Math.Round(fl.X);
                Top = Math.Round(fl.Y);
                if (fl.Y >= targetTop)
                {
                    fl.Y = targetTop;
                    fl.Tilt = 0.0;
                    FinishFlight("parachute", Clamp(fl.X, minL, maxL), minL, maxL, targetTop);
                }
                return;
            }

            if (fl.Mode == "jetpack")
            {
                double overY = targetTop - 46.0;
                if (fl.Phase == "cruise" && (Hypot(homeX - fl.X, overY - fl.Y) < 34.0 || fl.Elapsed > 2.3))
                {
                    fl.Phase = "approach";
                }
                double tx = homeX;
                double ty = fl.Phase == "cruise" ? overY : (targetTop - 3.0);
                double kP = fl.Phase == "cruise" ? 6.8 : 9.4;
                double kD = fl.Phase == "cruise" ? 4.4 : 6.0;
                double ax = Clamp((tx - fl.X) * kP - fl.Vx * kD, -860.0, 860.0);
                double ay = Clamp((ty - fl.Y) * (kP + 0.6) - fl.Vy * (kD + 0.4), -860.0, 860.0);
                fl.Vx = Clamp(fl.Vx + ax * dt, -360.0, 360.0);
                fl.Vy = Clamp(fl.Vy + ay * dt, -360.0, 360.0);
                fl.X += fl.Vx * dt;
                fl.Y += fl.Vy * dt;
                fl.Tilt = Clamp(fl.Vx * 0.045, -15.0, 15.0);
                fl.SmokeAccum += dt;
                if (fl.SmokeAccum >= 0.036)
                {
                    fl.SmokeAccum = 0.0;
                    EmitJetpackSmoke(fl.X, fl.Y, fl.Vx);
                }
                _animPhase = "jetpack";
                _forcedJumpFrame = -1;
                Left = Math.Round(fl.X);
                Top = Math.Round(fl.Y);
                if ((fl.Phase == "approach" && Hypot(homeX - fl.X, targetTop - fl.Y) < 20.0 && Hypot(fl.Vx, fl.Vy) < 165.0) || fl.Elapsed > 3.2)
                {
                    fl.Mode = "jetpack_brake";
                    fl.Elapsed = 0.0;
                    fl.BrakeDur = 0.18;
                    fl.Tilt = 0.0;
                    _animPhase = "jetpack_brake";
                    _frameIdx = 0;
                }
                return;
            }

            if (fl.Mode == "jetpack_brake")
            {
                fl.X += (homeX - fl.X) * Math.Min(1.0, dt * 12.0);
                fl.Y += (targetTop - 3.0 - fl.Y) * Math.Min(1.0, dt * 10.0);
                fl.Tilt = 0.0;
                _animPhase = "jetpack_brake";
                _forcedJumpFrame = -1;
                Left = Math.Round(fl.X);
                Top = Math.Round(fl.Y);
                if (fl.Elapsed >= fl.BrakeDur)
                {
                    FinishFlight("jetpack", homeX, minL, maxL, targetTop);
                }
                return;
            }

            if (fl.Mode == "wings")
            {
                double overY = targetTop - 32.0;
                if (fl.Phase == "cruise" && (Hypot(homeX - fl.X, overY - fl.Y) < 34.0 || fl.Elapsed > 2.4))
                {
                    fl.Phase = "approach";
                }
                double tx = homeX;
                double ty = fl.Phase == "cruise" ? overY : targetTop;
                double kP = fl.Phase == "cruise" ? 5.4 : 7.8;
                double kD = fl.Phase == "cruise" ? 4.0 : 5.5;
                double flapBeat = -Math.Sin(fl.Elapsed * 14.0) * 50.0;
                double ax = Clamp((tx - fl.X) * kP - fl.Vx * kD, -640.0, 640.0);
                double ay = Clamp((ty - fl.Y) * (kP + 0.5) - fl.Vy * kD + flapBeat, -640.0, 640.0);
                fl.Vx = Clamp(fl.Vx + ax * dt, -290.0, 290.0);
                fl.Vy = Clamp(fl.Vy + ay * dt, -290.0, 290.0);
                fl.X += fl.Vx * dt;
                fl.Y += fl.Vy * dt;
                fl.Tilt = Clamp(fl.Vx * 0.04, -13.0, 13.0);
                _animPhase = "wings";
                _forcedJumpFrame = -1;
                Left = Math.Round(fl.X);
                Top = Math.Round(fl.Y);
                if (Hypot(homeX - fl.X, targetTop - fl.Y) < 18.0 || fl.Elapsed > 3.4)
                {
                    FinishFlight("wings", homeX, minL, maxL, targetTop);
                }
            }
        }

        // -------------------------------------------------------------------------
        // Unified 60fps VSync Loop (CompositionTarget.Rendering)
        // -------------------------------------------------------------------------
        private void OnCompositionRendering(object sender, EventArgs e)
        {
            if (_shuttingDown) return;
            double nowSec = _clock.Elapsed.TotalSeconds;
            double dt = Clamp(nowSec - _lastRenderSec, 0.0, 0.05);
            _lastRenderSec = nowSec;

            // Step full-screen pixel particles
            if (_particles.HasParticles) _particles.Step(dt);

            // Pause background UIA during active drag/flight or taskbar mode
            _uiaPaused = _dragging || _flight != null || _anchorMode != "input-rim";

            // Smooth spring tilt
            if (_dragging)
            {
                _dragTilt += (_targetTilt - _dragTilt) * Math.Min(1.0, dt * 14.0);
                _targetTilt *= Math.Pow(0.08, dt);
            }
            else if (_flight != null)
            {
                _dragTilt += (_flight.Tilt - _dragTilt) * Math.Min(1.0, dt * 10.0);
            }
            else if (Math.Abs(_dragTilt) > 0.1)
            {
                _dragTilt *= Math.Pow(0.01, dt);
            }
            _tiltRot.Angle = Math.Abs(_dragTilt) < 0.2 ? 0.0 : _dragTilt;

            // Pull latest UIA composer rect & visibility state (lock-only, <0.01ms)
            if (!_dragging && _flight == null && _anchorMode == "input-rim")
            {
                SyncTrackedRectsFromUia();
            }

            // Visibility management: hide cleanly when Antigravity is minimized or covered by another app in input-rim mode
            if (!_userHidden && !_dragging && _flight == null)
            {
                if (_anchorMode == "input-rim")
                {
                    bool agyVisible = !_trackedAgyRect.IsEmpty && !_occludedByOtherApp;
                    if (!agyVisible && IsVisible) { Hide(); _particles.ClearAll(); }
                    else if (agyVisible && !IsVisible) Show();
                }
                else if (nowSec - _lastFsSec >= 0.25)
                {
                    _lastFsSec = nowSec;
                    CheckFullscreenHide();
                }
            }

            // Motion & Flight update (60fps)
            if (!_dragging && !_hitbox.IsMouseCaptured && string.IsNullOrEmpty(_dockEdge))
            {
                double minL, maxL, targetTop;
                GetActiveTrackBounds(out minL, out maxL, out targetTop);

                if (_flight != null)
                {
                    StepFlight(dt, minL, maxL, targetTop);
                }
                else if (IsVisible)
                {
                    bool pureIdle = !_suspendedWork && !_propBeatPending
                        && !_compacting && _activeSessions.Count == 0
                        && _agentState == "idle" && _activeProp == "none";

                    // Poll OS cursor every 200ms (clawd-on-desk mouseStillSince pattern):
                    // Clawd stays awake while you're moving your mouse; sleeps ONLY after 2 min of true stillness!
                    if (nowSec - _lastCursorPollSec >= 0.20)
                    {
                        _lastCursorPollSec = nowSec;
                        POINT cpt;
                        if (GetCursorPos(out cpt))
                        {
                            if (_lastCursorX == int.MinValue)
                            {
                                _lastCursorX = cpt.X; _lastCursorY = cpt.Y;
                            }
                            else
                            {
                                double moved = Hypot(cpt.X - _lastCursorX, cpt.Y - _lastCursorY);
                                if (moved >= 10.0)
                                {
                                    _lastCursorX = cpt.X; _lastCursorY = cpt.Y;
                                    _mouseStillSec = 0.0;
                                    _idleShowsInWindow = 0;
                                    if (moved >= 42.0 && _agentState == "snooze" && _activeProp == "none" && !_suspendedWork && _activeSessions.Count == 0)
                                    {
                                        _agentState = "idle";
                                        _animPhase = "stretch";
                                        _nextPhase = "idle";
                                        _frameIdx = 0;
                                        _didFirstBeat = false;
                                        ScheduleNextBeat("first");
                                        UpdateChip();
                                    }
                                }
                            }
                        }
                    }

                    if (!_suspendedWork && !_compacting && _activeSessions.Count == 0 && _agentState == "idle")
                    {
                        _mouseStillSec += dt;
                    }
                    if (pureIdle && _animPhase == "idle" && _nextBeatSec > 0.0)
                    {
                        _nextBeatSec -= dt;
                    }

                    if (pureIdle && (_animPhase == "walk_left" || _animPhase == "walk_right"))
                    {
                        double span = Math.Max(1.0, maxL - minL);
                        double speed = _roamState == "scoot_left" ? 38.0 : (_roamState == "return_home" ? 24.0 : 26.0);
                        double curLeft = minL + span * _inputRimRelX;
                        double nextLeft = Clamp(curLeft + (_animPhase == "walk_right" ? speed * dt : -speed * dt), minL, maxL);
                        double prevRel = _inputRimRelX;
                        _inputRimRelX = Clamp((nextLeft - minL) / span, 0.0, 1.0);
                        bool crossedMid = _midStopRel >= 0.0 && (
                            (_animPhase == "walk_left" && prevRel >= _midStopRel && _inputRimRelX <= _midStopRel) ||
                            (_animPhase == "walk_right" && prevRel <= _midStopRel && _inputRimRelX >= _midStopRel));

                        if (_roamState == "scoot_left" && _inputRimRelX <= _strollTargetRel + 0.015)
                        {
                            _inputRimRelX = _strollTargetRel;
                            _roamState = "stroll_pause";
                            string pend = _pendingIdleShow;
                            _pendingIdleShow = "";
                            _codingLoops = 0;
                            _frameIdx = 0;
                            if (pend == "christmas_gift")
                            {
                                _animPhase = "christmas_gift";
                                _nextPhase = "idle";
                            }
                            else if (pend == "laptop_coding")
                            {
                                _animPhase = "enter_laptop_coding";
                                _nextPhase = "idle";
                            }
                            else
                            {
                                _animPhase = "idle";
                                ScheduleNextBeat("pause");
                            }
                        }
                        else if (crossedMid)
                        {
                            // Mid-walk stop: either play an in-place idle animation OR pause quietly right on the spot!
                            string mode = _midStopMode;
                            _midStopRel = -1.0;
                            _midStopMode = "";
                            _roamState = "stroll_pause";
                            if (mode == "show")
                            {
                                _didStrollShow = true;
                                if (!StartIdleShow(PickIdleShow(true)))
                                {
                                    _animPhase = "idle";
                                    _frameIdx = 0;
                                    ScheduleNextBeat("pause");
                                }
                            }
                            else
                            {
                                _animPhase = "idle";
                                _frameIdx = 0;
                                ScheduleNextBeat("pause");
                            }
                        }
                        else if (_roamState == "stroll_out" && Math.Abs(_inputRimRelX - _strollTargetRel) < 0.020)
                        {
                            _inputRimRelX = _strollTargetRel;
                            _midStopRel = -1.0;
                            _midStopMode = "";
                            _roamState = "stroll_pause";
                            _animPhase = "idle";
                            _frameIdx = 0;
                            ScheduleNextBeat("pause");
                        }
                        else if (_roamState == "return_home" && _inputRimRelX >= _strollTargetRel - 0.015)
                        {
                            _midStopRel = -1.0;
                            _midStopMode = "";
                            if (_strollTargetRel >= 0.985 || _inputRimRelX >= 0.985)
                            {
                                _inputRimRelX = 1.0;
                                _roamState = "home";
                                _didStrollShow = false;
                                _animPhase = "idle";
                                _frameIdx = 0;
                                ScheduleNextBeat("steady");
                            }
                            else
                            {
                                // Finished a <= 40% return leg; pause peacefully before continuing home!
                                _inputRimRelX = _strollTargetRel;
                                _roamState = "stroll_pause";
                                _animPhase = "idle";
                                _frameIdx = 0;
                                ScheduleNextBeat("pause");
                            }
                        }
                    }

                    Left = Math.Round(minL + (maxL - minL) * _inputRimRelX);
                    Top = targetTop;
                }
            }

            // Spinner & stale session cleanup (every 120ms)
            if (nowSec - _lastSpinSec >= 0.12)
            {
                _lastSpinSec = nowSec;
                _spinIdx++;
                if (_activeSessions.Count > 0)
                {
                    DateTime cutoff = DateTime.UtcNow.AddSeconds(-120);
                    List<string> stale = null;
                    foreach (var kv in _activeSessions)
                    {
                        if (kv.Value < cutoff)
                        {
                            if (stale == null) stale = new List<string>();
                            stale.Add(kv.Key);
                        }
                    }
                    if (stale != null)
                    {
                        foreach (string k in stale) _activeSessions.Remove(k);
                        _sessionCount = _activeSessions.Count;
                        if (_activeSessions.Count == 0 && _agentState == "running") _agentState = "idle";
                        ReconcileProp();
                    }
                }
                if (_compacting || _agentState == "running" || _activeSessions.Count > 0) UpdateChip();
            }

            // Sprite frame stepping with exact DSH per-animation cadence
            double stepSec = GetStepSeconds(_animPhase);
            if (nowSec - _lastAnimSec >= stepSec)
            {
                _lastAnimSec = nowSec;
                StepAnimationFrame();
            }
        }

        private double GetStepSeconds(string ap)
        {
            if (ap == "jump" && _forcedJumpFrame >= 0) return 0.030;
            if (ap == "enter_laptop_coding" || ap == "exit_laptop_coding") return 0.095;
            if (ap == "laptop_coding") return 0.105;
            if (ap == "build_snowman" || ap == "christmas_gift") return 0.135;
            if (ap.StartsWith("enter_") || ap.StartsWith("exit_")) return 0.088;
            if (ap == "juggle") return 0.076;
            if (ap == "typing" || ap == "sweep") return 0.094;
            if (ap == "jetpack" || ap == "jetpack_brake" || ap == "freefall") return 0.075;
            if (ap == "wings") return 0.088;
            if (ap == "headphones") return 0.135;
            if (ap == "parachute" || ap == "cloud_ride" || ap == "ta_da" || ap == "jetpack_land" || ap == "parachute_land") return 0.115;
            if (ap == "rim_duck" || ap == "weights") return 0.140;
            if (ap == "idle") return 0.205;
            if (ap == "snooze") return 0.230;
            return 0.105;
        }

        private void StepAnimationFrame()
        {
            if (_dragging)
            {
                SetFrame("drag_dangle", _frameIdx % CountOf("drag_dangle"), false);
                _frameIdx++;
                return;
            }

            if (_animPhase == "jump" && _forcedJumpFrame >= 0)
            {
                SetFrame("jump", Math.Min(_forcedJumpFrame, CountOf("jump") - 1), false);
                return;
            }

            // Autonomous lively strolling + idle headphones chill + mini weights (strictly inside input box!)
            bool pureIdle = _flight == null && !_suspendedWork && !_propBeatPending
                && !_compacting && _activeSessions.Count == 0 && _agentState == "idle";

            if (pureIdle)
            {
                if (_activeProp == "headphones" && _animPhase == "headphones")
                {
                    _chillTicks++;
                    if (_chillTicks >= 40)
                    {
                        _chillTicks = 0;
                        _wantIdleHeadphones = false;
                        ScheduleNextBeat(_inputRimRelX < 0.985 ? "pause" : "steady");
                        ReconcileProp();
                    }
                }
                else if (_activeProp == "none" && _animPhase == "idle")
                {
                    if (_roamState == "stroll_out" || _roamState == "return_home" || _roamState == "scoot_left")
                        CancelIdleShow();
                    // Sleep threshold stays 120s of mouse stillness, AND guaranteed >= 3 idle animations played in that window!
                    bool needCatchup = (_mouseStillSec >= 65.0 && _idleShowsInWindow < 2)
                        || (_mouseStillSec >= 92.0 && _idleShowsInWindow < 3);
                    if (needCatchup && _nextBeatSec > 7.0) _nextBeatSec = 7.0;

                    if (_mouseStillSec >= 120.0 && _idleShowsInWindow >= 3 && _roamState == "home")
                    {
                        _agentState = "snooze";
                        _animPhase = "snooze";
                        _frameIdx = 0;
                        UpdateChip();
                    }
                    else if (_mouseStillSec >= 120.0 && _idleShowsInWindow >= 3 && _roamState == "stroll_pause")
                    {
                        StartShortWalk(1.0, "return_home", false);
                    }
                    else if (_nextBeatSec <= 0.0)
                    {
                        if (_roamState == "home")
                        {
                            // Balanced beat (18-30s): ~72% idle animation (100% if catching up to >=3 before 120s), ~28% 13-40% stroll!
                            _didFirstBeat = true;
                            if (needCatchup || !_patrolEnabled || _rng.NextDouble() < 0.72)
                            {
                                if (!StartIdleShow(PickIdleShow(false)))
                                    ScheduleNextBeat("steady");
                            }
                            else
                            {
                                _didStrollShow = false;
                                StartShortWalk(PickShortStrollTarget(_inputRimRelX, true), "stroll_out", true);
                            }
                        }
                        else if (_roamState == "stroll_pause")
                        {
                            if (needCatchup || (!_didStrollShow && _rng.NextDouble() < 0.45))
                            {
                                _didStrollShow = true;
                                if (!StartIdleShow(PickIdleShow(false)))
                                    StartShortWalk(1.0, "return_home", false);
                            }
                            else
                            {
                                StartShortWalk(1.0, "return_home", !_didStrollShow);
                            }
                        }
                    }
                }
            }

            bool flip = (_dockEdge == "right" && _animPhase == "lurk");

            // Prop Exit one-shots
            if (_animPhase == "exit_laptop" || _animPhase == "exit_juggle" || _animPhase == "exit_sweep" || _animPhase == "exit_headphones")
            {
                int n = CountOf(_animPhase);
                SetFrame(_animPhase, Math.Min(_frameIdx, n - 1), false);
                _frameIdx++;
                if (_frameIdx >= n)
                {
                    _activeProp = "none";
                    if (_nextPhase == "__prop_beat__")
                    {
                        _animPhase = "idle";
                        _frameIdx = 0;
                        _propBeatPending = true;
                        _propBeatTimer.Stop();
                        _propBeatTimer.Start();
                    }
                    else
                    {
                        _animPhase = _nextPhase;
                        _frameIdx = 0;
                        UpdateChip();
                    }
                }
                return;
            }

            // Prop Enter one-shots
            if (_animPhase == "enter_laptop" || _animPhase == "enter_juggle" || _animPhase == "enter_sweep" || _animPhase == "enter_headphones")
            {
                int n = CountOf(_animPhase);
                SetFrame(_animPhase, Math.Min(_frameIdx, n - 1), false);
                _frameIdx++;
                if (_frameIdx >= n)
                {
                    _animPhase = PropLoopAnim(_activeProp);
                    _frameIdx = 0;
                    _typingCycles = 0;
                }
                return;
            }

            // General one-shots
            if (_animPhase == "stretch" || _animPhase == "wave" || _animPhase == "jump"
                || _animPhase == "cloud_hop" || _animPhase == "parachute_land"
                || _animPhase == "jetpack_land" || _animPhase == "ta_da"
                || _animPhase == "land_dust" || _animPhase == "rim_duck")
            {
                int n = CountOf(_animPhase);
                SetFrame(_animPhase, Math.Min(_frameIdx, n - 1), false);
                _frameIdx++;
                if (_frameIdx >= n)
                {
                    if (_nextPhase == "__prop_enter__")
                    {
                        BeginEnterDesiredProp();
                    }
                    else
                    {
                        _animPhase = (_nextPhase == "idle" && _activeProp == "none") ? TargetBareAnim() : _nextPhase;
                        _frameIdx = 0;
                        if (!_suspendedWork) ReconcileProp();
                        UpdateChip();
                    }
                }
                return;
            }

            if (_animPhase == "build_snowman" || _animPhase == "christmas_gift")
            {
                int n = CountOf(_animPhase);
                SetFrame(_animPhase, Math.Min(_frameIdx, n - 1), false);
                _frameIdx++;
                if (_frameIdx >= n)
                {
                    _animPhase = "idle";
                    _frameIdx = 0;
                    ScheduleNextBeat(_roamState == "stroll_pause" ? "pause" : "steady");
                    if (!_suspendedWork) ReconcileProp();
                }
                return;
            }

            if (_animPhase == "enter_laptop_coding")
            {
                int n = CountOf("enter_laptop_coding");
                SetFrame("enter_laptop_coding", Math.Min(_frameIdx, n - 1), false);
                _frameIdx++;
                if (_frameIdx >= n)
                {
                    _animPhase = "laptop_coding";
                    _frameIdx = 0;
                    _codingLoops = 0;
                }
                return;
            }

            if (_animPhase == "laptop_coding")
            {
                int n = CountOf("laptop_coding");
                SetFrame("laptop_coding", _frameIdx % n, false);
                _frameIdx++;
                if (_frameIdx >= n)
                {
                    _frameIdx = 0;
                    _codingLoops++;
                    if (_codingLoops >= 2)
                    {
                        _animPhase = "exit_laptop_coding";
                        _frameIdx = 0;
                    }
                }
                return;
            }

            if (_animPhase == "exit_laptop_coding")
            {
                int n = CountOf("exit_laptop_coding");
                SetFrame("exit_laptop_coding", Math.Min(_frameIdx, n - 1), false);
                _frameIdx++;
                if (_frameIdx >= n)
                {
                    _animPhase = "idle";
                    _frameIdx = 0;
                    ScheduleNextBeat(_roamState == "stroll_pause" ? "pause" : "steady");
                    if (!_suspendedWork) ReconcileProp();
                }
                return;
            }

            if (_animPhase == "weights")
            {
                int n = CountOf("weights");
                SetFrame("weights", _frameIdx % n, false);
                _frameIdx++;
                if (_frameIdx >= n * 2)
                {
                    _animPhase = "idle";
                    _frameIdx = 0;
                    ScheduleNextBeat(_roamState == "stroll_pause" ? "pause" : "steady");
                }
                return;
            }

            if (_animPhase == "typing")
            {
                int n = CountOf("typing");
                int idx = _frameIdx % n;
                if (idx == 0 && _frameIdx > 0) _typingCycles++;
                if (_typingCycles > 0 && _typingCycles % 3 == 0 && idx == 4)
                    SetFrame("typing_blink", 0, false);
                else
                    SetFrame("typing", idx, false);
                _frameIdx++;
                return;
            }

            if (_animPhase == "ready")
            {
                int n = CountOf("ready");
                SetFrame("ready", _frameIdx % n, false);
                _frameIdx++;
                if (_frameIdx >= n * 2 && (_agentState == "ready" || _manualCelebrate))
                {
                    if (_agentState == "ready") _agentState = "idle";
                    _manualCelebrate = false;
                    _animPhase = TargetBareAnim();
                    _frameIdx = 0;
                    if (!_suspendedWork) ReconcileProp();
                    UpdateChip();
                }
                return;
            }

            if (_animPhase == "idle")
            {
                int li = GetGazeIndexWithHysteresis();
                if (li >= 0) SetFrame("look16", li, false);
                else { SetFrame("idle", _frameIdx % CountOf("idle"), false); _frameIdx++; }
                return;
            }

            int cnt = CountOf(_animPhase);
            SetFrame(_animPhase, _frameIdx % cnt, flip);
            _frameIdx++;
        }

        private void CheckFullscreenHide()
        {
            if (!_autoHideFullscreen || _userHidden) return;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == _myHwnd) return;
                RECT r;
                if (!GetWindowRect(fg, out r)) return;
                Rect lr = DeviceRectToLogical(r);
                double sw = SystemParameters.PrimaryScreenWidth;
                double sh = SystemParameters.PrimaryScreenHeight;
                bool isFs = (lr.Width >= sw - 2.0) && (lr.Height >= sh - 2.0) && lr.Left <= 2.0 && lr.Top <= 2.0;
                if (isFs && IsVisible) { Hide(); _particles.ClearAll(); }
                else if (!isFs && !IsVisible) Show();
            }
            catch { }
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
            double cx = Left + WIN_W * 0.5 - 2.0 * _scale;
            double cy = Top + WIN_H - 17.0 * _scale;
            double dx = mx - cx, dy = my - cy;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < 22.0 || dist > 380.0) { _lastLookIdx = -1; return -1; }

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
            int safeIdx = Math.Max(0, idx % list.Count);
            _sprite.Source = list[safeIdx];
            _flipScale.ScaleX = flipX ? -1.0 : 1.0;
            if (name == "rim_duck" && !_dragging && _flight == null)
                _sprite.Clip = new RectangleGeometry(new Rect(0, 0, GRID_W * _scale, FEET_Y * _scale));
            else if (_sprite.Clip != null)
                _sprite.Clip = null;
            UpdateChipLift(name, safeIdx);
        }

        private static double Clamp(double v, double lo, double hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        private static double Hypot(double dx, double dy)
        {
            return Math.Sqrt(dx * dx + dy * dy);
        }

        private void ShutdownClean()
        {
            _shuttingDown = true;
            try { CompositionTarget.Rendering -= OnCompositionRendering; } catch { }
            try { _particles.Close(); } catch { }
            try
            {
                if (_myHwnd != IntPtr.Zero) UnregisterHotKey(_myHwnd, HOTKEY_ID);
            }
            catch { }
            try { if (_listener != null) _listener.Stop(); } catch { }
            Application.Current.Shutdown();
        }
    }
}
