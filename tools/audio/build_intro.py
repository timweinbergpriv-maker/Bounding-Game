"""Mixes game/audio/intro.ogg, the sound of the film before the title screen.

    pip install numpy scipy soundfile
    python tools/audio/build_intro.py <folder with the originals>

The film is staged by hand (game/scripts/intro/IntroFilm.cs) and follows this recording, so all times
here are the seconds of the film: whoever moves a round or a cut there has to move it here as well.
Shots, impacts and the hand grenade are those of the game from game/audio. Steps, breath, wind, the calls and the
last blow are recordings of their own; game/audio/QUELLEN.md names them. The calls lie next to this script.

There is no music. A low pulse begins when the two men agree, beats faster with the squad and is gone
after the hand grenade. What is left are the steps of the column, and every dash of the name is one more step.
"""

import subprocess
import tempfile
from pathlib import Path

import numpy as np
import soundfile

from build_sounds import RATE, TARGET, bell, drive, fade, gain, high, level, load, low, mono, pitch, resample_poly, samples
from build_voices import split

LENGTH = 43.0
MARCH, CONTACT, SIGN, COVER, SWAP, SQUAD, THROW, WINDOW, BLAST, CLEAR, ONWARD = 0, 5, 8, 10.5, 14, 17.5, 22, 24, 25, 27.5, 31
TITLE = ONWARD + 4.4
DASHES = [TITLE + 0.25 + i * 0.17 for i in range(8)]
NAME = TITLE + 2.6
GOES_OFF = BLAST + 0.35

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


def glass():
    """Panes that burst and fall: many small pieces of metal and stone, high and short."""
    sound = np.zeros(samples(1.6))
    for i in range(70):
        at = 0.02 * i / 70 if i < 25 else 0.12 + 1.2 * random.random() ** 1.6
        piece = high(pitch(game("casing"), random.uniform(1.7, 3.2)), 2500)[:samples(0.25)]
        piece = fade(piece / level(piece), 0.001, 0.05) * random.uniform(0.2, 1) * (1.4 if i < 25 else np.exp(-at * 1.5))
        first = samples(at)
        piece = piece[:len(sound) - first]
        sound[first:first + len(piece)] += piece
    return fade(sound, 0.001, 0.2)


def gun(at, rounds, decibels, side=0.1, near_by=0.0):
    """A burst of the machine gun: the crack of every round, its impact in the road, and from afar the weapon. Near by the weapon comes first."""
    for i in range(rounds):
        put(world, game("crack"), at + i * 0.075, decibels - 2 - 6 * near_by, side + random.uniform(-0.3, 0.3))
        put(world, game("hit_ground"), at + i * 0.075 + 0.02, decibels - 6 - 4 * near_by, side + random.uniform(-0.3, 0.3))
        put(world, game("mg_close" if near_by > 0.5 else "mg_mid", 0.95), at + i * 0.075 + 0.12 * (1 - near_by), decibels - 5 + 5 * near_by, side * 0.5)
    put(world, game("mg_tail"), at + rounds * 0.075 + 0.1, decibels - 9, 0)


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
    """A low tone below the squad that opens until the throw cuts it off."""
    time = np.arange(samples(end - start)) / RATE
    share = time / time[-1]
    tone = sum(np.sin(2 * np.pi * 55 * n * time * (1 + 0.0015 * n) + n) / n for n in range(1, 9))
    sound = low(tone, 220) * (1 - share) + low(tone, 900) * share
    return fade(sound * share ** 1.6, 0.1, 0.03)


# --- The pictures, in their order ------------------------------------------------------------


def everything():
    wind = load("freesound/240914.ogg")[samples(20):samples(20 + LENGTH)]
    wind = high(wind, 90) / level(wind, 1)
    air = curve((0, -60), (1.2, -33), (5.4, -32), (5.8, -40), (14, -38), (22, -40), (25.3, -42), (26, -55), (28, -36), (31, -33), (34, -36), (TITLE + 2, -70), (LENGTH, -70))
    near[:len(wind)] += wind * gain(air[:len(wind)])[:, None]
    birds, _ = soundfile.read(next(TARGET.glob("birds*.*g")), always_2d=True)
    put(near, fade(birds[samples(3):samples(8.4)], 1.5, 0.05), 0, -39)

    # The column. One man is next to the ear, the others go before him on both sides.
    walk(MARCH, 6, 0, 5.8, lambda t: -23 + min(t, 3), 0.45)
    walk(MARCH, 7, 0, 5.8, lambda t: -27 + min(t, 3), -0.55)
    walk(MARCH, 5, 0.3, 5.8, lambda t: -34, -0.3)
    for at in (0.6, 1.65, 2.68, 3.7, 4.75):
        put(near, high(game("rustle", 0.8), 300), at, -34, 0.3)

    # The gun, out of nowhere, and all break away.
    gun(CONTACT + 0.45, 7, -12, 0.1)
    gun(CONTACT + 1.35, 8, -13, -0.1)
    gun(CONTACT + 2.3, 8, -13, 0.1)
    put(near, call("kontakt_holden"), CONTACT + 1.02, -13, 0.25)
    for at, side, loud in ((0.95, -0.5, -23), (0.88, 0.5, -24), (1.15, 0.3, -19)):
        put(near, game("rustle", 0.9), CONTACT + at, loud - 3, side)
        run(CONTACT + at + 0.1, 4.6, 0, 1.75, loud, side - (0.7 if at > 1.1 else 0), "step_dirt")
    put(near, game("rustle", 0.9), CONTACT + 1.05, -22, -0.4)
    run(CONTACT + 1, 3.6, 0.42, 1.1, -20, -0.4, "step_dirt")
    put(near, slide(0.6), CONTACT + 2.02, -19, -0.6)
    put(near, game("fall"), CONTACT + 2.42, -18, -0.6)
    put(near, breath("freesound/163383.ogg", 0.0, 3.2), CONTACT + 2.75, -29, 0.1)

    # Behind the wall the world is far away.
    gun(SIGN + 0.2, 6, -10, 0.2)
    gun(SIGN + 1.6, 6, -10, 0.1)
    for at in (1.0, 2.2):
        put(world, game("hit_stone"), SIGN + at, -14, -0.2)
    put(near, game("rustle"), SIGN + 0.2, -29, 0.1)
    put(near, call("decke_callum", 1), SIGN + 0.7, -16, 0.0)
    put(near, game("rustle"), SIGN + 1.5, -29, 0.1)
    for at in (8.5, 9.5, 10):
        put(felt, beat(1.2), at, -22)

    # He covers, the other runs: fire and steps by turns, and the cuts fall on the beat.
    for at in np.arange(COVER, SQUAD, 0.5):
        put(felt, beat(), at, -16 if at in (COVER, SWAP) else -21)
    put(near, game("rustle"), COVER + 0.02, -24)
    gun(COVER + 0.05, 5, -14, 0.4)
    for at in (0.45, 1.05, 1.6, 2.2, 2.8):
        burst(COVER + at, 3, -9, -0.1)
    run(COVER, 4.6, 0, 2.6, -21, 0.5, "step_dirt")
    put(near, breath("freesound/456037.ogg", 24.4, 3.4), COVER + 0.1, -26, 0.35)
    put(near, slide(0.75), COVER + 2.6, -25, 0.4)
    put(near, call("vor_bram"), SWAP - 0.62, -9, 0.3)

    gun(SWAP + 0.02, 4, -15, -0.5)
    for at in (0.35, 0.9, 1.4, 1.95, 2.45, 3):
        burst(SWAP + at, 3, -9, 0.1)
    run(SWAP, 4.6, 0, 2.3, -21, -0.6, "step_dirt")
    put(near, breath("freesound/456037.ogg", 24.4, 3.0), SWAP + 0.1, -27, -0.4)
    put(near, slide(0.75), SWAP + 2.3, -26, -0.6)

    # The squad: twice as fast, left and right answer each other.
    for i, at in enumerate(np.arange(SQUAD, THROW, 0.25)):
        put(felt, beat(0.8), at, -15 if i % 8 == 0 else -21 + i * 0.12)
    put(felt, tension(SQUAD, THROW + 1.75), SQUAD, -20)
    for at, side in ((0.1, 0.5), (0.2, 0.7), (0.35, 0.3), (0.6, 0.5), (0.75, 0.7), (0.85, 0.3), (1.2, 0.5), (1.3, 0.7), (1.45, 0.3), (1.7, 0.5), (1.8, 0.7)):
        burst(SQUAD + at, 2, -13, side, "close" if side == 0.5 else "mid")
    for at, side in ((2.5, -0.5), (2.65, -0.7), (3.0, -0.5), (3.2, -0.3), (3.5, -0.5), (3.9, -0.7), (4.1, -0.5)):
        burst(SQUAD + at, 2, -14, side, "mid")
    for at, side in ((0.3, -0.3), (1.3, -0.4), (2.5, 0.3), (3.5, 0.3)):
        gun(SQUAD + at, 7 if at < 3 else 6, -14, side)
    for start, side in ((0, -0.5), (0.15, -0.3), (2.15, 0.5), (2.3, 0.3)):
        run(SQUAD + start + 0.2, 4.6, 0, 2.2, -21, side)

    # Below the window. The gun is right above him, and he breathes out before he throws.
    gun(THROW + 0.15, 7, -11, -0.1, near_by=1)
    gun(THROW + 1.2, 6, -11, -0.1, near_by=1)
    gun(WINDOW + 0.05, 4, -11, 0.0, near_by=1)
    put(near, high(game("casing", 1.5), 1800), THROW + 0.3, -20, 0.2)
    put(near, breath("freesound/163383.ogg", 0.0, 1.3), THROW + 0.4, -23, 0.2)
    put(near, game("rustle", 0.8), THROW + 1.3, -19, 0.2)
    put(near, game("rustle", 1.2), THROW + 1.62, -18, 0.2)
    for i, at in enumerate((THROW, THROW + 0.5, THROW + 1, THROW + 1.5)):
        put(felt, beat(1.2), at, -17)
    # It falls on the boards of the room, twice.
    put(world, low(game("hit_stone", 0.55), 1800), WINDOW + 0.84, -23, 0.0)
    put(world, low(game("hit_stone", 0.6), 1800), WINDOW + 1.12, -28, 0.05)

    # A dull blow: the walls keep the highs, and what comes out of the window is glass and plaster.
    put(world, low(game("grenade_close", 0.75), 1500), GOES_OFF, -5, 0.0)
    put(felt, low(game("shell_close", 0.6), 90), GOES_OFF, -11)
    put(near, glass(), GOES_OFF + 0.04, -14, 0.0)
    put(near, game("debris", 1.1), GOES_OFF + 0.3, -21, 0.1)
    put(near, game("rustle"), GOES_OFF - 0.1, -26, 0.3)
    put(felt, ringing(), GOES_OFF + 0.1, -35)

    # Quiet. One stands up, the others are on the road again.
    put(near, game("rustle", 0.85), CLEAR + 0.35, -25, 0.5)
    put(near, game("rustle", 0.95), CLEAR + 1.1, -28, 0.5)
    put(near, breath("freesound/163383.ogg", 0.0, 2.2, 0.92), CLEAR + 0.3, -30, 0.3)
    walk(CLEAR, 3, 0.3, 3.7, lambda t: -31 + 0.8 * t, -0.35)
    walk(CLEAR, 4, 0.9, 3.7, lambda t: -31 + 0.6 * t, 0.2)
    walk(CLEAR, 5, 1.6, 3.7, lambda t: -34, -0.15)
    walk(ONWARD, 7, 0.1, 4.5, lambda t: -26 + 0.8 * t, -0.45)
    walk(ONWARD, 6, 0.2, 4.5, lambda t: -26 + 0.7 * t, 0.45)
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
    wall = curve((SIGN - 0.1, 0), (SIGN + 0.05, 0.93), (COVER - 0.1, 0.93), (COVER, 0), (GOES_OFF + 0.05, 0), (GOES_OFF + 0.5, 0.8), (29, 0), (LENGTH, 0))
    deaf = curve((GOES_OFF + 0.5, 0), (GOES_OFF + 0.6, 0.7), (26.6, 0.6), (28, 0), (LENGTH, 0))
    # A call goes through the noise, and in front of the window everything else steps back.
    room = np.ones(samples(LENGTH))
    for start, end in ((CONTACT + 0.99, CONTACT + 1.65), (SIGN + 0.66, SIGN + 1.4), (SWAP - 0.6, SWAP + 0.25)):
        room *= curve((start - 0.06, 1), (start, 0.35), (end, 0.35), (end + 0.15, 1))
    film = muffled(world * room[:, None], wall) + muffled(near, deaf) + felt
    film = high(film, 28)
    film *= curve((0, 1), (NAME + 3.4, 1), (LENGTH - 0.4, 0), (LENGTH, 0))[:, None]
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
