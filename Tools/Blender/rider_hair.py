"""
The riders' hair, bare-headed and under a hat: what a helmet, a beanie or the goggles cover lies flat on the skull, the rest hangs out below.

    python3 rider_hair.py <work dir>        (head-<who>.json of rider_head.py, gear.json: the headwear as the game sets it, from the middle of the head)

Adds the part 'nape' (hair as it shows under any hat) to head-<who>.json.
"""
import sys, os, json
import numpy as np

WORK = sys.argv[1]
TIPS = -0.185
gear = json.load(open(os.path.join(WORK, 'gear.json')))


def rays(origin, d, tri):
    """Nearest and farthest crossing of each direction with the triangles (inf / 0 where there is none)."""
    a, e1, e2 = tri[:, 0] - origin, tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0]
    near, far = np.full(len(d), np.inf), np.zeros(len(d))
    q = np.cross(-a, e1); h = (e2 * q).sum(1)
    for s in range(0, len(d), 400):
        k = d[s:s + 400]; p = np.cross(k[:, None], e2[None]); det = (e1[None] * p).sum(2)
        with np.errstate(all='ignore'):
            u = (-a[None] * p).sum(2) / det; v = (k @ q.T) / det; t = h[None] / det
            hit = (np.abs(det) > 1e-14) & (u > -1e-3) & (v > -1e-3) & (u + v < 1.002) & (t > 0.02)
        near[s:s + 400] = np.where(hit, t, np.inf).min(1); far[s:s + 400] = np.where(hit, t, 0).max(1)
    return near, far


def group(first, last):
    out = []
    for k, p in gear.items():
        if not k.startswith('head/'): continue
        i = int(k.split('/')[2])
        if first <= i <= last: v = np.array(p['v']).reshape(-1, 3); out.append(v[np.array(p['t']).reshape(-1, 3)])
    return np.concatenate(out)


shell = {'Helmet': group(1, 4), 'Goggles': group(5, 7), 'Beanie': group(8, 9), 'Pom': group(10, 11)}
GAITER = group(12, 14)
if __name__ == '__main__':
    for who in ('Male', 'Female'):
        path = os.path.join(WORK, 'head-%s.json' % who); head = json.load(open(path))
        eyes = np.array(head['eyes']['v']); mid = (eyes.min(0) + eyes.max(0)) / 2 - [0, 0.005, 0.072]
        hair = head['hair']; v = np.array(hair['v']); r = v - mid; far = np.linalg.norm(r, axis=1); d = r / far[:, None]
        # Long hair ends on the shoulders: a longer one would hang through hood, collar and pack. It draws in toward its tips.
        y = r[:, 1]; foot = y.min()
        if foot < TIPS - 0.01:
            k = np.clip((-0.07 - y) / (-0.07 - foot), 0, 1); r[:, 1] = np.where(k > 0, -0.07 + (TIPS + 0.07) * k ** 0.8, y)
            slim = 1 - 0.18 * k ** 2; r[:, 0] *= slim; r[:, 2] = np.where(k > 0, r[:, 2] * slim, r[:, 2])
            wide = np.hypot(r[:, 0], r[:, 2]); cap = 0.132; pull = np.where((wide > cap) & (y < -0.02), (cap + (wide - cap) * 0.3) / wide, 1); pull = 1 + (pull - 1) * np.clip((-0.02 - y) / 0.06, 0, 1)
            r[:, 0] *= pull; r[:, 2] *= pull
            v = mid + r; far = np.linalg.norm(r, axis=1); d = r / far[:, None]; hair['v'] = v.round(5).tolist()
        # Hair hangs outside a neck gaiter, worn or not.
        _, neck = rays(np.zeros(3), d, GAITER); low = np.clip((-0.03 - r[:, 1]) / 0.03, 0, 1)
        far = np.where((neck > 0) & (far > neck - 0.03), np.maximum(far, far + (neck + 0.004 - far) * low), far); hair['v'] = (mid + d * far[:, None]).round(5).tolist(); v = np.array(hair['v'])
        skin = np.array(head['skin']['v']); tri = skin[np.array(head['skin']['t']).reshape(-1, 3)] - mid; tri = tri[np.abs(tri).max((1, 2)) < 0.16]
        _, skull = rays(np.zeros(3), d, tri)
        room = np.full(len(v), np.inf); under = np.ones(len(v), bool); rim = np.ones(len(v))
        fan = [np.zeros(3)] + [np.array(o) * 0.10 for o in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))]
        for name, t in shell.items():
            rel = t
            hits = []
            for o in fan:
                k = d + o; k /= np.linalg.norm(k, axis=1, keepdims=True); hits.append(rays(np.zeros(3), k, rel)[0])
            hits = np.array(hits); room = np.minimum(room, hits.min(0))
            if name != 'Goggles': under &= np.isfinite(hits).all(0)
        # Under the cap it lies on the skull; past its edge it springs back over two centimetres of its length.
        flat = np.minimum(far, np.where(skull > 0, skull + 0.002, far))
        lie = np.clip(np.minimum(far, room - 0.004), flat, None)
        new = mid + d * lie[:, None]
        t = np.array(hair['t']).reshape(-1, 3); t = t[~under[t].all(1)]
        kept, at = np.unique(t, return_inverse=True)
        p = {k: np.array(hair[k])[kept] for k in ('n', 'uv', 'w')}; p['v'] = new[kept]
        head['nape'] = dict({k: a.round(5).tolist() for k, a in p.items()}, t=at.ravel().tolist())
        print(who, 'hair', len(v), 'under a hat', len(kept), 'tris', len(t), 'moved', int((far - lie > 0.001).sum()), 'room', room[np.isfinite(room)].min().round(3), 'mid', mid.round(3))
        json.dump(head, open(path, 'w'))
