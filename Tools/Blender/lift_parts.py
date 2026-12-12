# Lift parts for LiftBuilder.cs, modelled in the carrier's own space (Unity axes; origin at the rope grip).
#
#   /Applications/Blender.app/Contents/MacOS/Blender -b -P Tools/Blender/lift_parts.py -- <out folder> [preview.png]
#
# LiftChair{Seat,Paint,Steel,Dark}: a four-seat chair body (the bar and ski rack stay in the builder).
#   Feet 4 m under the rope, seat top 3.55 m under it; the passenger faces +z.
# LiftCabin{Paint,Glass,Dark}: a gondola body; its two side walls are the sliding doors (in the builder).
# LiftSheave{Dark,Steel}: one sheave train under a tower's crossarm, around one rope; z along the rope.
# LiftBullwheel{Dark}: the big wheel at a terminal, 4.94 m across, centred.
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
from kit import Model, preview, args

folder, shot = args()
bpy.ops.wm.read_factory_settings(use_empty=True)
made = []

# ---- chair -------------------------------------------------------------------------------------
feet = -4.0
seat = feet + 0.45
m = Model("LiftChair")
lean = -9.0                                  # backrest leans back
for i in range(4):
    x = -0.85 + i * 0.5667
    # padded seat and back cushions, one per passenger, with a small gap between
    m.box("Seat", (x, seat + 0.015, -0.23), (0.55, 0.11, 0.5), bevel=0.045, segments=3)
    m.box("Seat", (x, seat + 0.45, -0.465), (0.55, 0.58, 0.1), rot=(lean, 0, 0), bevel=0.04, segments=3)
# the moulded shell behind the back and under the seat
m.box("Paint", (0, seat + 0.44, -0.535), (2.34, 0.68, 0.05), rot=(lean, 0, 0), bevel=0.02)
m.box("Paint", (0, seat - 0.065, -0.23), (2.34, 0.05, 0.54), bevel=0.02)
# hanger: from the grip, back and down in a smooth curve to the top of the frame
hang = [(0, -0.12, -0.02), (0, -0.3, -0.36), (0, -0.62, -0.55), (0, seat + 1.3, -0.58)]
m.tube("Steel", hang, 0.055, 12)
# the frame: a rail across the top of the back, posts, armrests and the seat's side rails
top = seat + 1.28
m.tube("Steel", [(-1.18, top, -0.58), (1.18, top, -0.58)], 0.04)
for x in (-1.16, 0.0, 1.16):
    m.cyl("Steel", (x, seat - 0.07, -0.58), (x, top, -0.58), 0.028, 8)
for s in (-1.0, 1.0):
    x = s * 1.19
    m.tube("Steel", [(x, seat - 0.07, -0.56), (x, seat + 0.25, -0.56), (x, seat + 0.25, 0.1), (x, seat + 0.05, 0.2), (x, seat - 0.07, 0.02)], 0.026, 8)
    m.box("Dark", (x, seat + 0.27, -0.2), (0.07, 0.035, 0.46), bevel=0.012)        # rubber armrest pad
    m.cyl("Steel", (x, seat - 0.08, -0.56), (x, seat - 0.08, 0.02), 0.024, 8)
m.cyl("Steel", (-1.18, seat - 0.08, -0.04), (1.18, seat - 0.08, -0.04), 0.022, 8)
# the detachable grip on the rope, with its housing
m.box("Dark", (0, -0.08, -0.08), (0.2, 0.22, 0.6), bevel=0.05)
m.cyl("Dark", (-0.13, -0.05, 0.12), (0.13, -0.05, 0.12), 0.06, 12)                  # guide roller
m.cyl("Dark", (-0.13, -0.05, -0.28), (0.13, -0.05, -0.28), 0.06, 12)
made += [(o, (-3.0, 4.2, 0)) for o in m.finish(folder)]

# ---- gondola cabin -----------------------------------------------------------------------------
floor = -4.0
m = Model("LiftCabin")
bow = 0.08
for s in (-1.0, 1.0):
    # front and back walls bow outward, and lean out a little toward the window line
    def wall(x, y, s=s):
        swell = 0.05 * math.sin(min(1.0, max(0.0, (y - floor) / 2.3)) * math.pi)
        return s * (1.0 + bow * (1 - (x / 1.0) ** 2) + swell)
    m.sheet("Paint", -0.95, 0.95, floor, floor + 0.74, wall, 0.06, nx=14, ny=3)
    m.sheet("Glass", -0.95, 0.95, floor + 0.74, floor + 2.16, lambda x, y, w=wall: w(x, y) * 0.995, 0.025, nx=14, ny=4)
    m.sheet("Paint", -0.95, 0.95, floor + 2.16, floor + 2.3, wall, 0.06, nx=14, ny=1)
    m.sheet("Dark", -0.95, 0.95, floor + 0.74, floor + 0.8, lambda x, y, w=wall: w(x, y) * 1.012, 0.04, nx=14, ny=1)   # sill rail
    for x in (-1.0, 1.0):
        m.cyl("Dark", (x, floor - 0.02, s), (x, floor + 2.28, s), 0.075, 12)               # rounded corner posts
# floor pan with a rounded skirt underneath
m.box("Dark", (0, floor - 0.06, 0), (2.06, 0.12, 2.12), bevel=0.05)
m.box("Paint", (0, floor - 0.17, 0), (1.9, 0.12, 1.95), bevel=0.06, segments=3)
# roof: a rim, then a low dome, with a fairing round the hanger
m.box("Paint", (0, floor + 2.33, 0), (2.18, 0.16, 2.26), bevel=0.07, segments=3)
m.sphere("Paint", (0, floor + 2.38, 0), 1.0, 20, scale=(1.04, 0.2, 1.08))
m.box("Dark", (0, floor + 2.6, 0), (0.34, 0.14, 0.7), bevel=0.05)
# the hanger arm from the grip down to the roof, and the grip
m.tube("Steel", [(0, -0.1, 0.0), (0, -0.35, 0.22), (0, -0.9, 0.25), (0, floor + 2.55, 0.05)], 0.07, 12)
m.box("Dark", (0, -0.08, 0), (0.22, 0.22, 0.56), bevel=0.05)
made += [(o, (3.2, 4.2, 0)) for o in m.finish(folder)]

# ---- sheave train ------------------------------------------------------------------------------
m = Model("LiftSheave")
plate = [(-1.05, -0.12), (-1.0, -0.15), (1.0, -0.15), (1.05, -0.12), (1.05, 0.05), (0.85, 0.09), (-0.85, 0.09), (-1.05, 0.05)]
for lateral in (-1.0, 1.0):
    # outline drawn in (z, y), stood up so it lies along the rope
    m.profile("Dark", [(-z, y) for z, y in plate], 0.03, at=(lateral * 0.2, -0.03, 0), rot=(0, 90, 0))
    m.cyl("Steel", (lateral * 0.2, 0.06, 0), (lateral * 0.2, 0.3, 0), 0.04, 8)
    for along in (-0.75, -0.25, 0.25, 0.75):
        x = lateral * 0.12
        # a sheave with a grooved rim and a rubber liner, axle across the rope
        m.lathe("Steel", [(0.05, -0.02), (0.16, -0.02), (0.17, -0.012), (0.15, 0.0), (0.17, 0.012), (0.16, 0.02), (0.05, 0.02), (0.05, -0.02)],
                at=(x, -0.13, along), rot=(0, 0, 90), sides=18)
        m.cyl("Dark", (lateral * 0.06, -0.13, along), (lateral * 0.215, -0.13, along), 0.03, 8)
m.box("Steel", (0, 0.3, 0), (0.5, 0.06, 0.24), bevel=0.01)
made += [(o, (0, 1.2, 4.0)) for o in m.finish(folder)]

# ---- bullwheel ---------------------------------------------------------------------------------
m = Model("LiftBullwheel")
R = 2.6 * 0.95
m.lathe("Dark", [(R - 0.12, -0.06), (R, -0.06), (R + 0.02, -0.035), (R - 0.03, 0.0), (R + 0.02, 0.035), (R, 0.06), (R - 0.12, 0.06), (R - 0.12, -0.06)], sides=48)
m.lathe("Dark", [(0.0, -0.18), (0.32, -0.18), (0.32, 0.18), (0.0, 0.18)], sides=20)
for i in range(8):
    a = i * math.pi / 4
    c, s = math.cos(a), math.sin(a)
    m.box("Dark", (c * R * 0.52, 0, s * R * 0.52), (R * 0.95, 0.06, 0.1), rot=(0, -math.degrees(a), 0))
made += [(o, (0, 0.5, -4.0)) for o in m.finish(folder)]

if shot:
    preview(made, shot, cam_at=(7.5, 3.5, 8.5), cam_look=(0, 1.0, 0), lens=30)
