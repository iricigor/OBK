"""Generate matching OBK Windows and Android layered-bookmark icons.

Development tooling only; requires Pillow. Run from the repository root:
    python .\\tools\\make_app_icon.py

Sizes up to 32 px use pixel-aligned pages and a crisp bookmark notch.
The geometry below is the editable source for the approved variant 1.
"""
from pathlib import Path

from PIL import Image, ImageDraw

BLUE = (24, 105, 235, 255)
PAPER = (248, 246, 239, 255)
PAPER_BORDER = (104, 139, 161, 255)
TEAL = (13, 164, 157, 255)
SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)
OUTPUT = Path(__file__).resolve().parents[1] / "src" / "OBK.App" / "Assets" / "OBK.ico"
ANDROID_OUTPUT = Path(__file__).resolve().parents[1] / "src" / "OBK.Android" / "Resources" / "AppIcon" / "obk.png"


def render(size: int) -> Image.Image:
    if size <= 32:
        image = Image.new("RGBA", (size, size), (0, 0, 0, 0))
        d = ImageDraw.Draw(image)
        s = lambda value: round(size * value)
        radius = max(1, s(0.07))
        d.rounded_rectangle((s(0.12), s(0.10), s(0.72), s(0.80)),
                            radius=radius, fill=BLUE)
        d.rounded_rectangle((s(0.26), s(0.20), s(0.90), s(0.90)),
                            radius=radius, fill=PAPER, outline=PAPER_BORDER, width=1)
        d.polygon(((s(0.35), s(0.20)), (s(0.55), s(0.20)),
                   (s(0.55), s(0.63)), (s(0.45), s(0.53)),
                   (s(0.35), s(0.63))), fill=TEAL)
        return image

    pixels = size * 4
    scale = pixels / 1024
    image = Image.new("RGBA", (pixels, pixels), (0, 0, 0, 0))
    s = lambda *v: [round(x * scale) for x in v]

    def layer(mask: Image.Image, top: tuple, bottom: tuple, anchor: int) -> None:
        gradient = Image.new("RGBA", (1, pixels))
        gradient.putdata([
            tuple(round(a + (b - a) * y / (pixels - 1)) for a, b in zip(top, bottom))
            for y in range(pixels)
        ])
        colored = gradient.resize((pixels, pixels))
        colored.putalpha(mask)
        colored = colored.transform(
            colored.size, Image.Transform.AFFINE,
            (1, 0, 0, 0.22, 1, -anchor * scale * 0.22),
            resample=Image.Resampling.BICUBIC)
        image.alpha_composite(colored)

    rear = Image.new("L", image.size)
    ImageDraw.Draw(rear).rounded_rectangle(s(112, 248, 712, 920),
                                           radius=round(64 * scale), fill=255)
    layer(rear, (35, 126, 250, 255), (18, 86, 215, 255), 112)
    front = Image.new("L", image.size)
    ImageDraw.Draw(front).rounded_rectangle(s(264, 300, 912, 984),
                                            radius=round(56 * scale), fill=255)
    layer(front, (255, 253, 247, 255), PAPER, 264)
    border = Image.new("L", image.size)
    ImageDraw.Draw(border).rounded_rectangle(
        s(264, 300, 912, 984), radius=round(56 * scale),
        outline=255, width=max(4, round(6 * scale)))
    layer(border, PAPER_BORDER, PAPER_BORDER, 264)
    bookmark = Image.new("L", image.size)
    ImageDraw.Draw(bookmark).polygon(
        [tuple(s(x, y)) for x, y in ((360, 300), (532, 300), (532, 728),
                                    (446, 642), (360, 728))], fill=255)
    layer(bookmark, (18, 183, 174, 255), (9, 146, 145, 255), 264)
    return image.resize((size, size), Image.Resampling.LANCZOS)


def render_android() -> Image.Image:
    image = Image.new("RGBA", (512, 512))
    # Adaptive foregrounds are 108 dp; the visible circular mask is only 72 dp.
    image.alpha_composite(render(288), (112, 112))
    return image


def main() -> None:
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    images = [render(size) for size in SIZES]
    largest = images[-1]
    largest.save(OUTPUT, format="ICO", sizes=[(s, s) for s in SIZES], append_images=images[:-1])
    print(f"Wrote {OUTPUT}")
    ANDROID_OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    render_android().save(ANDROID_OUTPUT)
    print(f"Wrote {ANDROID_OUTPUT}")


if __name__ == "__main__":
    main()
