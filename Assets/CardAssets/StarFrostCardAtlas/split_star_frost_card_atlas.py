from __future__ import annotations

import json
from collections import deque
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter


SOURCE = Path(r"C:\Users\esr\Downloads\已生成图像 1 (2).png")
OUT_DIR = Path(__file__).resolve().parent


def alpha_from_border_flood(image: Image.Image, tolerance: int = 48) -> Image.Image:
    """Remove only background pixels connected to the crop border."""
    rgba = image.convert("RGBA")
    w, h = rgba.size
    px = rgba.load()
    samples = [
        px[0, 0],
        px[w - 1, 0],
        px[0, h - 1],
        px[w - 1, h - 1],
        px[w // 2, 0],
        px[w // 2, h - 1],
    ]
    bg = tuple(sum(c[i] for c in samples) // len(samples) for i in range(3))
    visited = bytearray(w * h)
    q: deque[tuple[int, int]] = deque()

    def similar(pixel: tuple[int, int, int, int]) -> bool:
        return sum(abs(pixel[i] - bg[i]) for i in range(3)) <= tolerance

    def push(x: int, y: int) -> None:
        idx = y * w + x
        if visited[idx]:
            return
        visited[idx] = 1
        if similar(px[x, y]):
            q.append((x, y))

    for x in range(w):
        push(x, 0)
        push(x, h - 1)
    for y in range(h):
        push(0, y)
        push(w - 1, y)

    alpha = Image.new("L", (w, h), 255)
    apx = alpha.load()
    while q:
        x, y = q.popleft()
        apx[x, y] = 0
        for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
            if 0 <= nx < w and 0 <= ny < h:
                idx = ny * w + nx
                if not visited[idx]:
                    visited[idx] = 1
                    if similar(px[nx, ny]):
                        q.append((nx, ny))

    alpha = alpha.filter(ImageFilter.GaussianBlur(0.4))
    rgba.putalpha(alpha)
    return rgba


def circle_alpha(image: Image.Image, feather: int = 2) -> Image.Image:
    rgba = image.convert("RGBA")
    w, h = rgba.size
    mask = Image.new("L", (w, h), 0)
    draw = ImageDraw.Draw(mask)
    inset = feather + 1
    draw.ellipse((inset, inset, w - inset, h - inset), fill=255)
    if feather:
        mask = mask.filter(ImageFilter.GaussianBlur(feather))
    rgba.putalpha(mask)
    return rgba


def cost_badge_alpha(image: Image.Image) -> Image.Image:
    flood = alpha_from_border_flood(image, tolerance=54)
    rgba = image.convert("RGBA")
    w, h = rgba.size
    mask = Image.new("L", (w, h), 0)
    draw = ImageDraw.Draw(mask)
    draw.ellipse((8, 2, 236, 232), fill=255)
    draw.polygon(((122, 0), (148, 42), (98, 42)), fill=255)
    draw.polygon(((0, 130), (42, 104), (42, 156)), fill=255)
    draw.polygon(((244, 128), (214, 102), (214, 154)), fill=255)
    draw.polygon(((126, 206), (166, 252), (126, 258), (88, 252)), fill=255)
    mask = mask.filter(ImageFilter.GaussianBlur(1.2))
    flood_alpha = flood.getchannel("A")
    rgba.putalpha(ImageChops.multiply(mask, flood_alpha))
    return rgba


def rounded_alpha(image: Image.Image, radius: int) -> Image.Image:
    rgba = image.convert("RGBA")
    w, h = rgba.size
    mask = Image.new("L", (w, h), 0)
    draw = ImageDraw.Draw(mask)
    draw.rounded_rectangle((0, 0, w - 1, h - 1), radius=radius, fill=255)
    rgba.putalpha(mask)
    return rgba


def crop(src: Image.Image, box: tuple[int, int, int, int], mode: str) -> Image.Image:
    part = src.crop(box)
    if mode == "flood":
        return alpha_from_border_flood(part)
    if mode == "circle":
        return circle_alpha(part)
    if mode == "cost":
        return cost_badge_alpha(part)
    if mode == "rounded24":
        return rounded_alpha(part, 24)
    if mode == "rounded34":
        return rounded_alpha(part, 34)
    return part.convert("RGBA")


def save_layers(source: Image.Image) -> dict[str, Image.Image]:
    layers = {
        "full_card_transparent.png": crop(source, (0, 0, 1060, 1484), "flood"),
        "cost_badge_with_number.png": crop(source, (16, 34, 270, 292), "cost"),
        "top_art_panel.png": crop(source, (70, 78, 972, 858), "rounded34"),
        "title_bar_with_text.png": crop(source, (82, 834, 984, 982), "flood"),
        "effect_panel_with_text.png": crop(source, (82, 954, 984, 1362), "rounded24"),
        "top_right_corner_ornament.png": crop(source, (845, 64, 1030, 210), "flood"),
        "bottom_left_corner_ornament.png": crop(source, (40, 1248, 242, 1446), "flood"),
        "bottom_right_corner_ornament.png": crop(source, (838, 1248, 1030, 1446), "flood"),
        "bottom_center_gem.png": crop(source, (425, 1322, 640, 1462), "flood"),
    }
    for name, image in layers.items():
        image.save(OUT_DIR / name)
    return layers


def pack(layers: dict[str, Image.Image]) -> dict[str, object]:
    atlas = Image.new("RGBA", (2048, 2048), (0, 0, 0, 0))
    positions = {
        "full_card_transparent.png": (24, 24),
        "top_art_panel.png": (1112, 24),
        "effect_panel_with_text.png": (1112, 836),
        "title_bar_with_text.png": (24, 1536),
        "cost_badge_with_number.png": (958, 1536),
        "top_right_corner_ornament.png": (1240, 1280),
        "bottom_left_corner_ornament.png": (1452, 1280),
        "bottom_right_corner_ornament.png": (1684, 1280),
        "bottom_center_gem.png": (958, 1824),
    }
    sprites = {}
    for name, pos in positions.items():
        image = layers[name]
        x, y = pos
        w, h = image.size
        if x + w > 2048 or y + h > 2048:
            raise ValueError(f"{name} does not fit at {pos}")
        atlas.alpha_composite(image, pos)
        sprites[Path(name).stem] = {"x": x, "y": y, "width": w, "height": h}
    atlas.save(OUT_DIR / "star_frost_card_atlas.png")
    return {
        "texture": "star_frost_card_atlas.png",
        "coordinateSpace": "top-left pixels",
        "sprites": sprites,
    }


def main() -> None:
    source = Image.open(SOURCE).convert("RGB")
    layers = save_layers(source)
    atlas = pack(layers)
    metadata = {
        "source": str(SOURCE),
        "notes": [
            "This atlas is extracted from a flattened design image, so text and artwork remain baked into extracted panels.",
            "Use the individual transparent PNG files when you want direct Unity sprites, or slice star_frost_card_atlas.png using these rects.",
        ],
        "atlas": atlas,
        "recommendedUnityImport": {
            "textureType": "Sprite (2D and UI)",
            "spriteMode": "Multiple",
            "maxSize": 2048,
            "alphaIsTransparency": True,
            "filterMode": "Bilinear",
            "compression": "None for prototype, High Quality for production",
        },
    }
    (OUT_DIR / "star_frost_card_atlas.json").write_text(
        json.dumps(metadata, ensure_ascii=False, indent=2),
        encoding="utf-8",
    )


if __name__ == "__main__":
    main()
