#!/usr/bin/env python3
"""
Markdown Viewer & Editor - Icon Background Transparency & Fit-to-Canvas Processor
Author: Antigravity
Description:
    Takes the generated 1024x1024 desktop app icon image, applies spatially adaptive
    flood fill to completely isolate the foreground (including binder punch holes and 
    eliminating JPEG ringing white noise around the bottom gradient bar), tight-crops
    the subject, and scales it to maximize canvas coverage within the 1024x1024 frame
    using Lanczos resampling and anti-aliased edge smoothing.
"""

import collections
import os
import sys
import numpy as np
from PIL import Image, ImageFilter


def process_icon_transparent(
    input_path: str,
    output_path: str,
    target_margin: int = 16,
    feather_radius: float = 0.9,
) -> str:
    """
    Remove solid white background and bottom ringing noise, and maximize icon size.

    Args:
        input_path: Path to the source icon image.
        output_path: Destination path for the transparent PNG.
        target_margin: Minimum margin (in pixels) from the 1024x1024 canvas border.
        feather_radius: Gaussian blur radius for anti-aliasing edges.

    Returns:
        Absolute path to the created transparent PNG.
    """
    if not os.path.exists(input_path):
        raise FileNotFoundError(f"Input file not found: {input_path}")

    # Load source image
    src_img = Image.open(input_path).convert("RGB")
    rgb_arr = np.array(src_img, dtype=np.float32)
    h, w, _ = rgb_arr.shape

    # Euclidean distance from pure white (255, 255, 255)
    dist_white = np.linalg.norm(rgb_arr - [255.0, 255.0, 255.0], axis=2)

    # Spatially adaptive tolerance map:
    # Upper notepad paper (white/off-white) uses a tight threshold (6.0) to prevent leaking into paper.
    # Lower colored gradient bar uses a higher threshold (35.0) to eliminate white ringing noise.
    tol_map = np.full((h, w), 6.0, dtype=np.float32)
    for y in range(750, 830):
        factor = (y - 750) / (830 - 750)
        tol_map[y, :] = 6.0 + factor * (35.0 - 6.0)
    tol_map[830:, :] = 35.0

    visited = np.zeros((h, w), dtype=bool)
    queue = collections.deque()

    # 1. Outer borders seed
    for x in range(w):
        for y in (0, h - 1):
            if dist_white[y, x] <= tol_map[y, x] and not visited[y, x]:
                visited[y, x] = True
                queue.append((y, x))
    for y in range(h):
        for x in (0, w - 1):
            if dist_white[y, x] <= tol_map[y, x] and not visited[y, x]:
                visited[y, x] = True
                queue.append((y, x))

    # 2. Punch hole centroids across the top binder strip
    hole_search_windows = [
        (210, 245),
        (270, 305),
        (340, 375),
        (405, 440),
        (465, 500),
        (530, 565),
    ]

    for x0, x1 in hole_search_windows:
        patch = dist_white[180:245, x0:x1]
        m = patch <= 6.0
        if np.any(m):
            ys, xs = np.where(m)
            cy = int(np.mean(ys)) + 180
            cx = int(np.mean(xs)) + x0
            if dist_white[cy, cx] <= tol_map[cy, cx] and not visited[cy, cx]:
                visited[cy, cx] = True
                queue.append((cy, cx))

    # 3. Flood Fill
    while queue:
        cy, cx = queue.popleft()
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            ny, nx = cy + dy, cx + dx
            if 0 <= ny < h and 0 <= nx < w:
                if not visited[ny, nx]:
                    visited[ny, nx] = True
                    if dist_white[ny, nx] <= tol_map[ny, nx]:
                        queue.append((ny, nx))

    # 4. Binary foreground mask
    fg_mask_arr = (~visited).astype(np.uint8) * 255

    # 5. Crop tight bounding box
    ys, xs = np.where(fg_mask_arr > 0)
    min_y, max_y = ys.min(), ys.max()
    min_x, max_x = xs.min(), xs.max()

    pad = 2
    crop_x0 = max(0, min_x - pad)
    crop_y0 = max(0, min_y - pad)
    crop_x1 = min(w, max_x + 1 + pad)
    crop_y1 = min(h, max_y + 1 + pad)

    fg_mask_cropped = fg_mask_arr[crop_y0:crop_y1, crop_x0:crop_x1]
    rgb_cropped = rgb_arr[crop_y0:crop_y1, crop_x0:crop_x1]

    # 6. Scale up to fill the 1024x1024 canvas
    max_avail = 1024 - 2 * target_margin
    orig_bw = crop_x1 - crop_x0
    orig_bh = crop_y1 - crop_y0

    scale = max_avail / max(orig_bw, orig_bh)
    new_w = int(round(orig_bw * scale))
    new_h = int(round(orig_bh * scale))

    img_cropped = Image.fromarray(rgb_cropped.astype(np.uint8), mode="RGB")
    mask_cropped = Image.fromarray(fg_mask_cropped, mode="L")

    # High-quality Lanczos resampling
    img_scaled = img_cropped.resize((new_w, new_h), Image.Resampling.LANCZOS)
    mask_scaled = mask_cropped.resize((new_w, new_h), Image.Resampling.LANCZOS)

    # Anti-aliasing feather
    mask_smooth = mask_scaled.filter(ImageFilter.GaussianBlur(radius=feather_radius))

    # Gentle unsharp mask for enhanced clarity at 1024x1024
    img_crisp = img_scaled.filter(ImageFilter.UnsharpMask(radius=1.2, percent=60, threshold=2))

    # 7. Assemble into 1024x1024 canvas
    final_icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    pos_x = (1024 - new_w) // 2
    pos_y = (1024 - new_h) // 2

    icon_rgba = img_crisp.convert("RGBA")
    icon_rgba.putalpha(mask_smooth)

    final_icon.paste(icon_rgba, (pos_x, pos_y), icon_rgba)

    os.makedirs(os.path.dirname(os.path.abspath(output_path)), exist_ok=True)
    final_icon.save(output_path, format="PNG", optimize=True)
    print(f"Successfully generated transparent icon: {output_path} ({new_w}x{new_h} on 1024x1024 canvas)")

    return os.path.abspath(output_path)


def generate_composite_previews(png_path: str, output_dir: str):
    """Generate dark-mode and checkerboard preview images to verify cutout quality."""
    os.makedirs(output_dir, exist_ok=True)
    icon = Image.open(png_path).convert("RGBA")
    w, h = icon.size

    # Dark background preview (#1E1E1E)
    dark_bg = Image.new("RGBA", (w, h), (30, 30, 30, 255))
    dark_bg.paste(icon, (0, 0), icon)
    dark_bg.save(os.path.join(output_dir, "preview_on_dark.png"))

    # Checkerboard background preview
    tile_size = 32
    checker_arr = np.full((h, w, 4), 255, dtype=np.uint8)
    for y in range(0, h, tile_size):
        for x in range(0, w, tile_size):
            if (x // tile_size + y // tile_size) % 2 == 1:
                checker_arr[y : y + tile_size, x : x + tile_size] = [215, 215, 215, 255]
    checker_img = Image.fromarray(checker_arr, mode="RGBA")
    checker_img.paste(icon, (0, 0), icon)
    checker_img.save(os.path.join(output_dir, "preview_on_checkerboard.png"))
    print(f"Composite previews updated in {output_dir}")


if __name__ == "__main__":
    default_input = os.path.join("assets", "markdown_viewer_editor_icon_original.jpg")
    default_output = os.path.join("assets", "markdown_viewer_editor_icon_transparent.png")

    in_file = sys.argv[1] if len(sys.argv) > 1 else default_input
    out_file = sys.argv[2] if len(sys.argv) > 2 else default_output

    out_path = process_icon_transparent(in_file, out_file, target_margin=16, feather_radius=0.9)
    generate_composite_previews(out_path, "assets")
