import math
import os
import random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

OUT = os.path.dirname(os.path.abspath(__file__))


def font(size, bold=False):
    for name in (("arialbd.ttf" if bold else "arial.ttf"), "DejaVuSans-Bold.ttf" if bold else "DejaVuSans.ttf"):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default(size=size)


def noise(size, scale, seed, octaves=4):
    rng = np.random.default_rng(seed)
    result = np.zeros((size, size))
    amplitude = 1.0
    total = 0.0
    for octave in range(octaves):
        cells = max(2, int(size / scale * (2 ** octave)))
        grid = rng.random((cells + 1, cells + 1))
        layer = np.array(Image.fromarray((grid * 255).astype(np.uint8)).resize((size, size), Image.BICUBIC)) / 255.0
        result += layer * amplitude
        total += amplitude
        amplitude *= 0.5
    return result / total


def save(name, array):
    Image.fromarray(np.clip(array, 0, 255).astype(np.uint8)).save(os.path.join(OUT, name))


def tint(gray, color):
    return np.stack([gray * color[0], gray * color[1], gray * color[2]], axis=-1)


def scratches(image, count, seed, length=(20, 120), color=(255, 255, 255), alpha=40):
    rng = random.Random(seed)
    layer = Image.new("RGBA", image.size, (0, 0, 0, 0))
    draw = ImageDraw.Draw(layer)
    for _ in range(count):
        x, y = rng.random() * image.width, rng.random() * image.height
        angle = rng.random() * math.pi
        size = rng.uniform(*length)
        draw.line((x, y, x + math.cos(angle) * size, y + math.sin(angle) * size), fill=(*color, alpha), width=1)
    image.alpha_composite(layer)
    return image


def plastic():
    size = 512
    grain = noise(size, 6, 1, 3) * 0.12 + 0.88
    base = tint(grain, (34, 34, 37))
    image = Image.fromarray(base.astype(np.uint8)).convert("RGBA")
    scratches(image, 160, 2, (8, 50), (180, 180, 180), 28)
    grime = noise(size, 120, 3, 3)
    array = np.array(image).astype(float)
    array[..., :3] *= (0.75 + grime[..., None] * 0.35)
    save("LootPlastic.png", array[..., :3])


def brushed(name, color, seed, rust=0.0):
    size = 512
    rng = np.random.default_rng(seed)
    lines = rng.random((size, 1)) * 0.25 + 0.75
    streak = np.repeat(lines, size, axis=1)
    streak = np.array(Image.fromarray((streak * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.6))) / 255.0
    blotch = noise(size, 90, seed + 1, 4)
    gray = streak * (0.85 + blotch * 0.25)
    rgb = tint(gray, color)
    if rust > 0:
        mask = np.clip((noise(size, 70, seed + 2, 5) - (1 - rust)) * 6, 0, 1)[..., None]
        rgb = rgb * (1 - mask) + np.array((96, 52, 28)) * mask * (0.7 + noise(size, 8, seed + 3, 2)[..., None] * 0.6)
    image = Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8)).convert("RGBA")
    scratches(image, 220, seed + 4, (10, 90), (255, 255, 255), 35)
    save(name, np.array(image)[..., :3])


def brass():
    size = 512
    base = noise(size, 60, 11, 5)
    rgb = tint(0.8 + base * 0.3, (196, 148, 64))
    patina = np.clip((noise(size, 50, 12, 5) - 0.64) * 5, 0, 1)[..., None]
    rgb = rgb * (1 - patina) + np.array((78, 140, 112)) * patina * (0.8 + noise(size, 10, 13, 2)[..., None] * 0.4)
    dark = np.clip((noise(size, 25, 14, 4) - 0.6) * 3, 0, 1)[..., None]
    rgb *= 1 - dark * 0.35
    image = Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8)).convert("RGBA")
    scratches(image, 120, 15, (6, 40), (255, 236, 180), 50)
    save("LootBrass.png", np.array(image)[..., :3])


def gold():
    size = 512
    base = noise(size, 120, 21, 4)
    rgb = tint(0.85 + base * 0.25, (232, 184, 70))
    smudge = np.clip((noise(size, 40, 22, 4) - 0.6) * 2.5, 0, 1)[..., None]
    rgb = rgb * (1 - smudge * 0.25)
    image = Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8)).convert("RGBA")
    scratches(image, 90, 23, (5, 30), (255, 250, 220), 60)
    save("LootGold.png", np.array(image)[..., :3])


def wood():
    size = 512
    y = np.linspace(0, 1, size)[:, None]
    x = np.linspace(0, 1, size)[None, :]
    warp = noise(size, 80, 31, 4) * 6
    rings = np.sin((y * 38 + warp) * math.pi) * 0.5 + 0.5
    fine = noise(size, 3, 32, 2)
    gray = 0.65 + rings * 0.25 + fine * 0.1 + x * 0
    rgb = tint(gray, (120, 66, 32))
    knots = np.clip((noise(size, 160, 33, 3) - 0.62) * 4, 0, 1)[..., None]
    rgb *= 1 - knots * 0.4
    save("LootWood.png", rgb)


def grille():
    size = 256
    image = Image.new("RGB", (size, size), (28, 24, 20))
    draw = ImageDraw.Draw(image)
    for y in range(6, size, 10):
        for x in range(6 + (y // 10 % 2) * 5, size, 10):
            draw.ellipse((x - 3, y - 3, x + 3, y + 3), fill=(8, 6, 5))
    draw.rectangle((0, 0, size - 1, size - 1), outline=(150, 120, 70), width=8)
    image.save(os.path.join(OUT, "LootGrille.png"))


def dial():
    image = Image.new("RGB", (512, 128), (232, 214, 170))
    draw = ImageDraw.Draw(image)
    small = font(18)
    for index, value in enumerate((54, 60, 70, 80, 100, 120, 140, 160)):
        x = 30 + index * 64
        draw.line((x, 70, x, 98), fill=(40, 30, 20), width=3)
        draw.text((x - 14, 34), str(value), fill=(40, 30, 20), font=small)
        for tick in range(1, 4):
            draw.line((x + tick * 16, 84, x + tick * 16, 98), fill=(80, 60, 40), width=1)
    draw.text((14, 6), "AM  kHz x10", fill=(150, 30, 20), font=font(16, True))
    draw.line((250, 20, 250, 120), fill=(200, 20, 10), width=4)
    draw.rectangle((0, 0, 511, 127), outline=(90, 70, 40), width=6)
    image.save(os.path.join(OUT, "LootDial.png"))


def battery_label():
    image = Image.new("RGB", (512, 256), (20, 20, 22))
    draw = ImageDraw.Draw(image)
    draw.rectangle((0, 0, 512, 70), fill=(212, 40, 30))
    draw.text((24, 10), "VOLTEX", fill=(255, 255, 255), font=font(48, True))
    draw.text((300, 22), "HEAVY DUTY", fill=(255, 230, 200), font=font(26, True))
    draw.text((24, 90), "12V  55Ah  480A", fill=(235, 235, 235), font=font(40, True))
    for index in range(16):
        x = index * 34 - 20
        draw.polygon([(x, 256), (x + 17, 256), (x + 47, 200), (x + 30, 200)], fill=(240, 200, 20))
    draw.rectangle((0, 196, 512, 200), fill=(10, 10, 10))
    draw.text((24, 150), "DANGER: ACID  -  KEEP UPRIGHT", fill=(230, 180, 40), font=font(22, True))
    image = image.convert("RGBA")
    scratches(image, 80, 41, (5, 40), (0, 0, 0), 90)
    image.convert("RGB").save(os.path.join(OUT, "LootBatteryLabel.png"))


def toaster_label():
    image = Image.new("RGB", (256, 128), (200, 200, 205))
    draw = ImageDraw.Draw(image)
    draw.rounded_rectangle((8, 8, 248, 120), 18, fill=(30, 30, 34), outline=(150, 150, 155), width=4)
    draw.text((26, 28), "TOASTMAN", fill=(230, 120, 40), font=font(38, True))
    draw.text((52, 78), "DELUXE 2-SLICE", fill=(200, 200, 200), font=font(18))
    image.save(os.path.join(OUT, "LootToasterBadge.png"))


def tape_label():
    image = Image.new("RGB", (512, 160), (238, 232, 214))
    draw = ImageDraw.Draw(image)
    for y in range(40, 160, 26):
        draw.line((10, y, 502, y), fill=(160, 180, 210), width=2)
    draw.rectangle((0, 0, 512, 30), fill=(30, 60, 140))
    draw.text((14, 2), "E-180  HIGH GRADE", fill=(255, 255, 255), font=font(22, True))
    rng = random.Random(51)
    hand = font(34)
    draw.text((26, 46), "Birthday '98 - DO NOT", fill=(30, 30, 120), font=hand)
    draw.text((26, 92), "TAPE OVER!!", fill=(170, 20, 20), font=hand)
    image = image.rotate(rng.uniform(-0.6, 0.6), fillcolor=(238, 232, 214)).convert("RGBA")
    scratches(image, 50, 52, (5, 30), (120, 100, 70), 60)
    image.convert("RGB").save(os.path.join(OUT, "LootTapeLabel.png"))


def plaque():
    image = Image.new("RGB", (512, 160), (190, 150, 60))
    draw = ImageDraw.Draw(image)
    draw.rectangle((10, 10, 502, 150), outline=(120, 90, 30), width=6)
    draw.text((60, 26), "CUSTARD CUP", fill=(70, 50, 15), font=font(46, True))
    draw.text((92, 90), "1st PLACE  -  1999", fill=(70, 50, 15), font=font(30, True))
    image = image.convert("RGBA")
    scratches(image, 60, 61, (5, 30), (255, 240, 200), 70)
    image.convert("RGB").save(os.path.join(OUT, "LootPlaque.png"))


def bell_top():
    size = 256
    image = Image.new("RGB", (size, size), (200, 30, 30))
    draw = ImageDraw.Draw(image)
    for radius, color in ((120, (210, 210, 215)), (100, (200, 30, 30)), (60, (230, 230, 235)), (22, (150, 150, 155))):
        draw.ellipse((128 - radius, 128 - radius, 128 + radius, 128 + radius), fill=color)
    draw.text((86, 104), "RING!", fill=(30, 30, 30), font=font(26, True))
    image = image.convert("RGBA")
    scratches(image, 70, 71, (4, 24), (255, 255, 255), 80)
    image.convert("RGB").save(os.path.join(OUT, "LootBellTop.png"))


def tank_paint():
    size = 512
    base = noise(size, 140, 91, 4)
    rgb = tint(0.88 + base * 0.18, (236, 176, 22))
    chips = np.clip((noise(size, 18, 92, 5) - 0.66) * 8, 0, 1)[..., None]
    rgb = rgb * (1 - chips) + np.array((150, 150, 155)) * chips * (0.7 + noise(size, 6, 93, 2)[..., None] * 0.5)
    grime = np.clip((noise(size, 60, 94, 4) - 0.5) * 2, 0, 1)[..., None]
    rgb *= 1 - grime * 0.25
    image = Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8)).convert("RGBA")
    scratches(image, 160, 95, (6, 50), (90, 80, 60), 70)
    save("GearTankPaint.png", np.array(image)[..., :3])


def tank_label():
    image = Image.new("RGB", (512, 256), (245, 245, 240))
    draw = ImageDraw.Draw(image)
    draw.rectangle((0, 0, 512, 60), fill=(20, 90, 170))
    draw.text((20, 8), "AQUA-LUNGE  S80", fill=(255, 255, 255), font=font(40, True))
    draw.text((20, 76), "COMPRESSED AIR", fill=(20, 20, 20), font=font(36, True))
    draw.text((20, 126), "200 BAR  /  11.1 L", fill=(40, 40, 40), font=font(30))
    draw.text((20, 176), "INSPECTED 03/97", fill=(200, 30, 30), font=font(28, True))
    draw.rectangle((0, 226, 512, 256), fill=(20, 20, 20))
    image = image.convert("RGBA")
    scratches(image, 70, 96, (5, 30), (120, 110, 90), 80)
    image.convert("RGB").save(os.path.join(OUT, "GearTankLabel.png"))


plastic()
tank_paint()
tank_label()
brushed("LootChrome.png", (205, 208, 214), 81)
brushed("LootSteel.png", (120, 118, 112), 82, rust=0.35)
brass()
gold()
wood()
grille()
dial()
battery_label()
toaster_label()
tape_label()
plaque()
bell_top()
print("loot textures done")
