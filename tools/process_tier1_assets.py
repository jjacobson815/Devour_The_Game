#!/usr/bin/env python3
"""
Accretion Tier 1 Asset Processor
Converts raw exports from Google Flow 2.5D Sprite Studio (Game/assets/tier1/raw/)
into Godot-ready RGBA flipbook sprite sheets, props, HUD icons, and derived terrain normal maps.

Features:
- Connected-component (edge flood-fill) magenta (#FF00FF) chromakey so internal violet/magenta
  bioluminescence inside creatures is 100% preserved.
- Anti-aliased boundary alpha feathering + magenta spill suppression along cutout edges.
- Auto-normalizes 4x2 flipbook cells and converts JPEG-encoded .png exports into true lossless PNGs.
- Derives Sobel tangent-space normal maps for seamless terrain albedo tiles.
"""

from collections import deque
from pathlib import Path
import numpy as np
from PIL import Image

REPO_ROOT = Path(__file__).resolve().parent.parent
RAW_DIR = REPO_ROOT / "Game" / "assets" / "tier1" / "raw"
ENTITIES_DIR = REPO_ROOT / "Game" / "assets" / "tier1" / "entities"
TERRAIN_DIR = REPO_ROOT / "Game" / "assets" / "tier1" / "terrain"
HUD_DIR = REPO_ROOT / "Game" / "assets" / "tier1" / "hud"


# Flow's "magenta" is about (253, 0, 252), not exactly #FF00FF.
KEY_RGB = np.array([253.0, 0.0, 252.0], dtype=np.float32)
KEY_CORE_DISTANCE = 42.0    # a solid 3x3 patch this close to the key is certainly background
KEY_SPREAD_DISTANCE = 105.0  # enclosed holes only grow through pixels this close, so violet glow survives


def enclosed_key_regions(rgb: np.ndarray, already: np.ndarray) -> np.ndarray:
    """Background trapped inside a creature (between tails or legs), which a fill from the borders never reaches."""
    dist = np.linalg.norm(rgb - KEY_RGB, axis=2)
    r, g, b = rgb[:, :, 0], rgb[:, :, 1], rgb[:, :, 2]
    # Shadowed background keeps the key's hue: no green at all. Creature glow always carries some.
    core = (dist < KEY_CORE_DISTANCE) | ((g < 26.0) & (r > 150.0) & (np.abs(r - b) < 48.0))
    solid = core.copy()
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            solid &= np.roll(core, (dy, dx), axis=(0, 1))
    region = solid & ~already
    spread = (dist < KEY_SPREAD_DISTANCE) & ~already
    while True:
        grown = region.copy()
        grown[1:, :] |= region[:-1, :]
        grown[:-1, :] |= region[1:, :]
        grown[:, 1:] |= region[:, :-1]
        grown[:, :-1] |= region[:, 1:]
        grown &= spread
        if grown.sum() == region.sum():
            return region
        region = grown


def find_raw(stems: list[str]) -> Path | None:
    if not RAW_DIR.exists():
        return None
    exts = (".png", ".jpg", ".jpeg", ".webp")
    for stem in stems:
        for ext in exts:
            candidate = RAW_DIR / f"{stem}{ext}"
            if candidate.exists():
                return candidate
    return None


def remove_magenta_chromakey(img: Image.Image) -> Image.Image:
    """
    Flood-fill from image borders (and cell borders if needed) across pixels that are
    strongly magenta (high R & B, low G). Then apply a soft 2-pixel boundary despill + alpha
    feather so JPEG chroma fringe disappears without touching internal purple/magenta glow.
    """
    rgba = np.array(img.convert("RGBA"), dtype=np.float32)
    h, w, _ = rgba.shape
    r, g, b = rgba[:, :, 0], rgba[:, :, 1], rgba[:, :, 2]

    # Magenta score: how much closer a pixel is to #FF00FF than to neutral/green
    # Pure #FF00FF has r=255, g=0, b=255 -> score ~ 255
    magenta_excess = np.minimum(r, b) - g
    rb_balance = np.abs(r - b)
    is_bg_candidate = (magenta_excess > 72.0) & (rb_balance < 85.0) & (r > 120.0) & (b > 120.0)

    # Flood-fill from all 4 outer edges + internal 4x2 grid seams to catch enclosed cell borders
    visited = np.zeros((h, w), dtype=bool)
    queue: deque[tuple[int, int]] = deque()

    def seed(y: int, x: int) -> None:
        if 0 <= y < h and 0 <= x < w and not visited[y, x] and is_bg_candidate[y, x]:
            visited[y, x] = True
            queue.append((y, x))

    # Grid seams can cross a creature, so a seam pixel only seeds the fill when it is the key colour itself.
    is_key = np.linalg.norm(rgba[:, :, :3] - KEY_RGB, axis=2) < KEY_CORE_DISTANCE

    for x in range(w):
        seed(0, x)
        seed(h - 1, x)
        for row in (1, 2, 3):
            if is_key[(h * row) // 4, x]:
                seed((h * row) // 4, x)
    for y in range(h):
        seed(y, 0)
        seed(y, w - 1)
        for col in (1, 2, 3):
            if is_key[y, (w * col) // 4]:
                seed(y, (w * col) // 4)

    while queue:
        cy, cx = queue.popleft()
        if cy > 0 and not visited[cy - 1, cx] and is_bg_candidate[cy - 1, cx]:
            visited[cy - 1, cx] = True
            queue.append((cy - 1, cx))
        if cy + 1 < h and not visited[cy + 1, cx] and is_bg_candidate[cy + 1, cx]:
            visited[cy + 1, cx] = True
            queue.append((cy + 1, cx))
        if cx > 0 and not visited[cy, cx - 1] and is_bg_candidate[cy, cx - 1]:
            visited[cy, cx - 1] = True
            queue.append((cy, cx - 1))
        if cx + 1 < w and not visited[cy, cx + 1] and is_bg_candidate[cy, cx + 1]:
            visited[cy, cx + 1] = True
            queue.append((cy, cx + 1))

    visited |= enclosed_key_regions(rgba[:, :, :3], visited)

    # Build a 2-pixel dilation ring around the background mask for anti-aliased edge cleanup
    def dilate(mask: np.ndarray) -> np.ndarray:
        out = mask.copy()
        out[1:, :] |= mask[:-1, :]
        out[:-1, :] |= mask[1:, :]
        out[:, 1:] |= mask[:, :-1]
        out[:, :-1] |= mask[:, 1:]
        return out

    ring1 = dilate(visited) & ~visited
    ring2 = dilate(visited | ring1) & ~(visited | ring1)
    edge_zone = ring1 | ring2

    alpha = np.where(visited, 0.0, 255.0)

    # Soft alpha fade & magenta despill strictly on the 2px exterior boundary
    edge_mag = np.clip((magenta_excess - 18.0) / 80.0, 0.0, 1.0)
    alpha = np.where(ring1, np.clip((1.0 - edge_mag * 0.92) * 255.0, 0.0, 255.0), alpha)
    alpha = np.where(ring2, np.clip((1.0 - edge_mag * 0.45) * 255.0, 0.0, 255.0), alpha)

    # Suppress magenta fringe in edge_zone by clamping excess R and B toward G + local luminance
    despill_cap = np.minimum(255.0, g * 1.15 + 24.0)
    r_clean = np.where(edge_zone & (magenta_excess > 12.0), np.minimum(r, despill_cap), r)
    b_clean = np.where(edge_zone & (magenta_excess > 12.0), np.minimum(b, despill_cap), b)

    # Zero RGB on fully transparent pixels for clean mipmap filtering in Godot
    transparent = alpha < 4.0
    out = np.empty_like(rgba, dtype=np.uint8)
    out[:, :, 0] = np.where(transparent, 0, np.clip(r_clean, 0, 255)).astype(np.uint8)
    out[:, :, 1] = np.where(transparent, 0, np.clip(g, 0, 255)).astype(np.uint8)
    out[:, :, 2] = np.where(transparent, 0, np.clip(b_clean, 0, 255)).astype(np.uint8)
    out[:, :, 3] = np.where(transparent, 0, np.clip(alpha, 0, 255)).astype(np.uint8)
    return Image.fromarray(out, mode="RGBA")


def detect_grid_layout(img: Image.Image) -> tuple[int, int]:
    """
    Auto-detects whether an 8-frame sheet is arranged as (4 cols x 2 rows) or (2 cols x 4 rows)
    by measuring how much non-transparent alpha sits along the candidate grid seam lines.
    Whichever layout has cleaner (more transparent) seams wins.
    """
    alpha = np.array(img.getchannel("A"), dtype=np.float32)
    h, w = alpha.shape

    # 4x2 seams: vertical at w/4, w/2, 3w/4 and horizontal at h/2
    seam_4x2 = (
        alpha[:, w // 4].mean()
        + alpha[:, w // 2].mean()
        + alpha[:, (3 * w) // 4].mean()
        + alpha[h // 2, :].mean()
    )
    # 2x4 seams: vertical at w/2 and horizontal at h/4, h/2, 3h/4
    seam_2x4 = (
        alpha[:, w // 2].mean()
        + alpha[h // 4, :].mean()
        + alpha[h // 2, :].mean()
        + alpha[(3 * h) // 4, :].mean()
    )
    return (2, 4) if seam_2x4 < seam_4x2 else (4, 2)


def normalize_flipbook_4x2(img: Image.Image, cell_size: int = 512) -> Image.Image:
    """
    Auto-detects 4x2 or 2x4 input layout, slices all 8 frames, and repacks them into a
    standard 4x2 (2048x1024) Godot flipbook with consistent global scaling and centered frames.
    """
    src_cols, src_rows = detect_grid_layout(img)
    w, h = img.size
    cw, ch = w / float(src_cols), h / float(src_rows)
    frames: list[Image.Image] = []
    bboxes: list[tuple[int, int, int, int] | None] = []

    max_span = 1
    for row in range(src_rows):
        for col in range(src_cols):
            box = (int(round(col * cw)), int(round(row * ch)),
                   int(round((col + 1) * cw)), int(round((row + 1) * ch)))
            cell = img.crop(box)
            bb = cell.getbbox()
            frames.append(cell)
            bboxes.append(bb)
            if bb is not None:
                max_span = max(max_span, bb[2] - bb[0], bb[3] - bb[1])

    pad = int(cell_size * 0.06)
    target_span = cell_size - pad * 2
    scale = target_span / float(max_span)

    sheet = Image.new("RGBA", (cell_size * 4, cell_size * 2), (0, 0, 0, 0))
    for idx, (cell, bb) in enumerate(zip(frames, bboxes)):
        if bb is None:
            continue
        cropped = cell.crop(bb)
        nw = max(1, int(round(cropped.width * scale)))
        nh = max(1, int(round(cropped.height * scale)))
        resized = cropped.resize((nw, nh), Image.Resampling.LANCZOS)
        row, col = divmod(idx, 4)
        ox = col * cell_size + (cell_size - nw) // 2
        oy = row * cell_size + (cell_size - nh) // 2
        sheet.paste(resized, (ox, oy), resized)
    return sheet


def derive_normal_map(albedo_img: Image.Image, strength: float = 3.2) -> Image.Image:
    """Derives a wrap-seamless tangent-space normal map from grayscale luminance via Sobel."""
    gray = np.array(albedo_img.convert("L"), dtype=np.float32) / 255.0
    # Wrap-around padding for seamless tiling
    g = np.pad(gray, 1, mode="wrap")
    dx = (
        (g[:-2, 2:] + 2.0 * g[1:-1, 2:] + g[2:, 2:])
        - (g[:-2, :-2] + 2.0 * g[1:-1, :-2] + g[2:, :-2])
    ) * strength
    dy = (
        (g[2:, :-2] + 2.0 * g[2:, 1:-1] + g[2:, 2:])
        - (g[:-2, :-2] + 2.0 * g[:-2, 1:-1] + g[:-2, 2:])
    ) * strength
    dz = np.ones_like(dx)
    inv_len = 1.0 / np.sqrt(dx * dx + dy * dy + dz * dz)
    nx = (-dx * inv_len) * 0.5 + 0.5
    ny = (-dy * inv_len) * 0.5 + 0.5
    nz = (dz * inv_len) * 0.5 + 0.5
    rgb = np.stack([nx, ny, nz], axis=-1)
    return Image.fromarray(np.clip(rgb * 255.0, 0, 255).astype(np.uint8), mode="RGB")


def main() -> None:
    RAW_DIR.mkdir(parents=True, exist_ok=True)
    ENTITIES_DIR.mkdir(parents=True, exist_ok=True)
    TERRAIN_DIR.mkdir(parents=True, exist_ok=True)
    HUD_DIR.mkdir(parents=True, exist_ok=True)

    processed = 0

    # 1. 4x2 Animated Organism Flipbook Sheets
    organism_specs = [
        (["amoeba_sheet", "amoeba"], ENTITIES_DIR / "amoeba_sheet.png"),
        (["rotifer_sheet", "rotifer", "micro_arachnid"], ENTITIES_DIR / "rotifer_sheet.png"),
        (["ciliate_sheet", "ciliate", "flagellate_bacillus"], ENTITIES_DIR / "ciliate_sheet.png"),
    ]
    for stems, dst in organism_specs:
        src = find_raw(stems)
        if src is None:
            print(f"[SKIP] Missing raw organism sheet ({', '.join(stems)})")
            continue
        with Image.open(src) as im:
            keyed = remove_magenta_chromakey(im)
            sheet = normalize_flipbook_4x2(keyed, cell_size=512)
            sheet.save(dst, format="PNG", optimize=True)
        print(f"[OK] Flipbook 4x2 -> {dst.relative_to(REPO_ROOT)} ({sheet.size[0]}x{sheet.size[1]})")
        processed += 1

    # 2. Crystal Shard Prop
    src_crystal = find_raw(["crystal_shards", "crystal", "crystal_shard"])
    if src_crystal is not None:
        with Image.open(src_crystal) as im:
            keyed = remove_magenta_chromakey(im)
            bb = keyed.getbbox()
            if bb is not None:
                keyed = keyed.crop(bb)
            keyed.thumbnail((512, 512), Image.Resampling.LANCZOS)
            canvas = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
            canvas.paste(keyed, ((512 - keyed.width) // 2, (512 - keyed.height) // 2), keyed)
            dst = ENTITIES_DIR / "crystal_shards.png"
            canvas.save(dst, format="PNG", optimize=True)
        print(f"[OK] Crystal prop -> {dst.relative_to(REPO_ROOT)} (512x512)")
        processed += 1
    else:
        print("[SKIP] Missing raw crystal prop (crystal_shards.png)")

    # 3. Seamless Trabecular Terrain Tile + Derived Normal Map
    src_terrain = find_raw(["trabecular_tile", "trabecular", "terrain_tile", "terrain"])
    if src_terrain is not None:
        with Image.open(src_terrain) as im:
            rgb = im.convert("RGB")
            size = min(1024, max(512, min(rgb.width, rgb.height)))
            # Center-crop to square for clean triplanar tiling
            side = min(rgb.width, rgb.height)
            left = (rgb.width - side) // 2
            top = (rgb.height - side) // 2
            sq = rgb.crop((left, top, left + side, top + side)).resize((size, size), Image.Resampling.LANCZOS)
            albedo_dst = TERRAIN_DIR / "trabecular_iridescent_albedo.png"
            normal_dst = TERRAIN_DIR / "trabecular_iridescent_normal.png"
            sq.save(albedo_dst, format="PNG", optimize=True)
            norm = derive_normal_map(sq, strength=3.4)
            norm.save(normal_dst, format="PNG", optimize=True)
        print(f"[OK] Terrain albedo + normal -> {albedo_dst.relative_to(REPO_ROOT)} ({size}x{size})")
        processed += 1
    else:
        print("[SKIP] Missing raw terrain tile (trabecular_tile.png)")

    # 4. Optional HUD Skill Icons
    for i in range(1, 6):
        src_icon = find_raw([f"icon_skill_{i}", f"skill_{i}"])
        if src_icon is None:
            continue
        with Image.open(src_icon) as im:
            sq_im = im.convert("RGBA")
            side = min(sq_im.width, sq_im.height)
            left = (sq_im.width - side) // 2
            top = (sq_im.height - side) // 2
            icon = sq_im.crop((left, top, left + side, top + side)).resize((128, 128), Image.Resampling.LANCZOS)
            dst = HUD_DIR / f"icon_skill_{i}.png"
            icon.save(dst, format="PNG", optimize=True)
        print(f"[OK] HUD Icon {i} -> {dst.relative_to(REPO_ROOT)} (128x128)")
        processed += 1

    print(f"Done. Processed {processed} asset(s).")


if __name__ == "__main__":
    main()
