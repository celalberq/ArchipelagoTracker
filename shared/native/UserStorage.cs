using System;
using System.IO;

static class UserStorage
{
    public static string ForApp(string app)
    {
        string root = Environment.GetEnvironmentVariable("TRACKER_SUITE_DATA");
        if (String.IsNullOrWhiteSpace(root))
        {
            string executableFolder = AppDomain.CurrentDomain.BaseDirectory;
            root = File.Exists(Path.Combine(executableFolder, "portable.flag"))
                       ? Path.Combine(executableFolder, "user-data")
                       : Path.Combine(
                             Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                             "ArchipelagoTrackerSuite");
        }
        string folder = Path.Combine(root, app);
        Directory.CreateDirectory(folder);
        return folder;
    }
}
