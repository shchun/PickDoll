"""Rasterize the project's simple mascot shapes at 4x resolution; no external assets."""
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1] / 'Assets/PickDoll/Art/Week14'
ROOT.mkdir(parents=True, exist_ok=True)
S = 4
INK = '#302933'
CREAM = '#fff8ed'
PINK = '#d893a5'

def mascot(background=None, monochrome=False):
    image = Image.new('RGBA', (1024*S, 1024*S), background or (0,0,0,0))
    d = ImageDraw.Draw(image)
    def ellipse(box, fill):
        d.ellipse(tuple(round(v*S) for v in box), fill=('#ffffff' if monochrome else fill))
    # All identity features stay within Android's adaptive icon safe circle.
    ellipse((323,207,456,522), INK)
    ellipse((568,207,701,522), INK)
    if not monochrome:
        ellipse((363,247,416,437), PINK)
        ellipse((608,247,661,437), PINK)
    ellipse((251,388,773,820), INK)
    ellipse((263,400,761,808), CREAM)
    if not monochrome:
        ellipse((330,472,465,627), INK)
        ellipse((559,472,694,627), INK)
        ellipse((373,500,408,539), CREAM)
        ellipse((602,500,637,539), CREAM)
        ellipse((325,630,425,675), PINK)
        ellipse((599,630,699,675), PINK)
        ellipse((491,638,533,665), PINK)
        d.line([(512*S,662*S),(512*S,683*S)], fill=INK, width=7*S)
        d.arc((475*S,660*S,513*S,702*S), 0, 160, fill=INK, width=7*S)
        d.arc((511*S,660*S,549*S,702*S), 20, 180, fill=INK, width=7*S)
    return image.resize((1024,1024), Image.Resampling.LANCZOS)

mascot().save(ROOT/'mascot.png')
mascot('#edd1d5').save(ROOT/'icon.png')
mascot(monochrome=True).save(ROOT/'icon-monochrome.png')
Image.new('RGBA',(1024,1024),'#edd1d5').save(ROOT/'icon-background.png')
mascot('#edd1d5').save(ROOT/'PickDoll.ico',sizes=[(16,16),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])
