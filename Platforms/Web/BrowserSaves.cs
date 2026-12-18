using System;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using Tower.Session.Configuration;
using Tower.Session.Playback;

namespace Tower.Web;

internal static partial class BrowserSaves
{
    private const string Levels = "/Content/Levels/";
    private static readonly string Replays = Path.GetFullPath(PracticeReplay.DirectoryPath) + "/";

    [JSImport("globalThis.towerSaveKeys")]
    private static partial string[] Keys();
    [JSImport("globalThis.towerReadSave")]
    private static partial string Read(string key);
    [JSImport("globalThis.towerWriteSave")]
    private static partial void Write(string key, string value);

    internal static void Initialize()
    {
        foreach (string key in Keys())
        {
            try
            {
                string path = Path.GetFullPath(key);
                if (path != key || !Allowed(path)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, Convert.FromBase64String(Read(key)));
            }
            catch (Exception error) when (error is FormatException or IOException or ArgumentException or JSException)
            {
                Console.Error.WriteLine($"Could not restore {key}: {error.Message}");
            }
        }

        LocalSaveStore.Persist = path =>
        {
            path = Path.GetFullPath(path);
            if (!Allowed(path)) throw new IOException("Unexpected browser save location.");
            try { Write(path, Convert.ToBase64String(File.ReadAllBytes(path))); }
            catch (JSException error) { throw new IOException("Browser storage could not save this file.", error); }
        };
    }

    private static bool Allowed(string path) =>
        path == Tower.Input.ControlProfiles.SavePath ||
        path.StartsWith(Levels, StringComparison.Ordinal) && path.EndsWith(".json", StringComparison.Ordinal) ||
        path.StartsWith(Replays, StringComparison.Ordinal) && path.EndsWith(".replay", StringComparison.Ordinal);
}
