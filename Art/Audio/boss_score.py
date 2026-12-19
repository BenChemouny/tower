"""Rebuild the original Tower encounter stems and Foley. Python 3, no packages."""
from array import array
from functools import lru_cache
from math import sin, tau, exp, tanh
from pathlib import Path
from random import Random
import sys
import wave

RATE = 22050
OUT = Path(__file__).resolve().parents[2] / "AudioAssets"
rng = Random(72)


@lru_cache(maxsize=196)
def voice(note, timbre, frames):
    step = tau * 440 * 2 ** ((note - 69) / 12) / RATE
    wavelet = []
    for i in range(frames):
        t, u, x = i / RATE, i / frames, i * step
        edge = min(1, (frames - i) / 270, i / 48)
        if timbre == "pipe":
            v = (.67 * sin(x) + .21 * sin(2 * x) + .14 * sin(3.002 * x) + .13 * sin(x * 1.003))
            v *= min(1, t * 11, (1 - u) * 3)
        elif timbre == "glass":
            v = (sin(x) + .52 * sin(2.007 * x) + .27 * sin(3.93 * x)) * exp(-u * 4)
        elif timbre == "string":
            v = (sin(x + .9 * sin(2 * x) * exp(-t * 14)) + .35 * sin(1.004 * x)) * exp(-u * 5)
        elif timbre == "brass":
            v = (sin(x) + .27 * sin(x * 1.005) + .28 * sin(3 * x) + .16 * sin(5 * x)) * exp(-u * 2.9)
        elif timbre == "drum":
            v = (sin(x + 8 * (1 - exp(-t * 45))) + .15 * sin(2.32 * x)) * exp(-u * 5)
        elif timbre == "air":
            v = (rng.random() - .5) * exp(-u * 4.5)
        elif timbre == "metal":
            v = (sin(x) + .65 * sin(2.56 * x) + .32 * sin(4.19 * x)) * exp(-u * 6)
        else:
            v = sin(x * (1 - u * .36)) * exp(-u * 3)
        wavelet.append(edge * v)
    return wavelet


def mix(buf, at, note, timbre, duration, gain):
    for i, v in enumerate(voice(note, timbre, round(duration * RATE)), round(at * RATE)):
        buf[i % len(buf)] += gain * v


def export(name, buf, peak=.72, echo=False):
    if echo:
        for ms, mix_level in [(143, .19), (278, .11), (361, .08)]:
            delay = round(ms * RATE / 1000)
            buf = [v + buf[i - delay] * mix_level for i, v in enumerate(buf)]
    scale = 1.42 / max(map(abs, buf))
    pcm = array("h", (round(32767 * peak * tanh(v * scale)) for v in buf))
    if sys.byteorder != "little":
        pcm.byteswap()
    with wave.open(str(OUT / ("boss-" + name + ".wav")), "wb") as out:
        out.setparams((1, 2, RATE, 0, "NONE", ""))
        out.writeframes(pcm.tobytes())


def score(name, beat_ticks, roots, tune, low, high, rhythm):
    # Eight bars. Tails and early reflections fold into the next downbeat.
    beat = beat_ticks / 60
    bed, drums, lead = ([0.] * round(RATE * beat * 32) for _ in range(3))
    for bar, root in enumerate(roots):
        start = 4 * bar
        third = 4 if bar in (1, 5, 7) else 3
        for offset, gain in [(0, .67), (7, .34), (12 + third, .19)]:
            mix(bed, start * beat, root + offset, low, beat * 5, gain)
        for k in range(8):
            n = (0, 7, 12, 12 + third, 19, 12, 7, 12 + third)[(k + bar % 2) % 8]
            mix(bed, (start + .5 * k) * beat, root + 12 + n, high, beat * 2, .26 if k % 2 == 0 else .14)
        for at in rhythm:
            mix(drums, (start + at) * beat, 35 if at % 2 == 0 else 42, "drum", beat, .86 if at == 0 else .51)
        for at in [1, 3, 3.75]:
            mix(drums, (start + at) * beat, 63, "air", beat * .45, .48)
            mix(drums, (start + at) * beat, root + 24, "metal", beat * .57, .16)
        for k, n in enumerate(tune[bar % 4]):
            if n:
                mix(lead, (start + k) * beat, n + (12 if bar == 6 else 0), high, beat * 2.72, .45)
                mix(lead, (start + k) * beat, n - 12, "pipe", beat * 2.1, .25)
    for i, buf in enumerate((bed, drums, lead)):
        export(f"{name}-{i}", buf, .52, True)


score("bell", 36, [38, 34, 41, 36, 38, 34, 43, 33],
      [(69, 0, 72, 74), (77, 76, 0, 72), (69, 72, 77, 81), (79, 0, 76, 0)],
      "pipe", "glass", [0, 1.5, 2, 2.75])
score("stone", 30, [36, 32, 36, 39, 36, 32, 41, 31],
      [(60, 60, 67, 63), (0, 60, 56, 60), (67, 0, 70, 72), (67, 63, 62, 0)],
      "brass", "brass", [0, .75, 1.5, 2, 3, 3.5])
score("vault", 24, [40, 36, 43, 38, 40, 36, 45, 35],
      [(76, 71, 0, 79), (76, 72, 79, 83), (0, 79, 83, 86), (81, 78, 71, 0)],
      "string", "string", [0, 1.5, 2.5, 3.5])


def cue(name, *events):
    samples = [0.] * (10 + round(RATE * max(t + duration for t, _, _, duration, _ in events)))
    for event in events:
        mix(samples, *event)
    export(name, samples)


cue("toll", (0, 42, "metal", 2.5, .6), (.01, 54, "glass", 2, .42), (0, 33, "drum", .8, .7))
cue("chain", (0, 66, "metal", .38, .65), (.06, 74, "metal", .49, .53),
    (.18, 54, "metal", .44, .57), (.12, 45, "air", .61, .78))
cue("stroke", (0, 33, "drum", .84, 1), (0, 59, "air", .39, 1.15),
    (.05, 48, "fall", .39, .56), (.1, 37, "metal", .91, .27))
cue("ratchet", *((k * .055, 56 + k, "metal", .12, .5 + .06 * k) for k in range(5)))
cue("plate", (0, 64, "metal", .36, .8), (.02, 49, "drum", .36, .73), (.05, 71, "glass", .24, .42))
cue("split", (0, 51, "air", .55, .9), (0, 39, "drum", .4, .68),
    *((k * .039, 75 + k % 3 * 3, "glass", .51, .34) for k in range(7)))
cue("latch", (0, 57, "string", .17, .6), (.042, 69, "string", .22, .72), (.09, 76, "glass", .19, .43))
cue("eject", (0, 76, "fall", .23, .79), (0, 52, "air", .27, .81), (.03, 53, "metal", .18, .43))
cue("reveal", *((k * .065, n, "glass", .94, .51) for k, n in enumerate([52, 59, 64, 67, 71, 76])))
cue("eye", (0, 63, "fall", .32, .86), (0, 39, "drum", .21, .81))
cue("fall", (0, 47, "fall", 1.25, .84), (.17, 31, "drum", 1.1, .98),
    (.09, 38, "air", 1.22, .69), (.34, 51, "metal", 1.21, .33))
cue("clear", *((k * .112, n, "glass", 1.75, .63) for k, n in enumerate([57, 64, 69, 72, 76, 81])))
