# Draws the program icon from the game's own title mark: the letter B over dashes that advance by turns.
#
#   python3 tools/icon/make.py            writes game/icon.png and game/icon.ico
#   python3 tools/icon/make.py drafts DIR writes all drafts and a sheet that compares them into DIR
#
# Needs Pillow. Which draft the game carries is set in CHOSEN.
import os
import sys
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
FONT = os.path.join(ROOT, "game", "ui", "fonts", "SofiaSansExtraCondensed.ttf")
CHOSEN = "a-hell-auf-dunkel"
NIGHT, LIGHT, AMBER, ON_AMBER = (14, 17, 18), (236, 238, 233), (232, 169, 47), (23, 18, 10)
S = 1024

def letter(size):
    font = ImageFont.truetype(FONT, size)
    font.set_variation_by_axes([800])
    return font

def dashes(draw, left, top, width, drop, thickness, color, count):
    step = width / count
    for i in range(count):
        x = left + i * step
        y = top + (drop if i % 2 else 0)
        draw.rectangle([x, y, x + step - max(2, step * 0.1), y + thickness], fill=color)

def plate(color, radius=180):
    image = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(image).rounded_rectangle([0, 0, S - 1, S - 1], radius, fill=color)
    return image

def with_letter(back, ink, mark):
    image = plate(back)
    draw = ImageDraw.Draw(image)
    font = letter(900)
    box = draw.textbbox((0, 0), "B", font=font)
    width, height = box[2] - box[0], box[3] - box[1]
    total = height + 64 + 124
    top = (S - total) / 2
    left = (S - width) / 2
    draw.text((left - box[0], top - box[1]), "B", font=font, fill=ink)
    wide = width * 1.9
    dashes(draw, (S - wide) / 2 + wide * 0.0125, top + height + 64, wide, 62, 62, mark, 6)
    return image

def only_dashes(back, mark):
    image = plate(back)
    draw = ImageDraw.Draw(image)
    for row in range(3):
        dashes(draw, 150, 250 + row * 200, 724, 86, 70, mark if row != 1 else LIGHT, 4)
    return image

drafts = {
    "a-hell-auf-dunkel": with_letter(NIGHT, LIGHT, AMBER),
    "b-dunkel-auf-gelb": with_letter(AMBER, ON_AMBER, ON_AMBER),
    "c-nur-striche": only_dashes(NIGHT, AMBER),
}
if len(sys.argv) >= 3 and sys.argv[1] == "drafts":
    os.makedirs(sys.argv[2], exist_ok=True)
    os.chdir(sys.argv[2])
    sheet = Image.new("RGB", (3 * 420 + 60, 560), (60, 64, 62))
    for i, (name, image) in enumerate(drafts.items()):
        image.save(f"{name}.png")
        x = 30 + i * 420
        big = image.resize((256, 256), Image.LANCZOS)
        sheet.paste(big, (x, 30), big)
        for j, size in enumerate((64, 48, 32, 16)):
            small = image.resize((size, size), Image.LANCZOS)
            sheet.paste(small, (x + 270, 30 + j * 70), small)
        # The same on a light ground, as on a bright desktop.
        light = Image.new("RGB", (400, 200), (225, 228, 232))
        for j, size in enumerate((128, 48, 32, 16)):
            small = image.resize((size, size), Image.LANCZOS)
            light.paste(small, (20 + j * 150 if j == 0 else 170 + (j - 1) * 70, 30), small)
        sheet.paste(light, (x, 320))
    sheet.save("entwuerfe.png")
else:
    icon = drafts[CHOSEN]
    icon.resize((256, 256), Image.LANCZOS).save(os.path.join(ROOT, "game", "icon.png"))
    icon.save(os.path.join(ROOT, "game", "icon.ico"), sizes=[(size, size) for size in (16, 24, 32, 48, 64, 128, 256)])
