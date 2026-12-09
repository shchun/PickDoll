"""Build original SVG achievement badges and PNG exports from PickDoll's own mascot geometry."""
from pathlib import Path
import sys
from math import cos, sin, pi
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'docs/android/media/week-17/achievements'
SCALE = 4
INK, CREAM, PINK = '#302933', '#fff8ed', '#d893a5'

class Badge:
    def __init__(self):
        self.image = Image.new('RGBA', (512 * SCALE, 512 * SCALE), (0, 0, 0, 0))
        self.draw = ImageDraw.Draw(self.image)
        self.svg = []

    def ellipse(self, box, fill, stroke=None, width=0):
        x0, y0, x1, y1 = box
        self.draw.ellipse(tuple(round(v * SCALE) for v in box), fill=fill, outline=stroke, width=round(width * SCALE))
        self.svg.append(f'<ellipse cx="{(x0+x1)/2:g}" cy="{(y0+y1)/2:g}" rx="{(x1-x0)/2:g}" ry="{(y1-y0)/2:g}" fill="{fill}" stroke="{stroke or "none"}" stroke-width="{width:g}"/>')

    def polygon(self, points, fill, stroke=INK, width=2):
        scaled = [(round(x * SCALE), round(y * SCALE)) for x, y in points]
        self.draw.polygon(scaled, fill=fill)
        self.draw.line(scaled + [scaled[0]], fill=stroke, width=round(width * SCALE), joint='curve')
        coords = ' '.join(f'{x:g},{y:g}' for x, y in points)
        self.svg.append(f'<polygon points="{coords}" fill="{fill}" stroke="{stroke}" stroke-width="{width:g}" stroke-linejoin="round"/>')

    def line(self, points, color, width):
        self.draw.line([(round(x*SCALE), round(y*SCALE)) for x, y in points], fill=color, width=round(width*SCALE), joint='curve')
        coords = ' '.join(f'{x:g},{y:g}' for x, y in points)
        self.svg.append(f'<polyline points="{coords}" fill="none" stroke="{color}" stroke-width="{width:g}" stroke-linecap="round" stroke-linejoin="round"/>')

    def mascot(self):
        # Same original shapes and colors as Create-Branding14.py; no external artwork.
        def oval(box, fill):
            self.ellipse(tuple(v * .48 + (10 if i % 2 == 0 else -5) for i, v in enumerate(box)), fill)
        for box in [(323,207,456,522),(568,207,701,522)]: oval(box, INK)
        for box in [(363,247,416,437),(608,247,661,437)]: oval(box, PINK)
        oval((251,388,773,820), INK)
        oval((263,400,761,808), CREAM)
        for box in [(330,472,465,627),(559,472,694,627)]: oval(box, INK)
        for box in [(373,500,408,539),(602,500,637,539)]: oval(box, CREAM)
        for box in [(325,630,425,675),(599,630,699,675),(491,638,533,665)]: oval(box, PINK)
        self.line([(256,312),(256,323),(249,331),(241,326)], INK, 3)
        self.line([(256,323),(263,331),(271,326)], INK, 3)

    def star(self, x, y, radius):
        points = [(x + cos(-pi/2 + i*pi/5)*radius*(1 if i%2==0 else .46),
                   y + sin(-pi/2 + i*pi/5)*radius*(1 if i%2==0 else .46)) for i in range(10)]
        self.polygon(points, CREAM, INK, 2.5)

    def save(self, stem):
        png = self.image.resize((512, 512), Image.Resampling.LANCZOS)
        png.save(OUT / f'{stem}.png', optimize=True)
        (OUT / f'{stem}.svg').write_text('<svg xmlns="http://www.w3.org/2000/svg" width="512" height="512" viewBox="0 0 512 512">\n' + '\n'.join(self.svg) + '\n</svg>\n', encoding='utf-8')
        return png

def expanded_badges():
    output = ROOT / "Unity/Assets/PickDoll/Resources/CollectionBadges"
    awards = [
        ("100", "#8ecacf", 1),
        ("200", "#a7baf0", 2),
        ("500", "#cba5e9", 3),
        ("1000", "#f2bc76", 4),
        ("species-3", "#a6cd93", 1),
        ("species-6", "#ea96ab", 2),
        ("species-12", "#dcc77e", 3),
    ]
    for key, color, marks in awards:
        badge = Badge()
        badge.ellipse((32, 32, 480, 480), color, INK, 11)
        badge.ellipse((50, 50, 462, 462), color, CREAM, 4)
        badge.mascot()
        for index in range(marks):
            x = 256 + (index - (marks - 1) / 2) * 48
            if key.startswith("species-"):
                badge.polygon([(x, 395), (x + 19, 417), (x, 439), (x - 19, 417)], CREAM, INK, 3)
            else:
                badge.star(x, 417, 21)
        image = badge.image.resize((512, 512), Image.Resampling.LANCZOS)
        image.save(output / f"achievement-{key}.png", optimize=True)


def legacy_badges():
    OUT.mkdir(parents=True, exist_ok=True)
    icons = []
    for threshold, color, stars in [(10,'#d9a17d',1),(20,'#e5a8bd',2),(50,'#efd292',3)]:
        badge = Badge()
        badge.ellipse((32,32,480,480), color, INK, 11)
        badge.ellipse((50,50,462,462), color, CREAM, 4)
        badge.mascot()
        for i in range(stars): badge.star(256 + (i - (stars-1)/2)*51, 425, 23 if stars < 3 or i == 1 else 19)
        icons.append(badge.save(f'achievement-{threshold}'))

    preview = Image.new('RGB', (1080, 430), '#f7f3f5')
    draw = ImageDraw.Draw(preview)
    font = ImageFont.truetype('C:/Windows/Fonts/arial.ttf', 26)
    for i, (threshold, icon) in enumerate(zip((10,20,50), icons)):
        thumb = icon.resize((330,330), Image.Resampling.LANCZOS)
        preview.paste(thumb, (i*360+15,16), thumb)
        draw.text((i*360+180,368), f'{threshold}', fill=INK, font=font, anchor='mm')
    preview.save(OUT / 'preview.png')
    for threshold in (10,20,50):
        file = OUT / f'achievement-{threshold}.png'
        with Image.open(file) as image:
            assert image.size == (512,512) and image.mode == 'RGBA'
            assert image.getpixel((0,0))[3] == 0 and image.getpixel((511,511))[3] == 0
        print(file.name, file.stat().st_size, 'bytes; 512x512 RGBA')


if __name__ == "__main__":
    if sys.argv[1:] == ["--expanded"]:
        expanded_badges()
    else:
        legacy_badges()
