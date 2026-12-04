using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace PokerStreamSlots;

/// <summary>
/// Автоматично обновяване от GitHub Releases (като в Buy-in Tracker).
/// При пускане: ако има по-нова версия — сваля Setup-а и го пуска тихо (настройките не се пипат).
/// Докато програмата работи: проверява на всеки 3 часа и пита преди да обнови (за да не прекъсне стрийм).
/// </summary>
internal static class Updater
{
    public const string Repo = "quantomR/poker-stream-slots";
    private const string AssetName = "PokerStreamSlotsSetup.exe";

    public static Version Current =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Current.Build}";

    private static readonly HttpClient Http = CreateClient();
    private static bool _busy;

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PokerStreamSlots", Current.ToString()));
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return c;
    }

    /// <param name="notify">Как да се покаже статус на потребителя (balloon в tray-а).</param>
    public static void Start(Action<string> notify)
    {
        _ = CheckAsync(ask: false, notify);
        var t = new System.Windows.Forms.Timer { Interval = 3 * 60 * 60 * 1000 };
        t.Tick += (_, _) => _ = CheckAsync(ask: true, notify);
        t.Start();
    }

    /// <summary>Ръчна проверка от менюто: винаги казва резултата.</summary>
    public static Task CheckNowAsync(Action<string> notify) => CheckAsync(ask: true, notify, manual: true);

    private static async Task CheckAsync(bool ask, Action<string> notify, bool manual = false)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var json = await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest) || latest <= Current)
            {
                if (manual) notify($"Имаш последната версия ({CurrentText}).");
                return;
            }

            string? url = null;
            foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
                if (a.GetProperty("name").GetString() == AssetName)
                    url = a.GetProperty("browser_download_url").GetString();
            if (url == null) return;

            if (ask && MessageBox.Show($"Има нова версия {tag} на PokerStreamSlots. Да обновя ли сега?\n\n" +
                        "Програмата ще се рестартира за няколко секунди и прозорецът за стрийма ще изчезне за кратко. " +
                        "Ако стриймваш, по-добре натисни „Не“: ще се обнови при следващото пускане.",
                    "PokerStreamSlots", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
                return;

            notify($"Обновяване до {tag}…");
            var file = Path.Combine(Path.GetTempPath(), $"PokerStreamSlotsSetup-{tag}.exe");
            await using (var s = await Http.GetStreamAsync(url))
            await using (var f = File.Create(file))
                await s.CopyToAsync(f);

            Process.Start(new ProcessStartInfo(file, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS")
                { UseShellExecute = true });
            Application.Exit();
        }
        catch (Exception ex)
        {
            // няма интернет / GitHub не отговаря / още няма release → опитваме пак по-късно
            if (manual) notify($"Не успях да проверя за нова версия: {ex.Message}");
        }
        finally { _busy = false; }
    }
}
