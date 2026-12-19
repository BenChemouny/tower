-- From the Tower root: aseprite -b --script Art/Enemies/export-bosses.lua
-- Export untrimmed horizontal strips in timeline order.
local function export(name, width, height, clips)
  local source = app.open("Art/Enemies/" .. name .. ".aseprite")
  assert(source.width == width and source.height == height, name .. ": check canvas size")
  local start = 1
  for _, clip in ipairs(clips) do
    local found = false
    for _, tag in ipairs(source.tags) do
      if tag.name == clip[1] then
        found = tag.fromFrame.frameNumber == start and tag.toFrame.frameNumber == start + clip[2] - 1
      end
    end
    assert(found, name .. ": check tag " .. clip[1])
    start = start + clip[2]
  end
  assert(#source.frames == start - 1, name .. ": check frame count")
  local strip = Image(width * #source.frames, height, ColorMode.RGB)
  for i = 1, #source.frames do
    strip:drawSprite(source, i, Point((i-1)*width, 0))
  end
  strip:saveAs("Content/Assets/Arena/" .. name .. ".png")
  source:close()
end
export("DawnFist", 32, 32, {{"Idle", 8}, {"Vertical strike", 10}, {"Horizontal strike", 12}})
export("Oculus", 48, 48, {{"Empty", 1}, {"Occupied", 1}, {"Locked", 1}, {"Exposed", 1}, {"Broken", 1}})
