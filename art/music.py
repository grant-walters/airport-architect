"""Writes the background music: one looping track for each airport title, in game/music/.

    python3 art/music.py                  all of them
    python3 art/music.py field regional   only these

Each title has a song of its own, with its own tune, chords, rhythm and pace. Made to be calm but adventurous. Tunes,
chords and instruments were written for this game, by Claude. Needs numpy, scipy and ffmpeg.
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
    """A grass strip on a slow morning: a loping guitar shuffle, somebody whistling, a foot on the porch."""
    p, key = Piece("field", 100, 4, 64, 0.64), 67
    verse = "1:a | 1:a | b7:a | 4:a | 1:a | 1:a | 4:a | 5:s | 6:-7 | 4:a | 1:a | 1:a/3 | b7:a | 4:a | 1:a | 1:a"
    tune = """3:1.5 2:.5 1:1 6,:1 | 5,:2.5 -:.5 5,:.5 6,:.5 | b7,:1 1:.5 2:1.5 4:1 | 1:3 -:1 | 3:1.5 2:.5 1:1 6,:1 | 5,:1 1:.5 3:1.5 5:1 | 6:1.5 5:.5 4:1 1:1 | 2:3 -:1
        | 3:.5 5:1 3:.5 1:2 | 6,:.5 1:1 6,:.5 4,:2 | 5,:.5 1:1 2:.5 3:2 | 5:3 -:1 | 4:1 2:.5 b7,:2.5 | 1:1 6,:.5 4,:2.5 | 5,:1 6,:1 1:2 | 1:2 -:2"""
    intro = p.section("1:a | 1:a | b7:a | 4:a", key)
    a1, a2 = p.section(verse, key), p.section(verse, key)
    b1 = p.section("2:-7 | 2:-7 | 4:M7 | 1:a | 2:-7 | b3:M7 | 4:a | 5:7s", key)
    a3 = p.section(verse, key)
    out = p.section("b7:a | 4:a | 1:a | 1:a", key)
    # Thumb, brush, thumb, brush: the bass note and then the chord.
    last = None
    for bar in range(p.bars - 1):
        last, root = p.voicing(bar * 4, 55, 71, 3, last), p.bass(bar * 4, 40)
        fifth = root - 5 if root >= 45 else root + 7
        calm = 0.8 if bar < 4 or b1 <= bar < a3 or bar >= out else 1
        p.play("strum", band.steel, [(bar * 4, 1.8, root, 0.62 * calm), (bar * 4 + 2, 1.8, fifth, 0.52 * calm)], -0.3)
        for at, v in ((1, 0.5), (3, 0.5), (3.5, 0.3)) if bar % 2 else ((1, 0.5), (1.5, 0.28), (3, 0.5)):
            p.play("strum", band.steel, [(bar * 4 + at + i * 0.02, 0.9, m, v * calm) for i, m in enumerate(last)], -0.3, 0.003)
    p.play("strum", band.steel, [((p.bars - 1) * 4 + i * 0.12, 4, m, 0.45) for i, m in enumerate((43, 50, 55, 59, 67))], -0.3)
    p.play("guitar", band.steel, p.tune(tune, a1, key), 0.3, ring=1.3)
    p.play("guitar", band.steel, p.tune("4:2 2:.5 4:1.5 | 6:3 5:1 | 5:1.5 4:.5 3:2 | 5:3 -:1 | 4:2 2:.5 4:1.5 | 5:1.5 b7:.5 9:2 | 8:1.5 6:.5 4:2 | 5:3 -:1", b1, key), 0.3, ring=1.3)
    p.play("guitar", band.steel, p.tune("-:4 | -:2 1:.5 2:.5 3:1 | -:4 | -:1 4:.5 5:.5 6:2 | -:4 | -:4 | -:4 | -:1 5:.5 4:.5 2:2 | -:4 | -:4 | -:4 | -:1 5:.5 6:.5 5:2 | -:4 | -:4 | -:4 | -:2 5:.5 3:.5 1:1", a2, key), 0.3, ring=1.8)
    p.blow("whistle", "whistle", p.tune(tune, a2, key + 12), 0.1, 0.85)
    p.play("guitar", band.steel, p.tune(tune, a3, key), 0.3, ring=1.3)
    p.blow("whistle", "whistle", p.tune("5:4 | 3:3 -:1 | 4:4 | 6:3 -:1 | 5:4 | 3:3 -:1 | 4:4 | 5:3 -:1 | 5:4 | 6:3 -:1 | 5:4 | 3:3 -:1 | 4:4 | 4:3 -:1 | 3:4 | 3:3 -:1", a3, key), 0.1, 0.6)
    p.blow("whistle", "whistle", p.tune("4:1 2:.5 b7,:2.5 | 1:3 -:1 | -:4 | -:4", out, key + 12), 0.1, 0.65)
    low_end(p, band.upright, a1, 32, [(0, 1.7, "r"), (2, 1.6, "f")], 0.6)
    low_end(p, band.upright, b1, 8, [(0, 3.6, "r")], 0.55)
    low_end(p, band.upright, a3, 18, [(0, 1.7, "r"), (2, 1.6, "f")], 0.62)
    p.hold("harmonium", band.pad, b1, 28, 55, 71, 3, 0.5)
    for first in (a2, a3):
        p.beatbox("foot", "tap", first, 16, "6...6...", 0.5)
        p.beatbox("shaker", "shaker", first, 16, "2.632.63", 0.5, 0.45)
    return p, p.mix({"strum": (-5, 0.22), "guitar": (0, 0.35), "whistle": (-3.5, 0.6), "bass": (-4, 0.08), "harmonium": (-11, 0.5), "foot": (-17, 0.2), "shaker": (-23, 0.2)}, 1.4)


def municipal():
    """The town's own airport: a gentle bandstand march, with a piano, a clarinet and old-fashioned chords."""
    p, key = Piece("municipal", 84, 4, 54), 58
    trio = key + 5                                                # marches change key for their middle part
    verse = "1:a | 3:7 | 6:- | 1:7 | 4:M7 | 4:- | 1:a/5 | 2:7+5:7 | 1:a | 3:7 | 6:- | 1:7 | 4:M7 | 2:7 | 5:7s+5:7 | 1:a"
    tune = """3:1.5 4:.5 5:1 8:1 | 7:1.5 #5:.5 3:2 | 6:.75 7:.25 8:1 6:1 3:1 | 5:3 -:1 | 6:1.5 5:.5 4:1 6:1 | 8:1.5 b6:.5 4:2 | 3:.75 4:.25 5:1 3:1 1:1 | 2:1 #4:1 5:2
        | 3:1.5 4:.5 5:1 8:1 | 7:1.5 #5:.5 3:2 | 6:.75 7:.25 8:1 10:1 8:1 | b7:3 -:1 | 6:1.5 8:.5 10:1 8:1 | 9:1.5 8:.5 #4:2 | 5:1 8:1 9:1 7:1 | 8:3 -:1"""
    intro = p.section("1:a | 4:-/1 | 1:a | 5:7s", key)
    a1 = p.section(verse, key)
    c = p.section("1:a | 1:a | 5:7/2 | 1:a | 4:M7 | 1:a/3 | 2:7 | 5:7 | 1:a | 1:a | 3:7 | 6:- | 4:M7 | 4:- | 1:a/5+5:7 | 1:a", trio)
    a2 = p.section(verse, key)
    out = p.section("4:-/1 | 1:a", key)
    # Left hand on one and three, right hand on two and four.
    last = None
    for bar in range(p.bars - 1):
        soft = 0.8 if bar < a1 or c <= bar < a2 or bar >= out else 1
        for at in range(4):
            beat = bar * 4 + at
            if at % 2 == 0:
                root = p.bass(beat, 36)
                p.play("piano", band.felt_piano, [(beat, 1.3, root if at == 0 or p.chord(beat)[0] == beat else root + 7 if (root + 7) % 12 in p.chord(beat)[2] else root, 0.5 * soft)], -0.15)
            else:
                last = p.voicing(beat, 53, 69, 3, last)
                p.play("piano", band.felt_piano, [(beat, 0.7, m, 0.38 * soft) for m in last], -0.15, 0.004)
    p.play("piano", band.felt_piano, [((p.bars - 1) * 4 + i * 0.1, 4, m, 0.42) for i, m in enumerate((34, 53, 58, 62, 65))], -0.15)
    p.play("keys", band.felt_piano, p.tune("5:1.5 6:.5 5:2 | b6:1.5 5:.5 4:2 | 5:1.5 6:.5 5:2 | 5:1 4:1 2:2", intro, key + 12), 0.15, ring=1.2)
    p.play("keys", band.felt_piano, p.tune(tune, a1, key + 12), 0.15, ring=1.1)
    p.play("keys", band.felt_piano, shift(p.tune(tune, a2, key + 12), 0, 0.8), 0.15, ring=1.1)
    p.blow("clarinet", "clarinet", p.tune("""5:3 6:1 | 5:2 3:2 | 4:3 5:1 | 3:3.5 -:.5 | 6:3 8:1 | 5:2 3:2 | #4:2 6:2 | 5:3 -:1
        | 5:3 6:1 | 5:2 8:2 | 7:2 #5:2 | 6:3.5 -:.5 | 8:3 6:1 | b6:2 4:2 | 5:2 4:1 2:1 | 1:3 -:1""", c, trio), 0.2, 0.85)
    p.blow("clarinet", "clarinet", p.tune(tune, a2, key), 0.2, 0.9)
    p.blow("horn", "horn", p.tune("-:4 | -:4 | -:4 | -:1 1:1 3:1 5:1 | 6:4 | b6:3 -:1 | 5:4 | #4:2 4:2 | 5:4 | #5:3 -:1 | 6:4 | b7:3 -:1 | 6:4 | #4:3 -:1 | 5:2 4:2 | 3:3 -:1", a2, key - 12), -0.2, 0.65)
    p.play("bells", band.bell, p.tune("-:2 5:.5 6:.5 8:1 | -:4 | -:4 | 9:4 | -:4 | -:4 | -:4 | -:2 5:1 9:1 | -:2 5:.5 6:.5 8:1 | -:4 | -:4 | 8:4 | -:4 | -:4 | -:4 | 5:1 8:1 10:2", c, trio + 12), 0.45)
    p.play("bells", band.bell, p.tune("-:4 | -:4 | -:4 | -:2 b7:1 8:1 | -:4 | -:4 | -:4 | -:4 | -:4 | -:4 | -:4 | -:2 b7:1 8:1 | -:4 | -:4 | -:4 | 5:1 8:1 10:2", a2, key + 24), 0.45)
    low_end(p, band.upright, c, 32, [(0, 1.7, "r"), (2, 1.6, "f")], 0.55)
    p.hold("strings", band.strings, c, 33, 55, 72, 3, 0.5)
    p.beatbox("drums", "brush", a1 + 8, 8, "3.5.3.53", 0.5, 0.15, 0.8)
    p.beatbox("drums", "brush", a2, 16, "3.6.3.633.6.3365", 0.5, 0.15)
    p.beatbox("drums", "kick", a2, 16, "5...4...", 0.5)
    p.beatbox("drums", "sweep", c, 16, "5.4.", 1, -0.2)
    return p, p.mix({"piano": (-5, 0.25), "keys": (-0.5, 0.3), "clarinet": (-1.5, 0.45), "horn": (-6.5, 0.5), "bells": (-15, 0.7), "bass": (-6, 0.08), "strings": (-10, 0.55), "drums": (-17, 0.2)}, 2.0)


def executive():
    """The first jets, at dusk: a cool bossa nova in a minor key, with nylon guitar, flute and vibraphone."""
    p, key = Piece("executive", 126, 4, 76), 60
    vamp = "1:-9 | 1:-9 | 4:9 | 4:9"
    verse = "1:-9 | 1:-9 | 4:9 | 4:9 | 1:-9 | 1:-9 | 4:9 | 4:9 | b6:M9 | b6:M9 | b3:M9 | b3:M9 | 2:h | 5:7 | 1:-9 | 1:-9"
    tune = """-:1.5 5:.5 b7:.5 8:1.5 | 9:1.5 b10:.5 9:1 8:1 | 6:3 5:1 | -:4 | -:1.5 5:.5 b7:.5 8:1.5 | b10:1.5 9:.5 8:1 b7:1 | 6:1.5 8:2.5 | -:4
        | b10:1.5 9:.5 8:2 | b7:1 8:1 5:2 | b7:1.5 8:.5 b7:1 5:1 | 4:1 5:3 | b6:1.5 5:.5 4:2 | 5:1 4:1 2:2 | 1:3.5 -:.5 | -:4"""
    intro = p.section(vamp + " | " + vamp, key)
    a1 = p.section(verse, key)
    b1 = p.section("4:-9 | 4:-9 | b7:9 | b7:9 | b3:M9 | b3:M9 | b6:M9 | b6:M9 | 2:h | 2:h | 5:7s | 5:7 | " + vamp, key)
    c = p.section(vamp + " | " + vamp + " | b6:M9 | b6:M9 | 5:7s | 5:7", key)
    a2 = p.section(verse, key)
    out = p.section(vamp + " | 1:-9 | 4:9 | 1:-9 | 1:-9", key)
    # The guitar pushes and pulls against the bar. That sway is what makes it a bossa.
    last = None
    for bar in range(p.bars - 1):
        for at, length in ((0, 0.8), (1, 1.2), (2.5, 1.2)) if bar % 2 == 0 else ((0.5, 1.2), (2, 0.8), (3, 0.9)):
            beat = bar * 4 + at
            last = p.voicing(beat, 53, 69, 4, last)
            for i, m in enumerate(last):
                p.play("guitar", band.nylon, [(beat + i * 0.015, length, m, 0.5 if at else 0.58)], -0.3, 0.003)
    p.play("guitar", band.nylon, [((p.bars - 1) * 4 + i * 0.2, 4, m, 0.45) for i, m in enumerate((55, 58, 62, 63))], -0.3)
    p.play("lead", band.nylon, p.tune(tune, a1, key), 0.3, ring=1.4)
    p.play("keys", band.electric_piano, p.tune("-:4 | -:4 | -:2.5 8:.5 b10:1 | 9:4 | -:4 | -:4 | -:2.5 b10:.5 12:1 | 9:4 | -:4 | -:4 | -:4 | -:2 9:.5 b10:.5 12:1 | -:4 | -:4 | -:2 5:.5 8:.5 9:1 | -:4", a1, key), 0.1, ring=1.5)
    p.blow("flute", "flute", p.tune("""b6:1.5 8:.5 b10:2 | 9:1 8:1 5:2 | 9:3 8:1 | b7:1.5 b6:.5 4:2 | 5:1.5 b7:.5 9:2 | b7:3.5 -:.5 | 8:1.5 b7:.5 5:2 | b3:3 -:1
        | 4:1.5 b6:.5 8:2 | b7:1 b6:1 4:2 | 5:4 | 4:2 2:2 | 1:3 -:1 | -:4 | -:4 | -:4""", b1, key + 12), 0.1, 0.8)
    p.play("vibes", band.vibraphone, p.tune("""-:4 | -:4 | -:2 9:.5 b10:.5 12:1 | -:4 | 12:.5 b10:.5 9:1 8:2 | -:4 | 6:.5 8:.5 9:1 b10:2 | -:1 9:1 8:2 | -:4 | 5:.5 b7:.5 8:.5 b10:2.5 | 9:4 | -:4""", c, key + 12), 0.25)
    p.blow("flute", "flute", p.tune(tune, a2, key + 12), 0.1, 0.8)
    p.play("vibes", band.vibraphone, p.tune("-:4 | -:4 | -:4 | 9:.5 b10:.5 12:3 | -:4 | -:4 | -:4 | b10:.5 9:.5 8:3 | -:4 | -:4 | -:4 | -:4 | -:4 | -:4 | -:2 5:.5 b7:.5 8:1 | 9:4", a2, key), 0.25)
    p.play("vibes", band.vibraphone, p.tune("-:4 | -:2 5:.5 b7:.5 8:1 | 6:4 | -:4 | -:2 5:.5 b7:.5 8:1 | 6:4 | -:4 | 9:4", out, key), 0.25)
    sway = [(0, 1.4, "r"), (1.5, 0.45, "f"), (2, 1.4, "f"), (3.5, 0.45, "r")]
    low_end(p, band.upright, intro + 4, 71, sway, 0.6)
    p.hold("pad", band.strings, b1, 16, 58, 74, 3, 0.45)
    p.hold("pad", band.strings, a2, 16, 58, 74, 3, 0.4)
    p.beatbox("drums", "rim", a1, 32, "5..5..5...4..4..", 0.5, 0.25)
    p.beatbox("drums", "rim", a2, 20, "5..5..5...4..4..", 0.5, 0.25)
    p.beatbox("drums", "shaker", intro + 4, 67, "42334233", 0.5, -0.35, 0.9)
    p.beatbox("drums", "tap", a1, 60, "4..34..3", 0.5, 0, 0.8)
    return p, p.mix({"guitar": (-5, 0.25), "lead": (0, 0.4), "keys": (-6, 0.5), "flute": (-2, 0.55), "vibes": (-4, 0.55), "bass": (-2, 0.06), "pad": (-12, 0.6), "drums": (-16, 0.25)}, 1.7)


def regional():
    """Airlines, and a timetable to keep: a bright bouncing marimba riff over a steady pulse, with room to look out of the window."""
    p, key = Piece("regional", 116, 4, 72), 64
    ride = "1:6a | 1:6a | 2:a/1 | 2:a/1 | 4:M9 | 4:M9 | 6:-7 | 5:s"
    view = "6:-9 | 6:-9 | 4:M9 | 4:M9 | 1:a/3 | 1:a/3 | 5:s | 5 | b7:M7 | b7:M7 | 4:a | 4:a | 1:a | 1:a | 5:s | 5:s"
    riff = """5:.5 5:.5 3:.5 5:1 6:.5 5:1 | 3:.5 2:.5 1:1 2:2 | #4:.5 #4:.5 3:.5 #4:1 6:.5 #4:1 | 3:.5 2:.5 6,:1 2:2
        | 6:.5 6:.5 5:.5 6:1 8:.5 6:1 | 5:.5 3:.5 1:1 3:2 | 8:.5 8:.5 7:.5 8:1 9:.5 8:1 | 5:1.5 2:2.5"""
    glide = """3:4 | 8:2 7:1 5:1 | 6:4 | 5:2 3:2 | 5:4 | 9:2 8:2 | 9:4 | 7:2 5:2 | 9:4 | 6:2 4:2 | 8:2 6:2 | 5:4 | 3:2 5:2 | 9:4 | 8:2 5:2 | 5:3 -:1"""
    intro = p.section(ride, key)
    a1, a2 = p.section(ride, key), p.section(ride, key)
    b1 = p.section(view, key)
    c = p.section("b7:M7 | b7:M7 | 4:M9 | 4:M9 | b7:M7 | b7:M7 | 5:s | 5:s", key)
    a3, a4 = p.section(ride, key), p.section(ride, key)
    out = p.section("1:6a | 1:6a | 2:a/1 | 2:a/1 | 4:M9 | 4:M9 | 1:6a | 1:6a", key)
    for first, bars, v in ((intro, 24, 0.5), (b1, 16, 0.42), (a3, 22, 0.5)):       # the pulse: one note, over and over, like joints in a runway
        last = None
        for i in range(bars * 8):
            beat = first * 4 + i / 2
            if i % 8 == 0:
                last = p.voicing(beat, 52, 66, 3, last)
            p.play("pulse", band.muted, [(beat, 0.4, last[(0, 0, 1, 0, 0, 2, 0, 1)[i % 8]], v * (1.2 if i % 8 in (0, 3, 6) else 0.85))], 0.35, 0.003)
    for first in (a1, a2, a3, a4):
        p.play("riff", band.marimba, p.tune(riff, first, key), -0.15, 0.003)
    p.play("riff", band.marimba, p.tune("-:4 | -:4 | -:4 | -:4 | -:4 | -:4 | 5:.5 5:.5 3:.5 5:1 6:.5 5:1 | 1:4", out, key), -0.15, 0.003)
    p.play("glint", band.bell, p.tune("-:4 | -:2.5 5:.5 8:1 | -:4 | -:2.5 #4:.5 6:1 | -:4 | -:2.5 5:.5 8:1 | -:4 | -:2 5:1 9:1", a2, key + 12), 0.45)
    p.play("glint", band.bell, p.tune("-:4 | -:2.5 5:.5 8:1 | -:4 | -:2.5 #4:.5 6:1 | -:4 | -:2.5 5:.5 8:1 | -:4 | -:2 5:1 9:1", a4, key + 12), 0.45)
    # Chords that jump in between the beats.
    for first, bars in ((a2, 8), (a3, 16), (out, 6)):
        last = None
        for bar in range(first, first + bars):
            for at, length in ((0, 1.2), (1.5, 1.2), (3, 0.8)):
                last = p.voicing(bar * 4 + at, 55, 71, 3, last)
                p.play("keys", band.electric_piano, [(bar * 4 + at, length, m, 0.5) for m in last], -0.25)
    p.play("keys", band.electric_piano, p.tune("9:3 8:1 | 6:4 | 8:3 6:1 | 5:4 | 9:3 11:1 | 13:4 | 12:2 9:2 | 8:2 9:2", c, key), 0, ring=1.4)
    last = None
    for bar in range(c, c + 8):
        last = p.voicing(bar * 4, 52, 67, 4, last)
        p.play("keys", band.electric_piano, [(bar * 4 + i * 0.05, 3.8, m, 0.45) for i, m in enumerate(last)], -0.25)
    p.blow("lead", "clarinet", p.tune(glide, b1, key), 0.1, 0.85)
    p.blow("lead", "clarinet", p.tune("3:4 | 5:4 | #4:4 | 2:3 -:1 | 3:4 | 5:4 | 3:4 | 2:3 -:1", a4, key), 0.1, 0.65)
    drive = [(0, 0.45, "r"), (0.5, 0.45, "r"), (1.5, 0.45, "r"), (2, 0.45, "r"), (2.5, 0.45, "r"), (3.5, 0.45, "o")]
    low_end(p, band.electric_bass, intro + 4, 20, drive, 0.55)
    low_end(p, band.electric_bass, b1, 16, [(0, 1.4, "r"), (1.5, 2.3, "r")], 0.6)
    low_end(p, band.electric_bass, c, 8, [(0, 3.7, "r")], 0.5)
    low_end(p, band.electric_bass, a3, 20, drive, 0.6)
    low_end(p, band.electric_bass, out + 4, 4, [(0, 3.7, "r")], 0.5)
    p.hold("strings", band.strings, b1, 24, 57, 74, 3, 0.5)
    p.hold("strings", band.strings, a4, 8, 57, 74, 3, 0.45)
    for first, bars in ((a1, 32), (a3, 20)):
        p.beatbox("drums", "kick", first, bars, "6.5.6.5.", 0.5)
        p.beatbox("drums", "brush", first, bars, "..5...5.", 0.5, 0.1)
        p.beatbox("drums", "shaker", first, bars, "25352535", 0.5, -0.35, 0.8)
    p.beatbox("drums", "swell", c + 6, 1, "...4", 1)
    p.beatbox("drums", "tom", c + 7, 1, "....3344", 0.5, 0.2)
    return p, p.mix({"pulse": (-8, 0.2), "riff": (-0.5, 0.3), "glint": (-14, 0.7), "keys": (-7, 0.4), "lead": (-2, 0.5), "bass": (-3, 0.04), "strings": (-9, 0.55), "drums": (-10.5, 0.12)}, 1.4)


def international():
    """The whole world on the board: slow, wide and cinematic, rolling in six. It starts in the dark and breaks into daylight."""
    p, key = Piece("international", 138, 6, 64), 62
    night = "1:- | b6:M7 | b3:a | b7:a | 1:- | b6:M7 | 4:-7 | 5:s"
    dawn = "1:a | 3:-7 | 4:M7 | 4:- | 1:a/3 | b6:M7 | b7:a | 1:a"
    call = "5,:3 1:3 | b3:4 2:1 1:1 | 5:6 | 4:3 2:3 | 1:3 5:3 | 8:4 b7:1 5:1 | b6:3 4:3 | 5:5 -:1"
    sun = "8:4 7:1 5:1 | 7:6 | 6:3 10:3 | 8:3 b6:3 | 5:3 8:3 | b10:4 9:1 8:1 | 9:3 b7:3 | 8:5 -:1"
    intro = p.section("1:- | b6:M7 | 1:- | b6:M7", key)
    a1, a2 = p.section(night, key), p.section(night, key)
    b1 = p.section(dawn, key)
    c = p.section("b3:M9 | b3:M9 | 1:-9 | 1:-9 | b6:M9 | b6:M9 | 5:s | 5", key)
    a3, b2, b3 = p.section(night, key), p.section(dawn, key), p.section(dawn, key)
    out = p.section("1:a | b6:M7 | 1:a | 1:s", key)
    for first, bars, order, v in ((intro, 20, "012432", 0.42), (b1, 8, "012343", 0.5), (c, 8, "0.2.4.", 0.4), (a3, 24, "012432", 0.5), (out, 3, "0.234.", 0.38)):
        picking(p, "rolling", band.felt_piano, first, bars, order, 53, 72, v, -0.2, 38, 1)
    p.play("rolling", band.felt_piano, [((out + 3) * 6 + i * 0.5, 6, m, 0.35) for i, m in enumerate((38, 57, 62, 67))], -0.2)
    p.blow("horn", "horn", p.tune(call, a1, key), 0.15, 0.7)
    p.blow("horn", "horn", p.tune("1:6 | 1:6 | b3:6 | 2:5 -:1 | b3:6 | 5:6 | 4:6 | 2:5 -:1", a2, key), 0.15, 0.6)
    p.blow("horn", "horn", p.tune(sun, b1, key), 0.15, 0.9)
    p.blow("horn", "horn", p.tune(call, a3, key), 0.15, 0.85)
    p.blow("horn", "horn", p.tune("3:6 | 5:6 | 8:6 | 4:5 -:1 | 3:6 | 5:6 | 4:6 | 3:5 -:1", b2, key), 0.15, 0.75)
    p.blow("horn", "horn", p.tune(sun, b3, key), 0.15, 1.0)
    # Here the strings carry the tune, not only the chords.
    for text, first, up, v in ((call, a2, 12, 0.6), (call, a3, 12, 0.6), (sun, b2, 12, 0.7), (sun, b3, 12, 0.75)):
        for beat, length, m, w in p.tune(text, first, key + up):
            p.put("high strings", band.ensemble(m, (length + 0.15) * p.beat, v, rise=0.16, release=0.25), beat * p.beat, w * v)
    p.play("bells", band.bell, p.tune("-:2 5:1 9:1 b10:2 | -:6 | -:2 5:1 8:1 9:2 | -:6 | -:2 5:1 8:1 b10:2 | -:6 | -:2 5:1 8:1 9:2 | 7:6", c, key + 12), 0.4)
    p.play("bells", band.bell, p.tune("-:3 5:1 8:1 9:1 | -:6 | -:3 5:1 8:1 9:1 | -:6", out, key + 12), 0.4)
    p.hold("low strings", band.strings, a1, 8, 50, 66, 3, 0.4)
    p.hold("low strings", band.strings, a2, 16, 50, 67, 4, 0.55)
    p.hold("low strings", band.pad, c, 8, 50, 67, 3, 0.5)
    p.hold("low strings", band.strings, a3, 26, 50, 67, 4, 0.62)
    low_end(p, band.electric_bass, a2, 16, [(0, 5.6, "r")], 0.55)
    low_end(p, band.electric_bass, c, 8, [(0, 5.6, "r")], 0.45)
    low_end(p, band.electric_bass, a3, 27, [(0, 2.8, "r"), (3, 2.6, "r")], 0.6)
    p.beatbox("drums", "low tom", a2, 16, "6..3.4", 1, -0.15)
    p.beatbox("drums", "low tom", a3, 24, "7..4.4", 1, -0.15)
    p.beatbox("drums", "tom", b2, 16, "..3..3......", 0.5, 0.3)
    p.beatbox("drums", "tom", a3, 8, "............3.....3.3.4.", 0.5, 0.3)
    for bar in (b1 - 1, b2 - 1, b3 - 1):
        p.put("drums", band.drum("swell", 0.45), ((bar + 1) * 6 * p.beat) - 3.0)
    return p, p.mix({"rolling": (-6, 0.45), "horn": (-1, 0.6), "high strings": (-3, 0.65), "low strings": (-8, 0.6), "bells": (-13, 0.8), "bass": (-3, 0.05), "drums": (-9, 0.35)}, 3.0, 4600)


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
