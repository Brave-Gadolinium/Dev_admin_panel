"""Генерирует многоразмерный значок приложения без внешних ассетов."""

from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw


ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "assets" / "app.ico"
PREVIEW = ROOT / "assets" / "app-icon-256.png"


def make_master(size: int = 1024) -> Image.Image:
    # Мягкий диагональный градиент индиго.
    y, x = np.mgrid[0:size, 0:size].astype(np.float32)
    t = np.clip((x / size * 0.55 + y / size * 0.45), 0, 1)
    start = np.array([91, 82, 240], dtype=np.float32)
    end = np.array([67, 56, 202], dtype=np.float32)
    rgb = (start[None, None, :] * (1 - t[..., None]) + end[None, None, :] * t[..., None]).astype(np.uint8)
    square = Image.fromarray(np.dstack([rgb, np.full((size, size), 255, dtype=np.uint8)]), "RGBA")

    mask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(mask).rounded_rectangle((48, 48, size - 48, size - 48), radius=232, fill=255)
    master = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    master.paste(square, (0, 0), mask)

    # Белая кнопка Play с мягко скруглёнными углами.
    draw = ImageDraw.Draw(master)
    tri = [(408, 312), (408, 712), (716, 512)]
    draw.polygon(tri, fill=(255, 255, 255, 255))
    draw.line(tri + [tri[0]], fill=(255, 255, 255, 255), width=58, joint="curve")
    for px, py in tri:
        r = 29
        draw.ellipse((px - r, py - r, px + r, py + r), fill=(255, 255, 255, 255))

    # Зелёный индикатор «работает» в правом нижнем углу.
    cx, cy, r = 774, 764, 130
    draw.ellipse((cx - r, cy - r, cx + r, cy + r), fill=(255, 255, 255, 255))
    r2 = 94
    draw.ellipse((cx - r2, cy - r2, cx + r2, cy + r2), fill=(18, 181, 128, 255))
    return master


def main() -> None:
    OUT.parent.mkdir(parents=True, exist_ok=True)
    master = make_master()
    sizes = [16, 24, 32, 48, 64, 128, 256]
    frames = [master.resize((s, s), Image.Resampling.LANCZOS) for s in sizes]
    # Pillow ожидает от largest к smallest для корректной записи ICO.
    frames = list(reversed(frames))
    frames[0].save(
        OUT,
        format="ICO",
        sizes=[(s, s) for s in reversed(sizes)],
        append_images=frames[1:],
    )
    master.resize((256, 256), Image.Resampling.LANCZOS).save(PREVIEW, format="PNG")
    with Image.open(OUT) as ico:
        print("ICO sizes:", sorted(ico.ico.sizes()))
    print("Saved:", OUT)
    print("Saved:", PREVIEW)


if __name__ == "__main__":
    main()
