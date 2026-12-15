"""
Floor Is Lava — procedural audio (own work, no third-party samples).
Writes 16-bit mono WAVs into Assets/Audio/SFX and Assets/Audio/Music.

  python3 Audio/generate_audio.py

Everything is synthesised with numpy from oscillators, noise and envelopes, seeded so it is reproducible.
Style: bright, bouncy, cartoony party-game — short punchy SFX, a 120 BPM major-key battle loop, a calm menu loop.
"""
import os, wave
import numpy as np

SR = 44100
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Audio")
rng = np.random.default_rng(42)


# ------------------------------------------------------------------ helpers
def t_axis(dur): return np.arange(int(SR * dur)) / SR

def sweep(f0, f1, dur, curve=1.0):
    """phase-accurate frequency sweep; returns phase array"""
    t = t_axis(dur); x = (t / dur) ** curve
    f = f0 + (f1 - f0) * x
    return 2 * np.pi * np.cumsum(f) / SR

def env(n, a=0.005, d=0.1, shape=4.0):
    """attack then exponential-ish decay over n samples"""
    t = np.arange(n) / SR
    att = np.clip(t / max(a, 1e-4), 0, 1)
    dec = np.exp(-np.maximum(t - a, 0) * shape / max(d, 1e-4))
    return att * dec

def adsr(n, a=0.01, d=0.08, s=0.6, r=0.1):
    e = np.full(n, s, dtype=float)
    na, nd, nr = int(a * SR), int(d * SR), int(r * SR)
    na = min(na, n); e[:na] = np.linspace(0, 1, na, endpoint=False)
    nd = min(nd, n - na); e[na:na + nd] = np.linspace(1, s, nd, endpoint=False)
    nr = min(nr, n); e[n - nr:] *= np.linspace(1, 0, nr)
    return e

def lowpass(x, cutoff):
    """one-pole low-pass (cutoff may be an array)"""
    cutoff = np.broadcast_to(np.asarray(cutoff, dtype=float), x.shape)
    a = 1 - np.exp(-2 * np.pi * cutoff / SR)
    y = np.empty_like(x); acc = 0.0
    for i in range(len(x)):
        acc += a[i] * (x[i] - acc); y[i] = acc
    return y

def highpass(x, cutoff): return x - lowpass(x, cutoff)

def noise(dur): return rng.uniform(-1, 1, int(SR * dur))

def square(phase, duty=0.5): return np.where((phase / (2 * np.pi)) % 1 < duty, 1.0, -1.0)

def tri(phase): return 2 * np.abs(2 * ((phase / (2 * np.pi)) % 1) - 1) - 1

def soft_clip(x, drive=1.5): return np.tanh(x * drive) / np.tanh(drive)

def norm(x, peak=0.9):
    m = np.max(np.abs(x)); return x * (peak / m) if m > 0 else x

def fade(x, ms_in=2, ms_out=8):
    x = x.copy(); a, b = int(SR * ms_in / 1000), int(SR * ms_out / 1000)
    if a: x[:a] *= np.linspace(0, 1, a)
    if b: x[-b:] *= np.linspace(1, 0, b)
    return x

def mix(*parts):
    n = max(len(p) for p in parts); out = np.zeros(n)
    for p in parts: out[:len(p)] += p
    return out

def place(buf, x, at):
    i = int(at * SR); j = min(len(buf), i + len(x)); buf[i:j] += x[:j - i]

def write(path, x, peak=0.9):
    x = norm(x, peak)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    data = (np.clip(x, -1, 1) * 32767).astype(np.int16)
    with wave.open(path, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(data.tobytes())
    print(f"  {os.path.relpath(path, ROOT):34s} {len(x) / SR:5.2f} s")

def note_hz(n): return 440.0 * 2 ** ((n - 69) / 12)   # MIDI note -> Hz


# ------------------------------------------------------------------ SFX
def sfx():
    out = os.path.join(ROOT, "SFX")

    # punch swing: short airy whoosh
    d = 0.16; n = noise(d)
    x = lowpass(highpass(n, 600), np.linspace(1800, 5000, len(n))) * env(len(n), 0.03, 0.1, 3)
    write(f"{out}/FL_PunchSwing.wav", fade(x), 0.55)

    # punch hits (3 variants): low thump + click + crunch
    for k, (f0, f1) in enumerate([(150, 48), (170, 55), (135, 42)]):
        d = 0.24
        body = np.sin(sweep(f0, f1, d, 0.5)) * env(int(SR * d), 0.002, 0.12, 3.5)
        click = highpass(noise(0.025), 2000) * env(int(SR * 0.025), 0.0005, 0.02, 5)
        crunch = lowpass(noise(0.09), 2500) * env(int(SR * 0.09), 0.001, 0.05, 4) * 0.6
        x = soft_clip(mix(body * 1.1, click * 0.5, crunch), 2.2)
        write(f"{out}/FL_Hit{k + 1}.wav", fade(x, 0, 15), 0.95)

    # big knock: hit + rising whoosh tail
    d = 0.5; n = noise(d)
    wh = lowpass(highpass(n, 400), np.linspace(900, 4200, len(n))) * env(len(n), 0.12, 0.35, 2.5)
    write(f"{out}/FL_Whoosh.wav", fade(wh, 5, 40), 0.6)

    # jump: bouncy rising blip
    d = 0.14; ph = sweep(320, 820, d, 0.7)
    x = (square(ph, 0.35) * 0.35 + np.sin(ph) * 0.65) * env(int(SR * d), 0.003, 0.11, 3)
    write(f"{out}/FL_Jump.wav", fade(lowpass(x, 4000)), 0.5)

    # land: soft thud
    d = 0.12
    x = np.sin(sweep(130, 60, d)) * env(int(SR * d), 0.001, 0.07, 4) + lowpass(noise(d), 700) * env(int(SR * d), 0.001, 0.04, 5) * 0.5
    write(f"{out}/FL_Land.wav", fade(x), 0.5)

    # knocked out: falling cartoon whistle + distant poof
    d = 1.0; t = t_axis(d)
    ph = sweep(1400, 220, d, 1.3)
    whistle = np.sin(ph + 0.4 * np.sin(2 * np.pi * 6 * t)) * adsr(len(t), 0.02, 0.1, 0.8, 0.25)
    poof = lowpass(noise(0.35), 900) * env(int(SR * 0.35), 0.01, 0.25, 3)
    x = np.zeros(int(SR * 1.3)); place(x, whistle * 0.7, 0); place(x, poof, 0.95)
    write(f"{out}/FL_KnockedOut.wav", fade(x), 0.7)

    # countdown beeps + GO
    for name, hz, d in [("FL_Count", 660, 0.16), ("FL_Go", 990, 0.5)]:
        t = t_axis(d)
        if name == "FL_Go":
            x = sum(np.sin(2 * np.pi * h * t) * w for h, w in [(hz, 1), (hz * 1.25, 0.7), (hz * 1.5, 0.6)])
        else:
            x = np.sin(2 * np.pi * hz * t) + 0.25 * square(2 * np.pi * hz * t)
        write(f"{out}/{name}.wav", fade(lowpass(x * adsr(len(t), 0.005, 0.05, 0.7, d * 0.5), 5000)), 0.55)

    # victory fanfare: C major arpeggio up + held chord with shimmer
    buf = np.zeros(int(SR * 2.0))
    for i, m in enumerate([60, 64, 67, 72]):
        place(buf, pluck(note_hz(m), 0.35, 0.9), i * 0.11)
    for m in [72, 76, 79, 84]:
        place(buf, pad(note_hz(m), 1.4, 0.35), 0.48)
    write(f"{out}/FL_Victory.wav", fade(buf, 0, 200), 0.8)

    # defeat: three falling notes, a bit sad but still cartoony
    buf = np.zeros(int(SR * 1.6))
    for i, m in enumerate([67, 63, 60]):
        place(buf, pluck(note_hz(m), 0.5 if i < 2 else 1.0, 0.8, bright=0.4), i * 0.28)
    write(f"{out}/FL_Defeat.wav", fade(buf, 0, 150), 0.7)

    # ---- volcano sounds
    # eruption: deep rumble swelling into a boom
    d = 2.2; t = t_axis(d)
    rumble = lowpass(noise(d), 160) * np.minimum(1, t / 0.6) * np.exp(-np.maximum(t - 0.8, 0) * 2)
    boom = np.sin(sweep(70, 30, 1.4, 0.5)) * env(int(SR * 1.4), 0.01, 0.9, 3)
    crackle = highpass(noise(d), 2500) * (rng.random(int(SR * d)) > 0.995) * 3 * np.exp(-t * 1.5)
    x = np.zeros(int(SR * d)); place(x, rumble * 1.2, 0); place(x, boom * 1.3, 0.55); x += lowpass(crackle, 6000)
    write(f"{out}/FL_Eruption.wav", fade(soft_clip(x, 1.6), 5, 200), 0.9)

    # fireball launch: rising fiery whoosh
    d = 0.9; n = noise(d)
    x = lowpass(highpass(n, 300), np.linspace(700, 3500, len(n))) * env(len(n), 0.15, 0.6, 2.5)
    x += 0.4 * np.sin(sweep(120, 260, d)) * env(len(n), 0.2, 0.6, 3)
    write(f"{out}/FL_FireballLaunch.wav", fade(x, 5, 60), 0.6)

    # fireball impact: explosion = thump + noise burst + crackle tail
    d = 1.1; t = t_axis(d)
    thump = np.sin(sweep(110, 35, 0.5, 0.4)) * env(int(SR * 0.5), 0.001, 0.3, 3)
    burst = lowpass(noise(d), np.linspace(5000, 400, int(SR * d))) * env(int(SR * d), 0.002, 0.5, 3)
    crack = highpass(noise(d), 3000) * (rng.random(int(SR * d)) > 0.99) * 2 * np.exp(-t * 3)
    x = mix(thump * 1.2, burst, crack)
    write(f"{out}/FL_FireballImpact.wav", fade(soft_clip(x, 2), 0, 100), 0.95)

    # rock crash: heavy crunchy thud
    d = 0.6
    body = np.sin(sweep(90, 40, d, 0.5)) * env(int(SR * d), 0.001, 0.25, 3)
    crunch = lowpass(noise(d), 1800) * env(int(SR * d), 0.001, 0.2, 3)
    pebbles = np.zeros(int(SR * d))
    for k in range(7):
        place(pebbles, highpass(noise(0.03), 1500) * env(int(SR * 0.03), 0.001, 0.02, 5) * 0.5, 0.08 + k * 0.05 + rng.random() * 0.03)
    write(f"{out}/FL_RockCrash.wav", fade(soft_clip(mix(body * 1.2, crunch, pebbles), 2), 0, 60), 0.9)

    # sizzle: falling into lava, hiss with bubbling
    d = 1.2; t = t_axis(d)
    hiss = highpass(noise(d), 3500) * env(int(SR * d), 0.01, 0.9, 2.2)
    bub = np.zeros(int(SR * d))
    for k in range(10):
        f = 300 + rng.random() * 500
        place(bub, np.sin(sweep(f, f * 1.8, 0.05)) * env(int(SR * 0.05), 0.002, 0.04, 4) * 0.6, rng.random() * 0.9)
    write(f"{out}/FL_Sizzle.wav", fade(mix(hiss * 0.8, bub), 5, 80), 0.75)

    # lava rise: long low rumble (4 s, matches the rise)
    d = 4.0; t = t_axis(d)
    x = lowpass(noise(d), 120) * np.sin(np.pi * t / d) ** 0.6 + 0.4 * np.sin(2 * np.pi * 42 * t + 2 * np.sin(2 * np.pi * 0.7 * t)) * np.sin(np.pi * t / d)
    write(f"{out}/FL_LavaRise.wav", fade(x, 20, 200), 0.85)

    # warning: two-tone horn (lava about to rise)
    buf = np.zeros(int(SR * 1.0))
    for i, hz in enumerate([523, 392, 523, 392]):
        tt = t_axis(0.22); ph = 2 * np.pi * hz * tt
        place(buf, lowpass(square(ph, 0.4) * 0.5 + np.sin(ph), 3000) * adsr(len(tt), 0.01, 0.05, 0.8, 0.05), i * 0.24)
    write(f"{out}/FL_Warning.wav", fade(buf), 0.55)

    # lava bubbling ambience: 6 s seamless loop of low bubble pops over a warm bed
    d = 6.3; n = int(SR * d)
    x = lowpass(noise(d), 220) * 0.35
    for k in range(70):
        f = 70 + rng.random() * 160; at = rng.random() * d
        pop = np.sin(sweep(f, f * 2.2, 0.09, 0.7)) * env(int(SR * 0.09), 0.003, 0.07, 4) * (0.3 + rng.random() * 0.5)
        i = int(at * SR); j = min(n, i + len(pop)); x[i:j] += pop[:j - i]
    xf = int(SR * 0.3)
    x[:xf] = x[:xf] * np.linspace(0, 1, xf) + x[-xf:] * np.linspace(1, 0, xf); x = x[:-xf]  # crossfade the seam
    write(f"{out}/FL_LavaBubbling.wav", x, 0.6)

    # UI click
    d = 0.05; t = t_axis(d)
    x = np.sin(2 * np.pi * 1800 * t) * env(len(t), 0.0005, 0.03, 6) + highpass(noise(d), 3000) * env(len(t), 0.0003, 0.01, 6) * 0.3
    write(f"{out}/FL_Click.wav", fade(x, 0, 5), 0.45)


# ------------------------------------------------------------------ instruments
def pluck(hz, dur, vel=1.0, bright=1.0):
    t = t_axis(dur); ph = 2 * np.pi * hz * t
    x = np.sin(ph) + 0.5 * bright * np.sin(2 * ph) * np.exp(-t * 10) + 0.25 * bright * tri(3 * ph) * np.exp(-t * 18)
    return x * env(len(t), 0.003, dur * 0.7, 3) * vel

def pad(hz, dur, vel=1.0):
    t = t_axis(dur)
    x = sum(np.sin(2 * np.pi * hz * k * t + 0.3 * np.sin(2 * np.pi * 5 * t)) / k for k in (1, 2, 3))
    return x * adsr(len(t), min(0.08, dur * 0.3), 0.1, 0.7, min(0.25, dur * 0.4)) * vel

def bass(hz, dur, vel=1.0):
    t = t_axis(dur); ph = 2 * np.pi * hz * t
    x = np.sin(ph) + 0.35 * square(ph, 0.5) * np.exp(-t * 8)
    return lowpass(x, 900) * adsr(len(t), 0.004, 0.05, 0.75, 0.04) * vel

def kick():
    d = 0.22; return np.sin(sweep(140, 45, d, 0.4)) * env(int(SR * d), 0.001, 0.16, 3.5)

def snare():
    d = 0.18; n = highpass(noise(d), 1200) * env(int(SR * d), 0.001, 0.12, 4)
    body = np.sin(2 * np.pi * 190 * t_axis(d)) * env(int(SR * d), 0.001, 0.05, 4) * 0.5
    return n * 0.8 + body

def hat(open_=False):
    d = 0.12 if open_ else 0.04
    return highpass(noise(d), 7000) * env(int(SR * d), 0.0005, d * 0.6, 4) * 0.35


# ------------------------------------------------------------------ music
def battle_loop():
    """132 BPM volcanic stomp, 16 bars (~29 s), loops. D minor: i-VI-VII-i with tom fills and a driving bass."""
    bpm = 132; beat = 60 / bpm; bars = 16
    buf = np.zeros(int(SR * beat * 4 * bars))
    prog = [(38, [62, 65, 69]), (46, [58, 62, 65]), (48, [60, 64, 67]), (38, [62, 65, 69])]  # Dm Bb C Dm
    scale = [62, 64, 65, 67, 69, 72, 74]
    mr = np.random.default_rng(11)
    motif = [int(mr.choice(scale)) for _ in range(8)]
    def tom(hz): d = 0.3; return np.sin(sweep(hz * 1.6, hz, d, 0.3)) * env(int(SR * d), 0.001, 0.2, 3.5)
    for bar in range(bars):
        root, chord = prog[bar % 4]; t0 = bar * 4 * beat
        for b in range(4):
            place(buf, kick(), t0 + b * beat)
            if b in (1, 3): place(buf, snare() * 0.6, t0 + b * beat)
            for h in range(2): place(buf, hat(open_=(h == 1)), t0 + b * beat + h * beat / 2)
        if bar % 2 == 1:
            for i, hz in enumerate([180, 150, 120, 95]): place(buf, tom(hz) * 0.6, t0 + 3 * beat + i * beat / 4)
        for e in range(8):
            place(buf, bass(note_hz(root + (12 if e in (3, 6) else 0)), beat / 2 * 0.85, 0.6), t0 + e * beat / 2)
        for m in chord: place(buf, pad(note_hz(m), beat * 4, 0.08), t0)
        if bar >= 4:
            for e, m in enumerate(motif):
                if (e + bar) % 3 == 2: continue
                shift = 0 if m % 12 in [c % 12 for c in chord] else (-2 if bar % 2 else 1)
                place(buf, pluck(note_hz(m + 12 + shift), beat * 0.4, 0.3), t0 + e * beat / 2)
    return buf

def menu_loop():
    """Calm 84 BPM, 8 bars: warm minor pads and a slow arpeggio."""
    bpm = 84; beat = 60 / bpm; bars = 8
    total = int(SR * beat * 4 * bars)
    buf = np.zeros(total + SR * 2)
    prog = [(38, [62, 65, 69, 72]), (46, [58, 62, 65, 69]), (41, [60, 65, 69, 72]), (45, [57, 61, 64, 69])]  # Dm7 Bbmaj7 F A
    for bar in range(bars):
        root, chord = prog[bar % 4]; t0 = bar * 4 * beat
        for m in chord: place(buf, pad(note_hz(m), beat * 4, 0.11), t0)
        place(buf, bass(note_hz(root), beat * 3.5, 0.35), t0)
        arp = chord + [chord[1] + 12]
        for e in range(8): place(buf, pluck(note_hz(arp[e % len(arp)] + 12), beat * 0.8, 0.14, bright=0.5), t0 + e * beat / 2)
    tail = buf[total:]; buf = buf[:total]; buf[:len(tail)] += tail
    return buf


def main():
    print("SFX:"); sfx()
    print("Music:")
    out = os.path.join(ROOT, "Music")
    b = battle_loop(); write(f"{out}/FL_Battle.wav", b, 0.8)
    m = menu_loop(); write(f"{out}/FL_Menu.wav", m, 0.7)


if __name__ == "__main__":
    main()
