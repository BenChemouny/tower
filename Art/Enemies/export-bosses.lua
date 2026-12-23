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
export("BellSwing", 56, 52, {{"Swing",5},{"Pull",4},{"Compression",4},{"Fall",4}})
export("BellCore", 80, 52, {{"Fracture",10},{"Exposed",10},{"Charge",6},{"Pulse",6},{"Hurt",4},{"Collapse",14}})
export("SunSeal", 40, 40, {{"Wake",6},{"Look",7},{"Focus",4},{"Strike",4},{"Extinguish",8},{"Plate",8}})
export("DawnRecovery", 32, 32, {{"Land",4},{"Brace",4},{"Lift",4}})
export("BelfryMetal", 24, 20, {{"Wave",6},{"Link",4},{"Chip",4}})
export("LanternMechanism", 72, 64, {{"Breathe",6},{"Inhale",5},{"Arrow",5},{"Spear",5},
    {"Chakram",6},{"Recoil",6},{"Overload",8},{"Rupture",8}})
