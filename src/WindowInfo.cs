using System.Diagnostics;

namespace PokerStreamSlots;

/// <summary>Снимка на top-level прозорец (покер маса).</summary>
internal sealed record WindowInfo(IntPtr Handle, string Title, string ClassName, string ExeName)
{
    private static readonly Dictionary<uint, string> ExeCache = new();

    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
    };

    /// <summary>Top-level прозорецът под дадена екранна точка (null за десктоп/таскбар/нашите прозорци).</summary>
    public static WindowInfo? FromPoint(Native.POINT pt)
    {
        var h = Native.WindowFromPoint(pt);
        if (h == IntPtr.Zero) return null;
        var root = Native.GetAncestor(h, Native.GA_ROOT);
        if (root == IntPtr.Zero) root = h;

        Native.GetWindowThreadProcessId(root, out var pid);
        if (pid == (uint)Environment.ProcessId) return null;

        var cls = Native.GetClass(root);
        if (ShellClasses.Contains(cls)) return null;

        return new WindowInfo(root, Native.GetTitle(root), cls, ExeOf(pid));
    }

    public static WindowInfo? UnderCursor()
        => Native.GetCursorPos(out var pt) ? FromPoint(pt) : null;

    private static string ExeOf(uint pid)
    {
        if (ExeCache.TryGetValue(pid, out var name)) return name;
        try { name = Process.GetProcessById((int)pid).ProcessName + ".exe"; }
        catch { name = ""; }
        ExeCache[pid] = name;
        return name;
    }

    /// <summary>
    /// Стойност за настройката "window" на OBS Window Capture: "title:class:exe",
    /// с OBS енкодинга ('#' → "#22", ':' → "#3A").
    /// </summary>
    public string ObsWindowString => $"{Enc(Title)}:{Enc(ClassName)}:{Enc(ExeName)}";

    private static string Enc(string s) => s.Replace("#", "#22").Replace(":", "#3A");

    public string ShortTitle(int max)
        => Title.Length <= max ? Title : Title[..(max - 1)] + "…";
}
