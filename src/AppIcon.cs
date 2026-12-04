namespace PokerStreamSlots;

/// <summary>Иконата на приложението (app.ico, вградена в exe-то чрез ApplicationIcon).</summary>
internal static class AppIcon
{
    private static Icon? _icon;

    public static Icon Get()
    {
        if (_icon != null) return _icon;
        try { _icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath); }
        catch { /* ignore */ }
        return _icon ??= SystemIcons.Application;
    }
}
