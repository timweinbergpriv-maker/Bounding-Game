"""Builds the sounds in game/audio from the original recordings.

    pip install numpy scipy soundfile
    python tools/audio/build_sounds.py <folder with the originals> [group ...]

Without a group everything is built. With groups, such as "blasts trucks", only their originals
are needed and all other files stay as they are.

The originals are too large for the repository. game/audio/QUELLEN.md says where each one comes
from and what the folder has to look like.

A shot is built from several recordings made at different distances, one file per layer. The game
blends the layers by the distance between the ear and the muzzle:

    close  the bang next to the shooter, with the pressure of a heavier rifle underneath
    mid    the bang from some way off, where the ground already swallows the sharp part
    far    a dull thump with the valley answering
    tail   the echo alone, in stereo, laid under all of them
"""

import sys
from pathlib import Path

import numpy as np
import soundfile
from scipy.signal import butter, resample_poly, sosfilt, sosfiltfilt

RATE = 48000
SOURCES = Path(sys.argv[1])
TARGET = Path(__file__).resolve().parents[2] / "game" / "audio"

_cache = {}


# --- Tools -----------------------------------------------------------------------------------


def load(name):
    """A recording in stereo at our sample rate."""
    if name not in _cache:
        sound, rate = soundfile.read(SOURCES / name, dtype="float64", always_2d=True)
        if sound.shape[1] == 1:
            sound = np.repeat(sound, 2, axis=1)
        if rate != RATE:
            step = np.gcd(rate, RATE)
            sound = resample_poly(sound, RATE // step, rate // step, axis=0)
        _cache[name] = sound
    return _cache[name]


def mono(sound):
    # One microphone only: adding both would cancel parts of the bang.
    return sound[:, 0] if sound.ndim == 2 else sound


def samples(seconds):
    return int(round(seconds * RATE))


def cut(name, start, length, before=0.002, search=0.08):
    """Cuts from the first loud moment near the given second, so that all takes begin alike."""
    sound = load(name)
    earliest = max(0, samples(start - 0.04))
    area = np.abs(sound[earliest:samples(start + search)]).max(axis=1)
    onset = earliest + int(np.argmax(area > 0.3 * area.max()))
    first = max(0, onset - samples(before))
    piece = sound[first:first + samples(length)].copy()
    return fade(piece, before / 2, min(0.3 * length, 0.4))


def fade(sound, fade_in, fade_out):
    sound = sound.copy()
    into, out = max(1, samples(fade_in)), max(1, samples(fade_out))
    shape = (slice(None),) + (None,) * (sound.ndim - 1)
    sound[:into] *= np.linspace(0, 1, into)[shape]
    sound[-out:] *= (np.cos(np.linspace(0, np.pi, out)) / 2 + 0.5)[shape]
    return sound


def low(sound, frequency, order=2):
    return sosfilt(butter(order, frequency, "low", fs=RATE, output="sos"), sound, axis=0)


def high(sound, frequency, order=2):
    return sosfilt(butter(order, frequency, "high", fs=RATE, output="sos"), sound, axis=0)


def bell(sound, frequency, decibels, width):
    """Raises or lowers the surroundings of a frequency; the width is in octaves."""
    turn = 2 * np.pi * frequency / RATE
    amount = 10 ** (decibels / 40)
    alpha = np.sin(turn) * np.sinh(np.log(2) / 2 * width * turn / np.sin(turn))
    over = [1 + alpha * amount, -2 * np.cos(turn), 1 - alpha * amount]
    under = [1 + alpha / amount, -2 * np.cos(turn), 1 - alpha / amount]
    return sosfilt(np.array([over + under]) / under[0], sound, axis=0)


def pitch(sound, factor):
    """Plays the sound at another speed; below 1 it becomes deeper and longer."""
    count = int(len(sound) / factor)
    places = np.arange(count) * factor
    index = np.arange(len(sound))
    if sound.ndim == 1:
        return np.interp(places, index, sound)
    return np.stack([np.interp(places, index, side) for side in sound.T], axis=1)


def gain(decibels):
    return 10 ** (decibels / 20)


def level(sound, seconds=0.05):
    """Loudest average over a short moment, closer to what is heard than the peak."""
    power = sound ** 2 if sound.ndim == 1 else (sound ** 2).mean(axis=1)
    width = min(len(power), samples(seconds))
    return np.sqrt(np.convolve(power, np.ones(width) / width, "valid").max())


def mix(length, *layers):
    """Adds (sound, decibels, delay in seconds); every layer is first brought to the same level."""
    stereo = any(sound.ndim == 2 for sound, _, _ in layers)
    out = np.zeros((samples(length), 2) if stereo else samples(length))
    for sound, decibels, delay in layers:
        if stereo and sound.ndim == 1:
            sound = np.repeat(sound[:, None], 2, axis=1)
        first = samples(delay)
        part = sound[:len(out) - first]
        out[first:first + len(part)] += part / level(sound) * gain(decibels)
    return out


def drive(sound, decibels):
    """Presses the peak down like a loud shot does with ear and microphone: denser and heavier."""
    return np.tanh(sound / np.abs(sound).max() * gain(decibels))


def shorten(sound, seconds):
    """Lets a sound die away quickly: after the given time it is down to a third."""
    curve = np.exp(-np.arange(len(sound)) / RATE / seconds)
    return sound * (curve if sound.ndim == 1 else curve[:, None])


def lift_tail(sound, decibels, start=0.03, full=0.25):
    """Raises what follows the bang, which is far too quiet in a clean recording."""
    time = np.arange(len(sound)) / RATE
    curve = 10 ** (np.interp(time, [0, start, full], [0, 0, decibels]) / 20)
    return sound * (curve if sound.ndim == 1 else curve[:, None])


def save(name, takes, loudness, fade_out=0.05):
    """Writes all takes of a sound equally loud, as loud as asked for or as the peak allows."""
    takes = [fade(take, 0.0005, fade_out) for take in takes]
    factors = [gain(loudness) / level(take) for take in takes]
    headroom = min(gain(-0.5) / np.abs(take * factor).max() for take, factor in zip(takes, factors))
    for number, (take, factor) in enumerate(zip(takes, factors), 1):
        soundfile.write(TARGET / f"{name}_{number}.wav", take * factor * min(1, headroom), RATE, subtype="PCM_16")
    print(f"{name}: {len(takes)} Aufnahmen, {20 * np.log10(min(1, headroom)):.1f} dB unter Wunsch")


# --- Weapons ---------------------------------------------------------------------------------

GUNS = "schiessstand/"
AR_CLOSE = [(GUNS + "AR-15/D_32P.wav", t) for t in (0.70, 5.65)]
AK_CLOSE = [(GUNS + "AK-47/C_28P.wav", t) for t in (0.61, 3.26, 6.02, 9.16)]
SKS_CLOSE = [(GUNS + "SKS/U_14P.wav", t) for t in (3.58, 6.75, 10.21, 13.29, 16.78)]
MOSIN_CLOSE = [(GUNS + "Mosin Nagant/M_21P.wav", t) for t in (1.03, 5.02, 9.15, 14.14)]
TIKKA_CLOSE = [(GUNS + "Tikka/W_29P.wav", t) for t in (0.58, 5.66)]

# In front of the shooter the crack of the bullet arrives first, the bang 0.12 seconds later.
AR_FRONT = [(GUNS + "AR-15/D_24P.wav", t) for t in (0.55, 3.91)]
SKS_FRONT = [(GUNS + "SKS/U_19P.wav", t) for t in (2.61, 8.02, 12.79)]
TIKKA_FRONT = [(GUNS + "Tikka/W_24P.wav", t) for t in (0.75, 5.38)]
MOSIN_FRONT = [(GUNS + "Mosin Nagant/M_26P.wav", t) for t in (1.14, 6.10, 10.74)]
BANG_DELAY = {"AR-15": 0.115, "SKS": 0.125, "Tikka": 0.11, "Mosin Nagant": 0.13}


def pick(takes, number):
    return takes[number % len(takes)]


def pressure(number, speed=1.7, length=0.35):
    """
    The push in the chest: only the lowest part of a full-power hunting rifle, raised to the
    range between 60 and 150 Hz that loudspeakers and headphones can still reproduce.
    """
    deep = low(mono(cut(*pick(TIKKA_CLOSE, number), length * speed)), 120, 3)
    return fade(pitch(deep, speed), 0.001, 0.2)


def unbox(sound, decibels):
    """The recordings are loudest around 700 Hz, which makes them sound small and hollow."""
    return bell(sound, 700, -decibels, 1.8)


def bang_from_front(take, length):
    """The muzzle bang of a recording in front of the shooter, without the crack before it."""
    name, start = take
    first = samples(start + BANG_DELAY[name.split("/")[1]] - 0.006)
    return fade(load(name)[first:first + samples(length)], 0.004, 0.3 * length)


def close(main, body, front, number, weight, speed):
    length = 1.1
    sharp = pitch(mono(cut(*main, length)), speed)
    full = low(pitch(mono(cut(*body, length)), speed * 0.93), 2200)
    shot = mix(length, (sharp, 0, 0), (full, -4, 0.001), (pressure(number), weight, 0.002),
               # Fills the short hole between the bang and its first echo.
               (low(pitch(mono(bang_from_front(front, length)), speed * 0.92), 3000), -10, 0.012))
    shot = bell(unbox(shot, 9), 3200, 5, 2)
    return lift_tail(drive(high(shot, 38), 10), 6)


def middle(front, body, number, weight, speed):
    length = 1.3
    bang = pitch(mono(bang_from_front(front, length)), speed)
    full = low(pitch(mono(cut(*body, length)), speed * 0.9), 1200)
    shot = mix(length, (low(bang, 5500, 1), 0, 0), (full, -2, 0.003), (pressure(number, 1.6), weight, 0.003))
    shot = bell(unbox(shot, 8), 2800, 2, 2)
    return lift_tail(drive(high(shot, 40), 8), 8)


def distant(front, body, number, speed):
    length = 2.6
    bang = pitch(mono(bang_from_front(front, length)), speed)
    thump = low(pitch(mono(cut(*body, length)), speed * 0.8), 350)
    shot = mix(length, (low(bang, 900, 1), 0, 0), (thump, 2, 0.004), (pressure(number, 1.5), -3, 0.004))
    return lift_tail(drive(high(unbox(shot, 9), 40), 7), 12, full=0.5)


def echo(main, speed, length):
    """What the valley answers, both sides different, so that it surrounds the listener."""
    sound = pitch(cut(*main, length + 0.3), speed)
    sound = unbox(low(high(sound, 60), 4500, 1), 6)
    time = np.arange(len(sound)) / RATE
    swell = np.interp(time, [0, 0.05, 0.22], [0, 0, 1])[:, None] * 10 ** (np.interp(time, [0.2, 1.2], [0, 9]) / 20)[:, None]
    return drive(sound * swell, 5)[samples(0.05):samples(0.05 + length)]


def build_weapons():
    speeds = [1.0, 0.97, 1.03, 0.985, 1.015, 0.96]
    save("rifle_close", [close(pick(AR_CLOSE, i), pick(SKS_CLOSE, i), pick(SKS_FRONT, i), i, 2, s) for i, s in enumerate(speeds)], -6)
    save("rifle_mid", [middle(pick(AR_FRONT, i), pick(AK_CLOSE, i), i, -1, s) for i, s in enumerate(speeds)], -8)
    save("rifle_far", [distant(pick(AR_FRONT + SKS_FRONT, i), pick(SKS_CLOSE, i), i, s) for i, s in enumerate(speeds[:5])], -11, 0.8)
    save("rifle_tail", [echo(pick(AR_CLOSE + AK_CLOSE, i), s, 2.2) for i, s in enumerate(speeds[:5])], -16, 1.0)

    # The machine gun fires the full-power cartridge: deeper, and with more pressure behind it.
    save("mg_close", [close(pick(AK_CLOSE, i), pick(MOSIN_CLOSE, i), pick(MOSIN_FRONT, i), i, 4, s * 0.94) for i, s in enumerate(speeds)], -5)
    save("mg_mid", [middle(pick(TIKKA_FRONT + MOSIN_FRONT, i), pick(MOSIN_CLOSE, i), i, 1, s * 0.95) for i, s in enumerate(speeds)], -7)
    save("mg_far", [distant(pick(MOSIN_FRONT, i), pick(MOSIN_CLOSE, i), i, s * 0.93) for i, s in enumerate(speeds[:5])], -10, 0.8)
    save("mg_tail", [echo(pick(MOSIN_CLOSE, i), s * 0.93, 2.2) for i, s in enumerate(speeds[:4])], -15, 1.0)

    casings = "freesound/318964.ogg"
    save("casing", [high(mono(cut(casings, t, 0.7)), 1500) for t in (0.10, 4.68, 6.85, 2.65)], -22, 0.3)


def build_handling():
    insert = mono(cut("freesound/815879.ogg", 0.60, 0.42))
    bolts = [("freesound/815879.ogg", 1.37, 0.5), ("freesound/142893.ogg", 9.34, 0.5), ("freesound/393732.ogg", 5.01, 0.4)]
    save("reload", [mix(1.25, (insert, 0, 0), (mono(cut(*bolt)), 1, 0.62)) for bolt in bolts], -17, 0.2)
    belt = load("freesound/881369.ogg")
    end = len(belt) - samples(0.3)
    save("mg_reload", [fade(mono(belt[end - samples(3.0):end]), 0.05, 0.3)], -17, 0.3)


# --- Bullets ---------------------------------------------------------------------------------


def crack(take, whiz_speed, number):
    """The real crack of a supersonic bullet, cut off before the bang of the gun arrives."""
    snap = fade(high(mono(cut(*take, 0.1)), 350), 0.0005, 0.04)
    whiz = pitch(mono(load("freesound/789222.ogg"))[samples(0.09):samples(0.6)], whiz_speed)
    whiz = fade(high(whiz, 1200), 0.002, 0.25)
    return drive(mix(0.4, (snap, 0, 0), (whiz, -17 - number % 3 * 3, 0.004)), 6)


def spray(name, start, length, frequency=900):
    return fade(high(mono(cut(name, start, length)), frequency), 0.001, length * 0.6)


def thump(number, speed=1.6):
    return fade(low(pressure(number, speed, 0.2), 300), 0.001, 0.08)


def build_bullets():
    fronts = AR_FRONT + SKS_FRONT + TIKKA_FRONT + MOSIN_FRONT
    save("crack", [crack(take, 1.1 + 0.12 * (i % 4), i) for i, take in enumerate(fronts)], -9, 0.1)

    dirt = [("319222", 0.28), ("319229", 0.33), ("319214", 2.08), ("319214", 3.77), ("319214", 7.03), ("319214", 5.48)]
    sprays = [("179341", 0.46), ("179341", 2.37), ("179341", 11.35), ("554148", 0.61), ("179341", 2.62), ("179341", 0.78)]
    save("hit_ground", [
        drive(mix(0.8, (mono(cut(f"freesound/{hit}.ogg", at, 0.2)), 0, 0), (thump(i), -1, 0),
                  (spray(f"freesound/{dust}.ogg", when, 0.7), -9, 0.012)), 7)
        for i, ((hit, at), (dust, when)) in enumerate(zip(dirt, sprays))], -13, 0.3)

    rocks = [1.56, 2.89, 4.11, 5.36, 6.41, 0.01]
    debris = [0.02, 4.02, 8.02, 0.89, 4.6, 8.7]
    save("hit_stone", [
        drive(mix(1.1, (high(mono(cut("freesound/567701.ogg", rock, 0.15)), 500), 0, 0),
                  (high(mono(cut(*pick(AR_FRONT + SKS_FRONT, i), 0.06)), 1500), -3, 0), (thump(i, 1.9), -4, 0),
                  (spray("freesound/554148.ogg", fall, 1.0, 400), -9, 0.015)), 6)
        for i, (rock, fall) in enumerate(zip(rocks, debris))], -13, 0.5)

    wood = "opengameart/holz/"
    save("hit_wood", [
        drive(mix(0.7, (shorten(mono(cut(f"{wood}impactwood{hit}.mp3.flac", 0.05, 0.4, search=0.6)), 0.03), 0, 0),
                  (shorten(high(mono(cut(f"{wood}crack{split}.mp3.flac", 0.05, 0.5, search=0.6)), 600), 0.07), -6, 0.004),
                  (thump(i, 2), -6, 0)), 6)
        for i, (hit, split) in enumerate([("01", "01"), ("05", "03"), ("09", "05"), ("13", "07"), ("17", "09")])], -14, 0.2)

    soft = [("319216", 3.79), ("319216", 1.27), ("319214", 2.08), ("319214", 3.77)]
    save("hit_body", [mix(0.35, (low(mono(cut(f"freesound/{hit}.ogg", at, 0.2)), 1400), 0, 0), (thump(i, 1.7), 0, 0))
                      for i, (hit, at) in enumerate(soft)], -16, 0.1)

    save("ricochet", [high(mono(cut("freesound/30932.ogg", at, 0.48)), 500) for at in (0.02, 0.99, 1.63)]
         + [high(pitch(mono(cut("freesound/30932.ogg", at, 0.48)), 0.86), 450) for at in (0.02, 0.99)], -18, 0.35)


# --- Explosions and falling houses -------------------------------------------------------------


def stones(name, start, length, speed, frequency=120):
    """What comes down after a blast or out of a wall."""
    first = samples(start)
    piece = load(f"freesound/{name}.ogg")[first:first + samples(length * speed)]
    return fade(high(pitch(piece, speed), frequency), 0.02, 0.35 * length)


def heave(speed, length, start=0.0):
    """The deep end of a real explosion, pressed so that small loudspeakers reproduce it as well."""
    deep = high(low(pitch(load("freesound/879283.ogg")[samples(start):], speed)[:samples(length)], 170, 3), 28)
    return fade(drive(deep, 9), 0.002, 0.6 * length)


def grenade(main, body, speed):
    """Short and dry: most of it is over after a quarter of a second."""
    length = 1.5
    bang = shorten(pitch(cut(*main, length), speed), 0.22)
    push = shorten(pitch(cut(*body, length), speed * 0.8), 0.16)
    blast = mix(length, (high(bang, 90), 0, 0), (low(push, 900), 0, 0.001), (heave(1.5, 0.5), -1, 0.002))
    return drive(high(bell(blast, 2600, 4, 2), 36), 11)


def shell(main, body, speed, number):
    """Heavy and long: the crack, the push in the chest and the ground that goes on rolling."""
    length = 5.5
    front = shorten(pitch(cut(*main, 2), speed * 1.15), 0.3)
    bang = high(pitch(cut(*main, length), speed), 70)
    push = shorten(pitch(cut(*body, 4), speed * 0.6), 0.5)
    roll = pitch(load("freesound/320788.ogg")[samples(pick([30.02, 42.02, 14.5], number)):][:samples(6)], 1.15)
    blast = mix(length, (high(front, 200), 1, 0), (bang, -3, 0), (low(push, 700), 0, 0.002),
                (shorten(heave(1.2, 3), 0.6), 0, 0.002), (high(roll, 45), -13, 0.05))
    blast = bell(bell(high(blast, 42), 110, 3, 1.2), 2600, 5, 2.2)
    return lift_tail(drive(blast, 12), 4, full=0.9)


def far_blast(name, start, speed, length, top, number, weight):
    """From a long way off only the deep part arrives, and the land answers for a while."""
    answer = pitch(mono(load(f"freesound/{name}.ogg"))[samples(start):][:samples(length * speed)], speed)
    front = shorten(pitch(mono(cut(*pick(BANGS, number), 2)), speed / weight), 0.1 * weight)
    blast = mix(length, (low(front, top), 3, 0), (fade(low(answer, top, 1), 0.05, 0.6 * length), -5, 0.02))
    return lift_tail(drive(high(blast, 40), 9), 3, full=0.6)


BANGS = [("freesound/840508.ogg", 0.01), ("freesound/737321.ogg", 0.03), ("freesound/784163.ogg", 0.01), ("freesound/529239.ogg", 0.0)]


def build_blasts():
    save("grenade_close", [grenade(pick(BANGS, i), pick(BANGS, i + 1), s) for i, s in enumerate([1.12, 1.25, 1.3, 1.35, 1.0])], -4, 0.4)
    save("grenade_far", [far_blast(name, at, s, 2.6, 900, i, 1) for i, (name, at, s) in enumerate(
        [("784660", 2.355, 1.0), ("438538", 2.86, 1.35), ("438538", 25.7, 1.45), ("438538", 47.83, 1.3)])], -11, 0.8)
    save("shell_close", [shell(pick(BANGS, take), pick(BANGS, take + 1), s, i) for i, (take, s) in enumerate([(3, 0.85), (0, 0.78), (1, 0.85)])], -2, 2)
    save("shell_far", [far_blast(name, at, s, 6, 420, i, 2) for i, (name, at, s) in enumerate(
        [("320788", 30.0, 1.0), ("320788", 42.0, 0.95), ("438538", 47.83, 0.8), ("320788", 14.45, 1.05)])], -8, 2.5)

    save("debris", [mix(2.4, (mono(stones("179341", dirt, 2.2, 0.9)), 0, 0), (mono(stones("554148", stone, 2.0, 0.85)), -3, 0.25))
                    for dirt, stone in [(0.3, 0.0), (2.2, 4.0), (7.2, 8.0), (11.2, 5.7)]], -18, 0.8)


def collapse(speed, order, number):
    """First timber and mortar give way, then floor upon floor comes down, then it trickles on."""
    length = 8.5
    timber = pitch(load("freesound/487142.ogg")[samples(0.1 + 0.8 * number):][:samples(4)], 0.85 * speed)
    wall = stones("693397", 0.05, 3.4, speed * 0.8, 60)
    first, second = ("567251", "567249") if order else ("567249", "567251")
    slab = pitch(cut("freesound/691986.ogg", 1.42, 0.9), 0.5 * speed)
    layers = [
        (fade(high(timber, 90), 0.15, 1.5), -4, 0),
        (wall, -1, 0.45),
        (stones(first, 0, 4.1, speed * 0.62, 45), 0, 0.7),
        (stones(second, 0, 4.1, speed * 0.75, 60), -2, 1.9),
        (heave(0.8 * speed, 4, 0.05), 1, 0.75),
        (stones("500638", 2.5 + 3 * number, 6, 0.9, 250), -13, 2.4),
    ]
    layers += [(slab, fall, when * (1 + 0.12 * number)) for fall, when in ((-1, 0.72), (1, 1.25), (-1, 1.9), (-5, 2.7))]
    return drive(high(mix(length, *layers), 32), 6)


def falling(sound, length, first, last):
    """Plays a sound ever slower, as something that rushes past sounds deeper the further it has come."""
    speeds = np.linspace(first, last, samples(length))
    places = np.cumsum(speeds) - speeds[0]
    return np.interp(places, np.arange(len(sound)), sound)


def incoming(tear, take, start, whistle, speed):
    """
    A heavy shell in its last moments: the air it tears apart, the deep rush of its body and a
    trace of a whistle. It swells right up to the strike, where the explosion takes over.
    """
    length = 1.6
    air = high(mono(load("freesound/647511.ogg"))[samples(tear):][:samples(3)], 500)
    body = high(mono(load(f"freesound/{take}.ogg"))[samples(start):], 90)
    body = np.pad(body, (0, samples(3)))
    howl = high(mono(load("freesound/486026.ogg"))[samples(whistle):][:samples(3)], 900)
    shot = mix(length, (falling(air, length, 1.45 * speed, 1.0 * speed), 0, 0), (body[:samples(length)], -3, 0),
               (falling(howl, length, 1.05 * speed, 0.8 * speed), -13, 0))
    time = np.arange(len(shot)) / RATE
    swell = 10 ** (np.interp(time, [0, 0.8, 1.35, length], [-30, -13, -3, 0]) / 20)
    return drive(bell(shot, 2600, 3, 2) * swell, 5)


def build_incoming():
    save("incoming", [incoming(*take) for take in [(10.6, 241838, 0.0, 4.4, 1.0), (12.6, 241839, 0.0, 5.0, 0.92), (13.9, 241837, 0.0, 4.7, 1.06),
                                                   (11.6, 241840, 0.0, 5.2, 0.96), (14.6, 241838, 0.1, 4.6, 0.88)]], -11, 0.05)


def build_houses():
    save("collapse", [collapse(s, i % 2, i) for i, s in enumerate([1.0, 0.92, 1.06])], -6, 3)


def build_smoke():
    leak = mono(load("opengameart/compressed_gas_leak.ogg"))
    hiss = high(pitch(np.resize(leak, samples(7)), 0.8)[:samples(7)], 300)
    hiss *= np.interp(np.arange(len(hiss)) / RATE, [0, 0.15, 1.5, 7], [0, 1, 0.6, 0])
    pop = mono(cut("freesound/319229.ogg", 0.33, 0.2))
    save("smoke", [mix(7, (pop, 2, 0), (thump(0, 1.8), 2, 0), (hiss, 0, 0.1))], -20, 2)


# --- Men and surroundings --------------------------------------------------------------------


def build_men():
    save("step_grass", [mono(cut("freesound/521587.ogg", t, 0.36)) for t in (0.11, 0.81, 1.50, 2.28, 3.06, 3.80)]
         + [mono(cut("freesound/813621.ogg", t, 0.36)) for t in (0.74, 1.52)], -20, 0.15)
    save("step_dirt", [mono(cut("freesound/832849.ogg", t, 0.38)) for t in (0.28, 0.89, 1.51, 2.12, 2.79, 3.47, 4.78, 5.47)], -20, 0.15)
    save("step_road", [mono(cut("freesound/530589.ogg", t, 0.36)) for t in (1.03, 2.14, 3.33, 4.25, 6.35, 7.36, 8.38, 9.4, 10.4)], -20, 0.15)
    gear = load("freesound/517150.ogg")
    save("rustle", [fade(high(mono(gear[samples(t):samples(t + 0.45)]), 120), 0.04, 0.2) for t in (0.6, 5.0, 6.3, 7.6, 13.0, 19.2)], -22, 0.2)
    falls = [("504626", 0.40, 1.1), ("853591", 0.98, 0.9), ("853591", 2.07, 0.9), ("853591", 3.28, 0.9), ("853591", 8.45, 0.9)]
    save("fall", [mix(1.2, (mono(cut(f"freesound/{name}.ogg", t, length)), 0, 0),
                      (fade(high(mono(gear[samples(5 + i):samples(5.5 + i)]), 200), 0.03, 0.2), -8, 0.05))
                  for i, (name, t, length) in enumerate(falls)], -17, 0.3)


def build_digging():
    """One stroke each: the blade goes in, then the earth lands beside the hole."""
    hole = "freesound/384362.ogg"
    blades = [("384362", 1.65), ("503672", 2.87), ("384362", 5.27), ("503672", 5.23), ("384362", 13.42), ("503672", 9.46)]
    lands = [3.95, 8.0, 12.15, 16.85, 20.15, 23.85]
    save("dig", [
        mix(1.7, (high(mono(cut(f"freesound/{name}.ogg", at, 0.55)), 110), 0, 0),
            (high(fade(mono(load(hole)[samples(land - 0.35):samples(land + 0.4)]), 0.1, 0.25), 60), -2, 0.8))
        for (name, at), land in zip(blades, lands)], -19, 0.3)

    # The bags of the recording fall on boards, which the ground here does not have.
    drops = [6.42, 7.73, 8.78, 9.30, 10.62, 12.48]
    save("sandbag", [
        mix(1.9, (high(mono(cut(f"freesound/{name}.ogg", at, 0.5)), 250), -4, 0),
            (low(mono(cut("freesound/481107.ogg", drop, 0.42)), 900), 0, 1.15),
            (fade(high(mono(cut("freesound/179341.ogg", 0.45, 0.4)), 700), 0.01, 0.2), -13, 1.15))
        for (name, at), drop in zip(blades, drops)], -18, 0.2)


def build_obstacles():
    """Single strokes and movements. The game puts them together to what the man is seen to do."""
    # A steel post takes the blow, and the ground under it gives way with a thud.
    blows = [(1.66, 28.09), (3.42, 57.04), (4.91, 58.60), (6.77, 72.23), (8.69, 88.14), (10.53, 113.61), (12.51, 115.38)]
    save("hammer", [
        mix(0.9, (shorten(high(mono(cut("freesound/351312.ogg", blow, 0.8)), 180), 0.16), 0, 0),
            (low(mono(cut("freesound/369816.ogg", thud, 0.6)), 700), -3, 0.004))
        for blow, thud in blows], -15, 0.25)

    # The coil is pulled apart in three jerks, and its turns strike each other all the while.
    # The wires of the recordings are thinner than barbed wire and therefore sound too high.
    pulls = [(0.05, 1.90, 2.62, 21.0), (2.62, 0.05, 1.90, 24.2), (1.90, 2.62, 0.05, 28.1), (0.05, 2.62, 1.18, 33.3)]
    save("wire", [
        mix(2.5, *[(fade(low(high(pitch(mono(load("freesound/392996.ogg"))[samples(at):samples(at + 0.55)], 0.62), 200), 6000), 0.06, 0.3), db, delay)
                   for at, db, delay in zip(jerks, (0, -3, -1), (0, 0.75, 1.5))],
            (fade(low(high(pitch(mono(load("freesound/812622.ogg"))[samples(coil):samples(coil + 1.6)], 0.65), 300), 6000), 0.3, 0.5), -7, 0))
        for *jerks, coil in pulls], -22, 0.3)

    # Bare hands in the earth.
    handfuls = [(0.76, 1.70), (8.25, 2.45), (11.12, 4.64), (13.39, 6.62), (21.48, 7.74), (23.08, 9.55)]
    save("scoop", [
        mix(0.95, (low(high(pitch(mono(cut("freesound/260130.ogg", hand, 0.65)), 0.75), 90), 5000), 0, 0),
            (high(mono(cut("freesound/651294.ogg", sand, 0.45)), 90), -3, 0.12))
        for hand, sand in handfuls], -23, 0.3)

    # A thread that catches, turn by turn.
    turns = [(2.37, 0.40), (3.16, 0.30), (3.73, 0.40)]
    save("fuse", [
        mix(1.7, *[(fade(high(pitch(mono(load("freesound/125534.ogg"))[samples(at):samples(at + length)], speed), 300), 0.02, 0.12), -2 * i, 0.55 * i)
                   for i, (at, length) in enumerate(turns[first:] + turns[:first])])
        for first, speed in ((0, 1.25), (1, 1.15), (2, 1.35))], -27, 0.1)


def loop(sound, overlap):
    """Blends the end into the beginning, so that no seam is heard when it starts over."""
    count = samples(overlap)
    rise = np.sqrt(np.linspace(0, 1, count))[:, None]
    body = sound[count:].copy()
    body[-count:] = body[-count:] * np.sqrt(1 - rise ** 2) + sound[:count] * rise
    return body


def join(parts, overlap):
    whole = parts[0]
    count = samples(overlap)
    rise = np.sqrt(np.linspace(0, 1, count))[:, None]
    for part in parts[1:]:
        seam = whole[-count:] * np.sqrt(1 - rise ** 2) + part[:count] * rise
        whole = np.concatenate([whole[:-count], seam, part[count:]])
    return whole


def save_loop(name, sound, loudness):
    sound = sound * gain(loudness) / np.sqrt((sound ** 2).mean())
    sound = np.tanh(sound)
    # In pieces, because the encoder cannot take a long block at once.
    with soundfile.SoundFile(TARGET / f"{name}.ogg", "w", RATE, 2, format="OGG", subtype="VORBIS") as file:
        for first in range(0, len(sound), RATE):
            file.write(sound[first:first + RATE])
    print(f"{name}: {len(sound) / RATE:.0f} s")


def build_surroundings():
    wind = load("opengameart/park_ambience_wind.wav")[samples(35):samples(125)]
    save_loop("wind", loop(high(wind, 70), 5), -26)
    birds = [load(f"freesound/{name}.ogg")[samples(0.5):-samples(0.5)] for name in ("855953", "855955", "855957")]
    birds = [sound / np.sqrt((sound ** 2).mean()) for sound in birds]
    save_loop("birds", loop(high(join(birds, 3), 900, 3), 3), -26)


def build_weather():
    rain = load("freesound/393728.ogg")[samples(1):samples(74)]
    save_loop("rain", loop(high(rain, 90), 4), -26)
    crickets = load("freesound/364860.ogg")[samples(2):samples(92)]
    save_loop("crickets", loop(high(crickets, 300, 3), 5), -30)


def build_trucks():
    """The game raises the engine with the speed, so one recording at idle speed is enough."""
    idle = load("freesound/332383.ogg")[samples(20):samples(45)]
    clatter = load("freesound/187564.ogg")[samples(0.3):samples(8.4)]
    clatter = np.concatenate([loop(clatter, 0.6)] * 4)[:len(idle)]
    engine = high(idle, 40) / level(idle, 1) + high(clatter, 400) / level(clatter, 1) * gain(-9)
    save_loop("truck_engine", loop(engine, 2), -17)
    tyres = load("freesound/251662.ogg")[samples(4):samples(17)]
    save_loop("truck_tyres", loop(high(tyres, 70), 2), -20)


def hum(name, start, end, speed=1):
    """A drone in flight, always equally loud: its distance is up to the game."""
    sound = load(name)[samples(start):samples(end), 1]
    sound = high(pitch(sound, speed), 130, 3)
    blocks = np.sqrt((sound[:len(sound) // samples(0.25) * samples(0.25)].reshape(-1, samples(0.25)) ** 2).mean(axis=1))
    sound = sound / np.interp(np.arange(len(sound)), (np.arange(len(blocks)) + 0.5) * samples(0.25), blocks)
    return np.repeat(sound[:, None], 2, axis=1)


def build_drones():
    """A camera drone that hovers, and a small racing drone, slowed down to the size that carries a charge."""
    save_loop("drone_scout", loop(hum("freesound/332036.ogg", 8.5, 19.5), 1.5), -17)
    save_loop("drone_strike", loop(hum("freesound/677833.ogg", 22, 38, 0.6), 2), -17)


def steady(name, start, end, speed=1, frequency=35):
    """A stretch of a running machine, equally loud from beginning to end, so that it can go round and round."""
    sound = high(pitch(load(f"freesound/{name}.ogg")[samples(start):samples(end)], speed), frequency)
    size = samples(0.5)
    blocks = np.sqrt((sound[:len(sound) // size * size].reshape(-1, size, 2) ** 2).mean(axis=(1, 2)))
    return sound / np.interp(np.arange(len(sound)), (np.arange(len(blocks)) + 0.5) * size, blocks)[:, None]


def together(length, *layers):
    """Lays loops of different length over each other; each of them is repeated until the time is filled."""
    whole = np.zeros((samples(length), 2))
    for sound, decibels in layers:
        turn = loop(sound, min(1.5, 0.2 * len(sound) / RATE))
        whole += np.tile(turn, (len(whole) // len(turn) + 1, 1))[:len(whole)] * gain(decibels)
    return loop(whole, 2)


def cannon(name, start, speed, number):
    """A tank gun nearby: a crack that hurts, a blow in the chest, and the land that throws it back."""
    length = 4.5
    shot = pitch(cut(f"freesound/{name}.ogg", start, 2.6, search=0.2), speed)
    crack = shorten(high(pitch(cut(*pick(BANGS, number), 1.5), 1.2), 250), 0.09)
    push = shorten(low(pitch(cut(*pick(BANGS, number + 1), 3), 0.6), 600), 0.35)
    roll = pitch(load("freesound/320788.ogg")[samples(pick([30.02, 42.02, 14.5], number)):][:samples(5)], 1.2)
    blast = mix(length, (crack, 2, 0), (high(shot, 60), 0, 0), (push, 1, 0.001), (shorten(heave(1.35, 2.5), 0.4), 1, 0.002),
                (high(roll, 45), -13, 0.05))
    blast = bell(bell(high(blast, 40), 95, 3, 1.2), 3000, 4, 2)
    return lift_tail(drive(blast, 15), 4, full=0.8)


def armour(ring, start, speed, blow, number, weight):
    """Steel struck by something heavy: the blow itself, the dull hull and the plate that rings on."""
    length = 1.8
    plate = pitch(mono(cut(f"freesound/{ring}.ogg", start, 1.6)), speed)
    dull = shorten(low(pitch(mono(cut(f"freesound/{blow}.ogg", 0, 1.2, search=0.5)), 0.8), 900), 0.2)
    hit = mix(length, (high(plate, 180), 0, 0), (dull, weight, 0), (heave(1.6 + 0.1 * number, 0.4), weight - 2, 0.001))
    return drive(high(hit, 45), 8)


def bounce(ring, start, speed, whine, number):
    """What does not get through: the hull rings like a bell, and the thing howls off into the sky."""
    length = 2.2
    plate = high(pitch(mono(cut(f"freesound/{ring}.ogg", start, 1.7)), speed), 300)
    howl = pitch(mono(cut("freesound/30932.ogg", whine, 0.9)), 0.5)
    hit = mix(length, (plate, 0, 0), (heave(1.9 + 0.1 * number, 0.3), -5, 0.001), (fade(howl, 0.03, 0.6), -11, 0.06))
    return drive(high(hit, 60), 7)


def build_vehicles():
    """Engines come in two loops, standing and working. The game blends them and raises them with the speed."""
    diesel = steady("453415", 2, 23, 0.9)
    save_loop("carrier_idle", together(24, (diesel, 0), (steady("435656", 20, 48, 0.95), -6)), -18)
    save_loop("carrier_drive", together(26, (steady("453415", 2, 23, 1.25), -2), (steady("182793", 1, 29, 1), 0)), -16)
    save_loop("carrier_wheels", together(16, (steady("251662", 4, 17, 0.75, 60), 0)), -20)

    save_loop("tank_idle", together(20, (steady("572294", 0.5, 8, 1), 0), (steady("435656", 20, 48, 0.75), -3)), -17)
    working = together(22, (bell(steady("572294", 60, 70, 0.9), 75, 9, 1.5), 0), (steady("187676", 0.2, 4.8, 0.85), -3), (steady("438121", 30, 42), -4))
    save_loop("tank_drive", working, -14)
    save_loop("tank_tracks", together(18, (steady("121531", 0.5, 8.5, 0.9, 120), 0), (steady("675211", 18, 38, 1, 120), -5)), -17)

    save_loop("turret", together(12, (steady("683806", 2.5, 12.5, 0.9, 120), 0)), -22)
    # The roar alone would be a mere rumble. What makes it a fire is the crackling.
    save_loop("vehicle_fire", together(26, (steady("698209", 2, 30, 1, 70), 0), (steady("563765", 1, 17, 1, 500), -3),
                                       (steady("698209", 40, 68, 1, 1500), -6)), -19)

    shots = [("239135", 0.0, 0.95), ("239135", 3.46, 1.0), ("169743", 3.93, 0.95), ("239135", 8.56, 0.92)]
    save("cannon_close", [cannon(name, at, s, i) for i, (name, at, s) in enumerate(shots)], -2, 1.6)
    save("cannon_far", [far_blast(name, at, s, 5, 550, i, 1.5) for i, (name, at, s) in enumerate(
        [("184275", 0.0, 1.0), ("184275", 6.02, 0.95), ("184275", 8.99, 1.0), ("184275", 11.98, 0.92)])], -9, 2)

    save("armour_ping", [shorten(high(pitch(mono(cut(f"freesound/{name}.ogg", at, 0.7, search=0.1)), s), 350), 0.16) for name, at, s in [
        ("351371", 0.0, 1.0), ("587443", 2.52, 1.35), ("587443", 4.76, 1.45), ("351312", 3.42, 1.5), ("351312", 6.76, 1.6), ("587443", 7.97, 1.4)]], -16, 0.3)
    save("armour_hit", [armour(ring, at, s, "614062", i, w) for i, (ring, at, s, w) in enumerate(
        [("841804", 0.0, 0.7, 0), ("351312", 1.66, 0.6, 1), ("614062", 0.0, 0.8, 0), ("351312", 8.68, 0.65, 1)])], -7, 0.8)

    save("armour_bounce", [bounce(ring, at, s, 0.0, i) for i, (ring, at, s) in enumerate(
        [("351312", 3.42, 0.85), ("841804", 0.0, 1.15), ("351312", 10.52, 0.9), ("587443", 5.24, 0.8)])], -10, 0.9)


def build_menu():
    save("menu_move", [high(mono(cut("opengameart/singlebullet1.wav", 0.13, 0.12)), 300)], -26)
    save("menu_press", [high(mono(cut("opengameart/clipload2.wav", 0.07, 0.12, search=0.02)), 150)], -22)


GROUPS = {
    "weapons": build_weapons,
    "handling": build_handling,
    "bullets": build_bullets,
    "blasts": build_blasts,
    "incoming": build_incoming,
    "houses": build_houses,
    "smoke": build_smoke,
    "men": build_men,
    "digging": build_digging,
    "obstacles": build_obstacles,
    "surroundings": build_surroundings,
    "weather": build_weather,
    "trucks": build_trucks,
    "drones": build_drones,
    "vehicles": build_vehicles,
    "menu": build_menu,
}

if __name__ == "__main__":
    TARGET.mkdir(parents=True, exist_ok=True)
    wanted = sys.argv[2:] or list(GROUPS)
    if not sys.argv[2:]:
        for old in [*TARGET.glob("*.wav"), *TARGET.glob("*.ogg")]:
            old.unlink()
    for group in wanted:
        GROUPS[group]()
