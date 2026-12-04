namespace PokerStreamSlots;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, "PokerStreamSlots_SingleInstance", out bool created);
        if (!created)
        {
            MessageBox.Show("PokerStreamSlots вече работи (виж иконата до часовника).", "PokerStreamSlots");
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}
