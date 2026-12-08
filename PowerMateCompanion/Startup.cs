using System.Diagnostics;
using System.Security;
using Microsoft.Win32;

namespace PowerMateCompanion;

/// <summary>
/// "Start with Windows" through a Task Scheduler task that runs at sign-in.
/// (The registry Run key was used before, but Windows sometimes skipped it, so it is migrated away.)
/// </summary>
static class Startup
{
    const string TaskName = "PowerMateCompanion";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string StartupArg = "--startup";

    public static bool IsEnabled() => Schtasks($"/Query /TN \"{TaskName}\"", out _) == 0;

    public static bool Enable(out string error)
    {
        string user = $"{Environment.UserDomainName}\\{Environment.UserName}";
        string exe = Environment.ProcessPath ?? "";
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Starts PowerMate Companion (Griffin PowerMate knob) when you sign in.</Description></RegistrationInfo>
              <Triggers>
                <LogonTrigger><Enabled>true</Enabled><UserId>{SecurityElement.Escape(user)}</UserId><Delay>PT5S</Delay></LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author"><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>7</Priority>
                <Enabled>true</Enabled>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{SecurityElement.Escape(exe)}</Command>
                  <Arguments>{StartupArg}</Arguments>
                  <WorkingDirectory>{SecurityElement.Escape(Path.GetDirectoryName(exe) ?? "")}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
        string file = Path.Combine(Path.GetTempPath(), "PowerMateCompanion-task.xml");
        try
        {
            File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
            int code = Schtasks($"/Create /TN \"{TaskName}\" /XML \"{file}\" /F", out error);
            if (code != 0) return false;
        }
        finally { try { File.Delete(file); } catch { } }
        RemoveRunKey();
        Log.Write("Start with Windows: sign-in task created");
        return true;
    }

    public static bool Disable(out string error)
    {
        RemoveRunKey();
        if (!IsEnabled()) { error = ""; return true; }
        bool ok = Schtasks($"/Delete /TN \"{TaskName}\" /F", out error) == 0;
        if (ok) Log.Write("Start with Windows: sign-in task removed");
        return ok;
    }

    /// <summary>Moves an old registry Run entry over to the sign-in task, once.</summary>
    public static void MigrateFromRunKey()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        if (key?.GetValue(TaskName) is not string) return;
        if (Enable(out var err)) Log.Write("Moved Start with Windows from the registry Run key to a sign-in task");
        else Log.Write("Could not create sign-in task: " + err);
    }

    static void RemoveRunKey()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(TaskName, false);
    }

    static int Schtasks(string args, out string output)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using var p = Process.Start(psi)!;
        string stdout = p.StandardOutput.ReadToEnd(), stderr = p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        output = (stderr.Trim().Length > 0 ? stderr : stdout).Trim();
        return p.ExitCode;
    }
}
