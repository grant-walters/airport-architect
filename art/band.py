"""The instruments and the mixing desk for music.py. Every sound is worked out from maths: no recordings, samples or sound fonts.

A piece is a circle. Notes and echoes that run past the end carry on at the start, so a track loops without a seam.
Needs numpy and scipy.
"""
import itertools
import re

import numpy as np
from scipy.signal import lfilter

RATE = 44100
rng = np.random.default_rng(7)


def hz(midi):
    return 440 * 2 ** ((midi - 69) / 12)


def biquad(x, kind, f, q=0.7):
    w = 2 * np.pi * f / RATE
    c, a = np.cos(w), np.sin(w) / (2 * q)
    b = {"low": [(1 - c) / 2, 1 - c, (1 - c) / 2], "high": [(1 + c) / 2, -(1 + c), (1 + c) / 2], "band": [a, 0, -a]}[kind]
    return lfilter(np.array(b) / (1 + a), np.array([1 + a, -2 * c, 1 - a]) / (1 + a), x)


def fade(x, length, release):
    """Lets go of a note after `length` seconds."""
    n = min(len(x), int((length + release * 5) * RATE))
    x = x[:n].copy()
    k = int(length * RATE)
    if k < n:
        x[k:] *= np.exp(-np.arange(n - k) / (release * RATE))
    x[-200:] *= np.linspace(1, 0, 200)
    return x


# ---- Plucked strings ----

def pluck(midi, length, vel, ring=5.0, dull=0.35, where=0.17, bright=3500, body=(105, 210, 400), warm=0.8, release=0.12):
    """A string: a pulse that runs round a loop as long as one wave, and loses a little of its brightness each time."""
    f = hz(midi)
    n = int(min(length + release * 5, ring) * RATE)
    whole = RATE / f - dull
    delay = int(whole - 0.3)
    part = whole - delay
    a = (1 - part) / (1 + part)
    g = 10 ** (-3 / (f * ring * (180 / f) ** 0.35))
    x = np.zeros(n)
    x[0] = 1
    grain = rng.standard_normal(delay)
    x[:delay] += 0.05 * grain
    gap = int(delay * where)
    x[gap:] -= 0.85 * x[:-gap].copy()
    x = biquad(biquad(x, "low", bright * (0.45 + 0.75 * vel)), "low", 7500)
    # A finger lets the string go gradually, so the pulse is smeared out: the same tone with a softer edge.
    for a2 in (0.72, 0.65, 0.58, 0.5, 0.42, 0.35):
        x = lfilter([a2, 1], [1, a2], x)
    under = np.zeros(delay + 3)
    under[0], under[1] = 1, a
    under[delay] -= g * (1 - dull) * a
    under[delay + 1] -= g * ((1 - dull) + dull * a)
    under[delay + 2] -= g * dull
    y = lfilter([1, a], under, x)
    y = y + warm * sum(biquad(y, "band", b, 3) for b in body)
    y[:40] *= np.linspace(0, 1, 40)
    return fade(y, length, release)


def steel(m, d, v): return pluck(m, d, v, 6.5, 0.32, 0.2, 2300, warm=1.3)
def nylon(m, d, v): return pluck(m, d, v, 3.8, 0.45, 0.24, 2300, (98, 190, 340), 1.1)
def upright(m, d, v): return pluck(m, d, v, 2.6, 0.5, 0.3, 900, (75, 120, 240), 0.9, 0.09)
def electric_bass(m, d, v): return pluck(m, d, v, 4.0, 0.45, 0.26, 1300, (90, 180), 0.4, 0.07)
def muted(m, d, v): return pluck(m, min(d, 0.22), v, 1.2, 0.5, 0.12, 2600, (120, 260), 0.8, 0.05)


# ---- Keys and bars ----

def partials(n, parts):
    """Adds up fading sine waves, each (pitch, loudness, seconds to fade to a thousandth)."""
    t = np.arange(n) / RATE
    y = np.zeros(n)
    for f, loud, die in parts:
        if f < 15000:
            y += loud * np.sin(2 * np.pi * f * t) * np.exp(-6.9 * t / die)
    return y


def felt_piano(m, d, v):
    f, parts = hz(m), []
    for k in range(1, 26):
        fk = f * k * np.sqrt(1 + 0.0004 * k * k)
        if fk > 7000:
            break
        loud = k ** -0.9 * np.exp(-fk / (700 + 1500 * v)) * (0.35 + abs(np.sin(np.pi * k / 7.3)))
        die = 11 * (110 / f) ** 0.55 / (1 + 0.22 * k)
        parts += [(fk * 0.99985, loud * 0.6, die), (fk * 1.0002, loud * 0.4, die * 1.6), (fk, loud * 0.5, die * 0.2)]
    y = partials(int(min(d + 0.8, 6) * RATE), parts)
    knock = biquad(rng.standard_normal(len(y)), "low", 420) * np.exp(-np.arange(len(y)) / (0.012 * RATE))
    y += 0.35 * v * knock
    soft = int(0.004 * RATE)
    y[:soft] *= np.linspace(0, 1, soft)
    return fade(y, d, 0.16)


def electric_piano(m, d, v):
    n = int(min(d + 0.7, 5) * RATE)
    t, f = np.arange(n) / RATE, hz(m)
    long = np.exp(-t * (0.75 + f / 900))
    growl = (0.35 + 0.9 * v) * np.exp(-t * 2.4)
    y = np.sin(2 * np.pi * f * t + growl * np.sin(2 * np.pi * f * t)) * long
    y += 0.10 * v * np.sin(2 * np.pi * f * t + 0.6 * np.sin(2 * np.pi * f * 7 * t)) * np.exp(-t * 9)
    y[:90] *= np.linspace(0, 1, 90)
    return fade(y, d, 0.14)


def bars(m, v, ratios, louds, dies, knock):
    f = hz(m)
    die = [x * (440 / f) ** 0.5 for x in dies]
    y = partials(int(min(max(die) * 1.05, 6) * RATE), [(f * r, a * (0.5 + 0.5 * v if i else 1), k) for i, (r, a, k) in enumerate(zip(ratios, louds, die))])
    y += knock * biquad(rng.standard_normal(len(y)), "band", 900, 0.8) * np.exp(-np.arange(len(y)) / (0.006 * RATE))
    y[:60] *= np.linspace(0, 1, 60)
    y[-400:] *= np.linspace(1, 0, 400)
    return y


def marimba(m, d, v): return bars(m, v, (1, 3.93, 9.2), (1, 0.16, 0.04), (1.1, 0.35, 0.12), 0.25)
def vibraphone(m, d, v): return fade(bars(m, v, (1, 4.0, 10.1), (1, 0.13, 0.025), (5.0, 1.6, 0.4), 0.06), d + 0.25, 0.3)
def bell(m, d, v): return bars(m, v, (1, 2.76, 5.4), (1, 0.22, 0.08), (3.2, 1.2, 0.5), 0.03)


def soft_pluck(m, d, v):
    """A round synthetic pluck, for running patterns."""
    f = hz(m)
    return fade(partials(int(1.4 * RATE), [(f * k, k ** -1.3 * np.exp(-f * k / (900 + 1600 * v)), 1.3 / (0.6 + 0.5 * k)) for k in range(1, 12)]) * np.minimum(1, np.arange(int(1.4 * RATE)) / 150), 1.0, 0.1)


# ---- Bowed and held ----

def ensemble(m, d, v, voices=7, top=2600, rise=0.35, release=0.5, spread=0.006):
    """Many slightly different players on one note, left to right. Returns two channels."""
    f = hz(m)
    n = int((d + release * 4) * RATE)
    t = np.arange(n) / RATE
    k = np.arange(1, max(2, int(9000 / f)))
    size = 2048
    turn = np.arange(size + 1) / size
    wave = (np.sin(2 * np.pi * np.outer(turn, k)) * (k ** -1.0 / (1 + (f * k / (top * (0.6 + 0.6 * v))) ** 2))).sum(1)
    out = np.zeros((2, n))
    for i in range(voices):
        side = i / (voices - 1)
        off = (side * 2 - 1) * spread * (1 if i % 2 else -0.8)
        wander = 0.0018 * np.sin(2 * np.pi * (4.6 + 0.25 * i) * t + rng.uniform(0, 6)) * np.minimum(1, t / 0.8)
        phase = np.cumsum(f * (1 + off * 0.5 + wander)) / RATE + rng.uniform()
        y = np.interp(phase % 1, turn, wave)
        out += y * np.array([[np.cos(side * np.pi / 2)], [np.sin(side * np.pi / 2)]])
    env = np.minimum(1, t / rise) ** 1.5
    k = int(d * RATE)
    env[k:] *= np.exp(-np.arange(n - k) / (release * RATE))
    env[-400:] *= np.linspace(1, 0, 400)
    return out * env / voices


def strings(m, d, v): return ensemble(m, d, v)
def pad(m, d, v): return ensemble(m, d, v, 6, 900, 0.9, 0.9, 0.009)


WINDS = {
    # loudness of each overtone, how fast it speaks, wobble (depth, speed), breath, how much louder playing brightens it
    "whistle": ((1, 0.10, 0.035, 0.01), 0.05, (0.006, 5.0), 0.030, 0.4),
    "flute": ((1, 0.32, 0.12, 0.05, 0.02), 0.06, (0.004, 4.8), 0.035, 0.6),
    "clarinet": ((1, 0.03, 0.42, 0.04, 0.20, 0.03, 0.09, 0.02, 0.04), 0.055, (0.0018, 4.6), 0.012, 0.8),
    "horn": ((1, 0.62, 0.40, 0.24, 0.13, 0.07, 0.04, 0.02), 0.09, (0.0016, 4.4), 0.008, 1.3),
}


def wind(kind, notes):
    """One breath: notes that lead into each other. Each is (seconds from the start, length, midi, loudness)."""
    tones, speak, (depth, pace), breath, open_up = WINDS[kind]
    end = notes[-1][0] + notes[-1][1]
    n = int((end + 0.6) * RATE)
    t = np.arange(n) / RATE
    pitch, loud = np.full(n, float(notes[0][2])), np.zeros(n)
    age = np.zeros(n)
    for at, length, m, v in notes:
        i, j = int(at * RATE), int((at + length) * RATE)
        pitch[i:] = m
        loud[i:j] = v * (0.86 + 0.14 * np.sin(np.pi * np.clip(np.arange(j - i) / (j - i), 0, 1)))
        dip = min(int(0.035 * RATE), (j - i) // 3)
        loud[j - dip:j] *= 0.55
        age[i:] = t[: n - i]
    glide = lambda x, s: lfilter([1 - np.exp(-1 / (s * RATE))], [1, -np.exp(-1 / (s * RATE))], x - x[0]) + x[0]
    pitch = glide(pitch, 0.012)
    loud = glide(glide(loud, speak * 0.5), speak * 0.5)
    sway = np.clip((age - 0.25) / 0.5, 0, 1)
    f = hz(pitch) * (1 + depth * sway * np.sin(2 * np.pi * pace * t + 0.4 * np.sin(1.3 * t)))
    phase = 2 * np.pi * np.cumsum(f) / RATE
    y = np.zeros(n)
    for i, a in enumerate(tones):
        y += a * np.sin(phase * (i + 1)) * np.clip(loud, 0, 1.2) ** (1 + i * 0.35 * open_up) * (f * (i + 1) < 12000)
    air = biquad(biquad(rng.standard_normal(n), "band", min(4500, 2.2 * hz(notes[0][2])), 0.7), "high", 500)
    y += breath * 3 * air * loud
    y[-400:] *= np.linspace(1, 0, 400)
    return y


# ---- Drums, all of them soft ----

def drum(kind, v):
    n = int({"kick": 0.35, "tom": 0.7, "low tom": 0.9, "brush": 0.24, "sweep": 0.5, "shaker": 0.1, "rim": 0.12, "tap": 0.15, "swell": 4.2}[kind] * RATE)
    t = np.arange(n) / RATE
    noise = rng.standard_normal(n)
    if kind == "kick":
        y = np.sin(2 * np.pi * (52 * t + 2.2 * (1 - np.exp(-t * 32)))) * np.exp(-t * 13)
    elif kind in ("tom", "low tom"):
        f = 104 if kind == "tom" else 74
        y = np.sin(2 * np.pi * (f * t + 1.0 * (1 - np.exp(-t * 25)))) * np.exp(-t * 7) + 0.25 * np.sin(2 * np.pi * f * 1.52 * t) * np.exp(-t * 12) + 0.12 * biquad(noise, "low", 700) * np.exp(-t * 60)
    elif kind == "brush":
        y = 0.8 * biquad(noise, "band", 2600, 0.5) * np.exp(-t * 20) + 0.35 * np.sin(2 * np.pi * 190 * t) * np.exp(-t * 35)
    elif kind == "sweep":
        y = biquad(noise, "band", 3000, 0.6) * np.sin(np.pi * t / t[-1]) ** 2 * 0.35
    elif kind == "shaker":
        y = biquad(biquad(noise, "band", 5200, 0.8), "low", 8000) * np.minimum(1, t / 0.018) * np.exp(-np.maximum(0, t - 0.018) * 55)
    elif kind == "rim":
        y = (np.sin(2 * np.pi * 820 * t) + 0.6 * np.sin(2 * np.pi * 1370 * t)) * np.exp(-t * 75) + 0.3 * biquad(noise, "band", 2000) * np.exp(-t * 200)
    elif kind == "tap":
        y = np.sin(2 * np.pi * 95 * t) * np.exp(-t * 38) + 0.5 * biquad(noise, "low", 900) * np.exp(-t * 90)
    else:  # a cymbal that grows and lets go
        y = biquad(biquad(noise, "band", 5000, 0.4), "high", 1800) * np.where(t < 3, (t / 3) ** 3, np.exp(-(t - 3) * 3.2))
    y[-200:] *= np.linspace(1, 0, 200)
    return y * v


# ---- Notes and chords ----

STEPS = (0, 2, 4, 5, 7, 9, 11)
KINDS = {
    "": (0, 4, 7), "a": (0, 4, 7, 14), "6a": (0, 4, 7, 9, 14), "6": (0, 4, 7, 9), "M7": (0, 4, 7, 11), "M9": (0, 4, 7, 11, 14), "-": (0, 3, 7), "-7": (0, 3, 7, 10), "-9": (0, 3, 7, 10, 14),
    "s": (0, 5, 7), "7": (0, 4, 7, 10), "7s": (0, 5, 7, 10), "9s": (0, 5, 7, 10, 14), "9": (0, 4, 7, 10, 14), "h": (0, 3, 6, 10),
}


def degree(s):
    """A note of the scale, in half steps: 1 to 7, 8 and up for the next octave, b7 for flat, 6, for the octave below."""
    flat = s.count("b") - s.count("#")
    n = int(re.sub(r"[^\d]", "", s)) - 1
    return STEPS[n % 7] + 12 * (n // 7) - flat - 12 * s.count(",")


class Piece:
    def __init__(self, name, tempo, meter, bars, swing=0.5):
        self.name, self.tempo, self.meter, self.swing = name, tempo, meter, swing
        self.beat = 60 / tempo
        self.bars = bars
        self.n = int(round(bars * meter * self.beat * RATE))
        self.stems, self.levels, self.chords, self.lines, self.cache, self.made = {}, {}, [], [], {}, 0

    # -- writing --

    def section(self, chords, key):
        """Adds bars of chords, such as "1:a | 4:M9/1 | 2:-7+5:7s". Returns the first bar."""
        first = self.made
        for bar in chords.split("|"):
            both = bar.strip().split("+")
            for i, c in enumerate(both):
                root, _, kind = c.partition(":")
                kind, _, bass = kind.partition("/") if ":" in c else ("", "", "")
                r = degree(root)
                length = self.meter / len(both)
                self.chords.append((self.made * self.meter + i * length, length, [(key + r + k) % 12 for k in KINDS[kind]], (key + (degree(bass) if bass else r)) % 12))
            self.made += 1
        return first

    def chord(self, beat):
        for c in reversed(self.chords):
            if c[0] <= beat + 1e-6:
                return c

    def tune(self, text, bar, base):
        """Turns "1:1 2:.5 5:2.5 | ..." into notes of (beat, beats, midi, loudness). "-" is a rest, "!" is an accent."""
        out, at = [], bar * self.meter
        for i, one in enumerate(text.split("|")):
            at = (bar + i) * self.meter
            for word in one.split():
                note, _, length = word.partition(":")
                length = float(length)
                if note[0] != "-":
                    out.append((at, length, base + degree(note.strip("!")), 0.85 if "!" in note else 0.7 + 0.06 * (abs(at % self.meter) < 0.01)))
                at += length
            assert abs(at - (bar + i + 1) * self.meter) < 1e-6, f"{self.name}: bar {i} of {text!r} is the wrong length"
        self.lines += out
        return out

    def voicing(self, beat, low, high, count, last):
        """The nearest way to play a chord after the last one, so that hands hardly move."""
        tones = self.chord(beat)[2]
        choices = [m for m in range(low, high + 1) if m % 12 in tones]
        best = None
        for c in itertools.combinations(choices, count):
            cost = 4 * len(set(tones[1:]) - {m % 12 for m in c}) + 3 * sum(b - a < 2 for a, b in zip(c, c[1:])) + 1.5 * sum(b - a > 9 for a, b in zip(c, c[1:]))
            cost += sum(abs(a - b) for a, b in zip(c, last)) * 0.4 if last else abs(sum(c) / count - (low + high) / 2) * 0.5
            if best is None or cost < best[0]:
                best = (cost, c)
        return best[1]

    def bass(self, beat, low=36):
        return low + (self.chord(beat)[3] - low) % 12

    # -- playing --

    def when(self, beat):
        whole, part = divmod(beat + 1e-9, 1)
        part = part * 2 * self.swing if part < 0.5 else self.swing + (part - 0.5) * 2 * (1 - self.swing)
        return (whole + part) * self.beat

    def put(self, stem, sound, seconds, loud=1.0, pan=0.0):
        if stem not in self.stems:
            self.stems[stem] = np.zeros((2, self.n))
        if sound.ndim == 1:
            a = (pan + 1) * np.pi / 4
            sound = np.stack([sound * np.cos(a), sound * np.sin(a)]) * 1.2
        out, at, i = self.stems[stem], int(seconds * RATE) % self.n, 0
        while i < sound.shape[1]:
            k = min(self.n - at, sound.shape[1] - i)
            out[:, at:at + k] += loud * sound[:, i:i + k]
            i, at = i + k, 0

    def play(self, stem, how, notes, pan=0.0, loose=0.006, ring=1.0):
        """Notes with an attack of their own. `ring` holds them longer than written."""
        for beat, length, m, v in notes:
            v = float(np.clip(v + rng.normal(0, 0.035), 0.1, 1))
            key = (how.__name__, m, round(length * ring, 2), round(v, 1), int(rng.integers(2)))
            if key not in self.cache:
                self.cache[key] = how(m, length * ring * self.beat, round(v, 1))
            self.put(stem, self.cache[key], self.when(beat) + abs(rng.normal(0, loose)), v, pan)

    def blow(self, stem, kind, notes, pan=0.0, soft=1.0):
        """Notes joined into breaths, split where there is a rest or after about eight beats at a long note."""
        breath = []
        for i, (beat, length, m, v) in enumerate(notes):
            breath.append((beat, length, m, v * soft))
            following = notes[i + 1] if i + 1 < len(notes) else None
            if following is None or following[0] > beat + length + 0.01 or (beat + length - breath[0][0] >= self.meter * 2 - 0.01 and length >= self.meter * 0.33):
                start = self.when(breath[0][0])
                parts = [(self.when(b) - start, self.when(b + n) - self.when(b), k, w) for b, n, k, w in breath]
                at, n, k, w = parts[-1]
                parts[-1] = (at, max(0.1, n - 0.12), k, w)
                self.put(stem, wind(kind, parts), start + rng.uniform(0, 0.012), 1, pan)
                breath = []

    def hold(self, stem, how, first, bars, low, high, count, v=0.6):
        """Long chords. Notes that two chords share are held across, not struck again."""
        last, held = None, {}
        end = (first + bars) * self.meter
        spans = [c for c in self.chords if first * self.meter - 1e-6 <= c[0] < end - 1e-6]
        for beat, length, *_ in spans:
            last = self.voicing(beat, low, high, count, last)
            for m in list(held):
                if m not in last:
                    self._long(stem, how, m, held.pop(m), beat, v)
            for m in last:
                held.setdefault(m, beat)
        for m, since in held.items():
            self._long(stem, how, m, since, end, v)

    def _long(self, stem, how, m, since, until, v):
        self.put(stem, how(m, (until - since) * self.beat, v), since * self.beat, v)

    def beatbox(self, stem, kind, first, bars, pattern, step, pan=0.0, loud=1.0):
        """One digit per step, 0 to 9 for how hard. The pattern may be longer than a bar."""
        count = int(round(bars * self.meter / step))
        for i in range(count):
            v = 0 if pattern[i % len(pattern)] in ".0" else int(pattern[i % len(pattern)]) / 9
            if v:
                self.put(stem, drum(kind, 1), self.when(first * self.meter + i * step) + abs(rng.normal(0, 0.004)), v * loud * rng.uniform(0.88, 1.06), pan)

    # -- mixing --

    def mix(self, levels, room=2.0, damp=5200, loudness=-20.0):
        """Sets each stem to a loudness against the others, in decibels, with (level, share of echo). Then adds the room."""
        assert self.made == self.bars, f"{self.name}: {self.made} bars written, {self.bars} planned"
        assert set(levels) == set(self.stems), set(levels) ^ set(self.stems)
        dry, wet = np.zeros((2, self.n)), np.zeros((2, self.n))
        for name, (level, echo) in levels.items():
            s = self.stems[name]
            s = s * 10 ** ((level - loud(s)) / 20)
            self.stems[name] = s
            dry += s
            wet += echo * s
        n = int(room * 1.3 * RATE)
        t = np.arange(n) / RATE
        ir = np.zeros((2, n))
        for side in range(2):
            h = rng.standard_normal(n)
            low = biquad(h, "low", 900)
            ir[side] = biquad(low * np.exp(-6.9 * t / room) + (biquad(h, "low", damp) - low) * np.exp(-6.9 * t / (room * 0.55)), "high", 180)
            ir[side, : int(0.018 * RATE)] = 0
            for _ in range(7):
                ir[side, int(rng.uniform(0.009, 0.045) * RATE)] += rng.choice([-1, 1]) * 5
        ir /= np.sqrt((ir ** 2).sum(1, keepdims=True))
        out = dry + circle(wet, ir)
        f = np.fft.rfftfreq(self.n, 1 / RATE)
        out = np.fft.irfft(np.fft.rfft(out) * (1 / np.sqrt(1 + (38 / np.maximum(f, 1e-3)) ** 6)), self.n)
        out *= 10 ** ((loudness - loud(out, gate=False)) / 20)
        top = 0.7
        big = np.abs(out) > top * 0.6
        out[big] = np.sign(out[big]) * top * (0.6 + 0.4 * np.tanh((np.abs(out[big]) / top - 0.6) / 0.4))
        return out

    def clashes(self):
        """Long tune notes a half step above a note of the chord under them, or a half step from another tune: the usual signs of a wrong note."""
        bad = []
        for beat, length, m, _ in self.lines:
            if length >= 1:
                tones = self.chord(beat)[2]
                if (m - 1) % 12 in tones and m % 12 not in tones:
                    bad.append((int(beat // self.meter), beat % self.meter, length, m))
        for i, (at, length, m, _) in enumerate(self.lines):
            for at2, length2, m2, _ in self.lines[i + 1:]:
                both = min(at + length, at2 + length2) - max(at, at2)
                tones = self.chord(max(at, at2))[2]
                if both >= 1 and (m - m2) % 12 in (1, 11) and not (m % 12 in tones and m2 % 12 in tones):
                    bad.append((int(max(at, at2) // self.meter), max(at, at2) % self.meter, both, m, m2))
        return bad


def circle(x, h):
    """Echo that wraps round from the end to the start."""
    return np.fft.irfft(np.fft.rfft(x) * np.fft.rfft(h, x.shape[1]), x.shape[1])


def loud(x, gate=True):
    """Loudness as broadcasters measure it (ITU-R BS.1770), near enough for balancing. Silent stretches don't count."""
    y = biquad(x, "high", 38, 0.5)
    y = y + 0.58 * biquad(y, "high", 1500, 0.7)
    size = int(0.4 * RATE)
    n = y.shape[1] // size
    p = (y[:, : n * size].reshape(2, n, size) ** 2).mean(2).sum(0)
    p = p[p > max(1e-9, p.max() * 1e-3)]
    if gate:
        p = p[p > p.mean() * 0.1]
    return -0.69 + 10 * np.log10(p.mean())
