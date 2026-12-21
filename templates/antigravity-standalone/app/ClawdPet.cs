// SPDX-License-Identifier: MIT-0
// Clawd Standalone Desktop Pet v2.0.0 for Google Antigravity (Windows .NET Framework 4.x WPF).
// - Default home: perches at the top-right corner of Antigravity's chat input box (read-only window bounds;
//   zero injection), strolling strictly within the input-box left/right edges and auto-returning home.
// - Startup cloud-riding entrance (original pixel tween).
// - Tightened zero-magnet Newtonian drag & release physics: short-distance parabolic little hops, freefall ->
//   parachute (strictly above rim, lands with collapsed chute + ^ ^), twin jetpack (curves over rim with
//   parallel dotted smoke + mid-air brake + thruster drop-off), and aviator-goggle wings (+ ta-da cheer).
// - Silky 0.3s prop transitions: 1 running session -> laptop typing, 2+ concurrent sessions -> 3-ball juggling,
//   context compaction -> mini broom / headphones cleanup, plus idle chill headphones & 0.7s post-drag resume.
// - Aligned soft-pastel 8-bit pixel status bar centered on torso (x=22) with dynamic jump & juggle lift.
// - Hold Shift + Drag (or right-click menu) to calibrate Antigravity's exact input-rim height.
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

    public class ClawdWindow : Window
    {
        private const int PORT = 47831;
        private const double GRID_W = 48.0;
        private const double GRID_H = 44.0;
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

        private class SmokeDot
        {
            public double ScreenX;
            public double ScreenY;
            public double Vx;
            public double Vy;
            public double Age;
            public double MaxAge;
            public Rectangle Visual;
        }

        private class FlightState
        {
            public string Mode; // cloud | rim_drop | hop_home | freefall | parachute | jetpack | jetpack_brake | wings
            public double X;
            public double Y;
            public double Vx;
            public double Vy;
            public double StartX;
            public double StartY;
            public double TargetX;
            public double TargetY;
            public double Elapsed;
            public double Duration;
            public double HopHeight;
            public int HopsLeft;
            public double SmokeAccum;
            public double WindPhase;
            public string ForcedKind; // "" | "parachute" | "jetpack" | "wings"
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
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        private readonly Dictionary<string, List<BitmapSource>> _strips = new Dictionary<string, List<BitmapSource>>();
        private readonly Canvas _root = new Canvas();
        private readonly Canvas _smokeCanvas = new Canvas();
        private readonly Image _sprite = new Image();
        private readonly Rectangle _hitbox = new Rectangle();
        private readonly Grid _chipHost = new Grid();
        private readonly StackPanel _chipWrap = new StackPanel();
        private readonly Border _chipBox = new Border();
        private readonly TextBlock _chipText = new TextBlock();
        private readonly Rectangle _chipTailFill = new Rectangle();
        private readonly Rectangle _chipTailBorder = new Rectangle();
        private readonly ScaleTransform _flipScale = new ScaleTransform(1.0, 1.0);
        private readonly RotateTransform _tiltRot = new RotateTransform(0.0);
        private readonly TranslateTransform _chipLift = new TranslateTransform(0.0, 0.0);

        private readonly DispatcherTimer _animTimer = new DispatcherTimer();
        private readonly DispatcherTimer _moveTimer = new DispatcherTimer();
        private readonly DispatcherTimer _spinTimer = new DispatcherTimer();
        private readonly DispatcherTimer _propBeatTimer = new DispatcherTimer();
        private readonly DispatcherTimer _resumeTimer = new DispatcherTimer();
        private readonly Random _rng = new Random();
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        private HttpListener _listener;
        private Thread _httpThread;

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
        private int _typingCycles = 0;
        private int _chillTicks = 0;
        private int _idleTicks = 0;

        // Compact refined default scale: 2.0x -> 96x88 canvas (identical petite Clawd body!)
        private double _scale = 2.0;
        private bool _patrolEnabled = true;
        private bool _showChip = true;
        private bool _autoHideFullscreen = true;
        private bool _userHidden = false;
        private bool _lightTheme = false;

        // Anchor & strict input-box roaming (default home = top-right corner relX = 1.0)
        private string _anchorMode = "input-rim"; // input-rim | taskbar
        private double _inputRimBottomOffset = 108.0;
        private double _inputRimRightBias = 0.0; // optional Shift+Drag horizontal shift from centered composer right edge
        private double _inputRimRelX = 1.0;
        private string _roamState = "home"; // home | stroll_out | stroll_pause | return_home
        private double _strollTargetRel = 1.0;
        private int _roamCooldown = 16;
        private int _strollHopsLeft = 0;
        private Rect _trackedAgyRect = Rect.Empty;
        private DateTime _lastTrackScan = DateTime.MinValue;
        private readonly string _anchorConfigPath;

        // Drag, inertia tilt, Newtonian flight & post-drag resume
        private DateTime _lastMoveTime = DateTime.UtcNow;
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
        private readonly List<SmokeDot> _smokeDots = new List<SmokeDot>();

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

            string cfgDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".clawd-pet");
            _anchorConfigPath = System.IO.Path.Combine(cfgDir, "anchor.txt");
            LoadAnchorPrefs();
            DetectSystemTheme();

            LoadAllStrips();
            BuildUi();
            BuildContextMenu();
            ScanAntigravityWindow();
            ApplyAnchorPosition();

            _propBeatTimer.Interval = TimeSpan.FromMilliseconds(300);
            _propBeatTimer.Tick += OnPropBeatTick;

            _resumeTimer.Interval = TimeSpan.FromMilliseconds(700);
            _resumeTimer.Tick += OnResumeTimerTick;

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
                    string.Format("mode={0}\nrimOffset={1:0}\nrimRightBias={2:0}\nscale={3:0.0}\ncompactStyle={4}\n",
                        _anchorMode, _inputRimBottomOffset, _inputRimRightBias, _scale, _compactProp),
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
                "enter_juggle", "juggle", "exit_juggle"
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

            _smokeCanvas.Width = WIN_W;
            _smokeCanvas.Height = WIN_H;
            _smokeCanvas.IsHitTestVisible = false;
            _root.Children.Add(_smokeCanvas);

            // Soft-pastel 8-bit pixel status bar (sharp corners, 2px stepped border, centered 4x2px tail)
            _chipText.FontFamily = new FontFamily("Consolas");
            _chipText.FontSize = 10.5;
            _chipText.FontWeight = FontWeights.SemiBold;

            _chipBox.BorderThickness = new Thickness(2);
            _chipBox.CornerRadius = new CornerRadius(0);
            _chipBox.Padding = new Thickness(7, 2, 7, 2);
            _chipBox.SnapsToDevicePixels = true;
            _chipBox.Child = _chipText;

            _chipTailFill.Width = 4;
            _chipTailFill.Height = 2;
            _chipTailFill.HorizontalAlignment = HorizontalAlignment.Center;
            _chipTailFill.Margin = new Thickness(0, -2, 0, 0);
            _chipTailFill.SnapsToDevicePixels = true;

            _chipTailBorder.Width = 4;
            _chipTailBorder.Height = 2;
            _chipTailBorder.HorizontalAlignment = HorizontalAlignment.Center;
            _chipTailBorder.SnapsToDevicePixels = true;

            _chipWrap.Orientation = Orientation.Vertical;
            _chipWrap.HorizontalAlignment = HorizontalAlignment.Center;
            _chipWrap.Children.Add(_chipBox);
            _chipWrap.Children.Add(_chipTailFill);
            _chipWrap.Children.Add(_chipTailBorder);
            _chipWrap.Visibility = Visibility.Collapsed;
            _chipWrap.IsHitTestVisible = false;

            _chipHost.Width = WIN_W;
            _chipHost.IsHitTestVisible = false;
            _chipHost.RenderTransform = _chipLift;
            _chipHost.Children.Add(_chipWrap);
            _root.Children.Add(_chipHost);

            var tg = new TransformGroup();
            tg.Children.Add(_flipScale);
            tg.Children.Add(_tiltRot);

            RenderOptions.SetBitmapScalingMode(_sprite, BitmapScalingMode.NearestNeighbor);
            _sprite.RenderTransformOrigin = new Point(22.0 / GRID_W, 0.54);
            _sprite.RenderTransform = tg;
            _sprite.IsHitTestVisible = false;
            _root.Children.Add(_sprite);

            // Compact body-only hitbox so empty canvas area never intercepts Antigravity input/clicks!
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

            // Center pixel status bar dead-on torso visual center x=22 (sprite center is 24 -> -2*scale offset)
            // Snug 11px above Clawd's head top (y=22 -> 22*scale above window bottom)
            Canvas.SetLeft(_chipHost, Math.Round(-2.0 * _scale));
            Canvas.SetBottom(_chipHost, Math.Round(22.0 * _scale + 11.0));
        }

        private void BuildContextMenu()
        {
            var menu = new ContextMenu();

            var mDuck = new MenuItem { Header = "Peek-a-Boo (Rim Duck)" };
            mDuck.Click += (s, e) => TriggerRimDuck();

            var mCloud = new MenuItem { Header = "Replay Cloud Entrance" };
            mCloud.Click += (s, e) => StartCloudEntrance();

            var mWork = new MenuItem { Header = "Preview: Laptop Typing (1 Session)" };
            mWork.Click += (s, e) => { _activeSessions.Clear(); ApplyExternalState("running", "Clauding\u2026", "demo-1"); };

            var mJuggle = new MenuItem { Header = "Preview: Multi-Project Juggle (2 Sessions)" };
            mJuggle.Click += (s, e) =>
            {
                _activeSessions["demo-1"] = DateTime.UtcNow;
                ApplyExternalState("running", "Juggling 2 tasks\u2026", "demo-2");
            };

            var mCompact = new MenuItem { Header = "Preview: Context Cleanup (0.3s Transition)" };
            mCompact.Click += (s, e) => ApplyExternalState("compacting", "Compacting\u2026", "demo-1");

            var mChill = new MenuItem { Header = "Toggle Chill Headphones" };
            mChill.Click += (s, e) =>
            {
                _activeSessions.Clear();
                _compacting = false;
                _agentState = "idle";
                _wantIdleHeadphones = !_wantIdleHeadphones;
                _chillTicks = 0;
                ReconcileProp();
                UpdateChip();
            };

            var mDone = new MenuItem { Header = "Preview: Stow & Cheer (^ ^)" };
            mDone.Click += (s, e) => { _activeSessions.Clear(); _compacting = false; ApplyExternalState("ready", "Done", "demo-1"); };

            var mIdle = new MenuItem { Header = "Set Idle" };
            mIdle.Click += (s, e) => { _activeSessions.Clear(); _compacting = false; _wantIdleHeadphones = false; ApplyExternalState("idle", "", "demo-1"); };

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

            var mAnchor = new MenuItem { Header = "Anchor Position (Shift+Drag to Calibrate)" };
            var mRim = new MenuItem { Header = "Antigravity Input Box Top-Right (Default)" };
            mRim.Click += (s, e) => { _anchorMode = "input-rim"; _dockEdge = null; _inputRimRelX = 1.0; _roamState = "home"; SaveAnchorPrefs(); ScanAntigravityWindow(); ApplyAnchorPosition(); };
            var mBar = new MenuItem { Header = "Desktop Taskbar" };
            mBar.Click += (s, e) => { _anchorMode = "taskbar"; _dockEdge = null; _inputRimRelX = 1.0; _roamState = "home"; SaveAnchorPrefs(); ApplyAnchorPosition(); };
            var mUp = new MenuItem { Header = "Nudge Input Rim Up 4px" };
            mUp.Click += (s, e) => { _inputRimBottomOffset = Math.Min(420.0, _inputRimBottomOffset + 4.0); SaveAnchorPrefs(); ApplyAnchorPosition(); };
            var mDown = new MenuItem { Header = "Nudge Input Rim Down 4px" };
            mDown.Click += (s, e) => { _inputRimBottomOffset = Math.Max(36.0, _inputRimBottomOffset - 4.0); SaveAnchorPrefs(); ApplyAnchorPosition(); };
            var mResetCal = new MenuItem { Header = "Reset Rim Calibration" };
            mResetCal.Click += (s, e) => { _inputRimBottomOffset = 108.0; _inputRimRightBias = 0.0; _inputRimRelX = 1.0; SaveAnchorPrefs(); ScanAntigravityWindow(); ApplyAnchorPosition(); };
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
            mHide.Click += (s, e) => { _userHidden = true; Hide(); };

            var mQuit = new MenuItem { Header = "Quit Clawd" };
            mQuit.Click += (s, e) => ShutdownClean();

            menu.Items.Add(mDuck);
            menu.Items.Add(mCloud);
            menu.Items.Add(new Separator());
            menu.Items.Add(mWork);
            menu.Items.Add(mJuggle);
            menu.Items.Add(mCompact);
            menu.Items.Add(mChill);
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
            double sprLeftInWin = (WIN_W - GRID_W * _scale) * 0.5;
            if (_anchorMode == "input-rim" && !_trackedAgyRect.IsEmpty && _trackedAgyRect.Width > 420)
            {
                // Center chat composer track inside Antigravity's chat pane (matches centered rounded input box; Shift+Drag calibrates!)
                double sidebarW = _trackedAgyRect.Width > 840 ? 250.0 : 20.0;
                double paneLeft = _trackedAgyRect.Left + sidebarW;
                double paneW = Math.Max(220.0, _trackedAgyRect.Right - paneLeft);
                double composerW = Math.Min(paneW - 48.0, 820.0);
                double trackLeft = paneLeft + (paneW - composerW) * 0.5 + _inputRimRightBias;
                double trackRight = trackLeft + composerW;
                trackLeft = Clamp(trackLeft, _trackedAgyRect.Left + 24.0, _trackedAgyRect.Right - 160.0);
                trackRight = Clamp(trackRight, trackLeft + 140.0, _trackedAgyRect.Right - 20.0);

                minLeft = Math.Round(trackLeft + 22.0 - sprLeftInWin - 14.0 * _scale);
                maxLeft = Math.Max(minLeft, Math.Round(trackRight - 24.0 - sprLeftInWin - 30.0 * _scale));
                // Feet bottom y=35 of 44 -> ground baseline at y=36 -> 8*scale above window bottom!
                double rimY = _trackedAgyRect.Bottom - _inputRimBottomOffset;
                targetTop = Math.Round(rimY - WIN_H + 8.0 * _scale);
                return;
            }
            minLeft = Math.Round(wa.Left + 8.0);
            maxLeft = Math.Max(minLeft, Math.Round(wa.Right - WIN_W - 8.0));
            targetTop = Math.Round(wa.Bottom - WIN_H + 8.0 * _scale);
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
            int ex = GetWindowLong(helper.Handle, GWL_EXSTYLE);
            SetWindowLong(helper.Handle, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
            RegisterHotKey(helper.Handle, HOTKEY_ID, MOD_WIN | MOD_ALT, VK_C);
            var src = HwndSource.FromHwnd(helper.Handle);
            if (src != null) src.AddHook(WndProc);
            ScanAntigravityWindow();
            StartCloudEntrance();
        }

        private void StartCloudEntrance()
        {
            CancelPropBeat();
            ClearSmoke();
            _dockEdge = null;
            _roamState = "home";
            _inputRimRelX = 1.0;
            _wantIdleHeadphones = false;
            _activeProp = "none";

            double minL, maxL, targetTop;
            GetActiveTrackBounds(out minL, out maxL, out targetTop);
            double homeX = maxL;
            double homeY = targetTop;

            _flight = new FlightState
            {
                Mode = "cloud",
                StartX = homeX - 125.0,
                StartY = homeY - 44.0,
                X = homeX - 125.0,
                Y = homeY - 44.0,
                TargetX = homeX,
                TargetY = homeY,
                Elapsed = 0.0,
                Duration = 1.35
            };
            Left = Math.Round(_flight.X);
            Top = Math.Round(_flight.Y);
            _animPhase = "cloud_ride";
            _nextPhase = "idle";
            _frameIdx = 0;
            UpdateChip();
        }

        private void TriggerDemoFlight(string kind)
        {
            if (_dragging) return;
            CancelPropBeat();
            ClearSmoke();
            _dockEdge = null;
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
            double startY = kind == "parachute" ? homeY - 170.0 : (kind == "jetpack" ? homeY + 95.0 : homeY - 78.0);
            double vx = kind == "parachute" ? -18.0 : 32.0;
            double vy = kind == "jetpack" ? 45.0 : -30.0;

            _flight = new FlightState
            {
                Mode = "freefall",
                X = startX,
                Y = startY,
                Vx = vx,
                Vy = vy,
                TargetX = homeX,
                TargetY = homeY,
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
            _roamState = "home";
            _animPhase = "rim_duck";
            _nextPhase = "idle";
            _frameIdx = 0;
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
                        string resp = string.Format(
                            "{{\"ok\":true,\"pet\":\"clawd\",\"version\":\"2.0.2\",\"mode\":\"standalone\",\"anchor\":\"{0}\",\"sessions\":{1}}}",
                            _anchorMode, _sessionCount);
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

        private string DesiredProp()
        {
            if (_compacting) return _compactProp;
            if (_activeSessions.Count >= 2) return "juggle";
            if (_activeSessions.Count == 1) return "laptop";
            if (_agentState == "idle" && _wantIdleHeadphones && _roamState == "home") return "headphones";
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
            _idleTicks = 0;
            if (!string.IsNullOrEmpty(label)) _statusLabel = label;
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
                    if (_animPhase != target && !IsOneShot(_animPhase))
                    {
                        _animPhase = target;
                        _frameIdx = 0;
                    }
                }
                else
                {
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

            // Need to swap props (or stow current prop cleanly first!)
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

            // Currently bare-handed and want a prop -> if waking from snooze, stretch first!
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
            _suspendedWork = false;
            _resumeTimer.Stop();
            _resumeTimer.Start();
        }

        private void OnResumeTimerTick(object sender, EventArgs e)
        {
            _resumeTimer.Stop();
            if (_dragging || _flight != null) return;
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
                || ph == "stretch" || ph == "wave" || ph == "jump" || ph == "weights";
        }

        private void StyleChip(Color bg, Color border, Color fg)
        {
            var bgB = new SolidColorBrush(bg);
            var bdB = new SolidColorBrush(border);
            var fgB = new SolidColorBrush(fg);
            _chipBox.Background = bgB;
            _chipBox.BorderBrush = bdB;
            _chipText.Foreground = fgB;
            _chipTailFill.Fill = bgB;
            _chipTailBorder.Fill = bdB;
        }

        private void UpdateChip()
        {
            if (!_showChip || _dragging || _flight != null)
            {
                _chipWrap.Visibility = Visibility.Collapsed;
                return;
            }

            if (_compacting)
            {
                if (_lightTheme) StyleChip(Color.FromRgb(254, 243, 237), Color.FromRgb(232, 166, 143), Color.FromRgb(197, 107, 78));
                else StyleChip(Color.FromRgb(37, 31, 29), Color.FromRgb(122, 76, 61), Color.FromRgb(243, 168, 142));
                _chipText.Text = SPINNER[_spinIdx % SPINNER.Length] + " Compacting\u2026";
                _chipWrap.Visibility = Visibility.Visible;
            }
            else if (_activeSessions.Count >= 2)
            {
                if (_lightTheme) StyleChip(Color.FromRgb(254, 243, 237), Color.FromRgb(232, 166, 143), Color.FromRgb(197, 107, 78));
                else StyleChip(Color.FromRgb(37, 31, 29), Color.FromRgb(122, 76, 61), Color.FromRgb(243, 168, 142));
                _chipText.Text = string.Format("{0} Juggling {1} tasks\u2026", SPINNER[_spinIdx % SPINNER.Length], _activeSessions.Count);
                _chipWrap.Visibility = Visibility.Visible;
            }
            else if (_agentState == "running" || _activeSessions.Count == 1)
            {
                if (_lightTheme) StyleChip(Color.FromRgb(254, 243, 237), Color.FromRgb(232, 166, 143), Color.FromRgb(197, 107, 78));
                else StyleChip(Color.FromRgb(37, 31, 29), Color.FromRgb(122, 76, 61), Color.FromRgb(243, 168, 142));
                string verb = string.IsNullOrEmpty(_statusLabel) ? VERBS[_verbIdx % VERBS.Length] : _statusLabel;
                _chipText.Text = SPINNER[_spinIdx % SPINNER.Length] + " " + verb;
                _chipWrap.Visibility = Visibility.Visible;
            }
            else if (_agentState == "needs_input")
            {
                if (_lightTheme) StyleChip(Color.FromRgb(254, 249, 236), Color.FromRgb(232, 205, 139), Color.FromRgb(168, 123, 36));
                else StyleChip(Color.FromRgb(39, 34, 27), Color.FromRgb(124, 101, 61), Color.FromRgb(240, 206, 134));
                _chipText.Text = "? Waiting for input";
                _chipWrap.Visibility = Visibility.Visible;
            }
            else if (_agentState == "blocked")
            {
                if (_lightTheme) StyleChip(Color.FromRgb(254, 241, 242), Color.FromRgb(234, 171, 180), Color.FromRgb(196, 89, 106));
                else StyleChip(Color.FromRgb(42, 31, 33), Color.FromRgb(128, 73, 82), Color.FromRgb(242, 154, 167));
                _chipText.Text = "\u23FA " + (string.IsNullOrEmpty(_statusLabel) ? "Blocked" : _statusLabel);
                _chipWrap.Visibility = Visibility.Visible;
            }
            else if (_agentState == "ready")
            {
                if (_lightTheme) StyleChip(Color.FromRgb(239, 251, 244), Color.FromRgb(157, 213, 182), Color.FromRgb(62, 142, 104));
                else StyleChip(Color.FromRgb(29, 38, 33), Color.FromRgb(74, 120, 95), Color.FromRgb(151, 223, 184));
                _chipText.Text = "\u2713 Done";
                _chipWrap.Visibility = Visibility.Visible;
            }
            else
            {
                _chipWrap.Visibility = Visibility.Collapsed;
            }
        }

        private void UpdateChipLift(string shownAnim, int shownIdx)
        {
            double lift = 0.0;
            if (shownAnim == "ready") lift = READY_LIFT[shownIdx % READY_LIFT.Length] * _scale;
            else if (shownAnim == "jump") lift = JUMP_LIFT[shownIdx % JUMP_LIFT.Length] * _scale;
            else if (shownAnim == "juggle" || shownAnim == "enter_juggle" || shownAnim == "exit_juggle") lift = 14.0 * _scale;
            else if (shownAnim == "enter_laptop" && shownIdx == 7) lift = 5.0 * _scale;
            else if ((shownAnim == "headphones" || shownAnim == "enter_headphones" || shownAnim == "exit_headphones") && _compacting) lift = 3.0 * _scale;
            _chipLift.Y = -Math.Round(lift);
        }

        private void OnSpriteMouseEnter(object sender, MouseEventArgs e)
        {
            if (_dragging || _flight != null) return;
            _idleTicks = 0;
            if (_agentState == "snooze")
            {
                _agentState = "idle"; _animPhase = "stretch"; _nextPhase = "idle"; _frameIdx = 0;
                UpdateChip();
            }
            else if (_agentState == "idle" && _activeProp == "none" && (_animPhase == "idle" || _animPhase == "walk_left" || _animPhase == "walk_right"))
            {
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
            // Use OS-global GetCursorPos (independent of Window.Left/Top) to eliminate WPF drag feedback oscillation!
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
            _idleTicks = 0;

            if (e.ClickCount >= 2 && _flight == null && !HasWorkActive() && _activeProp == "none")
            {
                _dockEdge = null; _agentState = "idle";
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
                _resumeTimer.Stop();
                if (HasWorkActive()) _suspendedWork = true;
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
                _targetTilt = Clamp(stepDx * 1.15, -16.0, 16.0);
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
            // Only fires if capture was stolen externally (e.g. Alt+Tab) while still dragging!
            if (_dragging)
            {
                _dragging = false;
                _shiftCalibrating = false;
                _targetTilt = 0.0;
                LaunchReleasePhysics();
            }
        }

        private void OnSpriteMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_hitbox.IsMouseCaptured) return;
            // Clear _dragging BEFORE ReleaseMouseCapture so LostMouseCapture does not double-trigger!
            bool wasDragging = _dragging;
            _dragging = false;
            _hitbox.ReleaseMouseCapture();

            if (wasDragging)
            {
                _targetTilt = 0.0;

                // Shift + Drag calibrates Antigravity input-rim height AND right edge directly & saves it
                if (_shiftCalibrating && _anchorMode == "input-rim")
                {
                    _shiftCalibrating = false;
                    ScanAntigravityWindow();
                    if (!_trackedAgyRect.IsEmpty)
                    {
                        double feetY = Top + WIN_H - 8.0 * _scale;
                        if (feetY >= _trackedAgyRect.Top + 60 && feetY <= _trackedAgyRect.Bottom - 24)
                        {
                            _inputRimBottomOffset = Math.Round(_trackedAgyRect.Bottom - feetY);
                        }
                        double prevBias = _inputRimRightBias;
                        _inputRimRightBias = 0.0;
                        double defMin, defMax, defTop;
                        GetActiveTrackBounds(out defMin, out defMax, out defTop);
                        _inputRimRightBias = Clamp(Math.Round(Left - defMax), -360.0, 360.0);
                        if (Math.Abs(_inputRimRightBias) < 8.0) _inputRimRightBias = 0.0;
                        if (double.IsNaN(_inputRimRightBias)) _inputRimRightBias = prevBias;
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

                LaunchReleasePhysics();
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
                _dockEdge = null; _agentState = "idle";
                _animPhase = "jump"; _nextPhase = "idle"; _frameIdx = 0;
                ApplyAnchorPosition();
            }
        }

        private void LaunchReleasePhysics()
        {
            ScanAntigravityWindow();
            double minL, maxL, targetTop;
            GetActiveTrackBounds(out minL, out maxL, out targetTop);

            // Compute tightened non-slippery throw velocity from last 85ms samples
            double vx = 0.0, vy = 0.0;
            if (_dragSamples.Count >= 2)
            {
                DragSample first = _dragSamples[0];
                DragSample last = _dragSamples[_dragSamples.Count - 1];
                double dtS = Math.Max(0.018, (last.TMs - first.TMs) / 1000.0);
                vx = Clamp(((last.X - first.X) / dtS) * 0.44, -320.0, 320.0);
                vy = Clamp(((last.Y - first.Y) / dtS) * 0.44, -340.0, 260.0);
            }

            double curX = Left;
            double curY = Top;
            double homeX = maxL;
            double homeY = targetTop;
            double dist = Math.Sqrt((curX - homeX) * (curX - homeX) + (curY - homeY) * (curY - homeY));
            double dyAboveRim = targetTop - curY; // positive = above rim

            // Case 1: Short distance -> crisp natural gravity drop onto rim + 1-2 parabolic little hops home (ZERO magnet snap!)
            if (dist <= 165.0 && Math.Abs(dyAboveRim) <= 95.0 && curY >= targetTop - 52.0)
            {
                if (curY >= targetTop - 3.0)
                {
                    Top = targetTop;
                    double clampedX = Clamp(curX, minL, maxL);
                    Left = Math.Round(clampedX);
                    StartHopHomeOrSettle(clampedX, minL, maxL, targetTop);
                }
                else
                {
                    _flight = new FlightState
                    {
                        Mode = "rim_drop",
                        X = curX,
                        Y = curY,
                        Vx = vx,
                        Vy = Math.Max(vy, -120.0),
                        TargetX = homeX,
                        TargetY = homeY,
                        Elapsed = 0.0
                    };
                    _animPhase = "jump";
                    _forcedJumpFrame = 2;
                    _frameIdx = 0;
                }
                return;
            }

            // Case 2: Medium/Long/High/Deep -> brief freefall preserving real throw momentum, then parachute / jetpack / wings
            double ffDur = Clamp(0.19 + Math.Min(0.09, dist / 1400.0), 0.19, 0.28);
            _flight = new FlightState
            {
                Mode = "freefall",
                X = curX,
                Y = curY,
                Vx = vx,
                Vy = vy,
                TargetX = homeX,
                TargetY = homeY,
                Elapsed = 0.0,
                Duration = ffDur,
                WindPhase = _rng.NextDouble() * Math.PI * 2.0,
                ForcedKind = ""
            };
            _animPhase = "freefall";
            _nextPhase = "idle";
            _frameIdx = 0;
        }

        private void StartHopHomeOrSettle(double landX, double minL, double maxL, double targetTop)
        {
            double span = Math.Max(1.0, maxL - minL);
            double clamped = Clamp(landX, minL, maxL);
            _inputRimRelX = Clamp((clamped - minL) / span, 0.0, 1.0);
            double dxToHome = maxL - clamped;

            if (Math.Abs(dxToHome) > 12.0)
            {
                int hops = Math.Abs(dxToHome) > 95.0 ? 2 : 1;
                double nextX = hops == 2 ? (clamped + dxToHome * 0.52) : maxL;
                _flight = new FlightState
                {
                    Mode = "hop_home",
                    StartX = clamped,
                    StartY = targetTop,
                    X = clamped,
                    Y = targetTop,
                    TargetX = nextX,
                    TargetY = targetTop,
                    Elapsed = 0.0,
                    Duration = Clamp(0.26 + Math.Abs(nextX - clamped) / 560.0, 0.26, 0.42),
                    HopHeight = Clamp(18.0 + Math.Abs(nextX - clamped) * 0.18, 18.0, 38.0),
                    HopsLeft = hops - 1
                };
                _animPhase = "jump";
                _forcedJumpFrame = 0;
                _frameIdx = 0;
            }
            else
            {
                _flight = null;
                _forcedJumpFrame = -1;
                _inputRimRelX = 1.0;
                _roamState = "home";
                _roamCooldown = 16 + _rng.Next(12);
                _animPhase = "land_dust";
                _nextPhase = "idle";
                _frameIdx = 0;
                ApplyAnchorPosition();
                ScheduleWorkResume();
            }
        }

        private void EmitJetpackSmoke(double screenWinLeft, double screenWinTop)
        {
            double sprLeft = (WIN_W - GRID_W * _scale) * 0.5;
            double sprTop = WIN_H - GRID_H * _scale;
            // Twin parallel nozzles at x=17 and x=27, y=38
            double[] nozzleXs = { 17.0, 27.0 };
            foreach (double nx in nozzleXs)
            {
                var r = new Rectangle
                {
                    Width = Math.Max(2.0, Math.Round(1.5 * _scale)),
                    Height = Math.Max(2.0, Math.Round(1.5 * _scale)),
                    Fill = new SolidColorBrush(Color.FromRgb(186, 190, 198)),
                    SnapsToDevicePixels = true
                };
                _smokeCanvas.Children.Add(r);
                _smokeDots.Add(new SmokeDot
                {
                    ScreenX = screenWinLeft + sprLeft + nx * _scale + (_rng.NextDouble() - 0.5) * 1.4,
                    ScreenY = screenWinTop + sprTop + 38.0 * _scale,
                    Vx = (_rng.NextDouble() - 0.5) * 14.0,
                    Vy = 48.0 + _rng.NextDouble() * 24.0,
                    Age = 0.0,
                    MaxAge = 0.36 + _rng.NextDouble() * 0.14,
                    Visual = r
                });
            }
        }

        private void UpdateSmoke(double dt)
        {
            for (int i = _smokeDots.Count - 1; i >= 0; i--)
            {
                SmokeDot d = _smokeDots[i];
                d.Age += dt;
                if (d.Age >= d.MaxAge)
                {
                    _smokeCanvas.Children.Remove(d.Visual);
                    _smokeDots.RemoveAt(i);
                    continue;
                }
                d.ScreenX += d.Vx * dt;
                d.ScreenY += d.Vy * dt;
                double lx = d.ScreenX - Left;
                double ly = d.ScreenY - Top;
                if (lx < -8 || lx > WIN_W + 8 || ly < -8 || ly > WIN_H + 8)
                {
                    d.Visual.Visibility = Visibility.Hidden;
                }
                else
                {
                    d.Visual.Visibility = Visibility.Visible;
                    d.Visual.Opacity = Math.Max(0.0, 1.0 - d.Age / d.MaxAge) * 0.85;
                    Canvas.SetLeft(d.Visual, Math.Round(lx));
                    Canvas.SetTop(d.Visual, Math.Round(ly));
                }
            }
        }

        private void ClearSmoke()
        {
            _smokeCanvas.Children.Clear();
            _smokeDots.Clear();
        }

        private void StepFlight(double dt, double minL, double maxL, double targetTop)
        {
            FlightState f = _flight;
            if (f == null) return;
            f.Elapsed += dt;

            if (f.Mode == "cloud")
            {
                double t = Math.Min(1.0, f.Elapsed / f.Duration);
                double ease = 1.0 - Math.Pow(1.0 - t, 3.0);
                f.X = f.StartX + (maxL - f.StartX) * ease;
                f.Y = f.StartY + (targetTop - f.StartY) * ease + Math.Sin(t * Math.PI * 2.5) * (1.0 - t) * 7.0;
                Left = Math.Round(f.X);
                Top = Math.Round(f.Y);
                _targetTilt = (1.0 - t) * 4.5;
                if (t >= 1.0)
                {
                    _flight = null;
                    _targetTilt = 0.0;
                    _inputRimRelX = 1.0;
                    _roamState = "home";
                    _animPhase = "cloud_hop";
                    _nextPhase = "idle";
                    _frameIdx = 0;
                    ApplyAnchorPosition();
                    UpdateChip();
                }
                return;
            }

            if (f.Mode == "rim_drop")
            {
                f.Vy += 1320.0 * dt;
                f.Vx *= Math.Pow(0.035, dt);
                f.X = Clamp(f.X + f.Vx * dt, minL - 48.0, maxL + 48.0);
                f.Y += f.Vy * dt;
                _targetTilt = Clamp(f.Vx * 0.025, -10.0, 10.0);
                Left = Math.Round(f.X);
                Top = Math.Round(f.Y);
                if (f.Y >= targetTop)
                {
                    f.Y = targetTop;
                    Top = targetTop;
                    _targetTilt = 0.0;
                    double lx = Clamp(f.X, minL, maxL);
                    Left = Math.Round(lx);
                    StartHopHomeOrSettle(lx, minL, maxL, targetTop);
                }
                return;
            }

            if (f.Mode == "hop_home")
            {
                double t = Math.Min(1.0, f.Elapsed / f.Duration);
                f.X = f.StartX + (f.TargetX - f.StartX) * t;
                f.Y = targetTop - 4.0 * f.HopHeight * t * (1.0 - t);
                _forcedJumpFrame = t < 0.14 ? 0 : (t < 0.42 ? 1 : (t < 0.70 ? 2 : (t < 0.90 ? 3 : 4)));
                _targetTilt = Clamp((f.TargetX - f.StartX) * 0.05 * (1.0 - t), -8.0, 8.0);
                Left = Math.Round(f.X);
                Top = Math.Round(f.Y);
                if (t >= 1.0)
                {
                    Top = targetTop;
                    Left = Math.Round(f.TargetX);
                    _targetTilt = 0.0;
                    if (f.HopsLeft > 0)
                    {
                        double dx = maxL - f.TargetX;
                        f.StartX = f.TargetX;
                        f.TargetX = maxL;
                        f.Elapsed = 0.0;
                        f.Duration = Clamp(0.25 + Math.Abs(dx) / 560.0, 0.25, 0.40);
                        f.HopHeight = Clamp(16.0 + Math.Abs(dx) * 0.18, 16.0, 34.0);
                        f.HopsLeft--;
                    }
                    else
                    {
                        _flight = null;
                        _forcedJumpFrame = -1;
                        _inputRimRelX = 1.0;
                        _roamState = "home";
                        _roamCooldown = 16 + _rng.Next(12);
                        _animPhase = "land_dust";
                        _nextPhase = "idle";
                        _frameIdx = 0;
                        ApplyAnchorPosition();
                        ScheduleWorkResume();
                    }
                }
                return;
            }

            if (f.Mode == "freefall")
            {
                f.Vy += 1040.0 * dt;
                f.Vx *= Math.Pow(0.28, dt);
                f.X += f.Vx * dt;
                f.Y += f.Vy * dt;
                _targetTilt = Clamp(f.Vx * 0.035, -14.0, 14.0);
                Left = Math.Round(f.X);
                Top = Math.Round(f.Y);

                if (f.Y >= targetTop && f.Vy > 0 && string.IsNullOrEmpty(f.ForcedKind))
                {
                    f.Y = targetTop;
                    Top = targetTop;
                    _targetTilt = 0.0;
                    StartHopHomeOrSettle(Clamp(f.X, minL, maxL), minL, maxL, targetTop);
                    return;
                }

                if (f.Elapsed >= f.Duration)
                {
                    string pick = f.ForcedKind;
                    if (string.IsNullOrEmpty(pick))
                    {
                        if (f.Y < targetTop - 58.0)
                        {
                            pick = (_highFlightCount++ % 2 == 0) ? "parachute" : "wings";
                        }
                        else
                        {
                            pick = (_lowFlightCount++ % 2 == 0) ? "jetpack" : "wings";
                        }
                    }
                    else if (pick == "parachute" && f.Y >= targetTop - 58.0)
                    {
                        pick = "jetpack"; // safety invariant: parachute NEVER flies upward!
                    }

                    f.Mode = pick;
                    f.Elapsed = 0.0;
                    f.TargetX = maxL;
                    f.TargetY = targetTop;
                    _animPhase = pick;
                    _frameIdx = 0;
                }
                return;
            }

            if (f.Mode == "parachute")
            {
                // Strict downward canopy descent + gentle breeze (never upward!)
                f.Vy += (86.0 - f.Vy) * Math.Min(1.0, dt * 7.5);
                if (f.Vy < 24.0) f.Vy = 24.0;
                double breeze = Math.Sin(f.Elapsed * 3.6 + f.WindPhase) * 24.0;
                double pullHome = Clamp((maxL - f.X) * 0.35, -36.0, 36.0);
                f.Vx += (breeze + pullHome - f.Vx) * Math.Min(1.0, dt * 4.6);
                f.X += f.Vx * dt;
                f.Y += f.Vy * dt;
                _targetTilt = Clamp(f.Vx * 0.14, -12.0, 12.0);
                Left = Math.Round(f.X);
                Top = Math.Round(f.Y);

                if (f.Y >= targetTop)
                {
                    double lx = Clamp(f.X, minL, maxL);
                    _flight = null;
                    _targetTilt = 0.0;
                    _inputRimRelX = maxL > minL ? Clamp((lx - minL) / (maxL - minL), 0.0, 1.0) : 1.0;
                    Left = Math.Round(lx);
                    Top = targetTop;
                    _animPhase = "parachute_land";
                    _nextPhase = "idle";
                    _frameIdx = 0;
                    if (_inputRimRelX < 0.96) { _roamState = "return_home"; _roamCooldown = 6; }
                    else { _roamState = "home"; _roamCooldown = 18; }
                    ScheduleWorkResume();
                }
                return;
            }

            if (f.Mode == "jetpack")
            {
                double overY = targetTop - 46.0;
                double ax = (maxL - f.X) * 6.8 - f.Vx * 4.4;
                double ay = (overY - f.Y) * 9.4 - f.Vy * 6.0;
                f.Vx = Clamp(f.Vx + ax * dt, -360.0, 360.0);
                f.Vy = Clamp(f.Vy + ay * dt, -360.0, 360.0);
                f.X += f.Vx * dt;
                f.Y += f.Vy * dt;
                _targetTilt = Clamp(f.Vx * 0.055, -16.0, 16.0);
                Left = Math.Round(f.X);
                Top = Math.Round(f.Y);

                f.SmokeAccum += dt;
                if (f.SmokeAccum >= 0.036)
                {
                    f.SmokeAccum = 0.0;
                    EmitJetpackSmoke(f.X, f.Y);
                }

                if (Math.Abs(maxL - f.X) < 16.0 && Math.Abs(overY - f.Y) < 18.0 && f.Elapsed > 0.25)
                {
                    f.Mode = "jetpack_brake";
                    f.Elapsed = 0.0;
                    f.Duration = 0.18;
                    _animPhase = "jetpack_brake";
                    _frameIdx = 0;
                }
                return;
            }

            if (f.Mode == "jetpack_brake")
            {
                double t = Math.Min(1.0, f.Elapsed / f.Duration);
                f.X += (maxL - f.X) * Math.Min(1.0, dt * 11.0);
                f.Y += (targetTop - f.Y) * Math.Min(1.0, dt * 10.5);
                _targetTilt *= Math.Pow(0.02, dt);
                Left = Math.Round(f.X);
                Top = Math.Round(f.Y);
                if (t >= 1.0 || Math.Abs(f.Y - targetTop) < 3.0)
                {
                    _flight = null;
                    _targetTilt = 0.0;
                    _inputRimRelX = 1.0;
                    _roamState = "home";
                    _roamCooldown = 18;
                    Left = Math.Round(maxL);
                    Top = targetTop;
                    _animPhase = "jetpack_land";
                    _nextPhase = "idle";
                    _frameIdx = 0;
                    ScheduleWorkResume();
                }
                return;
            }

            if (f.Mode == "wings")
            {
                double overY = targetTop - 32.0;
                double distX = Math.Abs(maxL - f.X);
                double goalY = distX < 30.0 ? targetTop : overY;
                double flapLift = -Math.Sin(f.Elapsed * 14.0) * 50.0;
                double ax = (maxL - f.X) * 5.4 - f.Vx * 4.0;
                double ay = (goalY - f.Y) * 7.8 - f.Vy * 5.5 + (distX < 28.0 ? 0.0 : flapLift);
                f.Vx = Clamp(f.Vx + ax * dt, -290.0, 290.0);
                f.Vy = Clamp(f.Vy + ay * dt, -290.0, 290.0);
                f.X += f.Vx * dt;
                f.Y += f.Vy * dt;
                _targetTilt = Clamp(f.Vx * 0.055, -14.0, 14.0);
                Left = Math.Round(f.X);
                Top = Math.Round(f.Y);

                if (distX < 12.0 && Math.Abs(targetTop - f.Y) < 10.0 && f.Elapsed > 0.28)
                {
                    _flight = null;
                    _targetTilt = 0.0;
                    _inputRimRelX = 1.0;
                    _roamState = "home";
                    _roamCooldown = 18;
                    Left = Math.Round(maxL);
                    Top = targetTop;
                    _animPhase = "ta_da";
                    _nextPhase = "idle";
                    _frameIdx = 0;
                    ScheduleWorkResume();
                }
            }
        }

        private void OnSpinTick(object sender, EventArgs e)
        {
            _spinIdx++;

            // Clean up any stale sessions (>120s without heartbeat)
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
                Point tl = new Point(r.Left, r.Top);
                Point br = new Point(r.Right, r.Bottom);
                var src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    tl = src.CompositionTarget.TransformFromDevice.Transform(tl);
                    br = src.CompositionTarget.TransformFromDevice.Transform(br);
                }
                double sw = SystemParameters.PrimaryScreenWidth;
                double sh = SystemParameters.PrimaryScreenHeight;
                // Only true borderless/exclusive fullscreen (covers full screen INCLUDING taskbar, not maximized apps!)
                bool isFs = (br.X - tl.X >= sw - 2.0) && (br.Y - tl.Y >= sh - 2.0) && tl.X <= 2.0 && tl.Y <= 2.0;
                if (isFs && IsVisible) Hide();
                else if (!isFs && !IsVisible) Show();
            }
            catch { }
        }

        private void OnMoveTick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double dt = Math.Min(0.05, Math.Max(0.004, (now - _lastMoveTime).TotalSeconds));
            _lastMoveTime = now;

            // Smooth spring damping on body tilt
            _dragTilt += (_targetTilt - _dragTilt) * Math.Min(1.0, dt * 16.0);
            if (!_dragging) _targetTilt *= Math.Pow(0.08, dt);
            _tiltRot.Angle = Math.Abs(_dragTilt) < 0.15 ? 0.0 : _dragTilt;

            if (_smokeDots.Count > 0) UpdateSmoke(dt);
            if (_dragging || _hitbox.IsMouseCaptured || !string.IsNullOrEmpty(_dockEdge)) return;

            if (_anchorMode == "input-rim" && (now - _lastTrackScan).TotalMilliseconds >= 80)
            {
                _lastTrackScan = now;
                ScanAntigravityWindow();
            }

            double minL, maxL, targetTop;
            GetActiveTrackBounds(out minL, out maxL, out targetTop);

            if (_flight != null)
            {
                StepFlight(dt, minL, maxL, targetTop);
                return;
            }

            // Strict input-box strolling & automatic return home to top-right (relX = 1.0)
            if (_agentState == "idle" && _activeProp == "none" && _patrolEnabled && (_animPhase == "walk_right" || _animPhase == "walk_left"))
            {
                double span = Math.Max(1.0, maxL - minL);
                double speed = 38.0;
                double curLeft = minL + span * _inputRimRelX;
                double goalLeft = minL + span * (_roamState == "return_home" ? 1.0 : _strollTargetRel);
                double dir = goalLeft >= curLeft ? 1.0 : -1.0;
                _animPhase = dir > 0 ? "walk_right" : "walk_left";
                curLeft += dir * speed * dt;

                if ((dir > 0 && curLeft >= goalLeft) || (dir < 0 && curLeft <= goalLeft))
                {
                    curLeft = goalLeft;
                    _inputRimRelX = Clamp((curLeft - minL) / span, 0.0, 1.0);
                    if (_roamState == "return_home")
                    {
                        _inputRimRelX = 1.0;
                        _roamState = "home";
                        _animPhase = "idle";
                        _roamCooldown = 14 + _rng.Next(12);
                    }
                    else
                    {
                        _roamState = "stroll_pause";
                        _animPhase = "idle";
                        _roamCooldown = 10 + _rng.Next(12);
                    }
                }
                else
                {
                    _inputRimRelX = Clamp((curLeft - minL) / span, 0.0, 1.0);
                }
            }

            Left = Math.Round(minL + (maxL - minL) * _inputRimRelX);
            Top = targetTop;
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            int ms = (_animPhase == "enter_laptop" || _animPhase == "exit_laptop"
                      || _animPhase == "enter_juggle" || _animPhase == "exit_juggle"
                      || _animPhase == "enter_sweep" || _animPhase == "exit_sweep"
                      || _animPhase == "enter_headphones" || _animPhase == "exit_headphones") ? 88
                   : (_animPhase == "juggle") ? 85
                   : (_animPhase == "typing") ? 95
                   : (_animPhase == "wings" || _animPhase == "jetpack") ? 82
                   : (_animPhase == "headphones" || _animPhase == "sweep") ? 135
                   : (_animPhase == "idle") ? 210
                   : (_animPhase == "snooze" || _animPhase == "lurk" || _animPhase == "rim_duck") ? 200
                   : 105;
            if ((int)_animTimer.Interval.TotalMilliseconds != ms)
                _animTimer.Interval = TimeSpan.FromMilliseconds(ms);

            if (_dragging)
            {
                SetFrame("drag_dangle", _frameIdx % CountOf("drag_dangle"), false);
                _frameIdx++;
                return;
            }

            if (_flight != null && _flight.Mode == "hop_home" && _forcedJumpFrame >= 0)
            {
                SetFrame("jump", _forcedJumpFrame, false);
                return;
            }

            if (_flight != null && _flight.Mode == "rim_drop")
            {
                SetFrame("jump", 2, false);
                return;
            }

            // Autonomous lively strolling + idle headphones chill + mini weights (strictly inside input box!)
            if (_flight == null && _agentState == "idle" && !_propBeatPending)
            {
                if (_activeProp == "headphones")
                {
                    _chillTicks++;
                    if (_chillTicks > 55)
                    {
                        _chillTicks = 0;
                        _wantIdleHeadphones = false;
                        ReconcileProp();
                    }
                }
                else if (_activeProp == "none" && _animPhase == "idle")
                {
                    _idleTicks++;
                    if (_patrolEnabled)
                    {
                        _roamCooldown--;
                        if (_roamCooldown <= 0)
                        {
                            if (_roamState == "home")
                            {
                                double roll = _rng.NextDouble();
                                if (roll < 0.86)
                                {
                                    _roamState = "stroll_out";
                                    _strollHopsLeft = _rng.NextDouble() < 0.45 ? 1 : 0;
                                    _strollTargetRel = Clamp(0.18 + _rng.NextDouble() * 0.66, 0.14, 0.86);
                                    _animPhase = _strollTargetRel < _inputRimRelX ? "walk_left" : "walk_right";
                                    _frameIdx = 0;
                                }
                                else if (roll < 0.94)
                                {
                                    _wantIdleHeadphones = true;
                                    _chillTicks = 0;
                                    ReconcileProp();
                                }
                                else
                                {
                                    _animPhase = "weights";
                                    _nextPhase = "idle";
                                    _frameIdx = 0;
                                    _roamCooldown = 14 + _rng.Next(10);
                                }
                            }
                            else if (_roamState == "stroll_pause")
                            {
                                if (_strollHopsLeft > 0)
                                {
                                    _strollHopsLeft--;
                                    _roamState = "stroll_out";
                                    _strollTargetRel = Clamp(0.16 + _rng.NextDouble() * 0.68, 0.14, 0.86);
                                    _animPhase = _strollTargetRel < _inputRimRelX ? "walk_left" : "walk_right";
                                    _frameIdx = 0;
                                }
                                else
                                {
                                    _roamState = "return_home";
                                    _animPhase = "walk_right";
                                    _frameIdx = 0;
                                }
                            }
                        }
                    }
                    if (_idleTicks > 360 && _roamState == "home" && _animPhase == "idle")
                    {
                        _agentState = "snooze"; _animPhase = "snooze"; _frameIdx = 0; UpdateChip();
                    }
                }
            }

            bool flip = (_dockEdge == "right" && _animPhase == "lurk");

            // Prop Exit one-shots -> clear _activeProp -> optional 0.3s calm beat before entering next prop!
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

            // Prop Enter one-shots -> smooth transition into steady loop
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
                || _animPhase == "land_dust" || _animPhase == "rim_duck" || _animPhase == "weights")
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
                        if (_roamState == "return_home" && _agentState == "idle" && _activeProp == "none")
                        {
                            _animPhase = "walk_right";
                        }
                        UpdateChip();
                    }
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
                if (_frameIdx >= n * 2 && _agentState == "ready")
                {
                    _agentState = "idle"; _animPhase = "idle"; _frameIdx = 0; UpdateChip();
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
            double cy = Top + WIN_H - 16.0 * _scale;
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
            int safeIdx = Math.Max(0, idx % list.Count);
            _sprite.Source = list[safeIdx];
            _flipScale.ScaleX = flipX ? -1.0 : 1.0;
            if (name == "rim_duck")
                _sprite.Clip = new RectangleGeometry(new Rect(0, 0, GRID_W * _scale, 36.0 * _scale));
            else if (_sprite.Clip != null)
                _sprite.Clip = null;
            UpdateChipLift(name, safeIdx);
        }

        private static double Clamp(double v, double lo, double hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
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
