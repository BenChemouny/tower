using System;
using System.Collections.Generic;
using System.IO;
using Gum.DataTypes;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Presentation;

namespace Tower.UI;

// Title-screen choreography runs on a presentation clock, independent of a match.
internal sealed class MenuArcher : IDisposable
{
    private enum Move { Idle, Jump, DashUp, Shoot }
    private const int Scale = ArenaLayout.CanvasScale, Center = 66, Floor = 151;
    private readonly List<Texture2D> textures = new();
    private readonly (Texture2D Body, Texture2D Bow)[] looks = new (Texture2D, Texture2D)[PlayerAppearance.Characters.Length];
    private readonly SpriteRuntime body, bow, arrow;
    private readonly Random random = new();
    private readonly int[] rotation = new int[PlayerAppearance.Characters.Length];
    private int slot;
    private double age, turn, duration = 1.2;
    private Move move, previousMove;
    private bool left;

    public MenuArcher(GraphicsDevice device, ContainerRuntime rail)
    {
        Texture2D Load(string path)
        {
            using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", path + ".png"));
            var result = Texture2D.FromStream(device, stream, DefaultColorProcessors.PremultiplyAlpha);
            textures.Add(result);
            return result;
        }
        SpriteRuntime Sprite(Texture2D texture, int x, int y, Rectangle crop)
        {
            var sprite = new SpriteRuntime
            {
                Texture = texture, TextureAddress = Gum.Managers.TextureAddress.Custom,
                TextureLeft = crop.X, TextureTop = crop.Y, TextureWidth = crop.Width, TextureHeight = crop.Height,
                X = x * Scale, Y = y * Scale, WidthUnits = DimensionUnitType.Absolute, HeightUnits = DimensionUnitType.Absolute,
                Width = crop.Width * Scale, Height = crop.Height * Scale
            };
            rail.Children.Add(sprite);
            return sprite;
        }
        Sprite(Load("Arena/Backgrounds/LancetChapel"), 0, 0, new Rectangle(144, 12, 131, 213)).Color = new Color(165, 162, 183);
        var brick = Load("Arena/SolidBlock");
        for (int x = Center - 30; x < Center + 30; x += 10)
            Sprite(brick, x, Floor, new Rectangle(0, 0, 10, 10));
        for (int i = 0; i < looks.Length; i++)
        {
            string name = PlayerAppearance.Characters[i].Name;
            looks[i] = (Load("Players/" + name), Load("Players/" + name + "Bow"));
            rotation[i] = i;
        }
        random.Shuffle(rotation.AsSpan(1));
        var cel = new Rectangle(0, 0, 32, 26);
        body = Sprite(looks[0].Body, Center - 16, Floor - 23, cel);
        bow = Sprite(looks[0].Bow, Center - 16, Floor - 23, cel);
        var shaft = ArenaView.MakeArrowSprite(device, new Color(140, 225, 202));
        textures.Add(shaft);
        arrow = Sprite(shaft, 0, 0, shaft.Bounds);
        arrow.Visible = false;
    }

    public void Update(double elapsed)
    {
        turn += elapsed;
        if (turn >= 15)
        {
            turn %= 15;
            if (++slot == rotation.Length)
            {
                int last = rotation[^1];
                random.Shuffle(rotation);
                if (rotation[0] == last && rotation.Length > 1)
                    (rotation[0], rotation[1]) = (rotation[1], rotation[0]);
                slot = 0;
            }
            var look = looks[rotation[slot]];
            body.Texture = look.Body;
            bow.Texture = look.Bow;
            move = Move.Idle;
            age = 0;
            duration = .8;
        }
        age += elapsed;
        if (age >= duration)
        {
            age = 0;
            if (move == Move.Idle)
            {
                do { move = (Move)random.Next(1, 4); } while (move == previousMove);
                previousMove = move;
                left = random.Next(2) == 0;
                duration = move == Move.Shoot ? .82 : .94;
            }
            else
            {
                move = Move.Idle;
                duration = .7 + random.NextDouble() * 1.25;
            }
        }

        int row = 0, frame = (int)(age * 5) % 4, lift = 0;
        bool flip = left;
        arrow.Visible = false;
        if (move is Move.Jump or Move.DashUp)
        {
            double t = Math.Min(1, age / .74);
            lift = (int)Math.Round(4 * t * (1 - t) * (move == Move.DashUp ? 32 : 24));
            if (move == Move.DashUp && t < .42)
                (row, frame) = (24, Math.Min(4, (int)(age * 18)));
            else if (t < 1)
                (row, frame) = (t < .5 ? 11 : 12, Math.Min(3, (int)((t % .5) * 12)));
            else
                (row, frame) = (13, Math.Min(3, (int)((age - .74) * 20)));
        }
        else if (move == Move.Shoot)
        {
            if (age < .39)
            {
                (row, frame) = (left ? 6 : 7, Math.Min(3, (int)(age * 12)));
                flip = false;
            }
            else
            {
                int distance = 9 + (int)((age - .39) * 145);
                int x = left ? Center - distance - 14 : Center + distance;
                arrow.X = x * Scale;
                arrow.Y = (Floor - 14) * Scale;
                arrow.FlipHorizontal = left;
                arrow.Visible = x >= 0 && x + 14 < 131;
            }
        }
        body.FlipHorizontal = bow.FlipHorizontal = flip;
        body.TextureLeft = bow.TextureLeft = frame * 32;
        body.TextureTop = bow.TextureTop = row * 26;
        body.Y = bow.Y = (Floor - 23 - lift) * Scale;
    }

    public void Dispose()
    {
        foreach (var texture in textures) texture.Dispose();
    }
}
