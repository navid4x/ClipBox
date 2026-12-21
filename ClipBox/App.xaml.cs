using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ClipBox
{
internal static class Native
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void RoundCorners(Window window)
    {
        window.SourceInitialized += delegate
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            try
            {
                int preference = 2;
                DwmSetWindowAttribute(handle, 33, ref preference, sizeof(int));
            }
            catch { }
            UseDarkFrame(handle, ThemeManager.IsDark);
        };
    }

    // DWMWA_USE_IMMERSIVE_DARK_MODE (20): lets Windows draw the window frame/system parts in the matching theme.
    public static void UseDarkFrame(IntPtr hwnd, bool dark)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            int value = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20, ref value, sizeof(int));
        }
        catch { }
    }
}

// Holds the dark/light palettes and swaps them at runtime.
// Every brush key listed here also exists in App.xaml (as the dark design-time default),
// and the XAML must reference them with DynamicResource so a swap updates open windows.
internal static class ThemeManager
{
    private static readonly Dictionary<string, string> Dark = new Dictionary<string, string>
    {
        { "WindowBackground", "#FF0F172A" },
        { "HeaderBackground", "#FF131D33" },
        { "NavBackground", "#FF10182B" },
        { "CardBackground", "#FF19253F" },
        { "CardHover", "#FF203052" },
        { "SegmentedTrack", "#FF1A2438" },
        { "SegmentedActive", "#FF1E2B47" },
        { "BorderBrushSubtle", "#FF243352" },
        { "AccentBrush", "#FF3B82F6" },
        { "AccentSoftBrush", "#FF1A2D52" },
        { "AccentIconBrush", "#FF60A5FA" },
        { "TextBrush", "#FFF8FAFC" },
        { "MutedBrush", "#FF94A3B8" },
        { "GlyphHoverBackground", "#FF22314F" },
        { "TabHoverBackground", "#FF182236" },
        { "CardActionHoverBackground", "#FF283A5E" },
        { "SecondaryButtonBackground", "#FF1E293B" },
        { "SecondaryButtonForeground", "#FFE2E8F0" },
        { "SecondaryButtonBorder", "#FF334155" },
        { "DialogBackground", "#FF192B49" },
        { "DialogBorder", "#FF304765" },
        { "DialogIconBackground", "#FF28496F" },
        { "DialogIconInfo", "#FF69B8FF" },
        { "DialogIconWarning", "#FFFFBE5A" },
        { "DialogTitle", "#FFF2F6FF" },
        { "DialogMessage", "#FFB7C7DE" },
        { "DialogCancelBackground", "#FF2B405F" },
        { "DialogCancelForeground", "#FFDCE7F7" },
        { "DialogAcceptBackground", "#FF398FDC" },
        { "FileIconBackground", "#FF35445F" },
        { "ImageIconBackground", "#FF24466E" },
        { "TextIconBackground", "#FF2D496F" },
        { "IconTint", "#FFBBD5FA" },
        { "PinnedTint", "#FF58B5FF" },
        { "UnpinnedTint", "#FFB2C4E0" },
        { "ScrollThumb", "#5994A3B8" },
        { "ScrollThumbHover", "#A694A3B8" }
    };

    private static readonly Dictionary<string, string> Light = new Dictionary<string, string>
    {
        { "WindowBackground", "#FFF1F5F9" },
        { "HeaderBackground", "#FFFFFFFF" },
        { "NavBackground", "#FFF8FAFC" },
        { "CardBackground", "#FFFFFFFF" },
        { "CardHover", "#FFEFF6FF" },
        { "SegmentedTrack", "#FFE2E8F0" },
        { "SegmentedActive", "#FFFFFFFF" },
        { "BorderBrushSubtle", "#FFDCE3EE" },
        { "AccentBrush", "#FF2563EB" },
        { "AccentSoftBrush", "#FFDBEAFE" },
        { "AccentIconBrush", "#FF2563EB" },
        { "TextBrush", "#FF0F172A" },
        { "MutedBrush", "#FF64748B" },
        { "GlyphHoverBackground", "#FFE2E8F0" },
        { "TabHoverBackground", "#FFEEF2F7" },
        { "CardActionHoverBackground", "#FFE8EDF4" },
        { "SecondaryButtonBackground", "#FFF1F5F9" },
        { "SecondaryButtonForeground", "#FF1E293B" },
        { "SecondaryButtonBorder", "#FFCBD5E1" },
        { "DialogBackground", "#FFFFFFFF" },
        { "DialogBorder", "#FFD5DEEA" },
        { "DialogIconBackground", "#FFE0EDFF" },
        { "DialogIconInfo", "#FF2563EB" },
        { "DialogIconWarning", "#FFD97706" },
        { "DialogTitle", "#FF0F172A" },
        { "DialogMessage", "#FF475569" },
        { "DialogCancelBackground", "#FFE9EEF5" },
        { "DialogCancelForeground", "#FF1E293B" },
        { "DialogAcceptBackground", "#FF2563EB" },
        { "FileIconBackground", "#FFE2E8F0" },
        { "ImageIconBackground", "#FFDBEAFE" },
        { "TextIconBackground", "#FFE1EDFF" },
        { "IconTint", "#FF2F66D0" },
        { "PinnedTint", "#FF2563EB" },
        { "UnpinnedTint", "#FF7B8CA5" },
        { "ScrollThumb", "#9994A3B8" },
        { "ScrollThumbHover", "#CC64748B" }
    };

    private static Dictionary<string, Brush> _brushes;

    public static bool IsDark { get; private set; }

    static ThemeManager()
    {
        IsDark = true;
        _brushes = Build(Dark);
    }

    // Switches the whole app to the given theme. Call on the UI thread.
    public static void Apply(bool dark)
    {
        var brushes = Build(dark ? Dark : Light);
        _brushes = brushes;
        IsDark = dark;

        var app = Application.Current;
        if (app == null) return;
        foreach (var pair in brushes) app.Resources[pair.Key] = pair.Value;
    }

    // Current brush for a palette key (used by view-models that bind brushes directly).
    public static Brush Get(string key)
    {
        Brush value;
        return _brushes.TryGetValue(key, out value) ? value : Brushes.Transparent;
    }

    private static Dictionary<string, Brush> Build(Dictionary<string, string> palette)
    {
        var result = new Dictionary<string, Brush>(palette.Count);
        foreach (var pair in palette)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(pair.Value));
            brush.Freeze();
            result[pair.Key] = brush;
        }
        return result;
    }
}

public partial class App : Application
{
    private Mutex _mutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

        bool created;
        _mutex = new Mutex(true, "ClipBoxApp", out created);

        if (!created)
        {
            Shutdown();
            return;
        }

        base.OnStartup(e);

        bool hidden = e.Args.Any(a =>
            string.Equals(a, "--hidden", StringComparison.OrdinalIgnoreCase));

        var window = new MainWindow(hidden);
        MainWindow = window;

        if (!hidden)
            window.ShowPopup();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_mutex != null)
        {
            try { _mutex.ReleaseMutex(); } catch { }

            _mutex.Dispose();
            _mutex = null;
        }

        base.OnExit(e);
    }
}
}
