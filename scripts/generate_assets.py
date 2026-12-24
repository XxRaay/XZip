import os
import subprocess
import tempfile
from PIL import Image

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, ".."))
SVG_PATH = os.path.join(REPO_ROOT, "assets", "xzip-icon.svg")
ASSETS_DIR = os.path.join(REPO_ROOT, "src", "XZip.App", "Assets")
APP_DIR = os.path.join(REPO_ROOT, "src", "XZip.App")

CHROME_PATH = r"C:\Program Files\Google\Chrome\Application\chrome.exe"

def render_svg_to_png(svg_path, out_png, width=1024, height=1024):
    html_content = f"""<!DOCTYPE html>
<html>
<head>
<style>
  html, body {{
    margin: 0;
    padding: 0;
    width: {width}px;
    height: {height}px;
    overflow: hidden;
    background: transparent;
  }}
  img {{
    width: {width}px;
    height: {height}px;
    display: block;
  }}
</style>
</head>
<body>
  <img src="file:///{svg_path.replace(os.sep, '/')}" />
</body>
</html>
"""
    with tempfile.NamedTemporaryFile("w", suffix=".html", delete=False, encoding="utf-8") as f:
        html_file = f.name
        f.write(html_content)

    try:
        cmd = [
            CHROME_PATH,
            "--headless=new",
            "--disable-gpu",
            "--force-device-scale-factor=1",
            f"--window-size={width},{height}",
            "--default-background-color=00000000",
            f"--screenshot={out_png}",
            html_file
        ]
        subprocess.run(cmd, check=True)
    finally:
        if os.path.exists(html_file):
            os.remove(html_file)

def make_centered_canvas(img, width, height):
    canvas = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    # scale img keeping aspect ratio
    scale = min(width / img.width, height / img.height)
    new_w = max(1, int(img.width * scale))
    new_h = max(1, int(img.height * scale))
    resized = img.resize((new_w, new_h), Image.Resampling.LANCZOS)
    x = (width - new_w) // 2
    y = (height - new_h) // 2
    canvas.paste(resized, (x, y), resized)
    return canvas

def main():
    print("Rendering SVG via headless Chrome...")
    temp_hi_res = os.path.join(tempfile.gettempdir(), "xzip_1024.png")
    render_svg_to_png(SVG_PATH, temp_hi_res, 1024, 1024)

    base_img = Image.open(temp_hi_res).convert("RGBA")
    print(f"Loaded master PNG: {base_img.size}")

    # Generate individual PNG assets
    targets = {
        os.path.join(ASSETS_DIR, "AppIcon.png"): (512, 512),
        os.path.join(ASSETS_DIR, "AppIcon.transparent.png"): (512, 512),
        os.path.join(ASSETS_DIR, "Square150x150Logo.png"): (150, 150),
        os.path.join(ASSETS_DIR, "Square44x44Logo.png"): (44, 44),
        os.path.join(ASSETS_DIR, "SmallTile.png"): (71, 71),
        os.path.join(ASSETS_DIR, "StoreLogo.png"): (50, 50),
        os.path.join(ASSETS_DIR, "LockScreenLogo.png"): (24, 24),
        os.path.join(ASSETS_DIR, "Wide310x150Logo.png"): (310, 150),
        os.path.join(ASSETS_DIR, "SplashScreen.png"): (620, 300),
        os.path.join(ASSETS_DIR, "FileTypes", "archive.png"): (256, 256),
    }

    # Target-size assets (unplated removes blue box on taskbar)
    target_sizes = [16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256]
    for s in target_sizes:
        targets[os.path.join(ASSETS_DIR, f"Square44x44Logo.targetsize-{s}.png")] = (s, s)
        targets[os.path.join(ASSETS_DIR, f"Square44x44Logo.altform-unplated_targetsize-{s}.png")] = (s, s)
        targets[os.path.join(ASSETS_DIR, f"Square44x44Logo.altform-lightunplated_targetsize-{s}.png")] = (s, s)

    # Scale variants
    scale_44 = {100: 44, 125: 55, 150: 66, 200: 88, 400: 176}
    for scale, sz in scale_44.items():
        targets[os.path.join(ASSETS_DIR, f"Square44x44Logo.scale-{scale}.png")] = (sz, sz)

    scale_150 = {100: 150, 125: 188, 150: 225, 200: 300, 400: 600}
    for scale, sz in scale_150.items():
        targets[os.path.join(ASSETS_DIR, f"Square150x150Logo.scale-{scale}.png")] = (sz, sz)

    scale_small = {100: 71, 125: 89, 150: 107, 200: 142, 400: 284}
    for scale, sz in scale_small.items():
        targets[os.path.join(ASSETS_DIR, f"SmallTile.scale-{scale}.png")] = (sz, sz)

    scale_wide = {100: (310, 150), 125: (388, 188), 150: (465, 225), 200: (620, 300), 400: (1240, 600)}
    for scale, (w, h) in scale_wide.items():
        targets[os.path.join(ASSETS_DIR, f"Wide310x150Logo.scale-{scale}.png")] = (w, h)

    scale_store = {100: 50, 125: 63, 150: 75, 200: 100, 400: 200}
    for scale, sz in scale_store.items():
        targets[os.path.join(ASSETS_DIR, f"StoreLogo.scale-{scale}.png")] = (sz, sz)

    scale_splash = {100: (620, 300), 125: (775, 375), 150: (930, 450), 200: (1240, 600), 400: (2480, 1200)}
    for scale, (w, h) in scale_splash.items():
        targets[os.path.join(ASSETS_DIR, f"SplashScreen.scale-{scale}.png")] = (w, h)

    os.makedirs(os.path.join(ASSETS_DIR, "FileTypes"), exist_ok=True)

    for target_path, (w, h) in targets.items():
        if w == h:
            resized = base_img.resize((w, h), Image.Resampling.LANCZOS)
            resized.save(target_path, "PNG")
        else:
            canvas = make_centered_canvas(base_img, w, h)
            canvas.save(target_path, "PNG")

    print(f"Generated {len(targets)} asset PNGs.")

    # Generate multi-res .ico files (256, 128, 64, 48, 32, 16)
    ico_sizes = [(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (16, 16)]
    ico_images = [base_img.resize(s, Image.Resampling.LANCZOS) for s in ico_sizes]

    ico_path1 = os.path.join(APP_DIR, "XZip.ico")
    ico_path2 = os.path.join(APP_DIR, "favicon.ico")

    ico_images[0].save(ico_path1, format="ICO", sizes=ico_sizes, append_images=ico_images[1:])
    ico_images[0].save(ico_path2, format="ICO", sizes=ico_sizes, append_images=ico_images[1:])
    print(f"Generated {ico_path1} and {ico_path2} with multi-res icons")

    if os.path.exists(temp_hi_res):
        os.remove(temp_hi_res)

    print("Asset generation complete!")

if __name__ == "__main__":
    main()
