# Builds the game's three snowy spruces out of drooping needle cards and exports them as FBX.
#
#   /Applications/Blender.app/Contents/MacOS/Blender -b -P Tools/Blender/spruce_tree.py -- <out folder>
#
# Each FBX holds four meshes, one material each, which the map builder stacks as sub-meshes:
#   Bark  - the trunk
#   Cards - drooping boughs, UV-mapped onto spruce_branch.png (u along the bough, v across)
#   Snow  - snow lying on the lower boughs
#   Core  - a dark solid heart, so the sky never shows through the middle of the crown
# Sizes match the old procedural pines (WorldBuilder.MakePineMesh) so colliders still fit.
import bpy, math, random, sys, os
from mathutils import Vector

folder = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "/tmp"
os.makedirs(folder, exist_ok=True)

U0, U1 = 0.019, 0.98          # where the twig starts and ends across the card texture


class Part:
    def __init__(self):
        self.verts, self.faces, self.uvs, self.normals = [], [], [], []

    def add(self, p, uv=(0.0, 0.0), n=None):
        self.verts.append(Vector(p))
        self.uvs.append(uv)
        self.normals.append(n)
        return len(self.verts) - 1


def lerp(a, b, t):
    return a + (b - a) * t


def build(name, girth, tallness, seed, far=False):
    # far: the same tree for a few hundred metres off, with a tenth of the cards. Fewer, wider
    # boughs and a fuller dark heart keep the same outline and colour, so the change is not seen.
    rnd = random.Random(seed * 131 + 17)
    R = lambda a, b: rnd.uniform(a, b)
    bark, cards, snow, core = Part(), Part(), Part(), Part()

    foot = 1.0 * tallness
    crown = 6.9 * tallness
    apex = crown + 0.9 * tallness

    def trunk_radius(z):
        if z < 0.6:
            return lerp(0.34, 0.22, z / 0.6) * girth
        return lerp(0.15, 0.02, min(1.0, (z - 0.6) / (apex - 0.6)) ** 0.7) * girth

    # --- trunk ---------------------------------------------------------------------
    sides = 4 if far else 8
    heights = [0.0, 0.6, crown * 0.5] if far else [0.0, 0.6, crown * 0.5, apex - 0.4]
    rows = []
    for z in heights:
        row = []
        for k in range(sides + 1):          # a seam column, so the UVs wrap
            a = k * 2 * math.pi / sides
            lobe = 1.0 + (0.14 * math.cos(a * 3 + seed) if z == 0.0 else 0.0)
            r = trunk_radius(z) * lobe
            row.append(bark.add((math.cos(a) * r, math.sin(a) * r, z), (k / sides, z / 2.0)))
        rows.append(row)
    for j in range(len(rows) - 1):
        for k in range(sides):
            bark.faces.append((rows[j][k], rows[j][k + 1], rows[j + 1][k + 1], rows[j + 1][k]))

    # --- dark heart ----------------------------------------------------------------
    ring_z = [foot * 0.9, lerp(foot, crown, 0.4), crown * 0.78]
    ring_r = [s * girth for s in ((0.95, 0.55, 0.12) if far else (0.42, 0.2, 0.05))]
    crows = []
    cs = 5 if far else 8
    for z, r in zip(ring_z, ring_r):
        crows.append([core.add((math.cos(k * 2 * math.pi / cs) * r, math.sin(k * 2 * math.pi / cs) * r, z), (0.5, 0.5))
                      for k in range(cs)])
    for j in range(2):
        for k in range(cs):
            core.faces.append((crows[j][k], crows[j][(k + 1) % cs], crows[j + 1][(k + 1) % cs], crows[j + 1][k]))
    top = core.add((0, 0, crown * 0.85), (0.5, 0.5))
    for k in range(cs):
        core.faces.append((crows[2][k], crows[2][(k + 1) % cs], top))
    # underside, so a skier under the branches sees no hole
    bottom = core.add((0, 0, foot * 0.9 - 0.15), (0.5, 0.5))
    for k in range(cs if not far else 0):        # nobody stands under a far tree
        core.faces.append((crows[0][(k + 1) % cs], crows[0][k], bottom))

    # --- boughs --------------------------------------------------------------------
    def bough(h, t, angle, reach, with_snow):
        d = Vector((math.cos(angle), math.sin(angle), 0.0))
        side = Vector((-d.y, d.x, 0.0))
        roll = math.radians(R(-14, 14))
        across = side * math.cos(roll) + Vector((0, 0, 1)) * math.sin(roll)
        droop = reach * lerp(0.55, 0.16, t) * R(0.75, 1.25)
        rise = reach * lerp(0.12, 0.32, t)
        width = reach * (1.25 if far else 0.8) * R(0.9, 1.1)
        start = trunk_radius(h) * 0.6

        def centre(s):
            return d * (start + reach * s) + Vector((0, 0, h + rise * s - droop * s * s))

        steps = (0.0, 0.5, 1.0) if reach > 0.9 and not far else (0.0, 1.0)
        idx = []
        for s in steps:
            c = centre(s)
            u = lerp(U0, U1, s)
            sag = Vector((0, 0, -0.14 * width * s))           # the sides of a frond hang
            out = (c * 0.6 + Vector((0, 0, 1.4))).normalized()  # foliage normals: up and outward
            if far:     # one flat card: its fold is not seen from far off
                row = [cards.add(c - across * width * 0.5 + sag, (u, 0.0), out),
                       cards.add(c + across * width * 0.5 + sag, (u, 1.0), out)]
            else:
                row = [cards.add(c - across * width * 0.5 + sag, (u, 0.0), out),
                       cards.add(c, (u, 0.5), out),
                       cards.add(c + across * width * 0.5 + sag, (u, 1.0), out)]
            idx.append(row)
        for j in range(len(steps) - 1):
            for k in range(len(idx[j]) - 1):
                cards.faces.append((idx[j][k], idx[j + 1][k], idx[j + 1][k + 1], idx[j][k + 1]))

        # Hanging twigs: a second card stood nearly upright along the bough, so the
        # crown has body seen from the side too (Norway spruce "curtains"). From far off the
        # fuller dark heart gives that body instead.
        tilt = math.radians(R(62, 88)) * (1 if rnd.random() < 0.5 else -1)
        upright = side * math.cos(tilt) + Vector((0, 0, 1)) * math.sin(tilt)
        hang = width * 0.42 * R(0.85, 1.15)
        idx = []
        for s in (() if far else steps):
            c = centre(s) + Vector((0, 0, -hang * 0.35 * s))
            u = lerp(U0, U1, s)
            out = (c * 0.8 + Vector((0, 0, 0.6))).normalized()
            idx.append([cards.add(c - upright * hang, (u, 0.0), out),
                        cards.add(c + upright * hang, (u, 1.0), out)])
        for j in range(len(idx) - 1):
            cards.faces.append((idx[j][0], idx[j + 1][0], idx[j + 1][1], idx[j][1]))

        if with_snow:
            # a pillow of snow along the middle of the bough, following its slope
            mid = centre(0.42)
            ahead = (centre(0.7) - centre(0.15))
            length = ahead.length * 0.55 * R(0.8, 1.1)
            ahead.normalize()
            w = width * R(0.22, 0.32)
            thick = R(0.07, 0.12) * (1.0 + reach * 0.05)
            ring = []
            sides_snow = 4 if far else 7
            for k in range(sides_snow):
                a = k * 2 * math.pi / sides_snow + R(-0.15, 0.15)
                p = mid + ahead * math.cos(a) * length + side * math.sin(a) * w + Vector((0, 0, 0.03))
                ring.append(snow.add(p, (0.5, 0.5)))
            c = snow.add(mid + Vector((0, 0, 0.03 + thick)), (0.5, 0.5))
            for k in range(sides_snow):
                snow.faces.append((ring[k], ring[(k + 1) % sides_snow], c))

    whorl_gap = 0.52 * math.sqrt(tallness) * (1.7 if far else 1.0)
    whorls = max(4 if far else 6, int((crown - 0.3 - foot) / whorl_gap))
    turn = R(0, 6.28)
    for w in range(whorls):
        t = w / (whorls - 1)
        h = lerp(foot, crown - 0.3, t) + R(-0.08, 0.08)
        n = 7 if t < 0.45 else (6 if t < 0.7 else (5 if t < 0.88 else 4))
        if far:
            n = 5 if t < 0.5 else (4 if t < 0.8 else 3)
        turn += 2.39996
        base_reach = lerp(1.95, 0.55, t ** 0.85) * girth
        for k in range(n):
            angle = turn + (k + R(-0.2, 0.2)) * 2 * math.pi / n
            bough(h, t, angle, base_reach * R(0.85, 1.12), t < 0.78 and rnd.random() < 0.55)
        # smaller boughs between the whorls fill the gaps
        if t < 0.75 and w < whorls - 1 and not far:
            h2 = h + whorl_gap * 0.5
            for k in range(1):
                angle = turn + 1.2 + R(-0.4, 0.4)
                bough(h2, t + 0.03, angle, base_reach * R(0.55, 0.75), False)

    # the leader: three crossed upright cards up to the tip
    for k in range(2 if far else 3):
        a = k * math.pi / (2 if far else 3) + R(-0.2, 0.2)
        side = Vector((math.cos(a), math.sin(a), 0.0))
        w = 0.42 * girth
        z0, z1 = crown - 0.7 * tallness, apex + 0.1
        idx = []
        for s in (0.0, 1.0):
            z = lerp(z0, z1, s)
            u = lerp(U0, U1, s)
            ww = w * (1.0 - 0.6 * s)
            n = side.cross(Vector((0, 0, 1)))
            idx.append([cards.add(Vector((0, 0, z)) - side * ww, (u, 0.0), n),
                        cards.add(Vector((0, 0, z)), (u, 0.5), n),
                        cards.add(Vector((0, 0, z)) + side * ww, (u, 1.0), n)])
        for j in range(2):
            cards.faces.append((idx[0][j], idx[1][j], idx[1][j + 1], idx[0][j + 1]))

    # --- into Blender objects ------------------------------------------------------
    made = []
    for part, pname in ((bark, "Bark"), (cards, "Cards"), (snow, "Snow"), (core, "Core")):
        mesh = bpy.data.meshes.new(name + pname)
        mesh.from_pydata([tuple(v) for v in part.verts], [], part.faces)
        uv = mesh.uv_layers.new(name="UVMap")
        for loop in mesh.loops:
            uv.data[loop.index].uv = part.uvs[loop.vertex_index]
        mesh.update()
        if pname != "Core":
            for poly in mesh.polygons:
                poly.use_smooth = True
        if pname == "Cards":
            loops = [tuple(part.normals[l.vertex_index]) for l in mesh.loops]
            mesh.normals_split_custom_set(loops)
        mat = bpy.data.materials.get(pname) or bpy.data.materials.new(pname)
        mesh.materials.append(mat)
        obj = bpy.data.objects.new(pname, mesh)
        bpy.context.scene.collection.objects.link(obj)
        made.append(obj)
        print("%s %s: %d verts, %d faces" % (name, pname, len(part.verts), len(part.faces)))
    return made


bpy.ops.wm.read_factory_settings(use_empty=True)
for name, girth, tallness, seed, far in [(n + ("Far" if f else ""), g, t, s, f) for f in (False, True)
                                         for n, g, t, s in (("SpruceTree", 1.0, 1.12, 1), ("SpruceSlim", 0.7, 1.38, 2), ("SpruceBroad", 1.2, 0.9, 3))]:
    objs = build(name, girth, tallness, seed, far)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    path = os.path.join(folder, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'},
                             mesh_smooth_type='OFF', use_mesh_modifiers=False,
                             axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                             bake_space_transform=True, add_leaf_bones=False, bake_anim=False)
    print("wrote", path)
    for o in objs:
        bpy.data.objects.remove(o, do_unlink=True)
