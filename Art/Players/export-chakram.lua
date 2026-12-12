-- Run from the Tower root with aseprite -b --script Art/Players/export-chakram.lua
local out = "Content/Assets/Players/"
local function stamp(image, sprite, name, frame, x, y, channel)
  local layer
  for _, l in ipairs(sprite.layers) do if l.name == name then layer = l end end
  local cel = layer:cel(frame)
  if not cel then return end
  local ink = cel.image:clone()
  if channel then
    for p in ink:pixels() do
      local c = p()
      local shade = math.min(255, math.floor(channel[1](c) * 255 / channel[2] + .5))
      p(app.pixelColor.rgba(shade, shade, shade, app.pixelColor.rgbaA(c)))
    end
  end
  image:drawImage(ink, Point(x + cel.position.x, y + cel.position.y))
end
local pc = app.pixelColor
local channels = {{pc.rgbaG,224},{pc.rgbaR,252},{pc.rgbaB,255},{pc.rgbaR,249}}
for id, name in ipairs({"Smith","Diver","Herder","Claw"}) do
  local src = app.open("Art/Players/" .. name .. "Chakram.aseprite")
  -- Each cell is cropped around the feet with room above and below the hand.
  local bodies, rings = Image(11*48,8*48), Image(11*48,8*48)
  for dir=0,7 do for j=0,10 do
    local frame, x, y = dir*11+j+1, j*48-20, dir*48-22
    for _,layer in ipairs({"Body","Throwing arm","Hand"}) do stamp(bodies,src,layer,frame,x,y) end
    if j < 5 then
      stamp(rings,src,"Chakram",frame,x,y,channels[id])
      -- The grip passes in front of the near rim.
      local grip = Image(48,48)
      stamp(grip,src,"Hand",frame,-20,-22)
      for p in grip:pixels() do if pc.rgbaA(p())>0 then rings:drawPixel(j*48+p.x,dir*48+p.y,0) end end
    end
  end end
  bodies:saveAs(out..name.."ChakramPose.png")
  rings:saveAs(out..name.."ChakramGrip.png")
  src:close()
end
local src = app.open("Art/Players/Chakram.aseprite")
local blade = Image(16*21,16)
local frames = {2,3,4,5,6,7,8,9,45,46,47,48,49,50,51,52,53,54,55,56,57}
for i,f in ipairs(frames) do stamp(blade,src,"Blade",f,16*(i-1)-21,-8,channels[1]) end
blade:saveAs(out.."Chakram.png")
local icon = Image(42,34)
local tile = Image(16,16)
stamp(tile,src,"Blade",2,-21,-8,channels[1])
tile:resize(32,32)
icon:drawImage(tile,Point(5,1))
icon:saveAs("UIAssets/Pixel/Selection/Chakram.png")
