# Terrain source art

Edit these Aseprite files and export their horizontal sheets to `Content/Assets/Arena` from the repository root.

```sh
for source in Art/Terrain/*.aseprite; do
    name=$(basename "$source" .aseprite)
    aseprite -b "$source" --sheet-type horizontal --sheet "Content/Assets/Arena/$name.png"
done
```

Keep the frame order and canvas sizes when recoloring. Most frames are 10×10 pixels. The one-way platform is 10×5 and the jump pad frames are 10×6. The second Glass frame supplies the color for the pane perimeter through its top-left pixel. Recolor the warning, slam, and damage frames along with the base art to preserve their cues.
