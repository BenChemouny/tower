using System;
using System.IO;
using MonoGame.Runtime.Browser.WebGL2;
using Tower.App;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("browser")]

// The browser host mounts the startup manifest at /Content before invoking Main.
AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", "/");
Directory.SetCurrentDirectory("/Content");
Tower.Web.BrowserSaves.Initialize();
await BrowserGame.RunAsync(new Game1());
