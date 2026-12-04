using System.Text.Json;

namespace PokerStreamSlots;

internal sealed class AppSettings
{
    /// <summary>Колко маси се стриймват: 1, 2 или 4.</summary>
    public int Layout { get; set; } = 2;

    /// <summary>Размер на вътрешността на прозореца за стрийма (се запомня при ресайз).</summary>
    public int CanvasWidth { get; set; } = 1280;
    public int CanvasHeight { get; set; } = 720;

    /// <summary>Фон на прозореца за стрийма (напр. "#101014" или "#00FF00" за chroma key).</summary>
    public string BackgroundColor { get; set; } = "#101014";

    /// <summary>Разстояние между слотовете в пиксели.</summary>
    public int Gap { get; set; } = 8;

    /// <summary>true = показва само вътрешността на масата, без рамката/заглавната лента на Windows.</summary>
    public bool CropToClientArea { get; set; } = true;

    /// <summary>
    /// Незадължително. Празно = средният бутон работи върху всеки прозорец.
    /// Попълнено (напр. "PokerStars.exe") = само върху тези програми, а навсякъде другаде
    /// (браузър и т.н.) средният бутон си работи нормално.
    /// </summary>
    public List<string> PokerProcesses { get; set; } = new();

    public bool MiddleClickEnabled { get; set; } = true;

    /// <summary>
    /// При махане/затваряне на маса: 4 слота с ≤2 маси → 2 на един ред; 2 слота с 1 маса → 1 маса.
    /// </summary>
    public bool AutoCompact { get; set; } = true;

    /// <summary>Червена рамка „НА СТРИЙМА · N“ върху масите, които са на стрийма (само за теб, зрителите не я виждат).</summary>
    public bool ShowLiveIndicator { get; set; } = true;

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "PokerStreamSlots", "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch { /* повреден файл → defaults */ }

        var s = new AppSettings();
        s.Save();
        return s;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }

    public Color GetBackgroundColor()
    {
        try { return ColorTranslator.FromHtml(BackgroundColor); }
        catch { return Color.FromArgb(16, 16, 20); }
    }
}
