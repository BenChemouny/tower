using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace Tower;

internal sealed partial class Arena : Scene, System.IDisposable
{
    public const int Width = 320;
    public const int Height = 240;
    private static readonly Rectangle[] Platforms =
    {
        new(0, 64, 43, 12), new(69, 45, 43, 12),
        new(134, 65, 52, 12), new(208, 45, 43, 12), new(277, 64, 43, 12),
        new(0, 117, 55, 13), new(72, 101, 52, 13), new(196, 101, 52, 13),
        new(265, 117, 55, 13), new(139, 132, 42, 12),
        new(18, 179, 66, 13), new(94, 159, 33, 12),
        new(193, 159, 33, 12), new(236, 179, 66, 13)
    };

    private readonly Entity[] solids = new Entity[Platforms.Length];
    private readonly SpriteBatch batch;
    private readonly Texture2D pixel;
    private readonly Player player;
    public int PlayerAmmo => player.Ammo;
    public int PlayerHits => player.Score;
    public bool PlayerShield => player.Shield;
    public bool PlayerAlive => player.Alive;
    private readonly PracticeEnemy flyer;
    private readonly GroundEnemy walker;
    // Stable update and collision order by simulation ID.
    private readonly CombatTarget[] targets;
    public ulong SimulationTick { get; private set; }
    private static readonly Rectangle Ghost = new(138, 207, 44, 3);

    public Arena(GraphicsDevice device)
    {
        batch = new SpriteBatch(device);
        pixel = new Texture2D(device, 1, 1);
        pixel.SetData(new[] { Color.White });
        for (int i = 0; i < Platforms.Length; i++)
        {
            Rectangle bounds = Platforms[i];
            solids[i] = new Entity(new Vector2(bounds.X, bounds.Y))
            {
                Collider = new Hitbox(bounds.Width, bounds.Height)
            };
            Add(solids[i]);
        }

        player = new Player(this, new Vector2(22, 117));
        flyer = new PracticeEnemy(2, 0x7A31C529u);
        walker = new GroundEnemy(this, new Vector2(96, 101), 3, 0x1BC9273Du);
        targets = new CombatTarget[] { player, flyer, walker };
        player.Enemies.Add(flyer);
        player.Enemies.Add(walker);
        foreach (CombatTarget target in targets)
            Add(target);
    }

    public static Vector2 Wrap(Vector2 position) => new(
        (position.X % Width + Width) % Width,
        (position.Y % Height + Height) % Height);

    public bool Blocked(Player entity, Vector2 position, bool downward = true, bool skipGhost = false)
    {
        if (downward && !skipGhost && entity.Y <= Ghost.Y && position.Y > Ghost.Y &&
            position.X + 4 > Ghost.Left && position.X - 4 < Ghost.Right)
            return true;
        int wrapX = position.X < 4 ? Width : position.X >= Width - 4 ? -Width : 0;
        int wrapY = position.Y < 11 ? Height : 0;
        foreach (Entity solid in solids)
        {
            if (entity.CollideCheck(solid, position)
                || (wrapX != 0 && entity.CollideCheck(solid, position + new Vector2(wrapX, 0)))
                || (wrapY != 0 && entity.CollideCheck(solid, position + new Vector2(0, wrapY)))
                || (wrapX != 0 && wrapY != 0
                    && entity.CollideCheck(solid, position + new Vector2(wrapX, wrapY))))
                return true;
        }

        return false;
    }

    public override void Render()
    {
        base.Render();
        batch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: Engine.ScreenMatrix);
        Paint(0, 0, 116, Height, new Color(31, 22, 42));
        Paint(204, 0, 116, Height, new Color(31, 22, 42));
        Paint(114, 19, 92, 59, new Color(35, 24, 43));
        foreach (int x in new[] { 25, 87, 135, 168, 222, 283 })
            Window(x, x is 135 or 168 ? 27 : 14);
        foreach (int x in new[] { 30, 80, 218, 268 })
            Window(x, 137);

        foreach (Rectangle platform in Platforms)
        {
            Paint(platform.X, platform.Y, platform.Width, platform.Height, new Color(54, 44, 72));
            Paint(platform.X, platform.Y, platform.Width, 2, new Color(155, 123, 142));
            for (int x = platform.X + 2; x < platform.Right - 2; x += 8)
            {
                Paint(x, platform.Y + 3, 1, 4, new Color(29, 23, 48));
                Paint(x + 2, platform.Y + 8, 3, 1, new Color(91, 71, 106));
            }
        }

        Paint(Ghost.X, Ghost.Y, Ghost.Width, Ghost.Height, new Color(102, 175, 190));
        DrawCombat();
        if (flyer.Alive)
            DrawFlyer();
        if (walker.Alive)
            DrawWrappedArcher(walker, new Color(180, 101, 219), false);

        if (player.Alive)
            DrawWrappedArcher(player, new Color(41, 164, 154), true);
        batch.End();
    }

    private void DrawWrappedArcher(Player actor, Color coat, bool showEquipment)
    {
        for (int y = -Height; y <= Height; y += Height)
            for (int x = -Width; x <= Width; x += Width)
                DrawPlayer(actor, (int)actor.X + x, (int)actor.Y + y, coat, showEquipment);
    }

    private void DrawFlyer()
    {
        int x = (int)flyer.X;
        int y = (int)flyer.Y;
        int flap = (int)((SimulationTick / 6) % 2);
        var wing = new Color(170, 76, 57);
        Paint(x - 6, y - 2 - flap, 3, 4, wing);
        Paint(x + 3, y - 2 - flap, 3, 4, wing);
        Paint(x - 3, y - 4, 6, 8, new Color(235, 118, 64));
        Paint(x - 2, y - 2, 4, 2, new Color(46, 23, 38));
        Paint(x, y - 2, 2, 1, Color.Gold);
    }

    private void Window(int x, int y)
    {
        Paint(x + 3, y, 10, 3, new Color(71, 43, 70));
        Paint(x, y + 3, 16, 25, new Color(71, 43, 70));
        Paint(x + 2, y + 5, 12, 21, new Color(58, 37, 98));
        Paint(x + 7, y + 5, 2, 21, new Color(43, 29, 59));
        Paint(x + 2, y + 15, 12, 2, new Color(43, 29, 59));
    }

    private void DrawPlayer(Player player, int x, int y, Color coat, bool showEquipment)
    {
        int height = player.Ducking ? 6 : 11;
        if (darkness && player.Ducking && !player.Dodging)
            coat *= .22f;
        if (!player.Ducking)
        {
            Paint(x - 7, y - height - 2, 14, height + 3, coat * .18f);
            for (int i = 0; showEquipment && i < player.Ammo; i++)
                Paint(x - player.Ammo * 2 + i * 4, y - 15, 3, 1, Color.Khaki);
        }
        if (player.EmptyFlash > 0)
        {
            Paint(x - 1, y - 18, 3, 1, Color.Red);
            Paint(x, y - 19, 1, 3, Color.Red);
        }

        if (showEquipment && player.Shield && !(darkness && player.Ducking))
        {
            Paint(x - 5, y - height, 1, height, Color.LightSkyBlue);
            Paint(x + 4, y - height, 1, height, Color.LightSkyBlue);
        }
        Paint(x - 4, y - height, 8, height, player.Dodging ? Color.White : coat);
        Paint(x - 3, y - height, 6, 4, darkness && player.Ducking && !player.Dodging
            ? new Color(48, 35, 28) : new Color(255, 202, 123));
        Paint(x + player.Facing, y - height + 1, 1, 1, new Color(52, 44, 62));
        if (player.FastFalling)
            Paint(x - 1, y - height - 4, 2, 3, coat);
        if (player.Aiming)
        {
            int aimX = x + (int)(player.Aim.X * 16);
            int aimY = y - 6 + (int)(player.Aim.Y * 16);
            Paint(aimX - 2, aimY, 5, 1, Color.White);
            Paint(aimX, aimY - 2, 1, 5, Color.White);
        }
    }

    private void Paint(int x, int y, int width, int height, Color color)
        => batch.Draw(pixel, new Rectangle(x, y, width, height), color);

    public void Dispose()
    {
        batch.Dispose();
        pixel.Dispose();
    }
}
