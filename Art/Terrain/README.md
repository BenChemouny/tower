# Terrain source art

Edit these Aseprite files and export their horizontal sheets to `Content/Assets/Arena` from the repository root.

```sh
for source in Art/Terrain/*.aseprite; do
    name=$(basename "$source" .aseprite)
    aseprite -b "$source" --sheet-type horizontal --sheet "Content/Assets/Arena/$name.png"
done
```

Keep the frame order and canvas sizes when recoloring. Most frames are 10×10 pixels. The one-way platform is 10×5 and the jump pad frames are 10×6. The second Glass frame supplies the color for the pane perimeter through its top-left pixel. Recolor the warning, slam, and damage frames along with the base art to preserve their cues.

## Solid ground

`SolidBlock.aseprite` exports as a single 800×360 sheet. Its five frames follow the `GroundStyle` order of Kilnwall, Moonstone, Briar Keep, Rose Window and Blackforge. Each 160×360 frame has separate masonry and trim layers. The level file stores an optional `groundStyle` on each solid. Kilnwall is the default and is omitted. Styles are excluded from gameplay fingerprints.

- Each cell is 10×30. Keep the solid body in rows 5–14. The remaining space accommodates sprouts, pendants and vines. Trim stops at the next solid and never changes collision.
- Each set of three rows has 16 columns and holds 47 shapes in ascending mask order, followed by one blank cell. Repeat for four variations. Keep the last cell empty in each set.
- Bits 0–3 are N, E, S, W. Bits 4–7 are NE, SE, SW, NW. A diagonal counts only when both sides touching it are present. All ground styles connect. Other terrain kinds are independent.
- Review `visuals_2` in both Original and Final lighting, including the half-grid ledges and both wrap seams. The [terrain renderer](../../Source/Presentation/SolidTerrainArt.cs) uses the same sheet for play and the editor.
