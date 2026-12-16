"""
Renders the Mentor Help button's icon, Font Awesome Free 6.7.2's solid "user-graduate" (U+F501), as a white 64x64 PNG
with a sidecar that turns on linear filtering, like the other top bar icons.

    python Tools/_WG/MentorHelp/gen_mentor_icon.py <fa-solid-900.ttf>

The font comes from the Font Awesome Free 6.7.2 package (webfonts/fa-solid-900.ttf).
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / "Resources/Textures/_WG/MentorHelp/Icons"
GLYPH = ""
SIZE = 64
BOX = 52


def main():
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)

    # Draw large, then shrink, so the edges are smooth.
    scale = 4
    font = ImageFont.truetype(sys.argv[1], BOX * scale)
    left, top, right, bottom = font.getbbox(GLYPH)
    big = Image.new("RGBA", (right - left, bottom - top), (0, 0, 0, 0))
    ImageDraw.Draw(big).text((-left, -top), GLYPH, font=font, fill=(255, 255, 255, 255))
    ratio = BOX / max(big.width, big.height)
    glyph = big.resize((round(big.width * ratio), round(big.height * ratio)), Image.LANCZOS)

    icon = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    icon.paste(glyph, ((SIZE - glyph.width) // 2, (SIZE - glyph.height) // 2), glyph)
    OUT.mkdir(parents=True, exist_ok=True)
    icon.save(OUT / "user-graduate.png", optimize=True)
    (OUT / "user-graduate.png.yml").write_text("sample:\n  filter: true\n", encoding="utf-8", newline="\n")
    print(f"wrote {(OUT / 'user-graduate.png').relative_to(ROOT)}")


if __name__ == "__main__":
    main()
