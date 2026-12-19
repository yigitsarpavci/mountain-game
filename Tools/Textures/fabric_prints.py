"""
The wardrobe's printed cloths and the crease map, drawn from noise so they tile and belong to the game.

    python3 fabric_prints.py <out dir>      (needs ffmpeg)
"""
import sys, subprocess, os
import numpy as np
OUT = sys.argv[1]; N = 1024
Y, X = np.mgrid[0:N, 0:N] / N
hexc = lambda h: np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)]) / 255.


def noise(seed, lo, hi, power=1.0, ax=1.0, ay=1.0):
    """Tiling noise with wavelengths between 1/hi and 1/lo of the cloth, spread evenly over 0..1."""
    r = np.random.default_rng(seed); fx = np.fft.fftfreq(N, 1 / N)[None, :] * ax; fy = np.fft.fftfreq(N, 1 / N)[:, None] * ay; f = np.hypot(fx, fy)
    s = np.where((f >= lo) & (f <= hi), 1 / np.maximum(f, 1e-6) ** power, 0) * np.exp(2j * np.pi * r.random((N, N)))
    g = np.fft.ifft2(s).real; g = (g - g.mean()) / g.std()
    return 0.5 * (1 + np.tanh(g * 0.9))


def save(name, rgb, kind='jpg'):
    d = (np.clip(rgb, 0, 1) * 255 + 0.5).astype('u1')
    args = ['-q:v', '2'] if kind == 'jpg' else []
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-s', '%dx%d' % (d.shape[1], d.shape[0]), '-i', '-', *args, os.path.join(OUT, name + '.' + kind)], input=d.tobytes(), check=True)


def step(v, at, soft=0.006): return np.clip((v - at) / soft + 0.5, 0, 1)[..., None]
def over(base, colour, mask): return base * (1 - mask) + hexc(colour) * mask
def flat(colour): return np.ones((N, N, 1)) * hexc(colour)
thread = (noise(90, 120, 400, 0) - 0.5)[..., None]
cloth = lambda c, k=0.06: c * (1 + thread * k)


def camo(colours, seed, wide=1.0):
    c = flat(colours[0])
    for i, (tone, at) in enumerate(colours[1:]):
        c = over(c, tone, step(noise(seed + i, 2, 22, 1.9, wide, 1.5) * 0.9 + noise(seed + 40 + i, 20, 70, 1.2) * 0.1, at, 0.012))
    return cloth(c)


save('camo_terrain_albedo', camo(['6f6a52', ('4c4f3a', 0.50), ('8d8468', 0.68), ('2b2c25', 0.74)], 11))
save('camo_snow_albedo', camo(['dfe2e3', ('c3c8cc', 0.52), ('a3a9b0', 0.70), ('f2f3f2', 0.72)], 23))
h = noise(5, 1.5, 9, 2.2) * 0.96 + noise(6, 6, 20, 2) * 0.04; lines = np.abs((h * 17) % 1 - 0.5); gy, gx = np.gradient(h * 17); w = np.maximum(np.hypot(gx, gy), 1e-4)
index = (np.floor(h * 17) % 4 == 0); ink = np.clip(1.6 + index * 1.2 - (0.5 - lines) / w, 0, 1)[..., None]
save('topo_lines_albedo', cloth(over(flat('1d2021'), 'b9b29c', ink * 0.85)))


def plaid(ground, bands, seed, n=3):
    warp = np.zeros((N, N, 3)) + hexc(ground); weft = warp.copy(); u = (X * n) % 1; v = (Y * n) % 1
    for a, b, colour in bands:
        warp[(u >= a) & (u < b)] = hexc(colour); weft[(v >= a) & (v < b)] = hexc(colour)
    twill = (((np.arange(N)[None, :] + np.arange(N)[:, None]) // 2) % 4 < 2)[..., None]
    fuzz = (noise(seed, 60, 400, 0.4) - 0.5)[..., None]
    return np.where(twill, warp * 0.8 + weft * 0.2, weft * 0.8 + warp * 0.2) * (1 + fuzz * 0.14)


save('plaid_rust_albedo', plaid('8d3b22', [(0.0, 0.38, '211d1c'), (0.46, 0.50, 'd8c7a3'), (0.58, 0.61, '211d1c'), (0.80, 0.83, 'c98a3c')], 31))
save('plaid_sage_albedo', plaid('7d8570', [(0.0, 0.30, '3a4037'), (0.36, 0.38, 'e2dac4'), (0.44, 0.56, '59604f'), (0.70, 0.715, 'b4693f')], 32))
save('plaid_shadow_albedo', plaid('3b4148', [(0.0, 0.34, '1c1f23'), (0.42, 0.44, '8f99a1'), (0.52, 0.66, '2a2f35'), (0.82, 0.83, '8f99a1')], 33))
k = 10; chk = ((np.floor(X * k) + np.floor(Y * k)) % 2)[..., None]; worn = step(noise(44, 30, 200, 0.5), 0.90, 0.1)
save('checker_washed_albedo', cloth(over(flat('e4dccb') * (1 - chk) + flat('1b1b1d') * chk, 'a9a295', worn * 0.35)))
a = noise(51, 2, 14, 1.7) * 0.6 + noise(52, 14, 90, 1.1) * 0.4; m = np.clip((a - 0.28) * 1.9, 0, 1)[..., None] ** 1.4
save('acid_wash_albedo', cloth(flat('222427') * (1 - m) + flat('8b8f92') * m, 0.12))
bend = (noise(61, 1, 5, 2) - 0.5) * 0.55; band = 0.5 + 0.5 * np.cos(2 * np.pi * (Y * 4 + bend * 3)); bleed = band * 0.72 + noise(62, 8, 90, 1.0, 1, 0.25) * 0.28; d = np.clip((bleed - 0.35) * 2.6, 0, 1)[..., None]
save('shibori_indigo_albedo', cloth(flat('dfe2df') * (1 - d) + (flat('1f3350') * (0.9 + 0.25 * noise(63, 2, 12, 1.5)[..., None])) * d))
c = flat('e0b074')
def ridge(seed, at, size): r = np.random.default_rng(seed); x = X[0]; return at + size * sum(np.abs(((x * f + r.random()) % 1) - 0.5) * 2 / f ** 0.75 for f in (2, 3, 5, 9, 17)) / 2
for half in (0, 0.5):
    y = (Y + half) % 1
    for i, (tone, at) in enumerate([('d98a4e', 0.10), ('b9603e', 0.19), ('7c4340', 0.28), ('3e3a4a', 0.37), ('20252f', 0.43)]):
        r = ridge(i + 5, at, 0.13)[None, :]; c = over(c, tone, (step(y, r, 0.002)[..., 0] * (y < 0.5))[..., None])
save('ridge_sunset_albedo', cloth(c))
tw = (((np.arange(N)[None, :] + np.arange(N)[:, None]) // 2) % 3 == 0)[..., None] * 0.22; slub = (noise(71, 40, 400, 0.3, 0.12, 2) - 0.5)[..., None] * 0.28; fade = noise(72, 1, 6, 1.8)[..., None]
save('denim_washed_albedo', (flat('39485c') * (1 - fade * 0.6) + flat('7f90a3') * fade * 0.6) * (1 - 0.1 + tw) * (1 + slub))
c = flat('cbb7d8')
for i, (tone, at) in enumerate([('f0b79a', 0.42), ('8fb3cf', 0.55), ('6f5f9e', 0.66), ('f3dfb8', 0.74)]): c = over(c, tone, np.clip((noise(80 + i, 1, 3.5, 1.5) - at) / 0.35 + 0.5, 0, 1)[..., None] * 0.9)
save('aura_fade_albedo', cloth(c, 0.1))

# Creases: what handled cloth keeps between the big folds. Slope along u and v in R and G, height in B.
def creases(seed, lo, hi, ax, ay): return 1 - np.abs(noise(seed, lo, hi, 1.4, ax, ay) * 2 - 1) ** 0.55
H = creases(101, 2, 9, 1, 1) * 0.55 + creases(102, 5, 20, 1.4, 0.8) * 0.3 + noise(103, 12, 50, 1.2) * 0.22
F = np.fft.fft2(H); f = np.hypot(np.fft.fftfreq(N, 1 / N)[None, :], np.fft.fftfreq(N, 1 / N)[:, None]); H = np.fft.ifft2(F * np.exp(-(f / 60) ** 2)).real
gx = (np.roll(H, -1, 1) - np.roll(H, 1, 1)); gy = (np.roll(H, -1, 0) - np.roll(H, 1, 0)); g = 3.2 * max(gx.std(), gy.std())
m = np.stack([0.5 - gx / g * 0.5, 0.5 + gy / g * 0.5, (H - H.min()) / np.ptp(H)], -1); m = m.reshape(512, 2, 512, 2, 3).mean((1, 3))
save('cloth_creases', m, 'png')
