using System.Runtime.InteropServices.JavaScript;

namespace Tower.Web;

internal static partial class BrowserInput
{
    [JSImport("globalThis.towerShowTouch")]
    internal static partial bool ShowTouchControls();
}
