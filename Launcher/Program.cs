using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using Velopack;

namespace SidneyHarbour;

internal static class Program
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
        try
        {
            using var lifetime = new CancellationTokenSource();
            var settings = JsonSerializer.Deserialize<ChannelSettings>(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "channel.json")))
                ?? throw new InvalidDataException();
            using var channel = new Channel(settings, lifetime.Token);
            Directory.CreateDirectory(channel.GameDirectory);
            using var owner = Acquire(channel.GameDirectory);
            if (owner == null) return;
            new Application().Run(new LauncherWindow(channel, lifetime, args));
        }
        catch (Exception)
        {
            MessageBox.Show("Windows could not open the launcher. Check that you can write to your installation folder, or run SidneyHarbourSetup.exe again.",
                "Sidney Harbour", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static FileStream? Acquire(string root)
    {
        // Windows releases this handle on process exit, including a power loss or forced close.
        try { return new FileStream(Path.Combine(root, "launcher.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException ex) when ((ex.HResult & 0xffff) is 32 or 33)
        {
            using var self = Process.GetCurrentProcess();
            foreach (var process in Process.GetProcessesByName(self.ProcessName))
                using (process)
                    if (process.Id != self.Id && process.MainWindowHandle != IntPtr.Zero)
                        SetForegroundWindow(process.MainWindowHandle);
            return null;
        }
    }
}
