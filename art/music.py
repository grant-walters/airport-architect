"""Writes the background music: one looping track for each airport title, in game/music/.

    python3 art/music.py                  all of them
    python3 art/music.py field regional   only these

All tracks share one tune, "the climb": three rising steps, then a long note that settles. Each title plays it in its own key,
pace and set of instruments, with a middle section of its own. Made to be calm but adventurous. Tune, chords and instruments
were written for this game, by Claude. Needs numpy, scipy and ffmpeg.
"""
import os
import subprocess
import sys
import tempfile
from concurrent.futures import ProcessPoolExecutor

import numpy as np

import band
from band import Piece, RATE

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "game", "music")

# The shared tune, in steps of the scale. A is the climb, B looks further out.
A = "1:1 2:.5 5:2.5 | 4:1 3:.5 2:.5 3:2 | 6,:1 1:.5 4:2.5 | 3:1 2:.5 1:.5 2:2 | 1:1 2:.5 5:2.5 | 6:1 5:.5 3:.5 5:2 | 4:1 3:.5 1:.5 2:1 7,:1 | 1:3 -:1"
B = "8:1 7:.5 6:2.5 | 5:1 3:.5 5:2.5 | 6:1 5:.5 4:1.5 6:1 | 5:3 -:1 | 8:1 7:.5 6:1.5 8:1 | 5:1 6:1 7:2 | 8:1.5 9:.5 8:1 6:1 | 5:2 2:2"
A3 = "1:.5 2:.5 5:2 | 4:1 3:.5 2:.5 3:1 | 6,:.5 1:.5 4:2 | 3:1 2:.5 1:.5 2:1 | 1:.5 2:.5 5:2 | 6:1 5:.5 3:.5 5:1 | 4:1 3:.5 1:.5 2:.5 7,:.5 | 1:2.5 -:.5"
B3 = "8:.5 7:.5 6:2 | 5:.5 3:.5 5:2 | 6:1 5:.5 4:.5 6:1 | 5:2.5 -:.5 | 8:.5 7:.5 6:1 8:1 | 5:.5 6:.5 7:2 | 8:1 9:.5 8:.5 6:1 | 5:2 2:1"

HOME = "1:a | 4:M7/1 | 2:-7 | 5:7s | 1:a | 6:-7 | 2:-7+5:7s | 1:a"
FAR = "1:a | b7:M7 | 4:a | 5:s | 6:-7 | 4:M9 | 2:-7+5:7s | 1:a"
OUTWARD = "6:-7 | 3:-7 | 4:M7 | 1:a | 6:-7 | 3:-7 | 4:M7 | 5:s+5"


def picking(p, stem, how, first, bars, order, low=50, high=66, v=0.55, pan=0.0, bass_low=40, step=0.5):
    """Fingers on a chord: 0 is the bass, 9 the fifth below, 1 to 4 the upper strings, "." nothing."""
    last = None
    count = int(round(p.meter / step))
    for bar in range(first, first + bars):
        for i in range(count):
            beat = bar * p.meter + i * step
            if i == 0 or p.chord(beat)[0] == beat:
                last = p.voicing(beat, low, high, 4, last)
                root = p.bass(beat, bass_low)
            c = order[((bar - first) * count + i) % len(order)]
            if c == ".":
                continue
            fifth = next((m for m in range(root + 5, root + 9) if m % 12 in p.chord(beat)[2]), root)
            m = root if c == "0" else fifth if c == "9" else last[int(c) - 1]
            p.play(stem, how, [(beat, 2.0, m, v * (1.15 if c == "0" else 0.92 if i % 2 else 1))], pan)


def low_end(p, how, first, bars, shape, v=0.65, low=33):
    """A bass line: (beat in the bar, beats, r for the root, f for the fifth, o for the octave)."""
    for bar in range(first, first + bars):
        for at, length, what in shape:
            beat = bar * p.meter + at
            root = p.bass(beat, low)
            tones = p.chord(beat)[2]
            m = root + (0 if what == "r" else 12 if what == "o" else 7 if (root + 7) % 12 in tones else 12)
            p.play("bass", how, [(beat, length, m, v if what == "r" else v * 0.8)], 0)


def shift(notes, by, softer=1.0):
    return [(b, n, m + by, v * softer) for b, n, m, v in notes]


def field():
    """A grass strip in the morning: two guitars, a low whistle, a foot on the porch."""
    p, key = Piece("field", 88, 4, 56, 0.54), 62
    intro = p.section("1:a | 4:M7/1 | 1:a | 5:7s", key)
    a1, a2, b1 = p.section(HOME, key), p.section(FAR, key), p.section(OUTWARD, key)
    c = p.section("1:a | b7 | 4:a | 1:a | 1:a | b7:M7 | 4:M7 | 5:s", key)
    a3, b2 = p.section(HOME, key), p.section(OUTWARD, key)
    out = p.section("1:a | 4:M7/1 | 1:a | 1:a", key)
    picking(p, "picking", band.steel, intro, 28, "03249143", pan=-0.35)
    picking(p, "picking", band.steel, c, 8, "0234.342", v=0.5, pan=-0.35)
    picking(p, "picking", band.steel, a3, 18, "03249143", pan=-0.35)
    picking(p, "picking", band.steel, out + 2, 1, "02341...", v=0.5, pan=-0.35)
    p.play("picking", band.steel, [((out + 3) * 4 + i * 0.12, 4, m, 0.45) for i, m in enumerate((50, 57, 62, 66))], -0.35)
    lead = p.tune(A, a1, key) + p.tune("3:1.5 5:.5 8:2 | b7:1.5 6:.5 4:2 | 6:1.5 5:.5 4:1 6:1 | 5:3 -:1 | 3:1.5 5:.5 9:2 | 8:1 b7:1 4:2 | 4:1 5:1 6:1 8:1 | 9:1 5:3", c, key)
    p.play("guitar", band.steel, lead, 0.3, ring=1.5)
    # The guitar answers in the gaps of the whistle.
    p.play("guitar", band.steel, p.tune("-:4 | -:4 | -:4 | -:2 5:.5 6:.5 8:1 | -:4 | -:4 | -:4 | -:1.5 3:.5 5:.5 6:.5 5:1", a2, key), 0.3, ring=2)
    p.play("guitar", band.steel, p.tune("-:4 | -:4 | -:4 | -:2 3:.5 5:.5 8:1 | -:4 | -:4 | -:4 | -:4", b2, key), 0.3, ring=2)
    p.play("guitar", band.steel, p.tune(B, b1, key), 0.3, ring=1.5)
    p.play("guitar", band.steel, shift(p.tune(A, a3, key), 0, 0.85), 0.3, ring=1.5)
    p.blow("whistle", "whistle", p.tune(A, a2, key + 12), 0.1, 0.9)
    p.blow("whistle", "whistle", p.tune("3:4 | 6:4 | 4:4 | 2:4 | 3:4 | 1:4 | 2:2 2:2 | 1:3 -:1", a3, key + 12), 0.1, 0.7)
    p.blow("whistle", "whistle", p.tune(B, b2, key + 12), 0.1, 0.9)
    low_end(p, band.upright, a1, 24, [(0, 1.6, "r"), (2, 1, "f"), (3.5, 0.5, "r")])
    low_end(p, band.upright, c, 8, [(0, 3.5, "r")], 0.55)
    low_end(p, band.upright, a3, 16, [(0, 1.6, "r"), (2, 1, "f"), (3.5, 0.5, "r")])
    low_end(p, band.upright, out, 1, [(0, 3.5, "r")], 0.5)
    for first, bars in ((b1, 16), (a3, 20)):
        p.hold("harmonium", band.pad, first, bars, 54, 69, 3, 0.5)
    for first, bars in ((a2, 16), (a3, 16)):
        p.beatbox("foot", "tap", first, bars, "7...5...", 0.5)
        p.beatbox("shaker", "shaker", first, bars, "3275", 0.5, 0.45)
    return p, p.mix({"picking": (-3, 0.25), "guitar": (0, 0.35), "whistle": (-4, 0.6), "bass": (-3.5, 0.08), "harmonium": (-10, 0.5), "foot": (-17, 0.2), "shaker": (-23, 0.2)}, 1.6)


def municipal():
    """The town's own airport: a soft piano waltz with a clarinet, and a little pride."""
    p, key = Piece("municipal", 104, 3, 88), 65
    intro = p.section("1:a | 4:M7/1 | 1:a | 5:7s", key)
    a1, a2, b1, a3 = p.section(HOME, key), p.section(FAR, key), p.section(OUTWARD, key), p.section(HOME, key)
    c = p.section("6:-7 | 6:-7 | 4:M7 | 4:M7 | 1:a/3 | 1:a/3 | 5:s | 5 | b6:M7 | b6:M7 | b7:a | b7:a | 4:a | 4:M7 | 5:7s | 5:7", key)
    a4, b2, a5 = p.section(FAR, key), p.section(OUTWARD, key), p.section(HOME, key)
    solo = p.section("4:M7 | 1:a/3 | 2:-7 | 6:-7 | 4:M7 | 1:a/3 | 2:-7 | 5:7s", key)
    out = p.section("1:a | 4:M7/1 | 1:a | 1:a", key)
    picking(p, "piano", band.felt_piano, intro, 36, "0.2341", 53, 70, 0.45, -0.15, 41)
    picking(p, "piano", band.felt_piano, c, 16, "0.234.0.243.", 53, 70, 0.4, -0.15, 41)
    picking(p, "piano", band.felt_piano, a4, 34, "0.2341", 53, 70, 0.47, -0.15, 41)
    picking(p, "piano", band.felt_piano, out + 2, 1, "0.23..", 53, 70, 0.4, -0.15, 41)
    p.play("piano", band.felt_piano, [((out + 3) * 3 + i * 0.1, 3, m, 0.4) for i, m in enumerate((41, 60, 65, 69))], -0.15)
    p.play("keys", band.felt_piano, p.tune(A3, a1, key) + p.tune("6:3 | 5:2 8:1 | 6:1 5:1 4:1 | 3:3 | 6:1 8:1 10:1 | 9:1 8:1 5:1 | 6:2 4:1 | 5:3", solo, key), 0.15, ring=1.15)
    p.play("keys", band.felt_piano, shift(p.tune(B3, b2, key), 12, 0.8) , 0.15, ring=1.15)
    p.blow("clarinet", "clarinet", p.tune(A3, a2, key) + p.tune(B3, b1, key), 0.2, 0.9)
    p.blow("clarinet", "clarinet", p.tune("-:3 | -:1 6,:1 1:1 | 2:3 | -:3 | 3:3 | 1:2.5 -:.5 | 2:1.5 7,:1.5 | 1:2.5 -:.5", a3, key), 0.2, 0.7)
    p.play("keys", band.felt_piano, p.tune(A3, a3, key), 0.15, ring=1.15)
    p.blow("clarinet", "clarinet", p.tune("3:3 | 5:2 6:1 | 8:3 | 6:2 5:1 | 5:3 | 3:2 5:1 | 2:3 | 2:2 3:1 | b3:3 | 5:2 8:1 | 9:3 | 8:2 b7:1 | 6:3 | 8:2 6:1 | 5:3 | 5:2 -:1", c, key), 0.2, 0.85)
    p.blow("clarinet", "clarinet", p.tune(A3, a4, key) + p.tune("3:3 | 7,:3 | 1:3 | 3:2.5 -:.5 | 3:3 | 2:3 | 1:3 | 2:2 -:1", b2, key) + p.tune(A3, a5, key), 0.2, 0.9)
    bells = "-:2 8:.5 9:.5 | -:3 | -:3 | -:2 5:.5 6:.5 | -:3 | -:3 | -:3 | -:1 5:.5 8:.5 12:1"
    for first in (a2, a4, a5):
        p.play("bells", band.bell, p.tune(bells, first, key + 12), 0.45)
    p.play("bells", band.bell, p.tune("-:1 5:1 8:1 | -:3 | -:1 5:1 9:1 | -:3", out, key + 12), 0.45)
    low_end(p, band.upright, a2, 40, [(0, 2.2, "r")], 0.6)
    low_end(p, band.upright, a4, 24, [(0, 1.8, "r"), (2, 0.9, "f")], 0.62)
    low_end(p, band.upright, solo, 9, [(0, 2.6, "r")], 0.5)
    for first, bars, v in ((b1, 8, 0.5), (c, 16, 0.6), (a4, 24, 0.6), (out, 3, 0.4)):
        p.hold("strings", band.strings, first, bars, 55, 72, 3, v)
    p.beatbox("brushes", "brush", a2, 24, "0.4.3.", 0.5, 0.2)
    p.beatbox("brushes", "sweep", a2, 24, "5..", 1, -0.2)
    p.beatbox("brushes", "brush", a4, 24, "0.5.4.", 0.5, 0.2)
    p.beatbox("brushes", "sweep", a4, 24, "6..", 1, -0.2)
    p.beatbox("brushes", "swell", c + 6, 2, "3.....", 1)
    return p, p.mix({"piano": (-4.5, 0.3), "keys": (-0.5, 0.35), "clarinet": (-1.5, 0.45), "bells": (-14, 0.7), "bass": (-4.5, 0.08), "strings": (-9.5, 0.55), "brushes": (-20, 0.25)}, 2.0)


def executive():
    """The first jets, at dusk: electric piano, vibraphone, a flute and brushes, unhurried."""
    p, key = Piece("executive", 80, 4, 52, 0.57), 63
    intro = p.section("1:M9 | 4:M9 | 1:M9 | 5:9s", key)
    a1 = p.section("1:M9 | 4:M9 | 2:-9 | 5:9s | 6:-9 | 4:M9 | 2:-9+5:9s | 1:6a", key)
    a2 = p.section("1:M9 | b7:M7 | 4:M9 | 5:9s | 6:-9 | 4:M9 | 2:-9+5:9s | 1:6a", key)
    b1 = p.section("6:-9 | 3:-7 | 4:M9 | 1:M9/3 | 6:-9 | 3:-7 | 4:M9 | 5:9s", key)
    c = p.section("b6:M9 | b7:6 | 1:6a | 1:6a | b6:M9 | b7:6 | 2:-9 | 5:9s", key)
    a3 = p.section("1:M9 | b7:M7 | 4:M9 | 5:9s | 6:-9 | 4:M9 | 2:-9+5:9s | 1:6a", key)
    b2 = p.section("6:-9 | 3:-7 | 4:M9 | 1:M9/3 | b6:M9 | b7:6 | 4:M9 | 1:6a", key)
    last = None
    for bar in range(p.bars):
        quiet = 0.8 if bar < a1 or bar >= b2 + 6 else 1
        for at, length in ((0, 1.4), (1.5, 2.4)) if bar % 2 == 0 else ((0, 2.4), (2.5, 1.4)):
            beat = bar * 4 + at
            last = p.voicing(beat, 53, 70, 4, last)
            for i, m in enumerate(last):
                p.play("keys", band.electric_piano, [(beat + i * 0.012, length, m, (0.5 if at else 0.6) * quiet)], -0.2)
    p.play("vibes", band.vibraphone, p.tune("-:2 5:.5 8:1.5 | -:4 | -:2 5:.5 9:1.5 | -:4", intro, key), 0.25)
    p.play("vibes", band.vibraphone, p.tune(A, a1, key) + p.tune(B, b1, key), 0.25)
    p.play("vibes", band.vibraphone, p.tune("-:4 | -:4 | -:4 | -:2 8:.5 9:.5 12:1 | -:4 | -:4 | -:4 | -:1.5 5:.5 8:.5 9:.5 12:1", a2, key), 0.25)
    p.play("vibes", band.vibraphone, shift(p.tune(A, a3, key), 0, 0.85), 0.25)
    p.blow("flute", "flute", p.tune(A, a2, key + 12), 0.05, 0.85)
    p.blow("flute", "flute", p.tune("3:4 | 6:4 | 5:2 4:2 | 2:4 | 3:4 | 3:2 1:2 | 2:2 4:2 | 3:3 -:1", a3, key + 12), 0.05, 0.75)
    p.blow("flute", "flute", p.tune("8:1 7:.5 6:2.5 | 5:1 3:.5 5:2.5 | 6:1 5:.5 4:1.5 6:1 | 5:3 -:1 | b3:1 5:.5 8:2.5 | b7:1 8:.5 9:2.5 | 8:1.5 6:.5 5:2 | 5:3 -:1", b2, key), 0.05, 0.9)
    p.play("guitar", band.nylon, p.tune("b3:1.5 5:.5 8:2 | 9:1.5 8:.5 b7:2 | 5:3 6:1 | 5:3 -:1 | 8:1.5 b7:.5 5:2 | 4:1 5:1 b7:2 | 6:1.5 8:.5 4:2 | 5:2 -:2", c, key), 0.35, ring=1.5)
    picking(p, "strum", band.nylon, a2, 16, "..2.43.1", 51, 67, 0.45, 0.4, 39)
    picking(p, "strum", band.nylon, a3, 14, "..2.43.1", 51, 67, 0.45, 0.4, 39)
    low_end(p, band.upright, a1, 24, [(0, 1.4, "r"), (1.5, 1.2, "f"), (3, 0.9, "r")], 0.62)
    low_end(p, band.upright, c, 8, [(0, 2.8, "r"), (3, 0.8, "f")], 0.55)
    low_end(p, band.upright, a3, 14, [(0, 1.4, "r"), (1.5, 1.2, "f"), (3, 0.9, "r")], 0.62)
    low_end(p, band.upright, b2 + 6, 2, [(0, 3.6, "r")], 0.5)
    for first, bars in ((a2, 16), (c, 8), (a3, 16)):
        p.hold("pad", band.strings, first, bars, 55, 72, 3, 0.45)
    for first, bars in ((a1, 24), (a3, 14)):
        p.beatbox("brushes", "brush", first, bars, "..5...4.", 0.5, 0.15)
        p.beatbox("brushes", "sweep", first, bars, "6.5.", 1, -0.2)
        p.beatbox("brushes", "tap", first, bars, "5..3....", 0.5, 0, 0.8)
    p.beatbox("brushes", "sweep", c, 8, "5.4.", 1, -0.2)
    return p, p.mix({"keys": (-3.5, 0.35), "vibes": (-1, 0.5), "flute": (-3, 0.6), "guitar": (-0.5, 0.45), "strum": (-10, 0.4), "bass": (-1.5, 0.08), "pad": (-11, 0.6), "brushes": (-18, 0.3)}, 2.1)


def regional():
    """Airlines, and somewhere to be: running marimba, soft drums, and a horn that calls over the top."""
    p, key = Piece("regional", 104, 4, 68), 67
    intro = p.section("1:a | 1:a | 4:M7/1 | 4:M7/1 | 1:a | 1:a | 4:M7/1 | 5:s", key)
    a1, a2, b1 = p.section(HOME, key), p.section(FAR, key), p.section(OUTWARD, key)
    c = p.section("4:M9 | 4:M9 | 6:-7 | 5:s | 4:M9 | 1:a/3 | 2:-7 | 5:7s", key)
    a3, b2 = p.section(FAR, key), p.section(OUTWARD, key)
    a4 = p.section(HOME, key)
    out = p.section("4:M7/1 | 1:a | 4:M7/1 | 1:a", key)
    picking(p, "marimba", band.marimba, intro, 32, "13241324", 59, 76, 0.5, -0.4, 43)
    picking(p, "marimba", band.marimba, c, 8, "1.2.3.4.", 59, 76, 0.42, -0.4, 43)
    picking(p, "marimba", band.marimba, a3, 26, "13241324", 59, 76, 0.5, -0.4, 43)
    picking(p, "marimba", band.marimba, out + 2, 1, "1.2.3.4.", 59, 76, 0.4, -0.4, 43)
    picking(p, "guitar", band.muted, a2, 16, "0.2.13.2", 55, 71, 0.55, 0.4, 43)
    picking(p, "guitar", band.steel, c, 8, "0234.342", 52, 69, 0.45, 0.4, 43)
    picking(p, "guitar", band.muted, a3, 24, "0.2.13.2", 55, 71, 0.55, 0.4, 43)
    p.play("piano", band.felt_piano, p.tune(A, a1, key) + p.tune(A, a4, key), 0.1, ring=1.3)
    p.play("piano", band.felt_piano, p.tune("-:4 | -:2 5:.5 6:.5 8:1 | -:4 | -:2 5:.5 8:.5 9:1 | -:4 | -:4 | -:4 | -:1.5 5:.5 8:.5 9:.5 12:1", a2, key), 0.1, ring=2)
    p.play("piano", band.felt_piano, p.tune("-:2 8:.5 9:.5 12:1 | -:4 | -:2 5:.5 8:.5 10:1 | -:4 | -:2 8:.5 9:.5 12:1 | -:4 | -:4 | -:4", c, key), 0.1, ring=2.5)
    p.play("piano", band.felt_piano, shift(p.tune(B, b2, key), 0, 0.85), 0.1, ring=1.3)
    p.play("piano", band.felt_piano, p.tune("-:2 5:.5 6:.5 8:1 | -:4 | -:2 5:.5 6:.5 8:1 | 5:4", out, key), 0.1, ring=2)
    p.blow("horn", "horn", p.tune(A, a2, key - 12), 0.15, 0.8)
    p.blow("horn", "horn", p.tune(B, b1, key - 12), 0.15, 0.85)
    p.blow("horn", "horn", p.tune("6:3 5:1 | 8:4 | 8:1.5 7:.5 3:2 | 2:3 -:1 | 6:1.5 8:.5 10:2 | 9:1 8:1 5:2 | 4:1.5 6:.5 8:2 | 9:3 -:1", c, key - 12), 0.15, 0.8)
    p.blow("horn", "horn", p.tune(A, a3, key - 12), 0.15, 0.95)
    p.blow("horn", "horn", p.tune("3:4 | 7,:4 | 1:4 | 3:3 -:1 | 3:4 | 2:4 | 1:4 | 2:3 -:1", b2, key - 12), 0.15, 0.75)
    line = [(0, 1.3, "r"), (1.5, 0.45, "r"), (2, 1.4, "f"), (3.5, 0.45, "o")]
    low_end(p, band.electric_bass, intro + 4, 4, [(0, 3.6, "r")], 0.5)
    low_end(p, band.electric_bass, a1, 24, line, 0.6)
    low_end(p, band.electric_bass, c, 8, [(0, 3.6, "r")], 0.55)
    low_end(p, band.electric_bass, a3, 24, line, 0.62)
    low_end(p, band.electric_bass, out, 3, [(0, 3.6, "r")], 0.5)
    for first, bars, v in ((a2, 16, 0.5), (c, 8, 0.55), (a3, 16, 0.65), (a4, 12, 0.45)):
        p.hold("strings", band.strings, first, bars, 57, 76, 3, v)
    for first, bars in ((a1, 24), (a3, 24)):
        p.beatbox("drums", "kick", first, bars, "7...05..7.0.5...", 0.5)
        p.beatbox("drums", "brush", first, bars, "..6...6.", 0.5, 0.1)
        p.beatbox("drums", "shaker", first, bars, "4253", 0.5, -0.35, 0.8)
    p.beatbox("drums", "low tom", c, 8, "5...3.4.", 0.5, -0.25)
    p.beatbox("drums", "tom", c, 8, "......3.....3.3.", 0.5, 0.25)
    p.beatbox("drums", "swell", c + 6, 1, "...3", 1)
    return p, p.mix({"marimba": (-8, 0.4), "guitar": (-11, 0.3), "piano": (-1, 0.35), "horn": (-2, 0.55), "bass": (-1.5, 0.05), "strings": (-9, 0.55), "drums": (-10.5, 0.15)}, 1.9)


def international():
    """The whole world on the board: wide strings, a running pattern, and the tune at half pace, then in a new key."""
    p, key, up = Piece("international", 92, 4, 68), 60, 62
    intro = p.section("1:a | 1:a | b6:M7 | b7:a | 1:a | 1:a | b6:M7 | b7:a", key)
    wide = p.section("1:a | 1:M9 | 4:M7/1 | 4:M7/1 | 2:-7 | 2:-9 | 5:7s | 5:7s | 6:-7 | 6:-9 | 4:M9 | 4:M9 | 2:-7 | 5:7s | 1:a | 1:a", key)
    b1 = p.section(OUTWARD, key)
    a2 = p.section(FAR, key)
    c = p.section("b3:M9 | b3:M9 | b7:a | b7:a | 4:-7 | b6:M7 | 2:-7 | 6:7s", key)       # leaves home, and arrives a step higher
    a3, b2 = p.section(FAR, up), p.section(OUTWARD, up)
    out = p.section("1:a/5 | b7:a | 1:a | 1:a", key)
    for first, bars, v in ((intro, 24, 0.45), (b1, 16, 0.5), (c, 8, 0.42), (a3, 16, 0.55), (out, 3, 0.4)):
        picking(p, "pattern", band.soft_pluck, first, bars, "1324314213243142", 60, 79, v, 0.35, 48, 0.5)
    slow = "1:2 2:1 5:1 | 5:4 | 4:2 3:1 2:1 | 3:4 | 6,:2 1:1 4:1 | 4:4 | 3:2 2:1 1:1 | 2:4 | 1:2 2:1 5:1 | 5:4 | 6:2 5:1 3:1 | 5:4 | 4:2 3:1 1:1 | 2:2 7,:2 | 1:4 | -:4"
    p.play("piano", band.felt_piano, p.tune(slow, wide, key + 12), -0.1, ring=1.6)
    p.play("piano", band.felt_piano, shift(p.tune(slow, wide, key), 0, 0.7), -0.1, ring=1.6)
    p.play("piano", band.felt_piano, p.tune(B, b1, key), -0.1, ring=1.4)
    p.play("piano", band.felt_piano, p.tune("-:2 5:.5 6:.5 8:1 | -:4 | -:2 5:.5 6:.5 8:1 | -:2 5:.5 8:.5 9:1 | -:4 | -:4 | -:4 | -:1.5 5:.5 8:.5 9:.5 12:1", a3, up), -0.1, ring=2)
    p.play("piano", band.felt_piano, p.tune("-:2 5:.5 8:.5 9:1 | -:4 | -:2 5:.5 8:.5 9:1 | -:4", out, key), -0.1, ring=2)
    p.blow("horn", "horn", p.tune("-:4 | -:4 | -:4 | -:4 | 5:3 1:1 | 5:4 | b6:2 5:1 b3:1 | 4:3 -:1", intro, key), 0.15, 0.65)
    p.blow("horn", "horn", p.tune(A, a2, key), 0.15, 0.85)
    p.blow("horn", "horn", p.tune("5:3 b7:1 | 9:4 | 9:1.5 8:.5 b7:2 | 4:3 -:1 | b6:1.5 b7:.5 8:2 | b10:2 8:2 | 8:1.5 6:.5 4:2 | 6:3 -:1", c, key), 0.15, 0.8)
    p.blow("horn", "horn", p.tune(A, a3, up) + p.tune(B, b2, up), 0.15, 0.95)
    p.play("bells", band.bell, p.tune("-:1 5:1 8:1 9:1 | -:4 | -:4 | -:4 | -:1 5:1 8:1 9:1 | -:4 | -:4 | -:4", a2, key + 12) + p.tune("-:1 5:1 8:1 9:1 | -:4 | -:4 | -:4 | -:1 5:1 8:1 9:1 | -:4 | -:4 | -:4", a3, up + 12), 0.5)
    low_end(p, band.electric_bass, wide, 16, [(0, 3.7, "r")], 0.5)
    low_end(p, band.electric_bass, b1, 16, [(0, 1.4, "r"), (1.5, 1.4, "r"), (3, 0.9, "f")], 0.58)
    low_end(p, band.electric_bass, c, 8, [(0, 3.7, "r")], 0.55)
    low_end(p, band.electric_bass, a3, 16, [(0, 1.4, "r"), (1.5, 1.4, "r"), (3, 0.9, "f")], 0.62)
    low_end(p, band.electric_bass, out, 3, [(0, 3.7, "r")], 0.5)
    p.hold("pad", band.pad, intro, 68, 52, 69, 3, 0.5)
    for first, bars, v in ((wide + 8, 8, 0.4), (b1, 16, 0.55), (c, 8, 0.6), (a3, 16, 0.7), (out, 2, 0.4)):
        p.hold("strings", band.strings, first, bars, 60, 79, 4, v)
    for first, bars in ((b1, 16), (a3, 16)):
        p.beatbox("drums", "kick", first, bars, "7.0.6..3", 0.5)
        p.beatbox("drums", "brush", first, bars, "..5...5.", 0.5, 0.1)
        p.beatbox("drums", "shaker", first, bars, "42534253", 0.5, -0.4, 0.8)
    p.beatbox("drums", "low tom", wide + 8, 8, "5.....3.", 0.5, -0.25)
    p.beatbox("drums", "low tom", c, 8, "6..3..4.", 0.5, -0.25)
    p.beatbox("drums", "tom", c, 8, "....3..34...3.33", 0.5, 0.25)
    for bar in (b1 - 1, c + 7):
        p.beatbox("drums", "swell", bar, 1, ".3..", 1)
    return p, p.mix({"pattern": (-10, 0.5), "piano": (-1, 0.45), "horn": (-1.5, 0.6), "bells": (-15, 0.8), "bass": (-1.5, 0.05), "pad": (-9, 0.5), "strings": (-7, 0.6), "drums": (-11, 0.2)}, 2.6, 4600)


TRACKS = {"field": field, "municipal": municipal, "executive": executive, "regional": regional, "international": international}


def make(name):
    band.rng = np.random.default_rng(sum(map(ord, name)))
    p, sound = TRACKS[name]()
    return p, sound


def save(name, folder=OUT, quality=4):
    p, sound = make(name)
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, name + ".ogg")
    with tempfile.NamedTemporaryFile(suffix=".raw") as f:
        f.write(sound.T.astype("<f4").tobytes())
        f.flush()
        subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-f", "f32le", "-ar", str(RATE), "-ac", "2", "-i", f.name, "-c:a", "libvorbis", "-q:a", str(quality), "-fflags", "+bitexact", "-map_metadata", "-1", path], check=True)
    seam = np.abs(sound[:, 0] - sound[:, -1]).max()
    inside = np.abs(np.diff(sound)).max()
    return f"{name}: {p.n / RATE:.0f} s, {p.bars} bars, {os.path.getsize(path) / 1e6:.1f} MB, peak {np.abs(sound).max():.2f}, seam {seam:.4f} (largest step inside {inside:.4f}), clashes {p.clashes()}"


if __name__ == "__main__":
    names = [a for a in sys.argv[1:] if not a.startswith("-")] or list(TRACKS)
    with ProcessPoolExecutor() as pool:
        for line in pool.map(save, names):
            print(line)
