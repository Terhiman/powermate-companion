namespace PowerMateCompanion;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\PowerMateCompanion.SingleInstance", out bool first);
        if (!first)
        {
            // Started automatically at sign-in while already running: exit quietly.
            if (args.Contains(Startup.StartupArg)) return;
            MessageBox.Show("PowerMate Companion is already running (look in the system tray).",
                "PowerMate Companion", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}
