"""Grows the painted parts of a hair texture out over its empty background, so that the seams between
the pieces do not pick up the background's black. usage: python3 pad_texture.py picture.png..."""
import subprocess, sys
import numpy as np

for path in sys.argv[1:]:
    w, h = map(int, subprocess.check_output(['ffprobe', '-v', 'error', '-select_streams', 'v', '-show_entries', 'stream=width,height',
                                             '-of', 'csv=p=0', path]).decode().strip().split(','))
    raw = subprocess.check_output(['ffmpeg', '-v', 'error', '-i', path, '-f', 'rawvideo', '-pix_fmt', 'rgba', '-'])
    a = np.frombuffer(raw, np.uint8).reshape(h, w, 4).astype(np.float32).copy()
    lum = a[..., :3].mean(2)
    opaque = a[..., 3] > 127
    known = opaque & (lum > 14) if opaque.mean() < 0.98 else lum > 14
    # Loose specks and hair-thin lines are background too.
    def grow(m, n, all_of):
        for _ in range(n):
            near = [np.roll(m, d, (0, 1)) for d in ((0, 1), (0, -1), (1, 0), (-1, 0))]
            m = np.logical_and.reduce([m] + near) if all_of else np.logical_or.reduce([m] + near)
        return m
    known = known & grow(grow(known, 5, True), 4, False)
    colour = a[..., :3] * known[..., None]
    weight = known.astype(np.float32)
    for _ in range(max(w, h)):
        if weight.min() > 0: break
        s, k = np.zeros_like(colour), np.zeros_like(weight)
        for d in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            s += np.roll(colour * (weight > 0)[..., None], d, (0, 1)); k += np.roll((weight > 0).astype(np.float32), d, (0, 1))
        new = (weight == 0) & (k > 0)
        colour[new] = s[new] / k[new][:, None]
        weight[new] = 1
    a[..., :3] = np.clip(colour, 0, 255)
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'rgba', '-s', f'{w}x{h}', '-i', '-', '-frames:v', '1', path],
                   input=a.astype(np.uint8).tobytes(), check=True)
    print(path, f'{known.mean():.0%} painted')
