"""Simpler heads for everyone but the player.   blender -b --factory-startup -P rider_head_lod.py -- <work dir>"""
import bpy, json, sys, os
import numpy as np
from mathutils import Vector
from mathutils.kdtree import KDTree

WORK = sys.argv[-1]
for who in ('Male', 'Female'):
    d = json.load(open(os.path.join(WORK, 'head-%s.json' % who))); out = {}
    for key, want in (('skin', 1500), ('eyes', 320), ('brows', 96), ('hair', 800), ('nape', 300)):
        p = d[key]; me = bpy.data.meshes.new(key); tri = [p['t'][i:i + 3] for i in range(0, len(p['t']), 3)]
        # Joined across the uv seams for the reduction, the uv kept by corner.
        at, weld = {}, []
        for v in p['v']: weld.append(at.setdefault(tuple(round(x, 5) for x in v), len(at)))
        keep = [t for t in tri if len({weld[i] for i in t}) == 3]
        me.from_pydata(list(at), [], [[weld[i] for i in t] for t in keep]); u = me.uv_layers.new(name='uv')
        corner = {}
        for t in keep:
            for i in t: corner[(tuple(sorted(weld[j] for j in t)), weld[i])] = p['uv'][i]
        for f in me.polygons:
            k = tuple(sorted(f.vertices))
            for l in f.loop_indices: u.data[l].uv = corner[(k, me.loops[l].vertex_index)]
        o = bpy.data.objects.new(key, me); bpy.context.scene.collection.objects.link(o); bpy.context.view_layer.objects.active = o
        m = o.modifiers.new('d', 'DECIMATE'); m.ratio = min(1, want / len(me.polygons))
        me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get())); me.calc_loop_triangles()
        tree = KDTree(len(p['v'])); [tree.insert(Vector(v), i) for i, v in enumerate(p['v'])]; tree.balance()
        index, q = {}, dict(v=[], n=[], uv=[], w=[], t=[])
        for t in me.loop_triangles:
            for l in t.loops:
                vi = me.loops[l].vertex_index; uv = tuple(round(x, 5) for x in me.uv_layers[0].data[l].uv)
                if (vi, uv) not in index:
                    index[(vi, uv)] = len(q['v']); c = me.vertices[vi].co; n = tree.find(c)[1]
                    q['v'].append(list(c)); q['n'].append(p['n'][n]); q['uv'].append(uv); q['w'].append(p['w'][n])
                q['t'].append(index[(vi, uv)])
        out[key] = q; print(who, key, len(q['v']), len(q['t']) // 3)
    json.dump(out, open(os.path.join(WORK, 'head-%s-lo.json' % who), 'w'))
