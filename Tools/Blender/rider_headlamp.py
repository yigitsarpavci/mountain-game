"""
The headlamp: a tilting housing with two reflectors behind a clear window, its bracket, side clips and button, and the battery
box for the back of the head. Millimetres, +x right, +y up, +z front; written for rider_pack.py.

    blender -b --factory-startup -P rider_headlamp.py -- <work dir>
"""
import bpy, bmesh, json, math, os, sys
from mathutils import Matrix, Vector

WORK = sys.argv[-1]
HOUSING, ACCENT, LENS = 0, 1, 2
out = {}


def keep(name, bm, tag, at=(0, 0, 0), tilt=0.0, bevel=0.0, segments=3):
    """Adds a shape (game axes) to a model, its edges rounded."""
    if bevel: bmesh.ops.bevel(bm, geom=[e for e in bm.edges if e.calc_face_angle(0) > 0.6], offset=bevel, segments=segments, profile=0.6, affect='EDGES')
    bmesh.ops.transform(bm, matrix=Matrix.Translation(at) @ Matrix.Rotation(math.radians(tilt), 4, 'X'), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bmesh.ops.triangulate(bm, faces=bm.faces)
    q = out.setdefault(name, dict(v=[], n=[], uv=[], t=[], tag=[]))
    for f in bm.faces:
        for l in f.loops:
            # Smooth across gentle edges only.
            n = sum((g.normal * g.calc_area() for g in l.vert.link_faces if g.normal.dot(f.normal) > 0.75), Vector())
            if n.length < 1e-9: n = f.normal
            q['t'].append(len(q['v'])); q['v'].append([x / 1000 for x in l.vert.co]); q['n'].append(list(n.normalized())); q['uv'].append([l.vert.co.x / 40, l.vert.co.y / 40])
        q['tag'].append(tag)
    bm.free()


def block(w, h, d, squeeze=1.0):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts: k = squeeze if v.co.z > 0 else 1; v.co = Vector((v.co.x * w * k, v.co.y * h * k, v.co.z * d))
    return bm


def turned(profile, sides=28, axis='Z', wide=1.0):
    """Turned on a lathe: (radius, depth) points, closed by caps where the radius is not zero."""
    bm = bmesh.new(); rings = []
    for r, z in profile:
        rings.append([bm.verts.new((math.cos(a) * r * wide, math.sin(a) * r, z)) for a in (2 * math.pi * i / sides for i in range(sides))])
    for a, b in zip(rings, rings[1:]):
        for i in range(sides): bm.faces.new((a[i], a[(i + 1) % sides], b[(i + 1) % sides], b[i]))
    bm.faces.new(rings[0][::-1]); bm.faces.new(rings[-1])
    if axis == 'X': bmesh.ops.transform(bm, matrix=Matrix.Rotation(math.pi / 2, 4, 'Y'), verts=bm.verts)
    return bm


TILT = 14
tip = lambda x, y, z: Matrix.Rotation(math.radians(TILT), 4, 'X') @ Vector((x, y, z)) + Vector((0, 0, 9))
H = 'Headlamp'
# The plate on the strap and the hinge the lamp tilts on.
keep(H, block(58, 31, 5), HOUSING, (0, 0, 2.5), bevel=2.2)
for s in (-1, 1):
    keep(H, block(5, 15, 13), HOUSING, (s * 26.5, -9, 8), bevel=1.6)
    keep(H, turned([(0.6, -3), (5.2, -3), (5.8, -2.2), (5.8, 2.2), (5.2, 3), (0.6, 3)], 18, 'X'), ACCENT, (s * 29, -9, 11))
    keep(H, block(8, 26, 3.4), HOUSING, (s * 33, 0, 1.4), bevel=1.2, segments=2)         # strap buckles
# The housing, narrowing to the front, with cooling ribs on top and a switch.
keep(H, block(52, 33, 21, 0.93), HOUSING, tip(0, 0, 10), TILT, bevel=5, segments=4)
for i in range(6): keep(H, block(2.2, 2.6, 11), HOUSING, tip(-15 + i * 6, 16.2, 6.5), TILT, bevel=0.7, segments=1)
keep(H, block(11, 3, 7), ACCENT, tip(17, -16.2, 9), TILT, bevel=1.2, segments=2)
# The bezel and the two lamps behind their windows: a wide flood light and a narrow spot.
for x, r in ((-11.0, 10.6), (11.8, 8.6)):
    keep(H, turned([(r - 1.0, 18), (r + 0.9, 18), (r + 1.1, 22.0), (r + 0.4, 23.0), (r - 0.7, 23.0), (r - 1.0, 21.6)], 28), ACCENT, tip(x, 0, 0), TILT)
    keep(H, turned([(r - 0.9, 20.4), (r * 0.72, 21.5), (r * 0.40, 22.2), (0.5, 22.5)], 28), LENS, tip(x, 0, 0), TILT)
# The battery box for the back of the head.
B = 'HeadlampBattery'
keep(B, block(62, 33, 22, 0.9), HOUSING, (0, 0, 11), bevel=5.5, segments=4)
keep(B, block(47, 21, 2.4), ACCENT, (0, 0, 22), bevel=1.0, segments=2)
for s in (-1, 1): keep(B, block(8, 26, 3.4), HOUSING, (s * 34, 0, 1.6), bevel=1.2, segments=2)
for name, q in out.items():
    json.dump(q, open(os.path.join(WORK, 'gear-%s.json' % name), 'w')); print(name, len(q['v']), len(q['tag']))
