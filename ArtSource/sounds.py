"""Synthesises the car's sounds into Assets/Game/Art/Sounds.

blender -b -P ArtSource/sounds.py     (Blender only for its numpy)

Everything is filtered in the frequency domain, which wraps around, so every loop is seamless.
To use a recording instead, replace the WAV. For an engine loop, also set the rpm it was
recorded at in GameBuilder.CarSounds.
"""
import math, os, wave
import numpy as np

RATE = 44100
OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Assets", "Game", "Art", "Sounds")
rng = np.random.default_rng(7)


def save(name, x, rms):
    x = x - x.mean()
    x = x * rms / np.sqrt((x ** 2).mean())
    x = np.tanh(x * 1.2) / 1.2  # rounds off the odd peak
    os.makedirs(OUT, exist_ok=True)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as f:
        f.setnchannels(1), f.setsampwidth(2), f.setframerate(RATE)
        f.writeframes((np.clip(x, -1, 1) * 32767).astype("<i2").tobytes())
    print("SOUND", name, f"{len(x) / RATE:.2f} s, peak {np.abs(x).max():.2f}, seam {abs(x[0] - x[-1]):.4f}, "
          f"largest step {np.abs(np.diff(x)).max():.4f}")


def shape(x, gain):
    """Circular filter: gain is a function of frequency in Hz."""
    f = np.fft.rfftfreq(len(x), 1 / RATE)
    return np.fft.irfft(np.fft.rfft(x) * gain(np.maximum(f, 1)), len(x))


def bump(f, centre, width):
    """A resonance, width in octaves."""
    return np.exp(-(np.log2(f / centre) / width) ** 2)


def engine(name, rpm, seconds, bright):
    """Four cylinders, four strokes, built from its harmonics so nothing hisses or rattles.

    Order 2 is the firing pulse (two per turn). The orders between the even ones come from cylinders
    that are not quite alike; a little of them is the burble, a lot of them is a rattle.
    """
    cycles = round(seconds * rpm / 120)          # one cycle is two turns
    n = round(cycles * RATE * 120 / rpm)
    turn = np.arange(n) / n * cycles * 2          # revolutions
    x = np.zeros(n)
    for half in range(1, 65):
        order = half / 2
        f = order * rpm / 60
        if f > 1500:
            break
        share = 1.0 if order % 2 == 0 else .16 if order % 1 == 0 else .09
        # what is left after a long exhaust and a silencer: full low down, 12 dB an octave quieter above the knee
        pipe = 1 / (1 + (f / (150 + 130 * bright)) ** 2) * (.55 + bump(f, 115, .8))
        breathe = swell(n, 5, .10)
        x += share * pipe * breathe * np.sin(2 * math.pi * order * turn + rng.uniform(0, 2 * math.pi) * (order % 2 != 0) + order * .35)
    air = shape(rng.normal(0, 1, n), lambda f: bump(f, 190, .8))
    x = x / x.std() + .10 * air / air.std()
    save(name, x, .16)


def swell(n, count, depth):
    """Slow random loudness that loops."""
    x = shape(rng.normal(0, 1, n), lambda f: (f < count * RATE / n) * 1.0)
    return 1 + depth * x / x.std()


def roll():
    """Tyres on packed dirt: a soft low rumble. Single pebbles were what grated, so there are none."""
    n = RATE * 5
    x = shape(rng.normal(0, 1, n), lambda f: bump(f, 75, .8) + .30 * bump(f, 190, .8) + .07 * bump(f, 480, .8))
    save("Roll", x / x.std() * swell(n, 30, .12), .14)


def skid():
    """Tyres ploughing through gravel: a dull wash."""
    n = RATE * 4
    x = shape(rng.normal(0, 1, n), lambda f: bump(f, 330, .9) + .35 * bump(f, 800, .7))
    save("Skid", x / x.std() * swell(n, 40, .18), .14)


def once(name, seconds, parts, rms):
    """A single hit. parts: (loudness, fade in s, x) with x a tone in Hz or a noise band (centre, octaves)."""
    n = int(RATE * seconds)
    t = np.arange(n) / RATE
    x = np.zeros(n)
    for loud, fade, what in parts:
        if isinstance(what, tuple):
            p = shape(rng.normal(0, 1, n), lambda f: bump(f, *what))
            p /= p.std()
        else:
            p = 1.4 * np.sin(2 * math.pi * what * (t + .012 * np.exp(-t / .03)))  # starts a little higher, like a struck panel
        x += loud * p * np.exp(-t / fade)
    x *= np.minimum(1, t / .003) * np.minimum(1, (seconds - t) / .04)
    save(name, x, rms)


engine("Engine_Low", 1000, 3.0, .25)
engine("Engine_Mid", 2300, 2.5, .55)
engine("Engine_High", 4000, 2.0, .9)
roll()
skid()
once("Bump", .45, [(1, .07, 62), (.5, .05, 118), (.35, .05, (180, .9))], .12)
once("Crash", 1.1, [(1, .10, 58), (.7, .09, (260, 1.0)), (.35, .16, (620, .8)), (.22, .22, 196), (.16, .18, 331), (.10, .15, 523)], .12)
once("Splash", .9, [(1, .20, (520, 1.0)), (.5, .30, (950, .7)), (.4, .10, (150, .8))], .11)

once("Burst", .8, [(1, .05, (420, 1.0)), (.8, .10, 74), (.35, .30, (700, .7))], .13)


def starter():
    """The starter motor turning the engine over: a dull whirr that labours at every compression."""
    n = RATE                                     # one second
    t = np.arange(n) / RATE
    push = np.sin(2 * math.pi * 8 * t)           # four cylinders at 240 rpm
    whirr = sum(np.sin(2 * math.pi * 88 * k * t + .9 * push / 8 * k + k) * a for k, a in ((1, 1), (2, .55), (3, .30), (4, .14), (5, .06)))
    air = shape(rng.normal(0, 1, n), lambda f: bump(f, 240, .9))
    thud = np.maximum(0, push) ** 3 * np.sin(2 * math.pi * 48 * t)
    save("Starter", (whirr / whirr.std() + .35 * air / air.std()) * (.62 + .38 * push) + 1.1 * thud, .13)


starter()
once("Cough", .42, [(1, .055, 66), (.55, .07, (170, .9)), (.30, .05, 122), (.12, .06, (430, .7))], .12)


def ratchet():
    """A strap pulled tight: a few dull clicks, each a little higher."""
    n = int(RATE * .55)
    t = np.arange(n) / RATE
    x = np.zeros(n)
    for k in range(5):
        u = t - .03 - k * .085
        hit = shape(rng.normal(0, 1, n), lambda f: bump(f, 750 + 60 * k, .5))
        x += (u > 0) * np.exp(-np.maximum(u, 0) / .012) * (hit / hit.std() + 1.2 * np.sin(2 * math.pi * (180 + 14 * k) * u))
    x *= np.minimum(1, (.55 - t) / .04)
    save("Ratchet", x, .09)



once("Thud", .40, [(1, .055, 92), (.7, .045, (240, .8)), (.35, .05, 171), (.2, .035, (640, .7))], .13)
once("Crack", .45, [(1, .030, (900, .9)), (.7, .050, (420, .8)), (.5, .025, (1500, .7)), (.5, .05, 110)], .11)
ratchet()
once("Cash", .80, [(1, .16, 1047), (.7, .22, 1568), (.35, .12, 2093), (.3, .03, (700, 1))], .07)
