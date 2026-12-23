"""Rebuild the Tower boss effects, leaving any supplied music untouched. Python 3, no packages."""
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
        if timbre == "glass":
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


def export(name, buf, peak=.72):
    scale = 1.42 / max(map(abs, buf))
    pcm = array("h", (round(32767 * peak * tanh(v * scale)) for v in buf))
    if sys.byteorder != "little":
        pcm.byteswap()
    with wave.open(str(OUT / ("boss-" + name + ".wav")), "wb") as out:
        out.setparams((1, 2, RATE, 0, "NONE", ""))
        out.writeframes(pcm.tobytes())


# Preserve the noise sequence used by the original Foley. The removed score
# consumed one cached air sample at each of its three tempos before the cues.
for ticks in (36, 30, 24):
    for _ in range(round(ticks / 60 * .45 * RATE)):
        rng.random()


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

# High Belfry. A short stopped strike gives way to a longer open ring at the crash.
cue("close", (0, 54, "metal", .19, .95), (.018, 37, "drum", .22, .77), (.044, 47, "air", .14, .61))
cue("bronze", (0, 30, "drum", .33, .92), (.012, 42, "metal", .57, .73), (.024, 54, "glass", .53, .54))
cue("last", (0, 38, "metal", 1.24, .64), (.008, 50, "glass", 1.28, .51),
    (.013, 57, "glass", 1.27, .25), (.015, 62, "glass", 1.21, .18))
# Horizontal blows and the two wrists meeting.
cue("scrape", (0, 41, "air", .39, .84), (.016, 32, "drum", .39, .93), (.045, 45, "brass", .39, .42))
cue("clap", (0, 36, "drum", .46, .95), (.008, 54, "metal", .4, .66),
    (.016, 58, "metal", .39, .6), (.034, 52, "air", .26, .93))

# Wisp Lantern. The catch and release use the original metal latch.
cue("brace", (0, 42, "air", .47, .45), (0, 45, "metal", .36, .6),
    (.19, 50, "metal", .27, .57), (.35, 57, "string", .19, .68))
cue("spin", *((k * .045, 65 + k * 2, "fall", .093, .38 + .04 * k) for k in range(7)))
cue("recoil", (0, 45, "drum", .23, .62), (.016, 71, "glass", .32, .58))
cue("overload", (0, 37, "drum", .46, .91), (.045, 57, "metal", .33, .47),
    (.085, 69, "glass", .68, .69), (.16, 81, "glass", .73, .49))
cue("cascade", (0, 42, "fall", .71, .79), (.08, 34, "drum", .55, .83),
    *((.13 + k * .035, 89 - k * 3, "glass", .44, .44) for k in range(9)))
