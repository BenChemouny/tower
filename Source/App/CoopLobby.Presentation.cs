using Microsoft.Xna.Framework;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Practice;
using Tower.Simulation;

namespace Tower.App;

internal sealed partial class CoopLobby
{
    private readonly ArenaPresentation presentation;
    internal PlayerAppearance SelectedAppearance { get; set; }
    public ArenaDisplay Display { get; private set; }

    private bool practiceDark;

    // The Playground forks just the presentation settings on a toggle. The editor
    // draft, replay and simulation keep the original level and its fingerprint.
    private LevelFile playgroundPreview;
    private LevelFile RenderLevel => Session.InPlayground && Session.Drill == null && playgroundPreview != null
        ? playgroundPreview : Session.DisplayLevel;
    public bool InspectLighting => Session.InPlayground && RenderLevel?.Lighting != null;
    public bool ShowGroundRim => RenderLevel?.Lighting?.GroundRim?.Enabled == true;
    public bool ShowBackdropShadows => RenderLevel?.Lighting?.BackdropShadows?.Enabled == true;

    public void ToggleGroundRim() => PreviewLighting(scene => scene with
    {
        GroundRim = (scene.GroundRim ?? new GroundRim()) with { Enabled = !ShowGroundRim }
    });

    public void ToggleBackdropShadows() => PreviewLighting(scene => scene with
    {
        BackdropShadows = (scene.BackdropShadows ?? new BackdropShadows()) with { Enabled = !ShowBackdropShadows }
    });

    private void PreviewLighting(System.Func<LightingScene, LightingScene> change)
    {
        if (!Session.InPlayground || Session.Drill != null || RenderLevel is not { } level) return;
        playgroundPreview = level with { Lighting = change(level.Lighting ?? LightingScene.Unlit) };
        if (Lighting == LightingView.Original) Lighting = LightingView.Final;
    }

    public LightingView Lighting { get; private set; } = LightingView.Final;
    public void SelectLighting(LightingView lighting) => Lighting = lighting;
    public bool PlaygroundEffects { get; private set; } = true;

    public void TogglePlaygroundEffects()
    {
        if (!Session.InPlayground)
            return;
        PlaygroundEffects = !PlaygroundEffects;
        presentation.ResetEffects();
    }

    public Point ArenaShake => Session.InPlayground && Display == ArenaDisplay.Hitboxes ? Point.Zero : presentation.Shake;
    public CoopWorld.Actor DrawnPlaygroundPose => presentation.DrawnActor(Session.World, 0, Display);

    private void Present(FeedbackFrame frame)
    {
        bool enhanced = !Session.InPlayground || PlaygroundEffects;
        presentation.Present(frame, Session.Playing ? Session.World : null, enhanced);
    }

    public bool UdpCorrectionSmoothing { get; private set; } = true;
    private bool SmoothRemoteCorrections => steamMode || UdpCorrectionSmoothing;

    public void ToggleUdpCorrectionSmoothing()
    {
        UdpCorrectionSmoothing = !UdpCorrectionSmoothing;
        presentation.ResetRemote();
        if (Session.Playing && Session.World.PlayerCount == 2)
            presentation.UpdateRemote(Session.World.Actors[1 - Match.Slot]);
    }

    public void CycleDisplay() => Display = (ArenaDisplay)(((int)Display + 1) % 3);

    private void ApplyParty(MatchLoadout party)
    {
        for (int peer = 0; peer < party.Peers; peer++)
            for (int pad = 0; pad < 4; pad++)
            {
                int actor = party.Actor(peer, pad);
                if (actor < 0) continue;
                var choice = party.Choice(peer, pad);
                presentation.SetPlayerAppearance(actor, new PlayerAppearance(choice.Character, choice.Weapon));
            }
    }

    internal void DrawEntrance(CoopWorld world, MatchLoadout party)
    {
        ApplyParty(party);
        presentation.Render(world, party.Actor(party.Peer, 0), false, false, Matrix.Identity,
            ArenaDisplay.Sprites, null, null, party.Level, LightingView.Final);
    }

    public void Render(Matrix transform)
    {
        if (Session.Playing || Session.InPractice)
        {
            var forecast = Session.InPlayground && Display != ArenaDisplay.Sprites ? Session.Forecast() : null;
            if (Party is { Committed: true } party) ApplyParty(party);
            else for (int i = 0; i < Session.World.PlayerCount; i++)
            {
                PlayerAppearance? appearance = null;
                if (i == 1 && Session.Tutorial != null)
                    appearance = new PlayerAppearance(1, 0);
                else if (Session.Drill is ReviveDrill)
                    appearance = new PlayerAppearance(i == 0 ? 1 : 0, 0);
                else if (Session.Drill is PerfectBlockDrill)
                    appearance = i == 0 ? new PlayerAppearance(0, 1) : new PlayerAppearance(2, 0);
                else if (i == 0 && Session.InPlayground)
                    appearance = SelectedAppearance with { Weapon = (int)Session.World.EquippedWeapon };
                else if (i == 0 && Session.InPractice && !Session.InReplay && Session.Lab == null)
                    appearance = SelectedAppearance;
                presentation.SetPlayerAppearance(i, appearance);
            }
            presentation.Render(Session.RenderWorld, Session.InPractice ? 0 : Match.Slot, Session.InPractice && practiceDark,
                Session.Playing && !Session.World.WatchingRound && Session.World.PlayerCount == 2 && SmoothRemoteCorrections, transform,
                Session.InPlayground || Session.InReplay || Session.Lab != null ? Display : ArenaDisplay.Sprites,
                forecast, Session.Lab?.Demo.World, RenderLevel, InspectLighting ? Lighting : LightingView.Final,
                !Session.InPlayground || PlaygroundEffects, Session.InPractice || Match.ResultConfirmed, Session.InPractice && Session.PracticePaused);
        }
    }
}
