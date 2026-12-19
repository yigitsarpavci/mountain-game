"""
Packs what rider_head.py and rider_clothes.py wrote into the small binary files the game reads (ClothesPattern.cs).

    python3 rider_pack.py <work dir> <project>/Assets/Game/Models/Rider/Resources/Rider
"""
import sys, os, json, glob, struct, subprocess
import numpy as np

WORK, OUT = sys.argv[1:3]
NAMES = ["pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head", "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
         "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r", "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r"]


def pack(name, v, n, uv, ao, loose, b, w, t, tag):
    v, n, uv = (np.asarray(x, float) for x in (v, n, uv)); t = np.asarray(t).reshape(-1, 3)
    n = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    w = np.asarray(w, float); w = np.round(w / w.sum(1, keepdims=True) * 255); w[:, 0] += 255 - w.sum(1)
    order = np.argsort(tag, kind='stable'); t, tag = t[order], np.asarray(tag)[order]
    with open(os.path.join(OUT, name + '.bytes'), 'wb') as f:
        f.write(b'RC01' + struct.pack('<ii', len(v), len(t)))
        f.write(np.round(v * 16000).astype('<i2').tobytes()); f.write(np.round(n * 127).astype('i1').tobytes()); f.write(np.round(uv * 8000).astype('<i2').tobytes())
        f.write(np.clip(np.round(np.asarray(ao) * 230), 1, 255).astype('u1').tobytes()); f.write(np.round(np.asarray(loose) * 255).astype('u1').tobytes())
        f.write(np.asarray(b).astype('u1').tobytes()); f.write(w.astype('u1').tobytes()); f.write(t.astype('<u2').tobytes()); f.write(tag.astype('u1').tobytes())
    print(name, len(v), len(t), os.path.getsize(os.path.join(OUT, name + '.bytes')) // 1024, 'KB')


TOP = {n: i for i, n in enumerate(NAMES)}


def follow_trousers(d, who, fit, lo):
    """The skirt of a top lies on the thighs: from the hips down it moves as the trousers under it do, or a bent leg would come through."""
    legs = json.load(open(os.path.join(WORK, 'clothes-%s-Pants-%s%s.json' % (who, fit, lo)))); r = lambda q, k, c: np.array(q[k]).reshape(-1, c)
    v, b, w = r(d, 'v', 3), r(d, 'b', 4), r(d, 'w', 4); lv, lb, lw = r(legs, 'v', 3), r(legs, 'b', 4), r(legs, 'w', 4)
    full = np.zeros((len(v), 20)); np.add.at(full, (np.arange(len(v))[:, None], b), w)
    under = np.zeros((len(lv), 20)); np.add.at(under, (np.arange(len(lv))[:, None], lb), lw)
    body = json.load(open(os.path.join(WORK, 'body-%s.json' % who)))['bones']; hip, pelvis = body['thigh_l']['p'][1], body['pelvis']['p'][1]
    arms = full[:, [TOP[n + s] for n in ('clavicle_', 'upperarm_', 'lowerarm_', 'hand_') for s in 'lr']].sum(1)
    t = np.clip((pelvis + 0.06 - v[:, 1]) / 0.14, 0, 1); t = t * t * (3 - 2 * t) * np.clip(1 - arms * 2, 0, 1)
    for i in np.where(t > 0)[0]:
        g = np.linalg.norm(lv - v[i], axis=1); near = np.argpartition(g, 12)[:12]; k = 1 / (g[near] + 0.01) ** 2
        full[i] = full[i] * (1 - t[i]) + (under[near] * (k / k.sum())[:, None]).sum(0) * t[i]
    idx = np.argsort(-full, 1)[:, :4]
    return idx, np.take_along_axis(full, idx, 1)


def over_the_waist(d):
    """A cropped top must still cover the waistband when its wearer moves: one that does not is let out from the chest down."""
    v = np.array(d['v']).reshape(-1, 3); t = np.array(d['t']).reshape(-1, 3); tag = np.array(d['tag']); b = np.array(d['b']).reshape(-1, 4); w = np.array(d['w'], float).reshape(-1, 4)
    arm = (w * np.isin(b, [TOP[x + s] for x in ('upperarm_', 'lowerarm_', 'hand_') for s in 'lr'])).sum(1); m = np.unique(t[tag == 0]); m = m[(arm[m] < 0.05) & (np.abs(v[m, 0]) < 0.3)]
    a = np.arctan2(v[m, 0], v[m, 2] - np.median(v[m, 2])); hem = max(v[m][np.abs((a - c + np.pi) % (2 * np.pi) - np.pi) < 0.3, 1].min() for c in np.linspace(-np.pi, np.pi, 12, endpoint=False))
    top, want = 1.27, 0.925
    if hem > want:
        k = (top - want) / (top - hem); low = v[:, 1] < top; keep = np.clip(1 - arm * 3, 0, 1)
        v[:, 1] = np.where(low, v[:, 1] + (top - (top - v[:, 1]) * k - v[:, 1]) * keep, v[:, 1]); print('let out', round(hem, 3), 'by', round(k, 2))
    d['v'] = v.ravel().tolist()


def mend_straps(v, b, w, t, tag):
    """The pack's straps were laid on the nearest cloth, which under her arm was the sleeve: those rings are laid on the trunk again."""
    h = np.unique(t[tag == 3])
    if not len(h): return v, b, w
    v, b, w = v.copy(), b.copy(), w.copy(); arm = (w * np.isin(b, [TOP[x + s] for x in ('upperarm_', 'lowerarm_', 'hand_') for s in 'lr'])).sum(1)
    cloth = np.unique(t[tag == 0]); cloth = cloth[(arm[cloth] < 0.05) & (np.abs(v[cloth, 0]) < 0.36)]; trunk = v[cloth]; mz = np.median(trunk[:, 2])
    low = len(h) == 138; n = 9 if low else 36; assert len(h) == (2 * n + (5 if low else 14)) * 6, len(h)
    angle = lambda q: np.arctan2(np.abs(q[..., 0]), q[..., 2] - mz)       # 0 in front, a quarter turn at the side
    for s in (0, 1):
        rings = h[s * n * 6:(s + 1) * n * 6].reshape(n, 6); c = v[rings].mean(1); side = np.sign(c[n // 2, 0])
        under = np.arange(n) > n * 0.55                                  # the part from the chest round under the arm
        bad = under & ((arm[rings].max(1) > 0.05) | (np.abs(c[:, 0]) > 0.24)); wrong = np.where(bad)[0]
        if not len(wrong): continue
        first = wrong[0] - 1; a0, y0 = angle(c[first]), c[first, 1]; a1, y1 = 1.75, min(y0 - 0.03, c[first, 1] - 0.09)
        shape = v[rings[first]] - c[first]
        across = np.linalg.norm(shape[0] - shape[-1])
        centre = []
        for i in range(first + 1, n):
            f = (i - first) / (n - 1 - first); a, y = a0 + (a1 - a0) * f, y0 + (y1 - y0) * f
            near = trunk[(np.abs(trunk[:, 1] - y) < 0.03) & (np.abs(angle(trunk) - a) < 0.16) & (np.sign(trunk[:, 0]) == side)]
            reach = np.quantile(np.hypot(near[:, 0], near[:, 2] - mz), 0.9) if len(near) else np.hypot(c[first, 0], c[first, 2] - mz)
            centre.append((a, y, reach))
        centre = np.array(centre)
        for _ in range(3): centre[1:-1, 2] = centre[:-2, 2] / 4 + centre[1:-1, 2] / 2 + centre[2:, 2] / 4
        prof = [(-0.5, -0.004), (-0.5, 0.008), (-0.42, 0.014), (0.42, 0.014), (0.5, 0.008), (0.5, -0.004)]
        if shape[0, 1] > shape[-1, 1]: prof = [(-u, k) for u, k in prof]
        for i, (a, y, reach) in zip(range(first + 1, n), centre):
            for j, (u, k) in enumerate(prof): v[rings[i, j]] = [side * np.sin(a) * (reach + k), y + u * across, mz + np.cos(a) * (reach + k)]
    # The straps go with the trunk below the shoulder, whatever the arm does.
    for i in h:
        if arm[i] < 0.02 and not b[i].any(): continue
        g = np.linalg.norm(trunk - v[i], axis=1); k = cloth[np.argmin(g)]
        if arm[i] > 0.02 or g.min() < 0.05: b[i], w[i] = b[k], w[k]
    return v, b, w


def calm(v, n, ao, t, tag, bones, bw, rounds=7, boots=None):
    """The solver leaves creases finer than the mesh can show, which draw as torn edges and specks: big folds are kept, those go."""
    _, first, weld = np.unique(v.round(4), axis=0, return_index=True, return_inverse=True); weld = weld.ravel(); p = v[first]; k = len(p); q = weld[t]
    main = np.zeros(k, bool); main[q[tag == 0].ravel()] = True
    e, many = np.unique(np.sort(np.concatenate([q[:, [0, 1]], q[:, [1, 2]], q[:, [2, 0]]]), 1), axis=0, return_counts=True); rim = np.zeros(k, bool); rim[e[many == 1].ravel()] = True
    a, b = e.T      # a hem is smoothed along itself only
    wa = np.where(rim[a] & (many > 1), 0.0, 1.0); wb = np.where(rim[b] & (many > 1), 0.0, 1.0)
    total = np.zeros(k); np.add.at(total, a, wa); np.add.at(total, b, wb); total = np.maximum(total, 1)[:, None]
    def mean(x): m = np.zeros_like(x); np.add.at(m, a, x[b] * wa[:, None]); np.add.at(m, b, x[a] * wb[:, None]); return m / total
    s_ = p.copy()
    for _ in range(4):                      # a point pulled out of the cloth goes back into it
        m = mean(s_); off = np.linalg.norm(s_ - m, axis=1); far = main & (off > 0.016); s_[far] = m[far]
    for _ in range(rounds):
        for f in (0.5, -0.53): s_ = s_ + f * (mean(s_) - s_)
    move = np.where(main[:, None], s_ - p, 0); has = np.where(main)[0]
    for i in np.where(~main)[0]:            # zips, pockets and straps go with the cloth they lie on
        g = np.linalg.norm(p[has] - p[i], axis=1); near = np.argpartition(g, 40)[:40]; w = np.exp(-(g[near] / max(0.02, g[near].min() * 1.5)) ** 2) + 1e-9; move[i] = (move[has[near]] * (w / w.sum())[:, None]).sum(0)
    p = p + move
    if boots is not None:                   # room for the boot's cuff and its spoiler inside the leg
        for knee, foot in boots:
            f = np.clip((p[:, 1] - foot[1]) / (knee[1] - foot[1]), 0, 1)[:, None]; c = foot + (knee - foot) * f; out = (p - c) * [1, 0, 1]; far = np.linalg.norm(out, axis=1)
            near = (np.sign(p[:, 0]) == np.sign(foot[0])) & (far > 0.02); back = np.clip(-out[:, 2] / np.maximum(far, 1e-6), 0, 1)
            need = (0.108 + 0.046 * back) * np.clip((0.46 - p[:, 1]) / 0.10, 0, 1); grow = np.where(near & (far < need), need / np.maximum(far, 1e-6), 1); p = np.where(grow[:, None] > 1, c * [1, 0, 1] + p * [0, 1, 0] + out * grow[:, None], p)
    tri = p[q]; face = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0]); m = np.zeros((k, 3))
    for c in range(3): np.add.at(m, q[:, c], face * (tag == 0)[:, None])
    m /= np.maximum(np.linalg.norm(m, axis=1, keepdims=True), 1e-12); m = m + 0.5 * mean(m); m /= np.maximum(np.linalg.norm(m, axis=1, keepdims=True), 1e-12)
    soft = main[weld] & (np.einsum('ij,ij->i', m[weld], n) > 0.2); n = np.where(soft[:, None], m[weld] * 0.7 + n * 0.3, n)
    shade = np.zeros(k); shade[weld] = ao
    for _ in range(3): shade = 0.5 * shade + 0.5 * mean(shade[:, None])[:, 0]
    # Weights change as evenly as the cloth: one point given to the arm beside one given to the trunk tears at the armpit.
    full = np.zeros((k, 20)); once = np.zeros((len(v), 20)); np.add.at(once, (np.arange(len(v))[:, None], bones), bw); full[weld] = once
    for _ in range(5): full = 0.4 * full + 0.6 * mean(full)
    idx = np.argsort(-full, 1)[:, :4]; bw = np.take_along_axis(full, idx, 1)
    return p[weld], n, shade[weld], idx[weld], bw[weld]


for path in sorted(glob.glob(os.path.join(WORK, 'clothes-*.json'))):
    d = json.load(open(path)); r = lambda k, c: np.array(d[k]).reshape(-1, c); name = os.path.basename(path)[8:-5]; who, piece, fit = name.split('-')[:3]
    if piece != 'Pants': over_the_waist(d)
    b, w = (r('b', 4), r('w', 4)) if piece == 'Pants' else follow_trousers(d, who, fit, '-lo' if name.endswith('-lo') else '')
    joints = json.load(open(os.path.join(WORK, 'body-%s.json' % who)))['bones']; legs_ = [(np.array(joints['calf_' + s_]['p']), np.array(joints['foot_' + s_]['p'])) for s_ in 'lr'] if piece == 'Pants' else None
    body_v = r('v', 3)
    if piece != 'Pants': body_v, b, w = mend_straps(body_v, np.array(b), np.array(w, float), r('t', 3), np.array(d['tag']))
    v, n, ao, b, w = calm(body_v, r('n', 3), np.array(d['ao'], float), r('t', 3), np.array(d['tag']), b, w, boots=legs_)
    pack(name, v, n, r('uv', 2), ao, d['loose'], b, w, d['t'], d['tag'])
for path in sorted(glob.glob(os.path.join(WORK, 'head-*.json'))):
    d = json.load(open(path)); who = os.path.basename(path)[5:-5]
    for key, p in d.items():
        if key == 'eyes':       # the clear cornea over the eyeball draws as a black lid without real transparency: left out
            uv = np.array(p['uv']); t = np.array(p['t']).reshape(-1, 3); clear = (uv[:, 0] > 0.87) & (uv[:, 1] < 0.13)
            t = t[~clear[t].any(1)]; kept, at = np.unique(t, return_inverse=True)
            p = dict(p, t=at.ravel().tolist(), **{c: np.array(p[c])[kept].tolist() for c in ('v', 'n', 'uv', 'w')})
        w = np.array(p['w']); k = len(w); m = len(p['t']) // 3
        b = np.tile([NAMES.index('Head'), NAMES.index('neck_01'), NAMES.index('spine_03'), 0], (k, 1)); w = np.hstack([w, np.zeros((k, 1))])
        i = who.replace('-lo', ''); lo = '-lo' if who.endswith('-lo') else ''
        pack('%s-%s%s' % (i, key, lo), p['v'], p['n'], p['uv'], np.ones(k), np.zeros(k), b, w, p['t'], np.zeros(m, int))

for path in sorted(glob.glob(os.path.join(WORK, 'gear-*.json'))):
    d = json.load(open(path)); rows = np.hstack([np.array(d[k]) for k in ('v', 'n', 'uv')]); rows, at = np.unique(rows.round(4), axis=0, return_inverse=True); k = len(rows)
    pack(os.path.basename(path)[5:-5], rows[:, :3], rows[:, 3:6], rows[:, 6:], np.ones(k), np.zeros(k), np.tile([TOP['Head'], 0, 0, 0], (k, 1)), np.tile([1, 0, 0, 0], (k, 1)), at.ravel()[np.array(d['t'])], d['tag'])

# The painted eyes and hairs were made for a brighter renderer: their dark tones are lifted for the game's.
pictures = os.path.join(OUT, '..', '..', 'Textures')
for who in ('Male', 'Female'):
    for key, power in (('Eyes', 0.75), ('Brows', 0.42), ('Lashes', 0.8)):
        lift = "pow(val/255\\,%g)*255" % power
        if key == 'Brows': lift = "64+val*0.6"      # hair brown, never pure black
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', os.path.join(WORK, 'Rider%s_%s.png' % (key, who)), '-vf', "format=rgba,lutrgb=a='val*%g':r='%s':g='%s':b='%s'" % ({'Eyes': 1, 'Brows': 0.9, 'Lashes': 0.8}[key], lift, lift if key != 'Brows' else lift + '-9', lift if key != 'Brows' else lift + '-16'), os.path.join(pictures, 'Rider%s_%s.png' % (key, who))], check=True)
    name = 'RiderHead_%s' % who
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', os.path.join(WORK, name + '.png'), '-q:v', '2', os.path.join(pictures, name + '.jpg')], check=True)
    for name in ('RiderHead_%s_Normal.png' % who, 'RiderHair_%s.png' % who):
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', os.path.join(WORK, name), '-vf', 'scale=1024:1024:flags=lanczos', os.path.join(pictures, name)], check=True)
