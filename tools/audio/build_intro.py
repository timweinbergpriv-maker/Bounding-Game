"""Mixes game/audio/intro.ogg, the sound of the film before the title screen.

    pip install numpy scipy soundfile
    python tools/audio/build_intro.py <folder with the originals>

The film is staged by hand (game/scripts/intro/IntroFilm.cs) and follows this recording, so all times
here are the seconds of the film: whoever moves a round or a cut there has to move it here as well.
Shots, impacts and shells are those of the game from game/audio. Steps, breath, wind, the calls and the
last blow are recordings of their own; game/audio/QUELLEN.md names them. The calls lie next to this script.

There is no music. A low pulse begins when the two men agree, beats faster with the squad and is gone
after the shells. What is left are the steps of the column, and every dash of the name is one more step.
"""

import subprocess
import tempfile
from pathlib import Path

import numpy as np
import soundfile

from build_sounds import RATE, TARGET, bell, drive, fade, gain, high, level, load, low, mono, pitch, resample_poly, samples
from build_voices import split

LENGTH = 41.0
MARCH, CONTACT, GLANCE, COVER, BOUND, HALT, SWAP, SQUAD, SQUAD_BACK, STRIKE, ONWARD = 0, 6, 9, 12, 14, 17, 19, 22, 23.5, 25, 28
DASHES = [33.25 + i * 0.17 for i in range(8)]
NAME = 35.6
SHELLS = [(25.4, -0.1), (26.1, 0.35), (26.2, -0.3), (27.6, 0.0)]

LOUDNESS = -16.0
PEAK = -1.0

random = np.random.default_rng(8)

# What happens around the men, what is close to the ear, and what only the listener feels.
world, near, felt = (np.zeros((samples(LENGTH), 2)) for _ in range(3))


def put(bus, sound, at, decibels, side=0.0):
    """Adds a sound at a second of the film, brought to a level first. Side goes from -1, left, to 1, right."""
    if sound.ndim == 1:
        angle = (side + 1) * np.pi / 4
        sound = np.stack([sound * np.cos(angle), sound * np.sin(angle)], axis=1) * np.sqrt(2)
    else:
        sound = sound * [min(1, 1 - side), min(1, 1 + side)]
    sound = sound / level(sound) * gain(decibels)
    first = samples(at)
    if first < 0:
        sound, first = sound[-first:], 0
    sound = sound[:len(bus) - first]
    bus[first:first + len(sound)] += sound


_turns = {}


def game(name, speed=1.0):
    """The next take of a sound of the game, so that none follows itself."""
    takes = sorted(TARGET.glob(f"{name}_*.wav"))
    number = _turns[name] = _turns.get(name, -1) + 1
    sound, rate = soundfile.read(takes[number % len(takes)])
    assert rate == RATE
    return pitch(sound, speed * random.uniform(0.98, 1.02))


def curve(*points):
    """A value over the whole film, straight between (second, value)."""
    return np.interp(np.arange(samples(LENGTH)) / RATE, *zip(*points))


# --- Men -------------------------------------------------------------------------------------

_gravel = []


def gravel():
    """One boot on gravel. The recording holds eighteen of them, each with a pause behind it."""
    if not _gravel:
        sound = mono(load("freesound/854495.ogg"))
        _gravel.extend(piece[:samples(0.5)] for piece in split(sound, 0.1) if len(piece) > samples(0.15))
    number = _turns["gravel"] = _turns.get("gravel", -1) + 1
    piece = _gravel[number * 5 % len(_gravel)]
    # A soldier with his load is heavier than whoever walked there.
    body = low(pitch(piece, 0.6), 260)
    body = np.pad(body, (0, max(0, len(piece) - len(body))))[:len(piece)]
    return fade(piece / level(piece) + 0.7 * body / level(body), 0.002, 0.12)


def footfalls(speed, stride, first, last, ahead=0.0):
    """When the feet of a man come down. Ahead is the share of his double step that he has done when the picture begins."""
    times = (np.arange(-20, 200) / 2 - ahead) * stride / speed
    return times[(times >= first) & (times < last)]


def walk(start, man, first, last, decibels, side):
    """A man of the column, by his number. None is in step with another."""
    for i, step in enumerate(footfalls(1.35, 1.45, first, last, man * 0.37)):
        foot = 0.12 if i % 2 else -0.12
        put(near, gravel(), start + step + random.normal(0, 0.008), decibels(step) + random.normal(0, 0.8), side + foot)


def run(start, speed, first, last, decibels, side, ground="step_grass"):
    for i, step in enumerate(footfalls(speed, 2.5, first, last)):
        put(near, game(ground, 0.88), start + step, decibels + random.normal(0, 1), side + (0.1 if i % 2 else -0.1))
        if i % 2 == 0:
            put(near, game("rustle", 1.1), start + step + 0.05, decibels - 7, side)


def slide(length):
    """A knee that ploughs through earth and stalks: many steps in the corn, pressed together."""
    sound = mono(load("freesound/611146.ogg"))[samples(26.0):samples(26.0 + length)]
    earth = mono(load("freesound/854495.ogg"))[samples(0.2):samples(0.2 + length)]
    sound = high(sound, 200) / level(sound) + 0.5 * low(earth, 900)[:len(sound)] / level(earth)
    time = np.arange(len(sound)) / RATE
    return fade(sound * np.exp(-time / (length * 0.5)), 0.03, 0.15)


def breath(name, start, length, speed=1.0):
    return fade(bell(high(pitch(mono(load(name)[samples(start):samples(start + length * speed)]), speed), 180), 3000, 3, 2), 0.05, 0.12)


def call(name, strain=4):
    """The last piece of a recording is the call. What comes before only gives it the right tone."""
    sound, rate = soundfile.read(Path(__file__).parent / "intro" / f"{name}.mp3", always_2d=True)
    step = np.gcd(rate, RATE)
    piece = split(resample_poly(mono(sound), RATE // step, rate // step), 0.22)[-1]
    return fade(drive(bell(high(piece, 130), 2700, 3, 1.6), strain), 0.004, 0.06)


# --- Fire ------------------------------------------------------------------------------------


def burst(at, rounds, decibels, side=0.0, layer="close"):
    """A few rounds of one man. The echo runs under all of them."""
    for i in range(rounds):
        put(world, game(f"rifle_{layer}", 0.95), at + i * 0.09, decibels - (0 if i == 0 else 1), side)
        if layer == "close":
            put(world, low(game("rifle_mid", 0.8), 500), at + i * 0.09, decibels - 4, side)
            put(near, game("casing"), at + i * 0.09 + random.uniform(0.35, 0.5), decibels - 25, side + 0.2)
    put(world, game("rifle_tail"), at + rounds * 0.09, decibels - 11, side * 0.5)


def incoming(at, decibels, side, into="hit_stone"):
    """First the crack over the head and the impact, then from afar the shot itself."""
    put(world, game("crack"), at, decibels, side)
    put(world, game(into), at + 0.02, decibels - 3, side)
    put(world, game("rifle_far"), at + 0.16, decibels - 9, side * 0.4)


# --- What only the listener feels ------------------------------------------------------------


def beat(depth=1.0):
    """The pulse: a muffled blow whose pitch falls, with just enough above the bass for small loudspeakers."""
    time = np.arange(samples(0.42)) / RATE
    turn = 2 * np.pi * np.cumsum(47 + 60 * np.exp(-time / 0.03)) / RATE
    sound = np.sin(turn) + 0.35 * np.sin(2 * turn) * np.exp(-time / 0.07)
    return fade(drive(sound * np.exp(-time / (0.11 * depth)), 3), 0.002, 0.1)


def ringing():
    """What a blast leaves in the ear."""
    time = np.arange(samples(7)) / RATE
    tone = np.sin(2 * np.pi * 5230 * time) + 0.5 * np.sin(2 * np.pi * 5243 * time) + 0.25 * np.sin(2 * np.pi * 7890 * time)
    return fade(tone * np.exp(-time / 1.7), 0.12, 1.5)


def tension(start, end):
    """A low tone below the squad that opens until the shells cut it off."""
    time = np.arange(samples(end - start)) / RATE
    share = time / time[-1]
    tone = sum(np.sin(2 * np.pi * 55 * n * time * (1 + 0.0015 * n) + n) / n for n in range(1, 9))
    sound = low(tone, 220) * (1 - share) + low(tone, 900) * share
    return fade(sound * share ** 1.6, 0.1, 0.03)


# --- The pictures, in their order ------------------------------------------------------------


def everything():
    wind = load("freesound/240914.ogg")[samples(20):samples(20 + LENGTH)]
    wind = high(wind, 90) / level(wind, 1)
    air = curve((0, -60), (1.2, -33), (6, -32), (6.4, -40), (14, -37), (17, -40), (25, -42), (28, -60), (29.5, -42), (32, -36), (33.5, -38), (35, -70), (41, -70))
    near[:len(wind)] += wind * gain(air[:len(wind)])[:, None]
    birds, _ = soundfile.read(next(TARGET.glob("birds*.*g")), always_2d=True)
    put(near, fade(birds[samples(3):samples(9.3)], 1.5, 0.05), 0, -39)

    # The column. One man is next to the ear, the others go before him on both sides.
    walk(MARCH, 7, 0, 6.3, lambda t: -23 + min(t, 3), -0.35)
    walk(MARCH, 6, 0, 6.3, lambda t: -27 + min(t, 3) - t * 0.4, 0.55)
    walk(MARCH, 5, 0.3, 6.3, lambda t: -35, -0.7)
    for at in (0.6, 1.65, 2.68, 3.7, 4.75, 5.75):
        put(near, high(game("rustle", 0.8), 300), at, -34, -0.3)

    # A round out of nowhere. The breath before it is the only warning.
    for at, side, into, loud in ((0.4, 0.5, "hit_ground", -11), (0.95, 0.2, "hit_stone", -15), (1.4, 0.7, "hit_ground", -17), (1.9, 0.0, "hit_stone", -14), (2.02, 0.15, "hit_stone", -15), (2.6, -0.4, "hit_stone", -14)):
        incoming(CONTACT + at, loud, side, into)
    put(near, call("kontakt_holden"), CONTACT + 0.98, -14, 0.25)
    for at, side, loud in ((0.42, 0.4, -20), (0.62, 0.6, -23)):
        put(near, game("rustle", 0.9), CONTACT + at + 0.05, loud - 4, side)
        run(CONTACT + at, 3.6, 0.42, 1.1, loud, side - 0.1, "step_dirt")
        put(near, slide(0.6), CONTACT + at + 1.02, loud - 1, side - 0.2)
        put(near, game("fall"), CONTACT + at + 1.42, loud + 3, side - 0.3)
    put(near, breath("freesound/163383.ogg", 0.0, 3.9), CONTACT + 2.25, -29, 0.1)

    # Behind the wall the world is far away.
    for at, loud in ((0.2, -12), (2.2, -11)):
        incoming(GLANCE + at, loud, -0.1)
    for at in (0.15, 1.2, 1.35, 1.9, 2.6):
        put(world, game("rifle_mid"), GLANCE + at, -18, random.uniform(-0.6, 0.6))
    put(near, game("rustle"), GLANCE + 0.3, -29, -0.3)
    put(near, call("decke_callum", 1), GLANCE + 0.62, -16, 0.2)
    put(near, game("rustle"), GLANCE + 1.3, -29, 0.2)
    for at in (10, 11, 11.5):
        put(felt, beat(1.2), at, -22)

    # He covers, the other runs: fire and steps by turns, and the cuts fall on the beat.
    put(near, game("rustle"), COVER + 0.05, -24)
    for at in np.arange(12, 22, 0.5):
        put(felt, beat(), at, -16 if at in (COVER, BOUND, HALT, SWAP) else -21)
    for at in (0.6, 1.2, 1.7):
        burst(COVER + at, 3, -9, 0.05)
    put(near, game("rustle", 0.8), BOUND, -22)
    for step in (0.3, 0.72, 1.06, 1.36):
        put(near, game("step_dirt", 0.88), BOUND + step, -20 + step, 0.1)
    run(BOUND + 1.36, 4.6, 0.2, 1.64, -19, 0.0)
    corn = load("freesound/611146.ogg")
    put(near, fade(high(corn[samples(25.0):samples(27.2)], 250), 0.5, 0.15), BOUND + 0.8, -26)
    put(near, breath("freesound/456037.ogg", 24.4, 3.6), BOUND + 0.05, -23, 0.05)
    for at in (0.15, 0.75, 1.35, 1.95, 2.55):
        burst(BOUND + at, 3, -17, -0.35, "mid")
    for at, side in ((0.5, -0.5), (1.1, 0.6), (1.7, -0.4), (2.4, 0.5)):
        incoming(BOUND + at, -15, side, "hit_ground")

    run(HALT, 4.6, 0, 0.25, -19, -0.2)
    put(near, slide(0.75), HALT + 0.3, -17, 0.0)
    put(near, game("fall"), HALT + 0.42, -18, 0.0)
    for at in (1.05, 1.6):
        burst(HALT + at, 3, -9, 0.1)
    put(near, call("vor_bram"), HALT + 1.82, -8, 0.1)
    for at in (0.1, 0.65, 1.2, 1.75):
        burst(SWAP + at, 3, -10, 0.45)
    run(SWAP, 4.6, 0.1, 1.4, -20, -0.4)
    put(near, slide(0.75), SWAP + 1.45, -20, -0.4)
    put(near, game("fall"), SWAP + 1.57, -20, -0.4)
    for at, side in ((0.8, 0.1), (1.5, -0.6)):
        incoming(SWAP + at, -15, side, "hit_ground")
    for at in (2.45, 2.8):
        burst(SWAP + at, 3, -10, -0.45)

    # The squad: the same twice as fast, once from the right and once from the left.
    for i, at in enumerate(np.arange(22, 25, 0.25)):
        put(felt, beat(0.8), at, -15 if at in (SQUAD, SQUAD_BACK) else -20 + i * 0.25)
    put(felt, tension(SQUAD, STRIKE + 0.35), SQUAD, -20)
    for at in (0.1, 0.5, 0.9, 1.3):
        burst(SQUAD + at, 2, -11, 0.45)
    for at in (0.3, 0.7, 1.1):
        burst(SQUAD + at, 2, -12, 0.75)
    run(SQUAD, 4.8, 0, 1.4, -20, -0.4)
    run(SQUAD, 5.0, 0, 1.4, -21, -0.1)
    for at in (0.05, 0.4, 0.75, 1.1):
        burst(SQUAD_BACK + at, 2, -11, -0.45)
    for at in (0.22, 0.57, 0.92, 1.27):
        burst(SQUAD_BACK + at, 2, -12, -0.75)
    run(SQUAD_BACK, 4.8, 0, 1.5, -20, 0.4)
    run(SQUAD_BACK, 4.9, 0, 1.5, -21, 0.1)

    # The shells. The first whistles into the last bursts.
    for i, (at, side) in enumerate(SHELLS):
        whistle = game("incoming")
        put(world, whistle, at - len(whistle) / RATE + 0.05, -17 + (4 if i in (0, 3) else 0), side)
        put(world, game("shell_close", 0.9), at, -6 if i in (0, 3) else -8, side)
        put(felt, low(game("shell_close", 0.6), 90), at, -13)
        put(world, game("debris", 0.9), at + 0.25, -17, side)
    put(world, game("collapse", 0.9), 26.3, -11, 0.1)
    put(near, game("fall"), STRIKE + 0.7, -19, -0.2)
    put(near, game("fall"), STRIKE + 1.0, -20, 0.3)
    put(felt, ringing(), 27.68, -30)

    # Steps again, and nothing else.
    walk(ONWARD, 7, 0.3, 5.1, lambda t: -24 + 0.6 * t, -0.45)
    walk(ONWARD, 6, 0.8, 5.1, lambda t: -26 + 0.6 * t, 0.45)
    for i, at in enumerate(DASHES):
        side = -0.4 if i % 2 == 0 else 0.4
        put(near, gravel(), at, -19 + i * 0.4, side)
        put(felt, beat(0.6 + i * 0.08), at, -21 + i * 0.6, side * 0.4)

    # The name.
    blow = mono(load("freesound/608429.ogg"))
    drawn = high(low(blow, 2400), 60)[:samples(1.1)][::-1]
    put(felt, fade(drawn * np.linspace(0, 1, len(drawn)) ** 2, 0.3, 0.01), NAME - 0.02 - len(drawn) / RATE, -19)
    put(felt, fade(blow, 0.001, 1.5), NAME, -8)
    put(felt, fade(mono(load("freesound/866003.ogg")), 0.001, 1.5), NAME, -11)
    put(felt, fade(game("shell_far", 0.7), 0.001, 0.8), NAME, -15)
    put(near, gravel(), NAME, -17)

    # The map of the menu is drawn over the dark, from left to right.
    sheet = high(load("freesound/240914.ogg")[samples(70):samples(70.95)], 1500)
    way = np.linspace(0, 1, len(sheet))
    put(near, sheet * np.stack([1 - way, way], axis=1) * np.sin(np.pi * way)[:, None], NAME + 2.2, -30)


def muffled(sound, share):
    """As behind a wall, or after a blast."""
    dull = low(sound, 420, 3) * gain(3)
    return sound * (1 - share)[:, None] + dull * share[:, None]


def main():
    everything()
    wall = curve((8.9, 0), (9.05, 0.93), (11.9, 0.93), (12, 0), (27.62, 0), (27.75, 1), (30, 0.9), (32.5, 0), (41, 0))
    deaf = curve((27.62, 0), (27.75, 1), (28.6, 0.95), (31.5, 0), (41, 0))
    # A call goes through the noise, and after the last shell there is hardly anything but the ringing.
    room = np.ones(samples(LENGTH))
    for start, end in ((6.95, 7.6), (9.58, 10.3), (18.8, 19.65)):
        room *= curve((start - 0.06, 1), (start, 0.35), (end, 0.35), (end + 0.15, 1))
    room *= curve((27.7, 1), (28, 0.5), (28.6, 0.1), (29.6, 0.03), (31, 0))
    film = muffled(world * room[:, None], wall) + muffled(near, deaf) + felt
    film = high(film, 28)
    film *= curve((0, 1), (39, 1), (40.6, 0), (41, 0))[:, None]
    with tempfile.TemporaryDirectory() as folder:
        raw = Path(folder) / "film.wav"
        soundfile.write(raw, film, RATE, subtype="FLOAT")
        # The whole film gets as loud as asked for; only the hardest blows are held at the top.
        said = subprocess.run(["ffmpeg", "-i", raw, "-af", "ebur128", "-f", "null", "-"], capture_output=True, text=True).stderr
        measured = float(said.split("Integrated loudness:")[1].split("I:")[1].split("LUFS")[0])
        louder = LOUDNESS - measured
        limit = f"volume={louder}dB,alimiter=limit={gain(PEAK)}:attack=2:release=90:level=false"
        subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", raw, "-af", limit, "-ar", str(RATE), "-c:a", "libvorbis", "-q:a", "6", TARGET / "intro.ogg"], check=True)
    print(f"intro.ogg: {measured:.1f} LUFS, um {louder:.1f} dB gehoben")


if __name__ == "__main__":
    main()
