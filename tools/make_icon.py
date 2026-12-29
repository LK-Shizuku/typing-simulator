"""Generate assets/app.ico (a blue keyboard icon) with Pillow.

Usage:
    python tools/make_icon.py
"""
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "assets" / "app.ico"
SS = 4
SIZE = 256


def s(value):
    return int(round(value * SS))


def rounded_rect_mask(bounds, radius, size):
    mask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(mask).rounded_rectangle(bounds, radius=radius, fill=255)
    return mask


def main():
    canvas_size = SIZE * SS
    image = Image.new("RGBA", (canvas_size, canvas_size), (0, 0, 0, 0))

    # Blue gradient rounded-square background.
    gradient = Image.new("RGB", (canvas_size, canvas_size))
    pixels = gradient.load()
    top = (59, 130, 246)
    bottom = (29, 78, 216)
    for y in range(canvas_size):
        t = y / (canvas_size - 1)
        color = tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3))
        for x in range(canvas_size):
            pixels[x, y] = color

    bg_mask = rounded_rect_mask([s(8), s(8), s(248), s(248)], s(56), canvas_size)
    image.paste(gradient, (0, 0), bg_mask)

    draw = ImageDraw.Draw(image)

    # White keyboard body.
    body = [s(32), s(58), s(224), s(192)]
    draw.rounded_rectangle(body, radius=s(24), fill=(255, 255, 255, 255))

    # Keys laid out on a 6-column grid.
    left = 32 + 16
    inner_width = 192 - 32
    gap = 6
    key_width = (inner_width - gap * 5) / 6
    key_height = 24
    rows = [74, 104, 134]

    blue = (37, 99, 235, 255)
    orange = (245, 158, 11, 255)
    key_radius = 5

    def key(col, row, span=1, color=blue):
        x = left + col * (key_width + gap)
        w = key_width * span + gap * (span - 1)
        y = rows[row]
        draw.rounded_rectangle(
            [s(x), s(y), s(x + w), s(y + key_height)],
            radius=s(key_radius),
            fill=color,
        )

    for row in range(3):
        for col in range(6):
            color = orange if (row == 1 and col == 5) else blue
            key(col, row, color=color)

    # Turn the bottom row into a wide space bar with one key on each side.
    draw.rounded_rectangle(
        [s(left), s(rows[2]), s(left + inner_width), s(rows[2] + key_height)],
        radius=s(key_radius),
        fill=(255, 255, 255, 255),
    )
    draw.rounded_rectangle(
        [s(left), s(rows[2]), s(left + key_width), s(rows[2] + key_height)],
        radius=s(key_radius),
        fill=blue,
    )
    draw.rounded_rectangle(
        [
            s(left + inner_width - key_width),
            s(rows[2]),
            s(left + inner_width),
            s(rows[2] + key_height),
        ],
        radius=s(key_radius),
        fill=blue,
    )
    draw.rounded_rectangle(
        [
            s(left + key_width + gap),
            s(rows[2]),
            s(left + inner_width - key_width - gap),
            s(rows[2] + key_height),
        ],
        radius=s(key_radius),
        fill=blue,
    )

    final = image.resize((SIZE, SIZE), Image.LANCZOS)
    OUT.parent.mkdir(parents=True, exist_ok=True)
    final.save(
        OUT,
        format="ICO",
        sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)],
    )
    print(f"Icon written to {OUT}")


if __name__ == "__main__":
    main()
