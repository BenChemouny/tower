-- Run from the repository root with aseprite -b --script Art/Enemies/export-archers.lua
for _, name in ipairs({"Archer", "ArmorArcher"}) do
  local source = app.open("Art/Enemies/" .. name .. ".aseprite")
  local aimEnd
  for _, tag in ipairs(source.tags) do
    if tag.name == "aim" then aimEnd = tag.toFrame.frameNumber end
  end
  assert(aimEnd, "Missing aim tag")
  for _, part in ipairs({"Body", "Bow"}) do
    local atlas = Sprite(source.width * #source.frames, source.height, ColorMode.RGB)
    local strip = Image(atlas.spec)
    for index, frame in ipairs(source.frames) do
      for _, layer in ipairs(source.layers) do
        local weapon = layer.name == "Bow and hand" or layer.name == "Arrow"
        local cel = layer:cel(frame)
        -- After release the simulation draws the flying arrow.
        if cel and weapon == (part == "Bow") and (layer.name ~= "Arrow" or index <= aimEnd) then
          strip:drawImage(cel.image, Point((index - 1) * source.width + cel.position.x, cel.position.y))
        end
      end
    end
    atlas:newCel(atlas.layers[1], 1, strip)
    atlas:saveAs("Content/Assets/Arena/" .. name .. part .. ".png")
    atlas:close()
  end
  source:close()
end
