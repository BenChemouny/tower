using System;
using System.IO;
using Steamworks;

namespace Tower.Session.Steam;

internal static class SteamNative
{
    internal static string FileName => OperatingSystem.IsWindows() ? "steam_api64.dll" :
        OperatingSystem.IsLinux() ? "libsteam_api.so" : "libsteam_api.dylib";

    internal static ESteamAPIInitResult Initialize(out string details)
    {
        // Valve reads steam_appid.txt in the working directory. A shortcut or
        // terminal can launch the executable with a different directory.
        string previousDirectory = Environment.CurrentDirectory;
        bool useExecutableDirectory = File.Exists(Path.Combine(AppContext.BaseDirectory, "steam_appid.txt"));
        if (useExecutableDirectory)
            Environment.CurrentDirectory = AppContext.BaseDirectory;
        try
        {
            return SteamAPI.InitEx(out details);
        }
        finally
        {
            if (useExecutableDirectory)
                Environment.CurrentDirectory = previousDirectory;
        }
    }
}
