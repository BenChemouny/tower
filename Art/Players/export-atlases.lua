-- From the Tower root: aseprite -b --script Art/Players/export-atlases.lua
-- The engine indexes rows in this order. Unused cells stay transparent.
local clips = {"idle", "run", "crouch", "aim_1", "aim_2", "aim_3", "aim_4",
               "aim_6", "aim_7", "aim_8", "aim_9", "jump", "fall", "land", "dash_crouch",
               "wall_slide", "wall_jump", "ledge_hang",
               "dash_1", "dash_2", "dash_3", "dash_4", "dash_6", "dash_7", "dash_8", "dash_9", "defeated"}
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

-- The Sunwheel has a longer reach than the bow. Keep the padded native-pixel frames.
local shieldMask
for _, stem in ipairs({"Smith", "Diver", "Herder", "Claw"}) do
    local sprite = app.open("Art/Players/" .. stem .. "Peltast.aseprite")
    local sheet = Image(sprite.width * #sprite.frames, sprite.height)
    for i = 1, #sprite.frames do
        local frame = Image(sprite.spec)
        frame:drawSprite(sprite, i)
        sheet:drawImage(frame, Point((i - 1) * sprite.width, 0))
    end
    save(sheet, "Content/Assets/Players/" .. stem .. "Peltast.png")

    -- The four sets share a shield silhouette, with and without the spear.
    local mask = Image(sheet.width, sheet.height)
    local shield
    for _, layer in ipairs(sprite.layers) do
        if layer.name == "Shield" then shield = layer end
    end
    for i = 1, 16 do
        local cel = assert(shield:cel(i), stem .. " missing Shield in guard " .. i)
        local x = (i - 1) * sprite.width + cel.position.x
        for pixel in cel.image:pixels() do
            if app.pixelColor.rgbaA(pixel()) > 0 then
                mask:drawPixel(x + pixel.x, cel.position.y + pixel.y, app.pixelColor.rgba(255, 255, 255, 255))
            end
        end
    end
    assert(not shieldMask or mask:isEqual(shieldMask), stem .. " needs a separate shield mask")
    shieldMask = mask
    sprite:close()
end
save(shieldMask, "Content/Assets/Arena/PeltastShieldFlash.png")
