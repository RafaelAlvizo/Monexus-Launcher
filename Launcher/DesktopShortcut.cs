using System.IO;
using Velopack.Windows;

namespace SidneyHarbour;

internal static class DesktopShortcut
{
    private const string Name = "Sidney Harbour.lnk";
    private static string Location => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name);
    private static string Launcher => Environment.ProcessPath ?? throw new IOException("Cannot find the installed launcher.");

    private static bool PointsToLauncher(string path)
    {
        using var link = new ShellLink(path);
        return string.Equals(link.Target, Launcher, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsPresent()
    {
        if (!File.Exists(Location)) return false;
        if (!PointsToLauncher(Location)) throw new IOException("Another shortcut uses this name.");
        return true;
    }

    internal static void Set(bool enabled)
    {
        if (IsPresent() == enabled) return;
        if (!enabled) { File.Delete(Location); return; }

        // The Start menu link already has the installer's target, icon and Windows app identity.
        string start = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name);
        if (File.Exists(start) && PointsToLauncher(start))
        {
            File.Copy(start, Location, overwrite: false);
            return;
        }

        // The player may have moved the Start menu link. Still allow a desktop shortcut.
        string temporary = Path.Combine(Path.GetDirectoryName(Location)!, Guid.NewGuid() + ".lnk");
        try
        {
            using var link = new ShellLink { Target = Launcher, WorkingDirectory = AppContext.BaseDirectory, Description = "Sidney Harbour" };
            link.Save(temporary);
            File.Move(temporary, Location);
        }
        finally { File.Delete(temporary); }
    }
}
