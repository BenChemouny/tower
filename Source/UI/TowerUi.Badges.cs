using System;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Presentation;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    // Art/UI/Badges.aseprite, one untrimmed 16px tile per symbol.
    private enum Symbol
    {
        Bow, Shield, Ring, Archer, Armor, Eye, Bell, Eliminations, Deaths, Inspect, Clock, Effects,
        Scenario, Pause, Play, Step, Record, Stop, Back, Focus, Search, Retry, Gem, Target
    }

    private static SpriteRuntime Tile(Texture2D texture, int x, int y, int size = 16) => new()
    {
        Texture = texture, X = x, Y = y, Width = size, Height = size,
        WidthUnits = DimensionUnitType.Absolute, HeightUnits = DimensionUnitType.Absolute,
        TextureAddress = Gum.Managers.TextureAddress.Custom, TextureWidth = 16, TextureHeight = 16
    };

    private SpriteRuntime Icon(Button button, Symbol symbol, int size = 16)
    {
        var icon = Tile(glass.Badges, (int)(button.Width - size) / 2, (int)(button.Height - size) / 2, size);
        icon.TextureLeft = 16 * (int)symbol;
        button.Text = "";
        button.Visual.Children.Add(icon);
        return icon;
    }

    private void DrawIcon(Symbol symbol, int x, int y, int scale = 1) =>
        glass.Image(glass.Badges, new Rectangle((int)symbol * 16, 0, 16, 16), x, y, Color.White, scale);

    private void Disc(int x, int y, int radius, Color color)
    {
        for (int row = -radius; row <= radius; row++)
        {
            int dx = (int)Math.Sqrt(radius * radius - row * row);
            glass.Box(x - dx, y + row, 2 * dx + 1, 1, color);
        }
    }

    private void CountBadge(int x, int y, int amount, Color color)
    {
        int width = amount >= 100 ? 46 : amount >= 10 ? 34 : 24;
        glass.Box(x - width / 2, y - 11, width, 22, CrownCanvas.Dark);
        glass.Box(x - width / 2 + 2, y + 9, width - 4, 2, color);
        glass.Text(amount.ToString(), x, y - 1, color, small: true);
    }

    private void PlayerBadge(int slot, int character, int tick, int x, int y, int count, bool pvp, bool down = false)
    {
        var color = down ? Color.SlateGray : ArenaView.ActorColor(slot);
        Disc(x, y, 23, CrownCanvas.Dark);
        Disc(x, y, 21, color);
        Disc(x, y, 18, CrownCanvas.Dark);
        Portrait(character, x, y, down ? 0 : tick, 2, head: true, dim: down);
        CountBadge(x + (pvp ? 20 : 0), y + (pvp ? 15 : -24), count, color);
    }
}
