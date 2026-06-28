using System.IO;
using NLog;
using NLog.Config;
using NLog.Targets;

namespace SimpleMDvwr;

// One file log at %LOCALAPPDATA%\SimpleMDvwr\logs\app.log (rolls at 1 MB, keeps 3).
// Configured in code so there's no .config to ship. Classes use LogManager.GetCurrentClassLogger().
internal static class Logging
{
    public static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimpleMDvwr", "logs");

    public static void Init()
    {
        Directory.CreateDirectory(Dir);
        var config = new LoggingConfiguration();
        var file = new FileTarget("file")
        {
            FileName = Path.Combine(Dir, "app.log"),
            Layout = "${longdate}|${level:uppercase=true}|${logger:shortName=true}|${message}${onexception:|${exception:format=tostring}}",
            ArchiveAboveSize = 1024 * 1024,
            MaxArchiveFiles = 3,
            ConcurrentWrites = false,
        };
        config.AddRule(LogLevel.Debug, LogLevel.Fatal, file);
        LogManager.Configuration = config;
    }
}
