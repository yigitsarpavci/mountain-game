# Wind-shaped snow drifts and a trodden footpath with boot prints, for the village.
#
#   /Applications/Blender.app/Contents/MacOS/Blender -b -P Tools/Blender/snow_shapes.py -- <out folder>
#
# SnowDriftA/B/C: a drift one unit in radius and one high (like the old dome it replaces), whose
#   rim flares out to about 1.25 and melts into the ground instead of meeting it at an edge.
# SnowTrail: one metre of trodden snow, 0.9 wide, with boot prints going both ways; laid end to
#   end from a door to the street. Its edges fall to the ground on every side.
import bpy, math, random, sys, os
from mathutils import Vector, noise

folder = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "/tmp"
os.makedirs(folder, exist_ok=True)


def smoothstep(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def make_object(name, verts, faces, uvs):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    uv = mesh.uv_layers.new(name="UVMap")
    for loop in mesh.loops:
        uv.data[loop.index].uv = uvs[loop.vertex_index]
    for poly in mesh.polygons:
        poly.use_smooth = True
    mesh.update()
    mesh.materials.append(bpy.data.materials.get("Snow") or bpy.data.materials.new("Snow"))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def drift(name, seed):
    rnd = random.Random(seed)
    off = Vector((rnd.uniform(0, 50), rnd.uniform(0, 50), rnd.uniform(0, 50)))
    wind = rnd.uniform(0, 2 * math.pi)                # the steep, carved side faces the wind
    # two or three lobes, so the outline is never a circle
    lobes = [(Vector((0, 0)), 1.0, 1.0)]
    for _ in range(rnd.randint(1, 2)):
        a = rnd.uniform(0, 2 * math.pi)
        lobes.append((Vector((math.cos(a), math.sin(a))) * rnd.uniform(0.3, 0.5), rnd.uniform(0.45, 0.65), rnd.uniform(0.55, 0.85)))

    def height(x, y):
        h = 0.0
        for c, r, top in lobes:
            d = (Vector((x, y)) - c).length / r
            if d < 1.0:
                h = max(h, top * (1 - d * d) ** 1.25)
        if h <= 0:
            return 0.0
        a = math.atan2(y, x)
        lean = 1.0 + 0.28 * math.cos(a - wind) * min(1.0, math.hypot(x, y))      # leans away from the wind
        lumps = noise.noise(Vector((x * 1.7, y * 1.7, 0)) + off) * 0.09
        ripples = noise.noise(Vector((x * 6.5, y * 2.5, 1)) + off) * 0.018 * h    # wind-packed sastrugi
        return max(0.0, h * lean + (lumps + ripples) * min(1.0, h * 3))

    rings, around = 11, 28
    verts, uvs, faces = [], [], []
    verts.append((0, 0, height(0, 0)))
    uvs.append((0.5, 0.5))
    for i in range(1, rings + 1):
        t = i / rings
        for k in range(around):
            a = k * 2 * math.pi / around
            wobble = 1.0 + 0.12 * noise.noise(Vector((math.cos(a) * 1.3, math.sin(a) * 1.3, 7)) + off)
            rr = 1.25 * t * wobble
            x, y = math.cos(a) * rr, math.sin(a) * rr
            z = height(x / 1.0, y / 1.0)
            # the skirt: past the body the snow thins to nothing over a quarter metre
            body = 1.0 - smoothstep(0.82, 1.0, t)
            z = z * body + 0.025 * (1.0 - t) * (1 - body)
            if i == rings:
                z = -0.02                                    # tucked just under the ground
            verts.append((x, y, z))
            uvs.append((0.5 + x * 0.4, 0.5 + y * 0.4))
    for k in range(around):
        faces.append((0, 1 + k, 1 + (k + 1) % around))
    for i in range(rings - 1):
        a0, a1 = 1 + i * around, 1 + (i + 1) * around
        for k in range(around):
            k1 = (k + 1) % around
            faces.append((a0 + k, a1 + k, a1 + k1, a0 + k1))
    return make_object(name, verts, faces, uvs)


def trail(name, seed):
    rnd = random.Random(seed)
    length, width, depth = 1.0, 1.0, 0.035
    nx, ny = 44, 26
    # boot prints: (x along the path, y across, heading sign) - two walkers, one each way
    prints = []
    for walker, (lane, way) in enumerate(((-0.14, 1), (0.16, -1))):
        x = rnd.uniform(0.0, 0.1)
        step = 0
        while x < length - 0.25:
            side = 0.08 if step % 2 == 0 else -0.08
            prints.append((x - 0.15, lane + side + rnd.uniform(-0.02, 0.02), way, rnd.uniform(-0.25, 0.25)))
            x += rnd.uniform(0.32, 0.4)
            step += 1

    def boot(px, py, way, turn, x, y):
        """Depth of one boot print (0 outside, 1 at the bottom of the sole)."""
        dx, dy = x - px, y - py
        c, s = math.cos(turn), math.sin(turn)
        u, v = (dx * c + dy * s) * way, -dx * s + dy * c
        if abs(u) > 0.17 or abs(v) > 0.07:
            return 0.0
        sole = (u / 0.15) ** 2 + (v / (0.055 if u > -0.04 else 0.045)) ** 2      # wide toe, narrow heel
        heel_gap = 0.35 if -0.06 < u < -0.03 else 0.0                         # the instep leaves less
        return max(0.0, smoothstep(1.0, 0.55, sole) - heel_gap)

    verts, uvs, faces = [], [], []
    for j in range(ny + 1):
        for i in range(nx + 1):
            x = i / nx * length
            y = (j / ny - 0.5) * width
            edge = smoothstep(0.0, 0.3, 0.5 - abs(y / width)) if 0 < j < ny else 0.0
            # everything repeats each metre, so pieces laid end to end meet without a seam
            ring = math.sin(x / length * 2 * math.pi)
            base = depth * edge * (1.0 + 0.1 * ring * math.cos(y * 7))
            dent = 0.0
            for px, py, way, turn in prints:
                for shift in (-length, 0.0, length):
                    dent = max(dent, boot(px + shift, py, way, turn, x, y))
            # pressed down through the layer, with the displaced snow pushed up a little round it
            z = base * (1.0 - 0.95 * dent) + (0.004 * edge if 0.02 < dent < 0.2 else 0.0)
            z += math.sin(x / length * 2 * math.pi * 7) * math.cos(y * 31) * 0.002 * edge
            if j in (0, ny):
                z = -0.02
            verts.append((x, y, z))
            uvs.append((x, j / ny))
    for j in range(ny):
        for i in range(nx):
            a = j * (nx + 1) + i
            faces.append((a, a + 1, a + nx + 2, a + nx + 1))
    return make_object(name, verts, faces, uvs)


def export(obj, name):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    path = os.path.join(folder, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'},
                             mesh_smooth_type='OFF', axis_forward='-Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
                             add_leaf_bones=False, bake_anim=False)
    print("wrote %s: %d verts" % (path, len(obj.data.vertices)))
    bpy.data.objects.remove(obj, do_unlink=True)


bpy.ops.wm.read_factory_settings(use_empty=True)
for name, seed in (("SnowDriftA", 4), ("SnowDriftB", 9), ("SnowDriftC", 23)):
    export(drift(name, seed), name)
export(trail("SnowTrail", 5), "SnowTrail")
