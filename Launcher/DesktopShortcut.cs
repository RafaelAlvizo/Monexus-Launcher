using System.IO;
using Velopack.Windows;

namespace SidneyHarbour;

internal sealed class DesktopShortcut(string desktopDirectory)
{
    private const string Name = "Sidney Harbour.lnk";
    private readonly string location = Path.Combine(desktopDirectory, Name);
    private static string Launcher => Environment.ProcessPath ?? throw new IOException("Cannot find the installed launcher.");

    private static bool PointsToLauncher(string path)
    {
        using var link = new ShellLink(path);
        return string.Equals(link.Target, Launcher, StringComparison.OrdinalIgnoreCase);
    }

    internal bool IsPresent() => File.Exists(location) && PointsToLauncher(location);

    internal void Set(bool enabled)
    {
        if (IsPresent() == enabled) return;
        if (!enabled) { File.Delete(location); return; }
        if (File.Exists(location)) throw new IOException("Another shortcut uses this name.");

        // The Start menu link already has the installer's target, icon and Windows app identity.
        string start = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name);
        if (File.Exists(start) && PointsToLauncher(start))
        {
            File.Copy(start, location, overwrite: false);
            return;
        }

        // The player may have moved the Start menu link. Still allow a desktop shortcut.
        string temporary = Path.Combine(Path.GetDirectoryName(location)!, Guid.NewGuid() + ".lnk");
        try
        {
            using var link = new ShellLink { Target = Launcher, WorkingDirectory = AppContext.BaseDirectory, Description = "Sidney Harbour" };
            link.Save(temporary);
            File.Move(temporary, location);
        }
        finally { File.Delete(temporary); }
    }
}
