# Drinks with something in them: a pint glass of beer under a head of foam, a mug of coffee and
# a bottle filled to the shoulder. Each is a real vessel (walls with an inside) with its drink as
# its own mesh, so the C# side can give the glass a see-through material and the drink a colour.
# Everything stands with its foot at y = 0, in metres.
#
#   Blender -b -P drinks.py -- <outFolder> [preview.png]
import sys, os, math
sys.path.insert(0, os.path.dirname(__file__))
from kit import Model, preview, COLOURS
import bpy

# The start-up scene's 2 m cube would swallow things this small, camera and all.
for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
folder = args[0] if args else "/tmp/drinks"
shot = args[1] if len(args) > 1 else None
os.makedirs(folder, exist_ok=True)

COLOURS.update({"Glass": (0.75, 0.85, 0.9), "Liquid": (0.85, 0.5, 0.06), "Foam": (0.97, 0.95, 0.88),
                "Ceramic": (0.66, 0.1, 0.08), "Coffee": (0.18, 0.09, 0.04), "Label": (0.92, 0.88, 0.75), "Cap": (0.7, 0.6, 0.2)})

# ---- pint of beer: DrinkBeer{Glass,Liquid,Foam} -------------------------------------------------
b = Model("DrinkBeer")
# The glass: up the outside, over the rim and back down the inside to a thick base.
b.lathe("Glass", [(0.0, 0.0), (0.031, 0.0), (0.034, 0.004), (0.036, 0.05), (0.0425, 0.15), (0.0425, 0.152),
                  (0.0395, 0.152), (0.0392, 0.15), (0.0332, 0.05), (0.0295, 0.013), (0.0, 0.013)], sides=28)
# The beer inside, a hair short of the glass so the two never fight for the same pixels.
b.lathe("Liquid", [(0.0, 0.0135), (0.029, 0.0135), (0.0328, 0.05), (0.0386, 0.128), (0.0, 0.128)], sides=28)
# A head of foam, a little domed and rounded where it meets the glass.
b.lathe("Foam", [(0.0, 0.1275), (0.0387, 0.1275), (0.0389, 0.139), (0.036, 0.146), (0.027, 0.1495), (0.012, 0.151), (0.0, 0.1513)], sides=28)
beer = b.finish(folder)

# ---- mug of coffee: DrinkMug{Ceramic,Coffee} ----------------------------------------------------
m = Model("DrinkMug")
m.lathe("Ceramic", [(0.0, 0.0), (0.037, 0.0), (0.041, 0.004), (0.043, 0.012), (0.044, 0.098), (0.0435, 0.103),
                    (0.0415, 0.105), (0.0395, 0.103), (0.0388, 0.095), (0.0385, 0.014), (0.034, 0.01), (0.0, 0.01)], sides=28)
pts = []
for i in range(13):
    a = math.radians(-70 + 140 * i / 12)
    pts.append((0.043 + 0.026 * math.cos(a), 0.056 + 0.03 * math.sin(a), 0.0))
m.tube("Ceramic", pts, 0.0065, 10)                               # the handle
m.lathe("Coffee", [(0.0, 0.084), (0.0384, 0.084), (0.0384, 0.087), (0.0, 0.087)], sides=28)
mug = m.finish(folder)

# ---- bottle: DrinkBottle{Glass,Liquid,Label,Cap} ------------------------------------------------
t = Model("DrinkBottle")
t.lathe("Glass", [(0.0, 0.022), (0.026, 0.0), (0.035, 0.002), (0.037, 0.01), (0.037, 0.19), (0.033, 0.212), (0.022, 0.232),
                  (0.0145, 0.25), (0.0135, 0.288), (0.015, 0.292), (0.015, 0.298), (0.0112, 0.298), (0.011, 0.25),
                  (0.019, 0.233), (0.031, 0.211), (0.0345, 0.19), (0.0345, 0.012), (0.026, 0.008), (0.0, 0.028)], sides=24)
t.lathe("Liquid", [(0.0, 0.029), (0.026, 0.009), (0.0341, 0.013), (0.0341, 0.19), (0.0305, 0.208), (0.0, 0.208)], sides=24)
t.lathe("Label", [(0.0374, 0.07), (0.0374, 0.15)], sides=24)
t.lathe("Label", [(0.0145, 0.262), (0.0145, 0.278)], sides=24)  # a neck band
t.lathe("Cap", [(0.0, 0.296), (0.0158, 0.296), (0.0158, 0.316), (0.012, 0.318), (0.0, 0.318)], sides=20)
bottle = t.finish(folder)

if shot:
    made = [(o, (-0.12, 0, 0)) for o in beer] + [(o, (0.0, 0, 0)) for o in mug] + [(o, (0.13, 0, 0)) for o in bottle]
    preview(made, shot, cam_at=(0.05, 0.32, 0.55), cam_look=(0.0, 0.11, 0.0), lens=50)
