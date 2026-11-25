#!/usr/bin/env python3
"""Build the Windows icon and startup splash from the ENF Instrument Studio mark.

Requires Pillow (build-time only): python -m pip install Pillow
Run from the repository root: python tools/build_brand_assets.py
The source PNG remains a full-resolution embedded resource for the About dialog.
"""
from pathlib import Path
from io import BytesIO
from struct import pack
from PIL import Image, ImageDraw, ImageFont, ImageFilter

APP = Path(__file__).resolve().parents[1] / 'OcsFFT_Solution' / 'src' / 'OcsFFT.App'
SOURCE = APP / 'Resources' / 'enf-instrument-studio-mark.png'
source = Image.open(SOURCE).convert('RGB')
# Trim the wide navy margins so the actual instrument is recognizable at 16px.
mark = source.crop((182, 182, 842, 842)).convert('RGBA')
# The dark outside the machined housing should not draw a square on the taskbar.
mask = Image.new('L', mark.size, 0)
ImageDraw.Draw(mask).rounded_rectangle((1, 1, 658, 658), radius=100, fill=255)
mark.putalpha(mask.filter(ImageFilter.GaussianBlur(1)))
mark.save(APP / 'Resources' / 'enf-instrument-studio-mark-ui.png', optimize=True)

sizes = (16, 24, 32, 48, 64, 128, 256)
frames = []
for size in sizes:
    image = mark.resize((size, size), Image.Resampling.LANCZOS)
    data = BytesIO()
    image.save(data, format='PNG', optimize=True)
    frames.append(data.getvalue())
# PNG-compressed RGBA frames in an ICO directory, with explicit 32-bit entries.
header = pack('<HHH', 0, 1, len(sizes))
offset = 6 + len(sizes) * 16
for size, payload in zip(sizes, frames):
    header += pack('<BBBBHHII', size if size < 256 else 0,
                   size if size < 256 else 0, 0, 0, 1, 32, len(payload), offset)
    offset += len(payload)
(APP / 'Resources' / 'app.ico').write_bytes(header + b''.join(frames))

w, h = 700, 360
canvas = Image.new('RGB', (w, h))
px = canvas.load()
for y in range(h):
    for x in range(w):
        # Subtle diagonal/navy lighting behind the embossed hardware symbol.
        light = max(0, 1 - ((x-150)**2 / 290**2 + (y-160)**2 / 290**2))
        px[x, y] = (int(9 + 7*light), int(19 + 13*light), int(34 + 21*light))
draw = ImageDraw.Draw(canvas)
draw.rounded_rectangle((8, 8, w-9, h-9), radius=20, outline='#355061', width=2)
draw.line((282, 58, 282, 300), fill='#345669', width=2)
icon = mark.resize((248, 248), Image.Resampling.LANCZOS)
canvas.paste(icon, (20, 52), icon)
font = next((str(p) for p in (Path('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf'),
                                    Path('C:/Windows/Fonts/arial.ttf')) if p.exists()), None)
strong = next((str(p) for p in (Path('/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf'),
                                      Path('C:/Windows/Fonts/arialbd.ttf')) if p.exists()), font)
def ft(path, size):
    return ImageFont.truetype(path, size) if path else ImageFont.load_default()
draw.text((317, 77), 'ENF', font=ft(strong, 48), fill='#63e1e1', stroke_width=1, stroke_fill='#174751')
draw.text((317, 145), 'Instrument Studio', font=ft(strong, 28), fill='#f1f6f7')
draw.line((317, 196, 642, 196), fill='#577585', width=2)
draw.text((317, 220), 'ANALOG  /  DIGITAL  /  SPECTRUM', font=ft(font, 13), fill='#f4be7d')
draw.text((317, 262), 'Engineering signal workbench', font=ft(font, 16), fill='#b2c8d3')
canvas.save(APP / 'splash.png', optimize=True)
print('Wrote app.ico (%s) and splash.png' % (', '.join(map(str, sizes))))
