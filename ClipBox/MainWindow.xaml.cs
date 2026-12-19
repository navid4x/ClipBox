using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

[assembly: AssemblyTitle("ClipBox")]
[assembly: AssemblyProduct("ClipBox")]
[assembly: AssemblyDescription("Native WPF clipboard manager")]
[assembly: AssemblyVersion("2.1.0.0")]
[assembly: SupportedOSPlatform("windows")]

namespace ClipBox
{
    public sealed class Clip
    {
        public string id { get; set; }
        public string text { get; set; }
        public bool img { get; set; }
        public bool file { get; set; }
        public bool pin { get; set; }
        public string hash { get; set; }
        public string fileName { get; set; }
        public string mime { get; set; }
        public long size { get; set; }
        public long createdAt { get; set; }
    }

    public sealed class Config
    {
        public int port { get; set; } = 5178;
        public string publicUrl { get; set; } = "";
        public string theme { get; set; } = "dark";
    }

    public sealed class ClipViewModel : INotifyPropertyChanged
    {
        public Clip Model { get; private set; }
        public string Title { get; private set; }
        public string Subtitle { get; private set; }
        public string IconGlyph { get; private set; }
        public bool IsImage { get; private set; }
        public bool IsNotImage { get { return !IsImage; } }
        public bool IsFile { get; private set; }
        public bool CanDownload { get { return IsFile || IsImage; } }
        public bool IsPdf { get; private set; }
        public event PropertyChangedEventHandler PropertyChanged;
        private readonly string _imagePath;
        private BitmapImage _thumbnail;
        public BitmapImage Thumbnail
        {
            get
            {
                if (_thumbnail == null && IsImage) _thumbnail = LoadThumbnail(_imagePath);
                return _thumbnail;
            }
        }
        // Brushes follow the active theme (see ThemeManager); RefreshTheme() re-reads them after a switch.
        public Brush IconBackground
        {
            get { return ThemeManager.Get(IsFile ? "FileIconBackground" : IsImage ? "ImageIconBackground" : "TextIconBackground"); }
        }
        public Brush IconForeground { get { return ThemeManager.Get("IconTint"); } }
        public Brush PinForeground { get { return ThemeManager.Get(Model.pin ? "PinnedTint" : "UnpinnedTint"); } }

        public void RefreshTheme()
        {
            var handler = PropertyChanged;
            if (handler == null) return;
            handler(this, new PropertyChangedEventArgs("IconBackground"));
            handler(this, new PropertyChangedEventArgs("IconForeground"));
            handler(this, new PropertyChangedEventArgs("PinForeground"));
        }

        public ClipViewModel(Clip clip, string imagePath)
        {
            Model = clip;
            _imagePath = imagePath;
            IsImage = clip.img;
            IsFile = clip.file;
            IsPdf = clip.file && string.Equals(Path.GetExtension(clip.fileName ?? clip.text), ".pdf", StringComparison.OrdinalIgnoreCase);
            IconGlyph = clip.file ? "\uE8A5" : "\uE8C8";

            if (clip.file)
            {
                Title = clip.fileName ?? clip.text ?? "Shared file";
                Subtitle = FormatSize(clip.size) + "  ·  Shared file  ·  " + Age(clip.createdAt);
            }
            else if (clip.img)
            {
                Title = "Image clipboard";
                Subtitle = "Image  ·  " + Age(clip.createdAt);
            }
            else
            {
                string value = clip.text ?? "";
                int lineBreak = value.IndexOfAny(new[] { '\r', '\n' });
                if (lineBreak >= 0) value = value.Substring(0, lineBreak);
                value = value.Trim();
                if (value.Length > 180) value = value.Substring(0, 180) + "…";
                Title = value.Length == 0 ? "Text clipboard" : value;
                Subtitle = "Text  ·  " + Age(clip.createdAt);
            }
        }

        private static BitmapImage LoadThumbnail(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 110;
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch { return null; }
        }

        private static string Age(long timestamp)
        {
            if (timestamp <= 0) return "Saved";
            var span = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(timestamp);
            if (span.TotalMinutes < 1) return "Just now";
            if (span.TotalHours < 1) return Math.Max(1, (int)span.TotalMinutes) + " min ago";
            if (span.TotalDays < 1) return Math.Max(1, (int)span.TotalHours) + " hr ago";
            if (span.TotalDays < 7) return (int)span.TotalDays + " days ago";
            return DateTimeOffset.FromUnixTimeMilliseconds(timestamp).ToLocalTime().ToString("d MMM yyyy");
        }

        private static string FormatSize(long size)
        {
            if (size < 1024) return size + " B";
            if (size < 1024 * 1024) return (size / 1024.0).ToString("0.#") + " KB";
            return (size / 1024.0 / 1024.0).ToString("0.##") + " MB";
        }
    }

    public partial class MainWindow : Window
    {
        private const int WmHotKey = 0x0312;
        private const int WmClipboardUpdate = 0x031D;
        private const int ModWin = 0x0008;
        private const int ModCtrlShift = 0x0006;
        private const int VkV = 0x56;
        private const int WmTrayCallback = 0x8001;
        private const int WmLButtonUp = 0x0202;
        private const int WmRButtonUp = 0x0205;
        private const uint NimAdd = 0x00000000;
        private const uint NimModify = 0x00000001;
        private const uint NimDelete = 0x00000002;
        private const uint NifMessage = 0x00000001;
        private const uint NifIcon = 0x00000002;
        private const uint NifTip = 0x00000004;
        private const uint NifInfo = 0x00000010;
        private const uint NiifInfo = 0x00000001;
        private const uint ImageIcon = 1;
        private const uint LrLoadFromFile = 0x00000010;
        private const uint MonitorDefaultToNearest = 2;
        private const uint InputKeyboard = 1;
        private const uint KeyeventfKeyup = 0x0002;
        private const ushort VkControl = 0x11;

        [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, int vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr LoadImage(IntPtr instance, string name, uint type, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        private WinEventProc _foregroundProc;
        private IntPtr _foregroundHook;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left; public int Top; public int Right; public int Bottom; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect Work;
            public uint Flags;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NotifyIconData
        {
            public uint Size;
            public IntPtr Window;
            public uint Id;
            public uint Flags;
            public uint CallbackMessage;
            public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
            public uint State;
            public uint StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
            public uint TimeoutOrVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
            public uint InfoFlags;
            public Guid ItemGuid;
            public IntPtr BalloonIcon;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            public uint Type;
            public InputUnion Data;
        }
        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MouseInput Mouse;
            [FieldOffset(0)] public KeyboardInput Keyboard;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            public int Dx;
            public int Dy;
            public uint MouseData;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            public ushort VirtualKey;
            public ushort ScanCode;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = false
        };
        private readonly string _dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipBox");
        private readonly ObservableCollection<ClipViewModel> _visibleItems = new ObservableCollection<ClipViewModel>();
        private readonly DispatcherTimer _clipboardDebounce;
        private readonly DispatcherTimer _sendPasteTimer;
        private readonly List<Clip> _clips;
        private Config _config;
        private ContextMenu _trayMenu;
        private IntPtr _trayIconHandle;
        private bool _trayIconAdded;
        private MenuItem _pauseMenuItem;
        private TcpListener _listener;
        private HwndSource _hwndSource;
        private IntPtr _windowHandle;
        private IntPtr _previousForeground;
        private long _ignoreClipboardUntil;
        private bool _windowPinned;
        private bool _paused;
        private bool _busy;
        private bool _quitting;
        private bool _hotKeyWinV;
        private bool _hotKeyCtrlShiftV;
        private int _activeTab;

        private string ImagesDirectory { get { return Path.Combine(_dataDirectory, "img"); } }
        private string FilesDirectory { get { return Path.Combine(_dataDirectory, "files"); } }

        public MainWindow(bool startHidden)
        {
            InitializeComponent();
            Directory.CreateDirectory(ImagesDirectory);
            Directory.CreateDirectory(FilesDirectory);

            _clips = Load<List<Clip>>("clips.json") ?? new List<Clip>();
            _config = Load<Config>("config.json") ?? new Config();
            if (_config.port < 1024 || _config.port > 65535) _config.port = 5178;
            Save("config.json", _config);

            ThemeManager.Apply(!string.Equals(_config.theme, "light", StringComparison.OrdinalIgnoreCase));
            UpdateThemeVisual();

            ItemsHost.ItemsSource = _visibleItems;
            _clipboardDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _clipboardDebounce.Tick += delegate { _clipboardDebounce.Stop(); GrabClipboard(); };
            _sendPasteTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
            _sendPasteTimer.Tick += delegate
            {
                _sendPasteTimer.Stop();
                try { SendPasteShortcut(); } catch (Exception ex) { Debug.WriteLine(ex); }
            };

            Loaded += MainWindow_Loaded;
            Closed += MainWindow_Closed;
            var helper = new WindowInteropHelper(this);
            _windowHandle = helper.EnsureHandle();
            _hwndSource = HwndSource.FromHwnd(_windowHandle);
            if (_hwndSource != null) _hwndSource.AddHook(WindowMessageHook);
            AddClipboardFormatListener(_windowHandle);
            // Remember the last window of another app, so paste goes there even while ClipBox is pinned.
            _foregroundProc = (hook, evt, hwnd, obj, child, thread, time) => { if (hwnd != IntPtr.Zero) _previousForeground = hwnd; };
            _foregroundHook = SetWinEventHook(3, 3, IntPtr.Zero, _foregroundProc, 0, 0, 2);
            _hotKeyWinV = RegisterHotKey(_windowHandle, 2, ModWin, VkV);
            _hotKeyCtrlShiftV = RegisterHotKey(_windowHandle, 1, ModCtrlShift, VkV);

            BuildTrayMenu();
            StartWebServer();
            RefreshItems();
            UpdateWindowPinVisual();

            if (!_hotKeyWinV)
                ShowTrayNotification("Win+V is reserved by Windows. Run Enable-WinV.ps1, then sign out and back in.", "ClipBox");
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (_windowHandle != IntPtr.Zero)
            {
                try { int preference = 2; DwmSetWindowAttribute(_windowHandle, 33, ref preference, sizeof(int)); } catch { }
                try { int borderColorNone = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(_windowHandle, 34, ref borderColorNone, sizeof(int)); } catch { }
                Native.UseDarkFrame(_windowHandle, ThemeManager.IsDark);
            }
        }

        public void ShowPopup()
        {
            if (_quitting) return;
            IntPtr foreground = GetForegroundWindow();
            if (foreground != IntPtr.Zero && foreground != _windowHandle) _previousForeground = foreground;
            WindowState = WindowState.Normal;
            RefreshItems();
            PositionBottomRight();
            Topmost = true;
            if (!IsVisible) Show();
            Activate();
            SetForegroundWindow(_windowHandle);
        }

        private void PositionBottomRight()
        {
            IntPtr targetWindow = _previousForeground != IntPtr.Zero ? _previousForeground : _windowHandle;
            IntPtr monitor = MonitorFromWindow(targetWindow, MonitorDefaultToNearest);
            double scaleX = 1.0;
            double scaleY = 1.0;
            try
            {
                DpiScale dpi = VisualTreeHelper.GetDpi(this);
                scaleX = dpi.DpiScaleX;
                scaleY = dpi.DpiScaleY;
            }
            catch { }

            if (monitor != IntPtr.Zero)
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (GetMonitorInfo(monitor, ref info))
                {
                    Left = info.Work.Right / scaleX - Width - 12;
                    Top = info.Work.Bottom / scaleY - Height - 12;
                    return;
                }
            }

            var work = SystemParameters.WorkArea;
            Left = work.Right - Width - 12;
            Top = work.Bottom - Height - 12;
        }

        private static void SendPasteShortcut()
        {
            var inputs = new[]
            {
                KeyInput(VkControl, 0), KeyInput(VkV, 0),
                KeyInput(VkV, KeyeventfKeyup), KeyInput(VkControl, KeyeventfKeyup)
            };
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input)));
        }

        private static Input KeyInput(ushort key, uint flags)
        {
            return new Input
            {
                Type = InputKeyboard,
                Data = new InputUnion { Keyboard = new KeyboardInput { VirtualKey = key, Flags = flags } }
            };
        }

        private void TogglePopup()
        {
            if (_windowPinned) { if (!IsVisible) ShowPopup(); return; }
            if (IsVisible && IsActive) HidePopup();
            else ShowPopup();
        }

        private void HidePopup()
        {
            if (_windowPinned) return;
            if (IsVisible) Hide();
            Topmost = false;
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            if (_busy || _quitting) return;
            if (_windowPinned) Topmost = true;
            else if (IsVisible) HidePopup();
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (!_windowPinned) HidePopup();
                e.Handled = true;
                return;
            }
            int number = -1;
            if (e.Key >= Key.D1 && e.Key <= Key.D9) number = (int)e.Key - (int)Key.D1;
            if (e.Key >= Key.NumPad1 && e.Key <= Key.NumPad9) number = (int)e.Key - (int)Key.NumPad1;
            if (number >= 0 && number < _visibleItems.Count)
            {
                CopyItem(_visibleItems[number].Model);
                e.Handled = true;
            }
        }

        private IntPtr WindowMessageHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmHotKey)
            {
                int id = wParam.ToInt32();
                if (id == 2 || id == 1) { TogglePopup(); handled = true; }
            }
            else if (msg == WmTrayCallback)
            {
                int notification = lParam.ToInt32();
                if (notification == WmLButtonUp) Dispatcher.BeginInvoke(new Action(ShowPopup));
                else if (notification == WmRButtonUp) Dispatcher.BeginInvoke(new Action(ShowTrayMenu));
                handled = true;
            }
            else if (msg == WmClipboardUpdate && !_paused)
            {
                _clipboardDebounce.Stop();
                _clipboardDebounce.Start();
            }
            return IntPtr.Zero;
        }

        private void BuildTrayMenu()
        {
            string executable = Process.GetCurrentProcess().MainModule.FileName;
            string iconPath = Path.Combine(AppContext.BaseDirectory, "icon.ico");
            _trayIconHandle = File.Exists(iconPath)
                ? LoadImage(IntPtr.Zero, iconPath, ImageIcon, 0, 0, LrLoadFromFile)
                : IntPtr.Zero;

            _trayMenu = new ContextMenu();
            var open = new MenuItem { Header = "Open ClipBox" };
            open.Click += delegate { ShowPopup(); };
            _trayMenu.Items.Add(open);

            _pauseMenuItem = new MenuItem { Header = "Pause clipboard capture", IsCheckable = true };
            _pauseMenuItem.Checked += delegate { _paused = true; };
            _pauseMenuItem.Unchecked += delegate { _paused = false; };
            _trayMenu.Items.Add(_pauseMenuItem);

            const string runKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
            bool startsWithWindows = false;
            using (var readKey = Registry.CurrentUser.OpenSubKey(runKeyPath, false))
                startsWithWindows = readKey != null && readKey.GetValue("ClipBox") != null;
            var auto = new MenuItem { Header = "Start with Windows", IsCheckable = true, IsChecked = startsWithWindows };
            auto.Checked += delegate
            {
                using (var writeKey = Registry.CurrentUser.CreateSubKey(runKeyPath))
                    if (writeKey != null) writeKey.SetValue("ClipBox", "\"" + executable + "\" --hidden");
            };
            auto.Unchecked += delegate
            {
                using (var writeKey = Registry.CurrentUser.CreateSubKey(runKeyPath))
                    if (writeKey != null) writeKey.DeleteValue("ClipBox", false);
            };
            _trayMenu.Items.Add(auto);
            _trayMenu.Items.Add(new Separator());
            var exit = new MenuItem { Header = "Exit" };
            exit.Click += delegate { ExitApplication(); };
            _trayMenu.Items.Add(exit);

            var data = new NotifyIconData
            {
                Size = (uint)Marshal.SizeOf(typeof(NotifyIconData)),
                Window = _windowHandle,
                Id = 1,
                Flags = NifMessage | NifTip | (_trayIconHandle != IntPtr.Zero ? NifIcon : 0),
                CallbackMessage = WmTrayCallback,
                Icon = _trayIconHandle,
                Tip = "ClipBox",
                Info = "",
                InfoTitle = ""
            };
            _trayIconAdded = Shell_NotifyIcon(NimAdd, ref data);
        }

        private void ShowTrayMenu()
        {
            if (_trayMenu == null) return;
            GetCursorPos(out NativePoint point);
            _trayMenu.PlacementTarget = this;
            _trayMenu.Placement = PlacementMode.AbsolutePoint;
            _trayMenu.HorizontalOffset = point.X;
            _trayMenu.VerticalOffset = point.Y;
            _trayMenu.IsOpen = true;
            SetForegroundWindow(_windowHandle);
        }

        private void ShowTrayNotification(string message, string title)
        {
            if (!_trayIconAdded) return;
            var data = new NotifyIconData
            {
                Size = (uint)Marshal.SizeOf(typeof(NotifyIconData)),
                Window = _windowHandle,
                Id = 1,
                Flags = NifInfo,
                Info = message ?? "",
                InfoTitle = title ?? "ClipBox",
                InfoFlags = NiifInfo
            };
            Shell_NotifyIcon(NimModify, ref data);
        }

        private void ExitApplication()
        {
            _quitting = true;
            try { if (_listener != null) _listener.Stop(); } catch { }
            RemoveTrayIcon();
            Application.Current.Shutdown();
        }

        private void RemoveTrayIcon()
        {
            if (_trayIconAdded)
            {
                var data = new NotifyIconData { Size = (uint)Marshal.SizeOf(typeof(NotifyIconData)), Window = _windowHandle, Id = 1 };
                Shell_NotifyIcon(NimDelete, ref data);
                _trayIconAdded = false;
            }
            if (_trayIconHandle != IntPtr.Zero)
            {
                DestroyIcon(_trayIconHandle);
                _trayIconHandle = IntPtr.Zero;
            }
        }

        private void MainWindow_Closed(object sender, EventArgs e)
        {
            _quitting = true;
            try { if (_listener != null) _listener.Stop(); } catch { }
            if (_hwndSource != null) _hwndSource.RemoveHook(WindowMessageHook);
            if (_windowHandle != IntPtr.Zero)
            {
                RemoveClipboardFormatListener(_windowHandle);
                if (_foregroundHook != IntPtr.Zero) UnhookWinEvent(_foregroundHook);
                UnregisterHotKey(_windowHandle, 1);
                UnregisterHotKey(_windowHandle, 2);
            }
            RemoveTrayIcon();
        }

        private void PinWindow_Click(object sender, RoutedEventArgs e)
        {
            _windowPinned = !_windowPinned;
            Topmost = _windowPinned || IsVisible;
            UpdateWindowPinVisual();
        }

        private void UpdateWindowPinVisual()
        {
            PinWindowButton.SetResourceReference(Control.ForegroundProperty, _windowPinned ? "AccentBrush" : "MutedBrush");
            PinWindowButton.ToolTip = _windowPinned ? "Unpin window" : "Keep this window above other windows";
        }

        private void ThemeToggle_Click(object sender, RoutedEventArgs e)
        {
            bool dark = !ThemeManager.IsDark;
            ThemeManager.Apply(dark);
            Native.UseDarkFrame(_windowHandle, dark);
            foreach (var item in _visibleItems) item.RefreshTheme();
            UpdateThemeVisual();

            _config.theme = dark ? "dark" : "light";
            try { Save("config.json", _config); } catch (Exception ex) { Debug.WriteLine(ex); }
        }

        // The icon shows the mode you will switch to: sun while dark, moon while light.
        private void UpdateThemeVisual()
        {
            ThemeIcon.Text = ThemeManager.IsDark ? "\uE706" : "\uE708";
            ThemeButton.ToolTip = ThemeManager.IsDark ? "Switch to light mode" : "Switch to dark mode";
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            _windowPinned = false;
            UpdateWindowPinVisual();
            HidePopup();
        }

        private void ClearAll_Click(object sender, RoutedEventArgs e)
        {
            _busy = true;
            bool confirmed;
            try
            {
                confirmed = AppDialog.ShowConfirm(this, "Clear all items",
                    "This permanently removes every history item and shared file, including pinned items.",
                    "Clear all");
            }
            finally { _busy = false; }
            if (confirmed) ClearAllItems();
        }

        private void ClearAllItems()
        {
            foreach (var clip in _clips.ToList()) RemoveClip(clip);
            SaveAndRefresh();
        }

        private void Tab_Checked(object sender, RoutedEventArgs e)
        {
            if (HistoryTab == null || ItemsHost == null) return;
            _activeTab = FilesTab.IsChecked == true ? 1 : 0;
            RefreshItems();
        }

        private void RefreshItems()
        {
            if (ItemsHost == null) return;
            _visibleItems.Clear();
            IEnumerable<Clip> source = _clips.Where(c => c.file == (_activeTab == 1));
            foreach (var clip in source.OrderByDescending(c => c.pin).ThenByDescending(c => c.createdAt).Take(60))
                _visibleItems.Add(new ClipViewModel(clip, ImagePath(clip.id)));

            ShareFileCard.Visibility = _activeTab == 1 ? Visibility.Visible : Visibility.Collapsed;
            EmptyState.Visibility = _visibleItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyState.Text = _activeTab == 1 ? "No shared files yet." : "Nothing in clipboard history yet.";
            if (IsVisible && _visibleItems.Count > 0) ItemsHost.ScrollIntoView(_visibleItems[0]);
        }

        private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            var border = sender as Border;
            var item = border == null ? null : border.DataContext as ClipViewModel;
            if (item != null && !IsButtonSource(e.OriginalSource as DependencyObject)) CopyItem(item.Model);
        }

        private static bool IsButtonSource(DependencyObject source)
        {
            while (source != null)
            {
                if (source is Button) return true;
                source = System.Windows.Media.VisualTreeHelper.GetParent(source);
            }
            return false;
        }

        private void PinItem_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var vm = button == null ? null : button.Tag as ClipViewModel;
            if (vm == null) return;
            PinClip(vm.Model);
            e.Handled = true;
        }

        private void DeleteItem_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var vm = button == null ? null : button.Tag as ClipViewModel;
            if (vm == null) return;
            RemoveClip(vm.Model);
            SaveAndRefresh();
            e.Handled = true;
        }

        private void DownloadFile_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            var button = sender as Button;
            var vm = button == null ? null : button.Tag as ClipViewModel;
            if (vm == null || !vm.CanDownload) return;

            string sourcePath = vm.IsImage ? ImagePath(vm.Model.id) : FilePath(vm.Model.id);
            if (!File.Exists(sourcePath))
            {
                AppDialog.ShowError(this, "Download unavailable", "The stored file could not be found.");
                return;
            }

            var dialog = new SaveFileDialog
            {
                Title = vm.IsImage ? "Save image" : "Save shared file",
                FileName = vm.IsImage
                    ? "Screenshot_" + DateTimeOffset.FromUnixTimeMilliseconds(vm.Model.createdAt).ToLocalTime()
                        .ToString("yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture) + ".png"
                    : SafeName(vm.Model.fileName),
                Filter = vm.IsImage ? "PNG image (*.png)|*.png" : "All files (*.*)|*.*",
                AddExtension = vm.IsImage,
                DefaultExt = vm.IsImage ? ".png" : "",
                OverwritePrompt = true,
                CheckPathExists = true
            };

            _busy = true;
            try
            {
                if (dialog.ShowDialog(this) != true) return;

                string destinationPath = Path.GetFullPath(dialog.FileName);
                if (!string.Equals(Path.GetFullPath(sourcePath), destinationPath, StringComparison.OrdinalIgnoreCase))
                {
                    // File.Copy streams through the OS file cache; it does not load the file into a managed byte array.
                    File.Copy(sourcePath, destinationPath, true);
                }

                ShowTrayNotification("File saved: " + Path.GetFileName(destinationPath), "ClipBox");
            }
            catch (Exception ex)
            {
                AppDialog.ShowError(this, "Download failed", ex.Message);
            }
            finally
            {
                _busy = false;
            }
        }

        private void ShareFile_Click(object sender, MouseButtonEventArgs e)
        {
            PickFile();
            e.Handled = true;
        }

        private void ConnectPhone_Click(object sender, RoutedEventArgs e)
        {
            _busy = true;
            try
            {
                var window = new IpWindow("http://" + GetLocalIpAddress() + ":" + _config.port) { Owner = this, Topmost = Topmost };
                window.ShowDialog();
            }
            finally { _busy = false; }
        }

        private void TitleBar_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            DependencyObject source = e.OriginalSource as DependencyObject;
            while (source != null && !ReferenceEquals(source, sender))
            {
                if (source is ButtonBase) return;
                source = VisualTreeHelper.GetParent(source);
            }
            try { DragMove(); } catch (InvalidOperationException) { }
        }

        private void PickFile()
        {
            var dialog = new OpenFileDialog { Title = "Share a file", CheckFileExists = true, Multiselect = false };
            _busy = true;
            bool? result = dialog.ShowDialog(this);
            _busy = false;
            if (result != true) return;
            try
            {
                Clip shared = AddSharedFile(dialog.FileName);
                FilesTab.IsChecked = true;
                _activeTab = 1;
                RefreshItems();
                ShowShareLink(shared);
            }
            catch (Exception ex)
            {
                _busy = true;
                try { AppDialog.ShowError(this, "Could not add file", ex.Message); }
                finally { _busy = false; }
            }
        }

        private void GrabClipboard()
        {
            if (_paused || Now() < _ignoreClipboardUntil) return;
            try
            {
                if (Clipboard.ContainsText()) AddClipboardText(Clipboard.GetText());
                else if (Clipboard.ContainsImage())
                {
                    BitmapSource image = Clipboard.GetImage();
                    if (image != null) AddImage(image);
                }
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }

        private void AddClipboardText(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 100000) return;
            var clip = _clips.FirstOrDefault(c => !c.img && !c.file && c.text == text);
            if (clip == null) clip = new Clip { id = Guid.NewGuid().ToString("N"), text = text };
            _clips.Remove(clip);
            clip.createdAt = Now();
            _clips.Insert(0, clip);
            SaveAndRefresh();
        }

        private void AddImage(BitmapSource image)
        {
            string id = Guid.NewGuid().ToString("N");
            string tempPath = ImagePath(id) + ".tmp";
            try
            {
                using (var output = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    encoder.Save(output);
                }

                string hash;
                using (var input = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var sha = SHA256.Create())
                    hash = Convert.ToBase64String(sha.ComputeHash(input));

                var clip = _clips.FirstOrDefault(c => c.img && c.hash == hash);
                if (clip == null)
                {
                    clip = new Clip
                    {
                        id = id, img = true, hash = hash,
                        text = "Image " + image.PixelWidth + "x" + image.PixelHeight
                    };
                    File.Move(tempPath, ImagePath(id));
                }
                else
                {
                    File.Delete(tempPath);
                }

                _clips.Remove(clip);
                clip.createdAt = Now();
                _clips.Insert(0, clip);
                SaveAndRefresh();
            }
            catch
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                throw;
            }
        }

        private Clip AddSharedFile(string source)
        {
            var info = new FileInfo(source);
            if (!info.Exists) throw new FileNotFoundException("File not found.", source);
            if (info.Length <= 0) throw new InvalidOperationException("The selected file is empty.");
            if (info.Length > 100L * 1024 * 1024) throw new InvalidOperationException("Maximum file size is 100 MB.");
            var id = Guid.NewGuid().ToString("N");
            var target = FilePath(id);
            File.Copy(source, target, false);
            string mime = MimeFor(info.Name);
            var clip = new Clip
            {
                id = id, file = true, text = info.Name, fileName = info.Name,
                mime = mime, size = info.Length, createdAt = Now()
            };
            _clips.Insert(0, clip);
            SaveAndRefresh();
            return clip;
        }

        private void CopyItem(Clip clip)
        {
            if (clip == null || !PutOnClipboard(clip)) return;
            IntPtr target = _previousForeground;
            if (!_windowPinned) HidePopup();
            if (target != IntPtr.Zero && SetForegroundWindow(target)) _sendPasteTimer.Start();
        }

        private bool PutOnClipboard(Clip clip)
        {
            _ignoreClipboardUntil = Now() + 900;
            try
            {
                if (clip.file)
                {
                    if (!File.Exists(FilePath(clip.id))) return false;
                    // Stored files are named <id>.bin; paste a copy that has the original name.
                    Directory.CreateDirectory(PasteDirectory(clip.id));
                    string copy = Path.Combine(PasteDirectory(clip.id), SafeName(clip.fileName));
                    if (!File.Exists(copy)) File.Copy(FilePath(clip.id), copy);
                    Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { copy });
                }
                else if (clip.img)
                {
                    if (!File.Exists(ImagePath(clip.id))) return false;
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.UriSource = new Uri(ImagePath(clip.id), UriKind.Absolute);
                    bitmap.EndInit();
                    bitmap.Freeze();
                    Clipboard.SetImage(bitmap);
                }
                else Clipboard.SetText(clip.text ?? "");
                return true;
            }
            catch (Exception ex) { Debug.WriteLine(ex); return false; }
        }

        private void PinClip(Clip clip)
        {
            if (clip == null) return;
            clip.pin = !clip.pin;
            SaveAndRefresh();
        }

        private void ShowShareLink(Clip clip)
        {
            string link = Url() + "/api/download?id=" + clip.id;
            _ignoreClipboardUntil = Now() + 900;
            try { Clipboard.SetText(link); } catch { }
            ShowTrayNotification("Share link copied to clipboard.", "ClipBox");
        }

        private void SaveAndRefresh()
        {
            Save("clips.json", _clips);
            RefreshItems();
        }

        // Delete only the files of the removed item, never "everything not in the list":
        // that could erase an upload in progress or all files after a damaged clips.json.
        private void RemoveClip(Clip clip)
        {
            _clips.Remove(clip);
            try
            {
                File.Delete(ImagePath(clip.id));
                File.Delete(FilePath(clip.id));
                if (Directory.Exists(PasteDirectory(clip.id))) Directory.Delete(PasteDirectory(clip.id), true);
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }

        private string PasteDirectory(string id) { return Path.Combine(_dataDirectory, "paste", id); }

        private static string SafeName(string name)
        {
            name = Path.GetFileName(name ?? "");
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.TrimEnd('.', ' ');
            return name.Length == 0 ? "shared-file.bin" : name;
        }

        private T Load<T>(string file) where T : new()
        {
            string path = Path.Combine(_dataDirectory, file);
            try
            {
                if (!File.Exists(path)) return new T();
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path, Encoding.UTF8), JsonOptions);
            }
            catch
            {
                try { File.Copy(path, path + ".bad", true); } catch { }
                return new T();
            }
        }

        private void Save(string file, object value)
        {
            string path = Path.Combine(_dataDirectory, file);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(value, JsonOptions), Encoding.UTF8);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        private static long Now() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        private string ImagePath(string id) { return Path.Combine(ImagesDirectory, id + ".png"); }
        private string FilePath(string id) { return Path.Combine(FilesDirectory, id + ".bin"); }

        private static string MimeFor(string name)
        {
            string ext = Path.GetExtension(name).ToLowerInvariant();
            if (ext == ".png") return "image/png";
            if (ext == ".jpg" || ext == ".jpeg") return "image/jpeg";
            if (ext == ".gif") return "image/gif";
            if (ext == ".webp") return "image/webp";
            if (ext == ".pdf") return "application/pdf";
            if (ext == ".txt") return "text/plain";
            if (ext == ".zip") return "application/zip";
            return "application/octet-stream";
        }

        private string GetLocalIpAddress()
        {
            try
            {
                var address = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(a.Address));
                return address == null ? "127.0.0.1" : address.Address.ToString();
            }
            catch { return "127.0.0.1"; }
        }

        private string Url()
        {
            if (!string.IsNullOrWhiteSpace(_config.publicUrl)) return _config.publicUrl.TrimEnd('/');
            return "http://" + GetLocalIpAddress() + ":" + _config.port;
        }

        private void StartWebServer()
        {
            try
            {
                _listener = new TcpListener(IPAddress.Any, _config.port);
                _listener.Start();
                var serverThread = new Thread(delegate()
                {
                    while (!_quitting)
                    {
                        try
                        {
                            var client = _listener.AcceptTcpClient();
                            ThreadPool.QueueUserWorkItem(delegate { Serve(client); });
                        }
                        catch (SocketException) { if (_quitting) break; }
                        catch (ObjectDisposedException) { break; }
                    }
                }) { IsBackground = true, Name = "ClipBox HTTP listener" };
                serverThread.Start();
            }
            catch (SocketException ex)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    AppDialog.ShowError(this, "Web sharing is unavailable",
                        "Port " + _config.port + " is already in use.\n\n" + ex.Message);
                }));
            }
        }

        private void Serve(TcpClient client)
        {
            try
            {
                using (client)
                {
                    NetworkStream network = client.GetStream();
                    network.ReadTimeout = 30000;
                    network.WriteTimeout = 30000;
                    var input = new BufferedStream(network);
                    var header = new StringBuilder();
                    while (header.Length < 4 || header.ToString(header.Length - 4, 4) != "\r\n\r\n")
                    {
                        int value = input.ReadByte();
                        if (value < 0 || header.Length > 12000) return;
                        header.Append((char)value);
                    }
                    string[] lines = header.ToString().Split('\n');
                    string contentLengthLine = lines.FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                    long length = 0;
                    if (contentLengthLine != null && !long.TryParse(contentLengthLine.Substring(15).Trim(), out length)) return;
                    string[] first = lines[0].Trim().Split(' ');
                    if (first.Length < 2) return;
                    var uri = new Uri("http://x" + first[1]);
                    if (first[0] == "GET" && (uri.AbsolutePath == "/api/download" || uri.AbsolutePath == "/api/img"))
                    {
                        StreamClip(uri, network, uri.AbsolutePath == "/api/img");
                        return;
                    }

                    bool upload = first[0] == "POST" && uri.AbsolutePath == "/api/upload";
                    long maxLength = upload ? 100L * 1024 * 1024 : 1000000L;
                    if (length < 0 || length > maxLength)
                    {
                        WriteResponse(network, 413, "application/json", Encoding.UTF8.GetBytes("{}"));
                        return;
                    }

                    if (upload)
                    {
                        if (length <= 0) { WriteResponse(network, 400, "application/json", Encoding.UTF8.GetBytes("{}")); return; }
                        var query = ParseQuery(uri);
                        string name = SafeName(query.ContainsKey("name") ? query["name"] : null);
                        string mime = query.ContainsKey("mime") ? query["mime"] : "application/octet-stream";
                        if (!IsValidMime(mime)) mime = "application/octet-stream";
                        string id = Guid.NewGuid().ToString("N");
                        string path = FilePath(id);
                        try
                        {
                            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            {
                                var buffer = new byte[81920];
                                long remaining = length;
                                while (remaining > 0)
                                {
                                    int read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                                    if (read <= 0) throw new EndOfStreamException();
                                    output.Write(buffer, 0, read);
                                    remaining -= read;
                                }
                            }
                            long fileSize = new FileInfo(path).Length;
                            Dispatcher.Invoke(new Action(delegate
                            {
                                _clips.Insert(0, new Clip
                                {
                                    id = id, file = true, text = name, fileName = name,
                                    mime = mime, size = fileSize, createdAt = Now()
                                });
                                SaveAndRefresh();
                            }));
                            WriteResponse(network, 200, "application/json", Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { id = id, name = name, size = fileSize }, JsonOptions)));
                        }
                        catch
                        {
                            try { File.Delete(path); } catch { }
                            WriteResponse(network, 500, "application/json", Encoding.UTF8.GetBytes("{}"));
                        }
                        return;
                    }

                    byte[] body = new byte[(int)length];
                    for (int offset = 0, read; offset < body.Length; offset += read)
                        if ((read = input.Read(body, offset, body.Length - offset)) == 0) return;

                    int status = 200;
                    string contentType = "application/json";
                    byte[] response = null;
                    Dispatcher.Invoke(new Action(delegate
                    {
                        response = Route(first[0], uri, Encoding.UTF8.GetString(body), ref status, ref contentType);
                    }));
                    WriteResponse(network, status, contentType, response);
                }
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }

        private static bool IsValidMime(string mime)
        {
            return !string.IsNullOrEmpty(mime) && mime.Length <= 128 && mime.All(ch => char.IsLetterOrDigit(ch) || ch == '/' || ch == '-' || ch == '+' || ch == '.');
        }

        private static void WriteResponse(Stream network, int status, string type, byte[] data)
        {
            if (data == null) data = new byte[0];
            string reason = status == 200 ? "OK" : status == 413 ? "Payload Too Large" : status == 404 ? "Not Found" : "Error";
            byte[] header = Encoding.ASCII.GetBytes(
                "HTTP/1.1 " + status + " " + reason + "\r\n" +
                "Content-Type: " + type + "\r\n" +
                "Content-Length: " + data.Length + "\r\n" +
                "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n");
            network.Write(header, 0, header.Length);
            network.Write(data, 0, data.Length);
        }

        private void StreamClip(Uri uri, Stream network, bool image)
        {
            string id;
            ParseQuery(uri).TryGetValue("id", out id);
            Clip clip = null;
            Dispatcher.Invoke(new Action(delegate { clip = _clips.FirstOrDefault(c => c.id == id && (image ? c.img : c.file)); }));
            string path = clip == null ? null : image ? ImagePath(clip.id) : FilePath(clip.id);
            if (path == null || !File.Exists(path))
            {
                WriteResponse(network, 404, "application/json", Encoding.UTF8.GetBytes("{}"));
                return;
            }
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                string headers = image
                    ? "Content-Type: image/png\r\nCache-Control: max-age=31536000, immutable"
                    : "Content-Type: " + (IsValidMime(clip.mime) ? clip.mime : "application/octet-stream") +
                      "\r\nContent-Disposition: attachment; filename*=UTF-8''" + Uri.EscapeDataString(clip.fileName ?? "download.bin") +
                      "\r\nCache-Control: no-store";
                byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\n" + headers + "\r\nContent-Length: " + file.Length +
                    "\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n");
                network.Write(header, 0, header.Length);
                file.CopyTo(network, 81920);
            }
        }

        private static Dictionary<string, string> ParseQuery(Uri uri)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in uri.Query.TrimStart('?').Split('&'))
            {
                if (part.Length == 0) continue;
                int at = part.IndexOf('=');
                string key = at < 0 ? part : part.Substring(0, at);
                string value = at < 0 ? "" : part.Substring(at + 1);
                values[Uri.UnescapeDataString(key.Replace("+", " "))] = Uri.UnescapeDataString(value.Replace("+", " "));
            }
            return values;
        }

        private byte[] Route(string method, Uri uri, string body, ref int status, ref string contentType)
        {
            string path = uri.AbsolutePath;
            byte[] utf8(string value) { return Encoding.UTF8.GetBytes(value); }

            if (path == "/")
            {
                contentType = "text/html; charset=utf-8";
                return utf8(Encoding.UTF8.GetString(ReadResource("ui")).Replace("__BASE__", JsonSerializer.Serialize(Url())));
            }
            if (path == "/icon.png" || path == "/favicon.ico") { contentType = "image/png"; return ReadResource("png"); }
            if (path == "/manifest.json")
            {
                contentType = "application/manifest+json";
                return utf8(JsonSerializer.Serialize(new { name = "ClipBox", short_name = "ClipBox", display = "standalone", start_url = "/", background_color = "#f4f7fb", theme_color = "#347fce", icons = new[] { new { src = "/icon.png", sizes = "512x512", type = "image/png" } } }, JsonOptions));
            }
            if (path == "/api/items")
                return utf8(JsonSerializer.Serialize(new { items = _clips.OrderByDescending(c => c.pin).ThenByDescending(c => c.createdAt).ToList() }, JsonOptions));
            if (method != "POST") { status = 404; return utf8("{}"); }

            if (path == "/api/clear")
            {
                ClearAllItems();
                return utf8("{}");
            }
            Clip data = null;
            try { data = JsonSerializer.Deserialize<Clip>(body, JsonOptions); } catch { }
            Clip found = data == null ? null : _clips.FirstOrDefault(c => c.id == data.id);
            if (path == "/api/add" && data != null && !string.IsNullOrWhiteSpace(data.text))
            {
                PutOnClipboard(new Clip { text = data.text });
                AddClipboardText(data.text);
            }
            else if (path == "/api/pin" && found != null) PinClip(found);
            else if (path == "/api/delete" && found != null) { RemoveClip(found); SaveAndRefresh(); }
            else if (path == "/api/copy" && found != null) PutOnClipboard(found);
            return utf8("{}");
        }

        private static byte[] ReadResource(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (stream == null) return new byte[0];
                using (var memory = new MemoryStream()) { stream.CopyTo(memory); return memory.ToArray(); }
            }
        }
    }
}
