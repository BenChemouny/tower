using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class BrushWorkbench
{
    private static readonly string[] Swatches = ["#FFFFFF", "#FFD39A", "#FFA477", "#F79BAF", "#B4A4EF", "#92C1F5", "#8CE0C5", "#33394C"];

    private void DrawEnvironmentLibrary()
    {
        Label("Backdrops", 14, 168, 13, Muted, true);
        int y = 191;
        foreach (var background in Enum.GetValues<ArenaBackdrop>())
        {
            var r = new Rectangle(13, y, 174, 35);
            Tile(r, background == model.Background, BackdropName(background), () =>
            {
                PickSubject(Subject.Background);
                model.SetBackground(background);
                Changed();
            });
            if (art != null) ui.Art(art.BackdropThumbnail(background), new Rectangle(17, y + 3, 52, 29));
            Label(BackdropName(background), 77, y + 9, 13, Text);
            y += 40;
        }
        Label("Lighting", 14, y + 9, 13, Muted, true);
        y += 32;
        Button(13, y, 84, 28, "Ambient", "Edit the ambient light", () => PickSubject(Subject.Ambient), subject == Subject.Ambient);
        Button(102, y, 85, 28, "Directional", "Edit the directional light", () => PickSubject(Subject.Sun), subject == Subject.Sun);
        Button(13, y + 34, 84, 28, "+ Point", "Place a point light", () => PickSubject(Subject.Point), subject == Subject.Point);
        Button(102, y + 34, 85, 28, "+ Area", "Place an area light", () => PickSubject(Subject.Area), subject == Subject.Area);
        Button(13, y + 68, 174, 28, "Ground lighting", "Material rim and backdrop shadows",
            () => PickSubject(Subject.Ground), subject == Subject.Ground);
        y += 112;
        Label("Scene lights", 14, y, 13, Muted, true);
        var standalone = Enumerable.Range(0, LocalCount).Where(i => !model.Lighting.Lights[i].OwnerPiece.HasValue).ToArray();
        if (standalone.Length > 4)
        {
            Button(126, y - 3, 26, 22, "‹", "Previous lights", () => lightPage--, enabled: lightPage > 0);
            Button(158, y - 3, 26, 22, "›", "Next lights", () => lightPage++, enabled: (lightPage + 1) * 4 < standalone.Length);
        }
        lightPage = Math.Clamp(lightPage, 0, Math.Max(0, (standalone.Length - 1) / 4));
        if (standalone.Length == 0) Label("No standalone lights", 15, y + 25, 13, Dim);
        for (int row = 0; row < 4 && lightPage * 4 + row < standalone.Length; row++)
        {
            int i = standalone[lightPage * 4 + row];
            var light = model.Lighting.Lights[i];
            var r = new Rectangle(13, y + 24 + row * 27, 174, 24);
            Tile(r, localIndex == i, $"Select light {i + 1} at {light.X}, {light.Y}", () => PickLocal(i));
            Fill(20, r.Y + 7, 10, 10, ColorOf(light.Color));
            Label($"{LightType(light)} {i + 1}", 39, r.Y + 3, 13, Text);
        }
    }

    private static string LightType(LocalLight light) => light.Width > 1 || light.Height > 1 ? "Area light" : "Point light";
    private static Color ColorOf(string hex)
    {
        int rgb = LightingScene.Rgb(hex);
        return new Color(rgb >> 16, (rgb >> 8) & 255, rgb & 255);
    }

    private void PickSubject(Subject next)
    {
        localIndex = -1;
        subject = next;
        advanced = colorOpen = false;
        tool = next is Subject.Area or Subject.Point ? Tool.Brush : Tool.Select;
        if (next != Subject.Background) layers |= Layers.Lighting;
        invalidate();
    }

    private void PickLocal(int index)
    {
        PickSubject(Subject.Local);
        localIndex = index;
        lightPage = model.Lighting.Lights.Take(index).Count(l => !l.OwnerPiece.HasValue) / 4;
    }

    private void PlaceLight(ArenaPoint p)
    {
        if (!layers.HasFlag(Layers.Lighting)) return;
        bool area = subject == Subject.Area;
        var scene = model.Lighting ?? EmptyScene;
        var light = new LocalLight("#FFD39A", p.X, p.Y, 42, area ? 24 : 1, area ? 12 : 1);
        model.SetLighting(scene with { Lights = [.. scene.Lights ?? [], light] });
        PickLocal(LocalCount - 1);
        Changed();
    }

    private void RemoveLocal(int index)
    {
        if (index < 0 || index >= LocalCount) return;
        var scene = model.Lighting;
        model.SetLighting(scene with { Lights = scene.Lights.Where((_, i) => i != index).ToArray() });
        if (index == localIndex) localIndex = -1;
        else if (index < localIndex) localIndex--;
        Changed();
    }

    private void SetLocal(Func<LocalLight, LocalLight> edit)
    {
        if (Local == null) return;
        var next = edit(Local);
        if (next == Local) return;
        var lights = (LocalLight[])model.Lighting.Lights.Clone();
        lights[localIndex] = next;
        model.SetLighting(model.Lighting with { Lights = lights });
        Changed();
    }

    private void SetSun(Func<DirectionalLight, DirectionalLight> edit)
    {
        var scene = model.Lighting ?? EmptyScene;
        var sun = edit(scene.Directional ?? DefaultSun);
        if (sun.TowardX == 0 && sun.TowardY == 0) return;
        model.SetLighting(scene with { Directional = sun });
        Changed();
    }

    private void DrawGroundInspector(ref int y)
    {
        var scene = model.Lighting ?? LightingScene.Unlit;
        var rim = scene.GroundRim ?? new GroundRim();
        var shadows = scene.BackdropShadows ?? new BackdropShadows();
        void SetRim(GroundRim value)
        {
            model.SetLighting(scene with { GroundRim = value });
            Changed();
        }
        void SetShadows(BackdropShadows value)
        {
            model.SetLighting(scene with { BackdropShadows = value });
            Changed();
        }

        int x = Right + 15;
        Button(x, y, 209, 26, "Material rim    " + (rim.Enabled ? "On" : "Off"), "Toggle tinted ground edges",
            () => SetRim(rim with { Enabled = !rim.Enabled }), rim.Enabled);
        y += 34;
        Field(ref y, "Strength", rim.Strength, "%", v => SetRim(rim with { Strength = v }), 0, 100);
        Field(ref y, "Rim width", rim.Width, "px", v => SetRim(rim with { Width = v }), 1, 3);
        y += 12;
        Button(x, y, 209, 26, "Backdrop shadows    " + (shadows.Enabled ? "On" : "Off"), "Toggle projected and contact shadows",
            () => SetShadows(shadows with { Enabled = !shadows.Enabled }), shadows.Enabled);
        y += 34;
        Field(ref y, "Strength", shadows.Strength, "%", v => SetShadows(shadows with { Strength = v }), 0, 100);
        Field(ref y, "Reach", shadows.Reach, "px", v => SetShadows(shadows with { Reach = v }), 1, 48);
        Field(ref y, "Fade steps", shadows.Steps, "", v => SetShadows(shadows with { Steps = v }), 1, 12);
        Field(ref y, "Contact", shadows.ContactStrength, "%", v => SetShadows(shadows with { ContactStrength = v }), 0, 100);
        Field(ref y, "Contact radius", shadows.ContactRadius, "px", v => SetShadows(shadows with { ContactRadius = v }), 1, 16);
        Label(scene.Directional == null ? "Light from upper left" : "Follows directional light", x, y + 6, 13, Muted);
    }

    private void DrawLightInspector(ref int y)
    {
        if (subject == Subject.Ground)
        {
            DrawGroundInspector(ref y);
            return;
        }
        var scene = model.Lighting ?? EmptyScene;
        bool ambient = subject == Subject.Ambient, sun = subject == Subject.Sun;
        var light = Local;
        if (subject == Subject.Background)
        {
            if (art != null) ui.Art(art.BackdropThumbnail(model.Background), new Rectangle(Right + 15, y, RightWidth - 30, 118));
            y += 129;
            Label(BackdropName(model.Background), Right + 15, y, 16, Text, true);
            return;
        }
        if (subject is Subject.Point or Subject.Area || subject == Subject.Local && light == null)
        {
            Label(subject == Subject.Local ? "Select a light on the canvas." : "Click the arena to place this light.", Right + 15, y, 13, Muted);
            return;
        }
        if (sun && scene.Directional == null)
        {
            Button(Right + 15, y, 208, 28, "Add directional light", "Add a directional light to this arena", () => SetSun(_ => DefaultSun));
            return;
        }
        int intensity = ambient ? scene.AmbientIntensity : sun ? scene.Directional.Intensity : light.Intensity;
        Field(ref y, "Intensity", intensity, "%", v =>
        {
            if (ambient) { model.SetLighting((model.Lighting ?? EmptyScene) with { AmbientIntensity = v }); Changed(); }
            else if (sun) SetSun(s => s with { Intensity = v });
            else SetLocal(l => l with { Intensity = v });
        }, 0, 100);
        if (light != null)
        {
            Field(ref y, "Light radius", light.Radius, "px", v => SetLocal(l => l with { Radius = v }), 1, 120);
            if (LightType(light) == "Area light")
            {
                Field(ref y, "Width", light.Width, "px", v => SetLocal(l => l with { Width = v }), 2, 420);
                Field(ref y, "Height", light.Height, "px", v => SetLocal(l => l with { Height = v }), 1, 240);
            }
        }
        string color = ambient ? scene.Ambient : sun ? scene.Directional.Color : light.Color;
        void SetColor(string value)
        {
            if (ambient) { model.SetLighting((model.Lighting ?? EmptyScene) with { Ambient = value }); Changed(); }
            else if (sun) SetSun(s => s with { Color = value });
            else SetLocal(l => l with { Color = value });
        }
        Label("Color", Right + 15, y + 4, 13, Text);
        var swatch = new Rectangle(Right + 115, y, 109, 25);
        Tile(swatch, colorOpen, "Choose a swatch or scrub RGB", () => { colorOpen = !colorOpen; advanced = false; });
        Fill(swatch.X + 7, y + 6, 14, 13, ColorOf(color));
        Label(color, swatch.X + 29, y + 4, 12, Text);
        y += 32;
        if (colorOpen)
        {
            for (int i = 0; i < Swatches.Length; i++)
            {
                string hex = Swatches[i];
                var r = new Rectangle(Right + 15 + i * 26, y, 22, 18);
                Tile(r, hex == color, hex, () => SetColor(hex));
                ui.Fill(new Rectangle(r.X + 3, r.Y + 3, 16, 12), ColorOf(hex));
            }
            y += 23;
            int rgb = LightingScene.Rgb(color);
            foreach (var (channel, shift) in new[] { ("Red", 16), ("Green", 8), ("Blue", 0) })
                Field(ref y, channel, rgb >> shift & 255, "", v => SetColor($"#{((rgb & ~(255 << shift)) | (v << shift)):X6}"), 0, 255);
        }
        if (sun || light != null)
        {
            Disclosure(ref y, "Advanced");
            if (!advanced) return;
            if (sun)
            {
                Field(ref y, "Direction X", scene.Directional.TowardX, "", v => SetSun(s => s with { TowardX = v }), -420, 420);
                Field(ref y, "Direction Y", scene.Directional.TowardY, "", v => SetSun(s => s with { TowardY = v }), -240, 240);
                Button(Right + 15, y, 209, 24, "Remove directional light", "Remove this directional light", () =>
                { model.SetLighting(model.Lighting with { Directional = null }); Changed(); });
            }
            else
            {
                InspectorButton(ref y, $"Cast shadows   {(light.CastsShadows ? "On" : "Off")}", () => SetLocal(l => l with { CastsShadows = !l.CastsShadows }));
                int platforms = model.Pieces.Count(p => ArenaDefinition.IsDynamic(p.Kind));
                if (light.OwnerPiece == null) Field(ref y, "Platform slot", (light.PlatformSlot ?? -1) + 1, "", v => SetLocal(l => l with { PlatformSlot = v == 0 ? null : v - 1 }),
                    0, platforms, display: light.PlatformSlot is int slot ? (slot + 1).ToString() : "None");
                InspectorButton(ref y, "Delete light", () => RemoveLocal(localIndex));
            }
        }
    }
}
