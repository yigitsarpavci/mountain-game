# Decorations for the village chalets.
#
#   /Applications/Blender.app/Contents/MacOS/Blender -b -P Tools/Blender/chalet_parts.py -- <out folder> [preview.png]
#
# Everything is in metres, Blender z up; UVs are planar in metres so tiled textures keep their size.
# SnowEave:      one metre (along x, repeating) of the snow lip at the end of a roof slope. Origin at
#                the end of the roof's snow layer, mid-thickness; +y runs down-slope and out over the
#                edge, where the lip bulges and droops in tongues.
# SnowRidge:     one metre (along x, repeating) of the soft snow crest along a ridge.
# IcicleA/B/C:   a metre-wide clump of icicles hanging from z = 0, rippled and a little bent.
# BalconyBoard:  an Alpine sawn railing board 0.2 wide, 0.64 high, 0.05 thick, centred, with a
#                heart cut through it and scalloped edges that make shapes with its neighbours.
# RafterEnd:     a carved rafter end 0.13 wide, its length along +y (0.62) and its foot at y = 0.
# ChimneyHood / ChimneyHoodSnow: an iron rain hood on four legs, and the snow on it; foot at z = 0.
import bpy, bmesh, math, random, sys, os
from mathutils import Vector, noise

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
folder = args[0] if args else "/tmp"
preview = args[1] if len(args) > 1 else None
os.makedirs(folder, exist_ok=True)


def smoothstep(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def planar_uvs(mesh):
    """Box-projected UVs in metres."""
    uv = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for li in poly.loop_indices:
            p = mesh.vertices[mesh.loops[li].vertex_index].co
            uv.data[li].uv = (p.y, p.z) if ax == 0 else (p.x, p.z) if ax == 1 else (p.x, p.y)


def make_object(name, verts, faces, smooth=True, uvs=None):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.validate()
    if uvs:
        layer = mesh.uv_layers.new(name="UVMap")
        for loop in mesh.loops:
            layer.data[loop.index].uv = uvs[loop.vertex_index]
    else:
        planar_uvs(mesh)
    for poly in mesh.polygons:
        poly.use_smooth = smooth
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def tube(name, sections, closed_ends=True, smooth=True):
    """Skin a list of equal-length closed rings (lists of 3D points)."""
    n = len(sections[0])
    verts, faces = [], []
    for ring in sections:
        verts.extend(ring)
    for i in range(len(sections) - 1):
        a, b = i * n, (i + 1) * n
        for k in range(n):
            k1 = (k + 1) % n
            faces.append((a + k, a + k1, b + k1, b + k))
    if closed_ends:
        for idx, ring in ((0, sections[0]), (len(sections) - 1, sections[-1])):
            c = sum((Vector(p) for p in ring), Vector()) / n
            verts.append(tuple(c))
            ci = len(verts) - 1
            base = idx * n
            for k in range(n):
                k1 = (k + 1) % n
                faces.append((ci, base + k1, base + k) if idx == 0 else (ci, base + k, base + k1))
    obj = make_object(name, verts, faces, smooth)
    fix_normals(obj)
    return obj


def fix_normals(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def periodic(x, seed, terms):
    """A wobble that repeats every metre: sum of a few sines with whole-number frequencies."""
    rnd = random.Random(seed)
    return sum(rnd.uniform(0.4, 1.0) / f * math.sin(2 * math.pi * f * x + rnd.uniform(0, 6.28)) for f in terms)


def snow_eave():
    nx, around = 40, 20
    sections = []
    for i in range(nx + 1):
        x = i / nx
        over = 0.27 + 0.05 * periodic(x, 3, (1, 2, 3))           # how far past the snow layer's end it reaches
        tongue = max(0.0, periodic(x, 8, (3, 4, 5)))               # tongues that sag further
        droop = 0.08 + 0.1 * tongue
        back, top, bottom = -0.38, 0.115 + 0.012 * periodic(x, 5, (2, 5)), -0.11
        ring = []
        for k in range(around):
            a = k / around * 2 * math.pi
            # an egg-shaped section: blunt and fat at the front, thinning back under the roof snow
            cy, cz = (back + over) * 0.5, (top + bottom) * 0.5
            ry, rz = (over - back) * 0.5, (top - bottom) * 0.5
            c, s = math.cos(a), math.sin(a)
            fat = 1.0 + 0.25 * max(0.0, c)
            y = cy + ry * c
            z = cz + rz * s * fat
            # curling down over the edge
            t = smoothstep(0.0, over, y)
            z -= droop * t ** 1.6
            y -= 0.04 * t * t * (1 - s) * 0.5                       # the underside tucks back under the nose
            lump = noise.noise(Vector((x * 6.0, y * 6.0, z * 6.0 + 3))) * 0.018
            ring.append((x, y + lump * c, z + lump * s))
        sections.append(ring)
    return tube("SnowEave", sections)


def snow_ridge():
    nx, across = 40, 22
    sections = []
    for i in range(nx + 1):
        x = i / nx
        crest = 0.27 + 0.04 * periodic(x, 11, (1, 2, 4))
        lean = 0.04 * periodic(x, 13, (1, 3))
        ring = []
        for k in range(across):
            u = k / (across - 1) * 2 - 1                            # -1 .. 1 across the top
            y = u * 0.55 + lean * (1 - u * u)
            z = crest * (1 - abs(u) ** 1.7) ** 0.9 - 0.3 * abs(u) ** 2
            z += noise.noise(Vector((x * 5, u * 2, 9))) * 0.02 * (1 - abs(u))
            ring.append((x, y, z))
        # underneath, flat and hidden in the roof
        ring.append((x, 0.4, -0.4))
        ring.append((x, -0.4, -0.4))
        sections.append(ring)
    return tube("SnowRidge", sections)


def icicles(name, seed):
    rnd = random.Random(seed)
    verts, faces = [], []
    sides = 7

    def spike(px, py, length, thick):
        bend = Vector((rnd.uniform(-0.04, 0.04), rnd.uniform(-0.03, 0.03)))
        rings = max(6, int(length / 0.025))
        phase = rnd.uniform(0, 6.28)
        start = len(verts)
        for r in range(rings):
            t = r / rings
            radius = thick * (1 - t) ** 1.25
            radius *= 1.0 + 0.1 * math.sin(t * length * 90 + phase) * (1 - t)      # frozen drip rings
            cx, cy = px + bend.x * t * t, py + bend.y * t * t
            z = -t * length
            for k in range(sides):
                a = k / sides * 2 * math.pi
                verts.append((cx + math.cos(a) * radius, cy + math.sin(a) * radius, z))
        verts.append((px + bend.x, py + bend.y, -length))
        tip = len(verts) - 1
        for r in range(rings - 1):
            a, b = start + r * sides, start + (r + 1) * sides
            for k in range(sides):
                k1 = (k + 1) % sides
                faces.append((a + k, b + k, b + k1, a + k1))
        last = start + (rings - 1) * sides
        for k in range(sides):
            faces.append((last + k, tip, last + (k + 1) % sides))
        top = start
        verts.append((px, py, 0.01))
        cap = len(verts) - 1
        for k in range(sides):
            faces.append((cap, top + k, top + (k + 1) % sides))

    x = -0.5 + rnd.uniform(0.0, 0.06)
    while x < 0.48:
        big = rnd.random() ** 2.2
        length = 0.06 + big * 0.5
        spike(x, rnd.uniform(-0.03, 0.03), length, 0.012 + length * 0.07)
        # a little one often grows beside a big one
        if length > 0.25 and rnd.random() < 0.6:
            l2 = length * rnd.uniform(0.25, 0.5)
            spike(x + rnd.uniform(0.025, 0.04), rnd.uniform(-0.02, 0.02), l2, 0.008 + l2 * 0.07)
        x += rnd.uniform(0.07, 0.2)
    # the frozen drip line along the gutter that the icicles hang from
    ridge = []
    for i in range(25):
        xx = -0.5 + i / 24
        ring = []
        for k in range(6):
            a = k / 6 * 2 * math.pi
            r = 0.016 + 0.006 * math.sin(xx * 37 + seed)
            ring.append((xx, math.cos(a) * r, math.sin(a) * r * 0.7))
        ridge.append(ring)
    base = len(verts)
    for ring in ridge:
        verts.extend(ring)
    for i in range(24):
        a, b = base + i * 6, base + (i + 1) * 6
        for k in range(6):
            k1 = (k + 1) % 6
            faces.append((a + k, a + k1, b + k1, b + k))
    obj = make_object(name, verts, faces, smooth=True)
    fix_normals(obj)
    return obj


def outline_mesh(name, loops, thick, axis='y'):
    """Extrude 2D outlines (first the outer, then holes; points in the board's plane) to a solid."""
    curve = bpy.data.curves.new(name, 'CURVE')
    curve.dimensions = '2D'
    curve.fill_mode = 'BOTH'
    curve.extrude = thick * 0.5
    curve.resolution_u = 1
    for loop in loops:
        spline = curve.splines.new('POLY')
        spline.points.add(len(loop) - 1)
        for p, (u, v) in zip(spline.points, loop):
            p.co = (u, v, 0, 1)
        spline.use_cyclic_u = True
    obj = bpy.data.objects.new(name, curve)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.ops.object.convert(target='MESH')
    obj = bpy.context.view_layer.objects.active
    # stand it up: the outline was drawn in x-y; turn it so it is in the x-z plane (or y-z)
    for v in obj.data.vertices:
        u, w, d = v.co.x, v.co.y, v.co.z
        v.co = (u, d, w) if axis == 'y' else (d, u, w)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()
    while obj.data.uv_layers:
        obj.data.uv_layers.remove(obj.data.uv_layers[0])
    planar_uvs(obj.data)
    for poly in obj.data.polygons:
        poly.use_smooth = False
    obj.data.update()
    return obj


def balcony_board():
    h, w = 0.64, 0.1
    right = []
    steps = 64
    for i in range(steps + 1):
        t = i / steps
        hw = w
        # a deep round bite in the middle, and two shallow ones: neighbours' bites meet as holes
        for c, r, depth in ((0.5, 0.09, 0.05), (0.18, 0.05, 0.022), (0.82, 0.05, 0.022)):
            d = abs(t - c) * h
            if d < r:
                hw -= depth * math.sqrt(1 - (d / r) ** 2)
        # a pointed top
        if t > 0.92:
            hw *= 1 - smoothstep(0.92, 1.0, t) * 0.55
        right.append((hw, -h * 0.5 + t * h))
    outer = right + [(-x, y) for x, y in reversed(right)]
    heart = []
    for i in range(40):
        a = i / 40 * 2 * math.pi
        hx = 16 * math.sin(a) ** 3
        hy = 13 * math.cos(a) - 5 * math.cos(2 * a) - 2 * math.cos(3 * a) - math.cos(4 * a)
        heart.append((hx * 0.0028, 0.115 + hy * 0.0028))
    drop = [(math.cos(i / 16 * 2 * math.pi) * 0.012, -0.15 + math.sin(i / 16 * 2 * math.pi) * 0.022) for i in range(16)]
    return outline_mesh("BalconyBoard", [outer, heart, drop], 0.05)


def rafter_end():
    # side profile: (y along the rafter, z), drawn in the x-y plane then stood in the y-z plane
    top, bottom, length = 0.075, -0.075, 0.62
    pts = [(0.0, top), (length, top)]
    # the end: a rounded nose curling under, then an ogee and a scallop back along the underside
    for i in range(1, 12):
        a = i / 12 * math.pi
        pts.append((length - 0.04 + math.sin(a) * 0.04, top - 0.04 + math.cos(a) * 0.04 - 0.0))
    pts.append((length - 0.05, 0.0))
    for i in range(1, 10):
        t = i / 10
        pts.append((length - 0.05 - t * 0.12, 0.0 - 0.05 * math.sin(t * math.pi * 0.5) + 0.02 * math.sin(t * math.pi * 2)))
    for i in range(1, 9):
        a = i / 9 * math.pi
        pts.append((length - 0.17 - 0.06 * (1 - math.cos(a)), -0.05 + math.sin(a) * 0.018))
    pts.append((length - 0.32, bottom))
    pts.append((0.0, bottom))
    obj = outline_mesh("RafterEnd", [pts], 0.13, axis='x')
    return obj


def chimney_hood():
    verts, faces = [], []

    def box(c, s):
        b = len(verts)
        for dx in (-1, 1):
            for dy in (-1, 1):
                for dz in (-1, 1):
                    verts.append((c[0] + dx * s[0] * 0.5, c[1] + dy * s[1] * 0.5, c[2] + dz * s[2] * 0.5))
        for f in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            faces.append(tuple(b + i for i in f))

    for x in (-0.3, 0.3):
        for y in (-0.3, 0.3):
            box((x, y, 0.17), (0.06, 0.06, 0.34))
    # a pitched sheet-iron hood with turned-down edges
    span, rise, length, t = 0.5, 0.17, 0.98, 0.025
    for side in (-1, 1):
        b = len(verts)
        for yy in (-length * 0.5, length * 0.5):
            for (x, z) in ((0, 0.34 + rise), (side * span, 0.34)):
                verts.append((x, yy, z + t))
                verts.append((x, yy, z))
        # quad strip: (top0,bot0) at ridge/edge for y- then y+
        tr0, br0, te0, be0, tr1, br1, te1, be1 = range(b, b + 8)
        faces += [(tr0, te0, te1, tr1), (br0, br1, be1, be0), (te0, be0, be1, te1),
                  (tr0, br0, be0, te0), (tr1, te1, be1, br1)]
        box((side * span, 0, 0.34 - 0.03), (0.02, length, 0.06))
    hood = make_object("ChimneyHood", verts, faces, smooth=False)
    fix_normals(hood)

    # snow lying on the hood, thicker on the ridge, rounded over the edges
    nx, across = 18, 20
    sections = []
    for i in range(nx + 1):
        yy = (i / nx - 0.5) * (length - 0.06)
        ring = []
        for k in range(across):
            u = k / (across - 1) * 2 - 1
            x = u * (span + 0.03)
            roof = 0.34 + t + rise * (1 - abs(u))
            depth = 0.06 * (1 - abs(u) ** 3) + 0.02
            depth *= 1 - smoothstep(0.42, 0.5, abs(yy)) * 0.7
            z = roof + depth + noise.noise(Vector((u * 2, yy * 4, 5))) * 0.012
            if abs(u) > 0.94:
                z -= (abs(u) - 0.94) * 1.2
            ring.append((yy, x, z))
        ring.append((yy, span * 0.95, 0.34 + 0.04))
        ring.append((yy, -span * 0.95, 0.34 + 0.04))
        sections.append([(p[1], p[0], p[2]) for p in ring])
    snow = tube("ChimneyHoodSnow", sections)
    return hood, snow


def export(obj, name):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    path = os.path.join(folder, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'},
                             mesh_smooth_type='OFF', axis_forward='-Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
                             add_leaf_bones=False, bake_anim=False)
    print("wrote %s: %d verts" % (path, len(obj.data.vertices)))


bpy.ops.wm.read_factory_settings(use_empty=True)
made = [snow_eave(), snow_ridge(), icicles("IcicleA", 2), icicles("IcicleB", 7), icicles("IcicleC", 19),
        balcony_board(), rafter_end()]
made += list(chimney_hood())
for obj in made:
    export(obj, obj.name)

if preview:
    # lay them out side by side and render a look at them
    colours = {"Snow": (0.9, 0.93, 0.97, 1), "Ice": (0.7, 0.85, 1.0, 1), "Wood": (0.5, 0.32, 0.17, 1), "Iron": (0.06, 0.06, 0.07, 1)}
    mats = {}
    for k, c in colours.items():
        m = bpy.data.materials.new(k)
        m.use_nodes = True
        bsdf = m.node_tree.nodes["Principled BSDF"]
        bsdf.inputs["Base Color"].default_value = c
        bsdf.inputs["Roughness"].default_value = 0.15 if k == "Ice" else 0.6
        mats[k] = m
    kind = {"SnowEave": "Snow", "SnowRidge": "Snow", "ChimneyHoodSnow": "Snow", "IcicleA": "Ice", "IcicleB": "Ice",
            "IcicleC": "Ice", "BalconyBoard": "Wood", "RafterEnd": "Wood", "ChimneyHood": "Iron"}
    spots = {"SnowEave": (-0.5, 0, 1.6), "SnowRidge": (0.9, 0, 1.6), "IcicleA": (-0.6, 0, 0.9), "IcicleB": (0.6, 0, 0.9),
             "IcicleC": (1.8, 0, 0.9), "BalconyBoard": (-1.6, 0, 0.4), "RafterEnd": (-1.9, 0, 1.5),
             "ChimneyHood": (2.4, 0.3, 1.2), "ChimneyHoodSnow": (2.4, 0.3, 1.2)}
    for obj in made:
        obj.data.materials.append(mats[kind[obj.name]])
        obj.location = spots[obj.name]
    for x in (-1.4, -1.2, -1.0):
        b = bpy.data.objects.new("Board", bpy.data.objects["BalconyBoard"].data)
        bpy.context.scene.collection.objects.link(b)
        b.location = (x, 0, 0.4)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 64
    scene.render.resolution_x, scene.render.resolution_y = 1600, 900
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.35, 0.42, 0.55, 1)
    scene.world = world
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN'))
    sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(50), 0, math.radians(30))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.location = (0.3, -5.2, 3.4)
    cam.rotation_euler = (math.radians(70), 0, math.radians(-6))
    cam.data.lens = 34
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.filepath = preview
    bpy.ops.render.render(write_still=True)
