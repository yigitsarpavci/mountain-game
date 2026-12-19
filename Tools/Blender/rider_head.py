"""
The riders' heads, from the MakeHuman base mesh, shapes and skins (all CC0): shaped, scaled and set on the game's skeleton.

    python3 rider_head.py <mpfb2 data dir> <unpacked system assets dir> <dir with body-Male.json / body-Female.json> <out dir>

Writes head-<who>.json (parts skin, eyes, lashes, brows, in the game's body space: +x right, +y up, +z front) and the textures.
"""
import sys, os, gzip, json, subprocess
import numpy as np

DATA, PACK, BODY, OUT = sys.argv[1:5]

E = 'expression/units/caucasian/'
# A face one is glad to meet: full cheeks, a rested eye, the corners of the mouth up and the brows relaxed.
KIND = {E + 'mouth-corner-puller': 0.34, E + 'eyebrows-left-inner-up': 0.22, E + 'eyebrows-right-inner-up': 0.22, E + 'eyebrows-left-extern-up': 0.12, E + 'eyebrows-right-extern-up': 0.12,
        E + 'eye-left-slit': 0.16, E + 'eye-right-slit': 0.16, 'cheek/l-cheek-volume-incr': 0.4, 'cheek/r-cheek-volume-incr': 0.4, 'eyes/l-eye-bag-decr': 0.6, 'eyes/r-eye-bag-decr': 0.6}
LOOK = {
    'Male': dict(
        targets={'macrodetails/caucasian-male-young': 1.0,
                 'macrodetails/universal-male-young-averagemuscle-averageweight': 0.7,
                 'macrodetails/universal-male-young-maxmuscle-averageweight': 0.3,
                 'head/head-oval': 0.3, 'head/head-age-decr': 0.35, 'head/head-scale-vert-decr': 0.12, 'chin/chin-width-incr': 0.25, 'chin/chin-prominent-incr': 0.1,
                 'cheek/l-cheek-bones-incr': 0.2, 'cheek/r-cheek-bones-incr': 0.2, 'forehead/forehead-trans-backward': 0.15,
                 'nose/nose-width2-decr': 0.15, 'mouth/mouth-scale-horiz-incr': 0.25, 'mouth/mouth-lowerlip-volume-incr': 0.2,
                 'eyes/l-eye-scale-incr': 0.18, 'eyes/r-eye-scale-incr': 0.18, **KIND},
        skin='skins/young_caucasian_male/young_lightskinned_male_diffuse.png', hair='short02', hairtone=(1.15, 0.98, 0.84),
        eye='eyes/materials/brown_eye.png', brow='eyebrow012', lash='eyelashes01', tall=1.81),
    'Female': dict(
        targets={'macrodetails/caucasian-female-young': 0.8, 'macrodetails/asian-female-young': 0.2,
                 'macrodetails/universal-female-young-averagemuscle-averageweight': 1.0,
                 'head/head-oval': 0.45, 'head/head-age-decr': 0.3, 'head/head-scale-vert-decr': 0.15, 'cheek/l-cheek-bones-incr': 0.2, 'cheek/r-cheek-bones-incr': 0.2,
                 'mouth/mouth-lowerlip-volume-incr': 0.4, 'mouth/mouth-upperlip-volume-incr': 0.3, 'nose/nose-scale-horiz-decr': 0.3, 'nose/nose-scale-vert-decr': 0.2,
                 'nose/nose-point-up': 0.25, 'eyes/l-eye-scale-incr': 0.3, 'eyes/r-eye-scale-incr': 0.3, **KIND},
        skin='skins/young_caucasian_female2/young_lightskinned_female_diffuse2.png', hair='long01', hairtone=(1.45, 1.15, 0.9),
        eye='eyes/materials/brownlight_eye.png', brow='eyebrow010', lash='eyelashes01', tall=1.767),
}


def obj(path):
    v, vt, faces, group = [], [], [], ''
    for line in open(path):
        p = line.split()
        if not p: continue
        if p[0] == 'v': v.append([float(x) for x in p[1:4]])
        elif p[0] == 'vt': vt.append([float(x) for x in p[1:3]])
        elif p[0] == 'g': group = p[1]
        elif p[0] == 'f': faces.append((group, [tuple(int(x) - 1 if x else -1 for x in (c.split('/') + [''])[:2]) for c in p[1:]]))
    return np.array(v), np.array(vt), faces


def target(v, name, amount):
    path = os.path.join(DATA, 'targets', name + '.target.gz')
    if not os.path.exists(path): print('no', name); return
    with gzip.open(path, 'rt') as f:
        for line in f:
            if line.startswith('#') or not line.strip(): continue
            i, x, y, z = line.split()[:4]
            v[int(i)] += amount * np.array([float(x), float(y), float(z)])


def fitted(folder, base):
    """A worn piece (.mhclo) laid on the shaped base mesh."""
    name = os.path.basename(folder)
    scale, rows, reading = [1, 1, 1], [], False
    for line in open(os.path.join(folder, name + '.mhclo')):
        p = line.split()
        if not p or p[0].startswith('#'): continue
        if p[0] in ('x_scale', 'y_scale', 'z_scale'):
            a, b, d = int(p[1]), int(p[2]), float(p[3]); k = 'xyz'.index(p[0][0])
            scale[k] = abs(base[a][k] - base[b][k]) / d
        elif p[0] == 'verts': reading = True
        elif reading:
            try: rows.append([float(x) for x in p])
            except ValueError: reading = not rows      # the material may be named between the heading and the rows
    out = []
    for r in rows:
        if len(r) == 1: out.append(base[int(r[0])])
        else: out.append(sum(base[int(r[k])] * r[3 + k] for k in range(3)) + np.array(r[6:9]) * scale)
    _, vt, faces = obj(os.path.join(folder, name + '.obj'))
    return np.array(out), vt, faces


def mesh(v, vt, faces):
    """Triangles with one vertex per (position, uv) pair; normals smooth across uv seams."""
    n = np.zeros_like(v)
    tri = []
    for f in faces:
        for k in range(1, len(f) - 1): tri.append((f[0], f[k], f[k + 1]))
    for t in tri:
        a, b, c = (v[x[0]] for x in t)
        m = np.cross(b - a, c - a)
        for x in t: n[x[0]] += m
    n /= np.maximum(np.linalg.norm(n, axis=1), 1e-12)[:, None]
    index, pairs, out = {}, [], []
    for t in tri:
        for x in t:
            if x not in index: index[x] = len(pairs); pairs.append(x)
            out.append(index[x])
    at = np.array([p[0] for p in pairs])
    return dict(v=v[at], n=n[at], uv=np.array([vt[p[1]] for p in pairs]), t=out, at=at)


def image(path, w=None, h=None, crop=None):
    vf = []
    if crop: vf.append('crop=%d:%d:%d:%d' % crop)
    if w: vf.append('scale=%d:%d:flags=lanczos' % (w, h))
    size = subprocess.check_output(['ffprobe', '-v', 'error', '-show_entries', 'stream=width,height', '-of', 'csv=p=0', path], text=True).split(',')
    ww, hh = (w, h) if w else (crop[0], crop[1]) if crop else (int(size[0]), int(size[1]))
    raw = subprocess.check_output(['ffmpeg', '-v', 'error', '-i', path] + (['-vf', ','.join(vf)] if vf else []) + ['-f', 'rawvideo', '-pix_fmt', 'rgba', '-'])
    return np.frombuffer(raw, np.uint8).reshape(hh, ww, 4).astype(np.float32) / 255


def save(path, a):
    a = np.clip(a * 255 + 0.5, 0, 255).astype(np.uint8)
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'rgba' if a.shape[2] == 4 else 'rgb24', '-s', '%dx%d' % (a.shape[1], a.shape[0]), '-i', '-', '-frames:v', '1', path], input=a.tobytes(), check=True)


def up(a, n):
    """A small map drawn out smoothly to n pixels."""
    t = np.clip((np.arange(n) + 0.5) * a.shape[0] / n - 0.5, 0, a.shape[0] - 1)
    i = np.minimum(t.astype(int), a.shape[0] - 2); f = (t - i)[:, None]; f = f * f * (3 - 2 * f)
    a = a[i] * (1 - f) + a[i + 1] * f
    a = a.T
    a = a[i] * (1 - f) + a[i + 1] * f
    return a.T


def blur(a, r):
    k = np.exp(-0.5 * (np.arange(-3 * r, 3 * r + 1) / r) ** 2); k /= k.sum()
    for ax in (0, 1):
        pad = [(0, 0)] * a.ndim; pad[ax] = (3 * r, 3 * r)
        a = np.apply_along_axis(lambda m: np.convolve(m, k, 'valid'), ax, np.pad(a, pad, 'edge'))
    return a


for who, look in LOOK.items():
    base, vt, faces = obj(os.path.join(DATA, '3dobjs', 'base.obj'))
    for name, amount in look['targets'].items(): target(base, name, amount)
    body = [f for g, f in faces if g == 'body']
    used = np.unique([c[0] for f in body for c in f])
    tall = np.ptp(base[used][:, 1])
    scale = look['tall'] / tall
    game = json.load(open(os.path.join(BODY, 'body-%s.json' % who)))
    eyes_game = np.array(game['parts']['Eyes']['v'])
    eye_mid = (eyes_game.min(0) + eyes_game.max(0)) / 2
    ev, evt, ef = fitted(os.path.join(PACK, 'eyes', 'high-poly'), base)
    mid = (ev.min(0) + ev.max(0)) / 2

    def place(v):
        # Seen from the front the base mesh's left is +x, the game's is -x: the mirror is made good by a turn of the triangles.
        q = (v - mid) * scale
        q = q * [-1, 1, 1]
        return q + eye_mid

    bones = {k: np.array(b['p']) for k, b in game['bones'].items()}
    neck, head = bones['neck_01'], bones['Head']
    all_placed = place(base)
    low = neck[1] - 0.075

    def weights(p):
        # The jaw and skull turn with the head; down the neck it passes to the neck bone, and at its foot to the chest.
        back = np.clip((head[2] + 0.03 - p[:, 2]) / 0.09, 0, 1)         # the nape hands over higher than the throat
        t = np.clip((p[:, 1] - (head[1] - 0.035 + 0.02 * back)) / 0.07, 0, 1); t = t * t * (3 - 2 * t)
        chin = np.clip((p[:, 2] - (head[2] + 0.045)) / 0.03, 0, 1) * np.clip((p[:, 1] - (head[1] - 0.04)) / 0.02, 0, 1)
        t = np.maximum(t, chin)
        s = np.clip((p[:, 1] - (neck[1] - 0.06)) / 0.06, 0, 1); s = s * s * (3 - 2 * s)
        return np.stack([t, (1 - t) * s, (1 - t) * (1 - s)], 1)

    def part(v, vt, faces, uvmap=None):
        faces = [[tuple(c) for c in reversed(f)] for f in faces]
        m = mesh(v, vt, faces)
        uv = m['uv'] if uvmap is None else uvmap(m['uv'])
        w = weights(m['v'])
        return dict(v=m['v'].round(5).tolist(), n=m['n'].round(4).tolist(), uv=uv.round(5).tolist(), t=m['t'], w=w.round(4).tolist())

    # Skin: everything above the collar; below it only as much chest as a wide neckline shows.
    keep = [f for f in body if min(all_placed[c[0]][1] for c in f) > low and max(abs(all_placed[c[0]][0]) for c in f) < 0.13]
    # Not the inside of the mouth: its faces sit in corners of their own in the texture.
    def outside(u, w): return (u > 0.63 and 0.145 < w < 0.825) or w > 0.8
    keep = [f for f in keep if all(outside(*vt[c[1]]) for c in f)]
    parts = {'skin': part(all_placed, vt, keep)}
    parts['eyes'] = part(place(ev), evt, [f for _, f in ef])
    for key, folder in (('brows', 'eyebrows/' + look['brow']), ('lashes', 'eyelashes/' + look['lash'])):
        v, t, f = fitted(os.path.join(PACK, folder), base)
        parts[key] = part(place(v), t, [x for _, x in f])
    v, t, f = fitted(os.path.join(PACK, 'hair', look['hair']), base)
    parts['hair'] = part(place(v), t, [x for _, x in f])
    for key, p in parts.items():
        a = np.array(p['v']); print(who, key, len(a), 'verts', len(p['t']) // 3, 'tris', a.min(0).round(3), a.max(0).round(3))
    json.dump(parts, open(os.path.join(OUT, 'head-%s.json' % who), 'w'))

    # Textures: the head's part of the skin, its pores as a normal map, and how it shines.
    path = os.path.join(PACK, look['skin'])
    skin = image(path, 2048, 2048)[:, :, :3]
    tone = skin @ np.array([0.3, 0.59, 0.11], np.float32)
    fine = tone - blur(tone, 5)
    fine = np.clip(fine, -0.12, 0.12)
    gy, gx = np.gradient(fine)
    # Out in the cold and the sun: warmer than the studio's skin, flushed on nose, cheeks and ears; a shadow of beard on him.
    P = np.array(parts['skin']['v']) - eye_mid; UV = np.array(parts['skin']['uv'])
    x, y, z = np.abs(P[:, 0]), P[:, 1], P[:, 2]
    g = lambda d, w: np.exp(-(d / w) ** 2)
    flush = np.maximum(g(np.sqrt((x - 0.045) ** 2 + (y + 0.035) ** 2), 0.022) * (z > 0), g(np.sqrt(x ** 2 + (y + 0.032) ** 2), 0.016) * (z > 0.02))
    flush = np.maximum(flush, 0.8 * (x > 0.072) * (np.abs(y + 0.02) < 0.04))
    beard = np.clip((-0.052 - y - 0.25 * np.clip(x - 0.03, 0, 1) + 0.9 * np.clip(x - 0.05, 0, 1)) / 0.012, 0, 1) * np.clip((z + 0.062) / 0.02, 0, 1) * np.clip((y + 0.145) / 0.03, 0, 1)
    lips = g(np.sqrt((x / 1.9) ** 2 + (y + 0.070) ** 2), 0.0095) * (z > 0.01)
    beard *= 1 - np.clip(lips * 1.6, 0, 1)
    m = 256
    grid = np.stack(np.meshgrid((np.arange(m) + 0.5) / m, 1 - (np.arange(m) + 0.5) / m), 2).reshape(-1, 2)
    maps = []
    for i in range(0, len(grid), 4096):
        d = ((grid[i:i + 4096, None] - UV[None]) ** 2).sum(2)
        w = 1 / (d + 2e-6) ** 2
        maps.append((w @ np.stack([flush, beard], 1)) / w.sum(1, keepdims=True))
    maps = np.concatenate(maps).reshape(m, m, 2).astype(np.float32)
    big = np.stack([np.array(up(maps[:, :, k], 2048)) for k in range(2)], 2)
    # The photographs have the lids and sockets dark, as if made up or sleepless: evened out.
    socket = np.exp(-(((x - 0.032) / 0.026) ** 2 + ((y - 0.002) / 0.020) ** 2)) * (z > -0.03)
    sock = np.concatenate([(lambda w: (w @ socket) / w.sum(1))(1 / (((grid[i:i + 4096, None] - UV[None]) ** 2).sum(2) + 2e-6) ** 2) for i in range(0, len(grid), 4096)]).reshape(m, m).astype(np.float32)
    sock = np.array(up(sock, 2048))[:, :, None]
    cheek = np.median(skin[(big[:, :, 0] < 0.2) & (sock[:, :, 0] > 0.12) & (sock[:, :, 0] < 0.3)], 0)
    lift = np.maximum(skin, skin ** 0.55 * cheek ** 0.45)
    skin = skin * (1 - 0.8 * sock) + lift * 0.8 * sock
    skin = skin ** 1.06 * np.array([1.03, 0.965, 0.89], np.float32)
    skin = skin * (1 - big[:, :, :1] * 0.5 * np.array([0.04, 0.30, 0.24], np.float32))
    if who == 'Male':
        grain = np.random.default_rng(3).random((2048, 2048)).astype(np.float32); grain = np.clip((blur(grain, 1) - 0.5) * 5 + 0.5, 0, 1)
        skin = skin * (1 - big[:, :, 1:] * (0.05 + 0.13 * grain[:, :, None]) * np.array([0.85, 0.95, 0.95], np.float32))
    k = 9.0
    nrm = np.stack([-gx * k, gy * k, np.ones_like(gx)], 2); nrm /= np.linalg.norm(nrm, axis=2, keepdims=True)
    save(os.path.join(OUT, 'RiderHead_%s.png' % who), skin)
    save(os.path.join(OUT, 'RiderHead_%s_Normal.png' % who), nrm * 0.5 + 0.5)
    save(os.path.join(OUT, 'RiderEyes_%s.png' % who), image(os.path.join(PACK, look['eye']), 512, 512))
    for key, folder in (('Brows', 'eyebrows/' + look['brow']), ('Lashes', 'eyelashes/' + look['lash'])):
        save(os.path.join(OUT, 'Rider%s_%s.png' % (key, who)), image(os.path.join(PACK, folder, os.path.basename(folder) + '.png'), 512, 512))
    h = image(os.path.join(PACK, 'hair', look['hair'], look['hair'] + '_diffuse.png'), 1024, 1024); h[:, :, :3] *= np.array(look['hairtone'], np.float32)
    save(os.path.join(OUT, 'RiderHair_%s.png' % who), h)
    subprocess.run([sys.executable if 'python' in sys.executable else 'python3', os.path.join(os.path.dirname(os.path.abspath(__file__)), 'pad_texture.py'), os.path.join(OUT, 'RiderHair_%s.png' % who)], check=True)
