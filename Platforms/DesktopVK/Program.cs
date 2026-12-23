using System;
using System.Linq;
using Tower.App;
using Tower.Diagnostics;

if (args is ["--capture-bosses", _] or ["--capture-bosses", _, "--frames" or "--runs" or "--collector-runs"])
{
    using var capture = new BossCapture(args[1], args.Length == 3, args[^1] is "--runs" or "--collector-runs", args[^1] == "--collector-runs");
    capture.Run();
    return 0;
}

if (args.Length > 0 && args[0] is "--test-peer" or "--verify-replay" or "--check-simulation" or "--check-steam")
    return CoopDiagnostics.Run(args);

int inviteArgument = Array.IndexOf(args, "+connect_lobby");
ulong invite = inviteArgument >= 0 && inviteArgument + 1 < args.Length &&
    ulong.TryParse(args[inviteArgument + 1], out ulong id) ? id : 0;
int recordArgument = Array.IndexOf(args, "--record-steam");
string recording = recordArgument >= 0 && recordArgument + 1 < args.Length ? args[recordArgument + 1] : null;
using var game = new Game1(invite, args.Contains("--steam-relay-only"), recording);
game.Run();
return 0;
