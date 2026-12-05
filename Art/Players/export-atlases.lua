-- From the Tower root: aseprite -b --script Art/Players/export-atlases.lua
-- The engine indexes rows in this order. Unused cells stay transparent.
local clips = {"idle", "run", "crouch", "aim_1", "aim_2", "aim_3", "aim_4",
               "aim_6", "aim_7", "aim_8", "aim_9", "jump", "fall", "land", "dash_crouch",
               "wall_slide", "wall_jump", "ledge_hang",
               "dash_1", "dash_2", "dash_3", "dash_4", "dash_6", "dash_7", "dash_8", "dash_9"}
local equipment = {Bow = true, ["Bow hand"] = true, Arrow = true}
local function save(image, filename)
    local sprite = Sprite(image.width, image.height)
    sprite:newCel(sprite.layers[1], 1, image)
    sprite:saveAs(filename)
    sprite:close()
end

for _, stem in ipairs({"Smith", "Diver", "Herder", "Claw"}) do
    local sprite = app.open("Art/Players/" .. stem .. ".aseprite")
    local tags = {}
    for _, tag in ipairs(sprite.tags) do tags[tag.name] = tag end
    local width, height = sprite.width, sprite.height
    local body = Image(6 * width, #clips * height)
    local bow = Image(body.width, body.height)
    for row, name in ipairs(clips) do
        local tag = assert(tags[name], stem .. " missing " .. name)
        for frame = tag.fromFrame.frameNumber, tag.toFrame.frameNumber do
            local col = frame - tag.fromFrame.frameNumber
            assert(col < 6, stem .. " has too many frames in " .. name)
            for _, layer in ipairs(sprite.layers) do
                local cel = layer:cel(frame)
                if cel and layer.isVisible then
                    local image = equipment[layer.name] and bow or body
                    local pos = Point(col * width + cel.position.x, (row - 1) * height + cel.position.y)
                    image:drawImage(cel.image, pos)
                end
            end
        end
    end
    local path = "Content/Assets/Players/" .. stem
    save(body, path .. ".png")
    save(bow, path .. "Bow.png")
    sprite:close()
end
