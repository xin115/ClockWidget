from pathlib import Path
from PIL import Image


ROOT = Path(__file__).resolve().parents[1]
source = ROOT / "assets" / "app-icon-raw.png"
png_output = ROOT / "assets" / "app-icon.png"
ico_output = ROOT / "assets" / "app-icon.ico"

image = Image.open(source).convert("RGBA")
alpha = image.getchannel("A")
bbox = alpha.getbbox()
if bbox is None:
    raise RuntimeError("The source image has no visible pixels.")

subject = image.crop(bbox)
side = max(subject.size)
padding = max(1, round(side * 0.06))
canvas_side = side + (padding * 2)
canvas = Image.new("RGBA", (canvas_side, canvas_side), (0, 0, 0, 0))
canvas.alpha_composite(
    subject,
    ((canvas_side - subject.width) // 2, (canvas_side - subject.height) // 2),
)

master = canvas.resize((1024, 1024), Image.Resampling.LANCZOS)
master.save(png_output, optimize=True)
master.save(
    ico_output,
    format="ICO",
    sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40),
           (48, 48), (64, 64), (128, 128), (256, 256)],
)

print(f"PNG: {png_output}")
print(f"ICO: {ico_output}")
print(f"Source alpha bounds: {bbox}")
