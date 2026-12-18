using System;
using Gum.Forms.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Input;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Simulation;
using Goal = Tower.Session.Practice.TutorialLesson.Goal;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private readonly Button tutorialNext;
    private bool InTutorial => trainingFlow.Session.Tutorial != null;
    private bool LessonComplete => trainingFlow.Session.Tutorial?.Current == Goal.Complete;
    private LevelFile NextLesson => !LessonComplete || editorPlaytest ? null :
        Array.Find(availableLevels, file => file.Tutorial == trainingFlow.Session.Tutorial.Kind + 1 && file.Arena != null);

    private void ContinueTutorial()
    {
        if (!LessonComplete) return;
        if (NextLesson is { } next) trainingFlow.OpenPractice(playground: true, level: next);
        else LeaveTraining();
        Devices.ConsumeHeld();
    }

    private (string Action, string Detail) LessonPrompt(TutorialLesson lesson)
    {
        string Key(Binding b) => Devices.Prompt(0, b);
        string right = Key(Binding.Right), left = Key(Binding.Left);
        string fire = Key(Binding.Fire), alt = Key(Binding.Alternate);
        var held = Devices.Suspended(0);
        if (held != 0)
        {
            string button = (held & CoopInput.Shoot) != 0 ? fire : alt;
            return ($"Press {button} again", "Take back your aim before releasing the shot.");
        }
        if (lesson.World.Actors[0].Aiming == (int)CoopInput.ShootAlt)
            (fire, alt) = (alt, fire);
        string dodge = Key(Binding.Dodge);
        if (lesson.Retrying) return ("Keep one button held", "Releasing both lowers the shield. Try again.");
        if (lesson.Current == Goal.AimLeft && (lesson.World.Actors[0].Dash != 0 || lesson.World.Actors[0].Vy != 0))
            return ("Dodge complete", "Get ready to aim when you land.");
        string aim = $"Hold {right} + {fire}";
        string move = $"Move with {left} or {right}";
        return lesson.Current switch
        {
            Goal.Walk => ($"Hold {right} to move", $"Reach the gold marker. Use {left} to turn back."),
            Goal.Jump => ($"Press {Key(Binding.Jump)} to jump", "Hold longer to jump higher."),
            Goal.Dodge => ($"Press {right} + {dodge} to dodge", "Choose a direction and tap dodge to dash through danger."),
            Goal.AimLeft when !lesson.Aiming => ($"Hold {left} + {fire} to aim", "Draw your bow toward the left wall."),
            Goal.AimLeft => ($"Release {fire} to shoot", "Watch where the arrow lands."),
            Goal.RecoverArrow => ("Retrieve your arrow", $"{move}. Walk over the marked arrow to pick it up."),
            Goal.Rescue when !lesson.InRange && lesson.World.GiveProgress(1) == 0 =>
                ("Reach your teammate", $"{move}. Approach the hollow diamond above P2."),
            Goal.Rescue => ($"Hold {Key(Binding.Give)} to revive P2", "Stay close until the diamond fills. This costs one spare."),
            Goal.BreakTarget when lesson.NeedsAmmo => ("Collect a spent arrow", $"{move}, then return to the target."),
            Goal.BreakTarget => (lesson.Aiming ? $"Release {fire} to fire" : $"{aim} to draw",
                $"Break the marked block.   {lesson.TargetHits} / 3 hits    -    {alt} is your second fire button."),
            Goal.CollectVolley => ("Refill your quiver", $"{move}. Walk through a resting arrow."),
            Goal.CatchArrow => ($"Tap {right} + {dodge} to catch", "A practice arrow will launch as you dash. Catch it to gain ammo."),
            Goal.Guard => ($"{aim} to guard", "Keep your shield raised against the incoming arrow."),
            Goal.DoubleGuard => ($"Hold both {fire} and {alt}", "Keep guarding and add the second aim button."),
            Goal.ThrowSpear => ($"Release {fire}, keep holding {alt}", "Pierce the block without lowering your shield."),
            Goal.RecoverSpear => ("Retrieve your spear", $"Release aim and walk to the spear with {right}. You can guard even when empty."),
            Goal.ThrowRing => (lesson.Aiming ? $"Release {fire} to throw" : $"{aim} to aim", "Send the ring into the right wall."),
            Goal.Bank => ("Watch the ricochet", "Each bounce uses some of the ring's energy."),
            Goal.Return or Goal.RecoverRing when lesson.World.Chakrams[0].Mode == CoopWorld.ChakramMode.Exhausted =>
                ("Collect the spent ring", $"{move}. A dim ring is safe to pick up."),
            Goal.Return => ("Catch the return", "Stay in the return path. Your own ring comes back to your hand."),
            Goal.Diagonal => (lesson.Aiming ? $"Release {fire} to throw" : $"Hold {Key(Binding.Up)} + {right} + {fire}", "Aim diagonally up and right for a longer ricochet."),
            Goal.RecoverRing => ("Follow the ring", $"Energy remaining   {lesson.World.Chakrams[0].Energy}    -    Watch for the last bounce."),
            _ => ("Lesson complete", NextLesson is { } next ? $"Next up    /    {next.Tutorial}" :
                editorPlaytest ? "Return to the editor." : "Return to the tutorial list.")
        };
    }

    internal void DrawTutorial(SpriteBatch batch, Rectangle layout)
    {
        if (trainingFlow.Session.Tutorial is not { } lesson) return;
        glass.Bind(batch, layout);
        var world = lesson.World;
        var (action, detail) = LessonPrompt(lesson);
        string title = lesson.Kind == TutorialKind.Basics ? "FIRST STEPS" : lesson.Kind.ToString().ToUpperInvariant();
        var accent = LessonComplete ? Mint : stageGold;

        glass.Box(12, 0, 840, 103, CrownCanvas.Dark * .95f);
        glass.Box(12, 102, 840, 2, ToolLine);
        glass.Text($"{(int)lesson.Kind:00}   /   {title}", 152, 22, accent);
        for (int i = 0; i < lesson.Count; i++)
        {
            int x = 432 + (2 * i - lesson.Count + 1) * 16;
            if (i > 0) glass.Box(x - 26, 21, 19, 2, i <= lesson.Index ? Mint : ToolLine);
            Jewel(x, 22, i < lesson.Index ? Mint : i == lesson.Index ? stageGold : PixelUiTheme.Button);
        }
        glass.Text(LessonComplete ? "COMPLETE" : $"STEP   {lesson.Index + 1} / {lesson.Count}", 733, 22, Muted, small: true);
        glass.Text(action, 432, 55, lesson.Retrying ? Coral : Ink, action.Length <= 39 ? 2 : 1, small: true);
        glass.Text(detail, 432, 86, Mint, small: true);

        if (!LessonComplete && lesson.Marker is { } marker)
        {
            int x = 12 + marker.X * 2, y = marker.Y * 2;
            int bob = (world.Tick / 12 % 2) * 3;
            if (lesson.Current == Goal.Walk) glass.Box(x - 15, y - 3, 30, 3, stageGold);
            if (lesson.Current != Goal.Rescue || !lesson.InRange)
            {
                for (int i = 0; i < 5; i++)
                    glass.Box(x - 12 + i * 2, y - 27 + i * 2 - bob, 24 - i * 4, 6, CrownCanvas.Dark);
                for (int i = 0; i < 5; i++)
                    glass.Box(x - 10 + i * 2, y - 25 + i * 2 - bob, 20 - i * 4, 2, stageGold);
            }
        }

        glass.Box(12, 424, 840, 56, CrownCanvas.Dark);
        glass.Box(12, 424, 840, 2, ToolLine);
        var weapon = world.EquippedWeapon;
        int ammo = weapon == PracticeWeapon.Chakram ? world.HeldChakrams(0) : world.Actors[0].Ammo;
        DrawIcon((Symbol)weapon, 154, 452, 2);
        glass.Text(ammo.ToString(), 188, 452, stageCream);
        if (lesson.Kind == TutorialKind.Basics)
        {
            DrawIcon(Symbol.Gem, 233, 452, 2);
            glass.Text(world.RespawnsLeft(0).ToString(), 264, 452, stageCream);
        }
        bool pad = Devices.Device(0) > 0;
        glass.Text(LessonComplete ? (pad ? "A   Continue" : "Enter   Continue") :
            $"{LocalControls.Label(Devices.Device(0))}     /     {(pad ? "Start" : "Esc")}   Menu", 458, 452, Mint, small: true);
        if (!LessonComplete) glass.Text(pad ? "Stick to move or aim" : "Menu to remap", 741, 452, Muted, small: true);
    }
}
