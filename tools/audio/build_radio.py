"""Builds the radio traffic in game/audio/funk from the originals next to this script.

    pip install numpy scipy soundfile
    python tools/audio/build_radio.py tools/audio/funk [group ...]

With groups only these are built and everything else stays as it is.

An original holds the sentences of one group with a pause between them, spoken by one speaker in
one mood: <language>/<speaker>/<mood>/<group>.mp3. Every sentence becomes a file of its own that
already sounds like it came out of a small loudspeaker. The game strings them together and adds
what belongs to the whole message: the click of the key, the hiss, and the shots around the sender.
"""

import sys

from build_sounds import SOURCES, TARGET, RATE, fade, gain, level, mono, resample_poly
from build_voices import split

import numpy as np
import soundfile
from scipy.signal import butter, iirpeak, lfilter, sosfilt

DIRECTIONS = ["nord", "nordost", "ost", "suedost", "sued", "suedwest", "west", "nordwest"]
MESSAGES = {
    "rufnamen_1": ["alfa", "bravo", "charlie", "delta", "echo", "foxtrot"],
    "rufnamen_2": ["golf", "hotel", "india", "juliett", "kilo"],
    "richtung": DIRECTIONS,
    "feind": ["feindkontakt", "feindliches_mg", "stehen_unter_feuer", "liegen_fest", "munition_knapp"],
    "auftrag": ["verstanden", "stellung_erreicht", "kein_schussfeld", "brauchen_neue_stellung", "feuerschutz_steht"],
    "angriff": ["umgehen_jetzt", "stuermen_jetzt", "angriff_abgebrochen", "weichen_aus"],
    "verluste": ["ein_mann_verwundet", "mehrere_verwundete", "verwundeter_geborgen", "niemand_zu_bergen", "ein_mann_gefallen"],
    "mangel": ["truppfuehrer_ausgefallen", "kein_rauch_mehr", "rauch_nicht_moeglich"],
    "befehl": ["ruecken_vor", "halten_stellung", "kein_feind_in_sicht"],
    "rufnamen_3": ["lima", "mike", "november", "oscar", "papa", "quebec", "romeo", "sierra"],
    "rufnamen_4": ["tango", "uniform", "victor", "whiskey", "x-ray", "yankee", "zulu"],
    # None: the aid station that is spoken of there is a tent now.
    "stuetzpunkt": ["hof_gesichert", "dorf_gesichert", "stadt_gesichert", "baracke_steht", "waffenkammer_steht", None],
    "repariert": ["baracke_repariert", "waffenkammer_repariert", None, "stuetzpunkt_repariert"],
    "haus": ["haus_eingestuerzt", "haus_haelt_nicht_mehr"],
    "verstaerkung": ["erbitten_rauch", "rauch_kommt", "erbitten_verstaerkung", "verstaerkung_kommt", "verstaerkung_bricht_ab",
                     "schon_als_verstaerkung_unterwegs"],
    "drohnen_1": ["drohne_in_der_luft", "angriffsdrohne_unterwegs", "drohne_ueber_uns", "drohne_verloren", "drohne_gestoert_kein_bild",
                  "drohne_gestoert_kommt_zurueck"],
    "drohnen_2": ["stoersender_laeuft", "keine_aufklaerungsdrohne_mehr", "keine_angriffsdrohnen_mehr", "sanitaetszelt_steht",
                  "sanitaetszelt_repariert"],
    "bitte": ["erbitten_feuerschutz", "kommen_nicht_weiter", "erbitten_sanitaeter", "sanitaeter_kommt", "sanitaeter_bricht_ab"],
    "absage": ["negativ", "liegen_selbst_fest", "haben_feuerverbot", "greifen_selbst_an", "geben_schon_feuerschutz"],
    "munition_panzer": ["erbitten_munition", "munition_kommt", "munition_uebergeben", "munition_kommt_nicht", "bringen_schon_munition",
                        "feindlicher_panzer", "sitzen_auf", "sind_an_bord", "sitzen_ab", "kein_platz_mehr"],
    "minen_vorposten": ["sind_auf_minen_gestossen", "minen_entdeckt", "einschlag_gesehen", "wir_korrigieren", "einschlag_liegt_gut",
                        "wirkungsfeuer", "nichts_zu_raeumen", "nachschub_reicht_nicht", "drohne_haengt_im_netz", "vorposten_steht",
                        "vorposten_repariert"],
    "hilfe": ["eigener_auftrag_geht_vor", "versorgen_noch_verwundete", "verlegen_feuer", "stellen_feuerschutz_ein", "von"],
    "bauen": ["bauen_danach_weiter", "bauen_unter_feuerschutz_weiter"],
    "kamerad_verluste": ["trupp_aufgerieben", "schliesse_mich_an", "eigenen_mann_befreit"],
}
# The three groups in one, for the moods in which their first takes had come out far too calm.
MESSAGES["absprachen"] = MESSAGES["bitte"] + MESSAGES["absage"] + MESSAGES["hilfe"]
# Nobody loses his leader calmly, and nobody storms that way.
CALM = {"mangel": ["umgehen_jetzt", "weichen_aus", "munition_knapp", "kein_rauch_mehr", "rauch_nicht_moeglich"]}
# The rest of these is never reported from the middle of a fight.
SHOUTED = {"minen_vorposten": MESSAGES["minen_vorposten"][:6]}
# Some speakers shouted "Süd" twice.
SOUTH_TWICE = ["nord", "nordost", "ost", "suedost", "sued", None, "suedwest", "west", "nordwest"]

# How hard a mood drives the transmitter, and how loud it comes out.
MOODS = {"ruhig": (1.7, -17), "angespannt": (2.6, -15.5), "geschrien": (3.6, -14)}

RADIO_RATE = 16000
# In parts of the loudest voice.
HISS = 0.03

random = np.random.default_rng(5)


def band(sound, lowest, highest, order=4):
    return sosfilt(butter(order, [lowest, highest], "band", fs=RATE, output="sos"), sound)


def squeeze(sound, threshold=-26, ratio=5):
    """The microphone amplifier evens out what is close and what is far, loud and quiet."""
    power = lfilter([0.0033], [1, -0.9967], sound ** 2) + 1e-9
    return sound * np.minimum(1, (np.sqrt(power) / gain(threshold)) ** (1 / ratio - 1))


def transmit(sound, push):
    """Through the microphone and the overdriven transmitter."""
    sound = squeeze(band(sound / np.sqrt((sound ** 2).mean()) * gain(-16), 380, 2900))
    return np.tanh(push * sound / np.abs(sound).max()) / np.tanh(push)


def receive(sound):
    """Through the receiver and its small loudspeaker, which rings in the middle."""
    sound = band(band(sound, 420, 3000, 3), 330, 3500, 2)
    over, under = iirpeak(1700, 1.4, fs=RATE)
    return sound + 0.5 * lfilter(over, under, sound)


def waver(sound):
    """The strength of the signal is never quite steady."""
    points = max(3, int(len(sound) / RATE * 4))
    return sound * np.interp(np.arange(len(sound)), np.linspace(0, len(sound), points), random.uniform(0.84, 1, points))


def click(strength):
    time = np.arange(int(0.03 * RATE)) / RATE
    snap = np.sin(2 * np.pi * 950 * time) * np.exp(-time / 0.0025) + 0.6 * np.sin(2 * np.pi * 420 * time) * np.exp(-time / 0.006)
    return strength * (snap + 0.8 * random.normal(size=len(time)) * np.exp(-time / 0.0015))


def save(path, sound):
    sound = resample_poly(np.r_[sound, np.zeros(-len(sound) % 3)], RADIO_RATE, RATE)
    soundfile.write(path, sound * min(1, 0.9 / np.abs(sound).max()), RADIO_RATE, subtype="PCM_16")


def build_messages(speaker, groups):
    for mood in sorted(speaker.iterdir()):
        push, loudness = MOODS[mood.name]
        target = TARGET / "funk" / mood.relative_to(SOURCES)
        target.mkdir(parents=True, exist_ok=True)
        if not groups:
            for old in target.glob("*.wav"):
                old.unlink()
        for original in sorted(mood.glob("*.mp3")):
            if groups and original.stem not in groups:
                continue
            names = MESSAGES[original.stem]
            if mood.name == "ruhig":
                names = CALM.get(original.stem, names)
            elif mood.name == "geschrien":
                names = SHOUTED.get(original.stem, names)
            sound, rate = soundfile.read(original, always_2d=True)
            step = np.gcd(rate, RATE)
            pieces = split(resample_poly(mono(sound), RATE // step, rate // step))
            if names == DIRECTIONS and len(pieces) == len(SOUTH_TWICE):
                names = SOUTH_TWICE
            if len(pieces) != len(names):
                raise SystemExit(f"{original}: {len(pieces)} Sätze gefunden, {len(names)} erwartet")
            for name, piece in zip(names, pieces):
                if name is None:
                    continue
                piece = fade(receive(waver(transmit(piece, push))), 0.004, 0.03)
                save(target / f"{name}.wav", piece * gain(loudness) / level(piece, 0.2))
        print(f"{target}: {len(list(target.glob('*.wav')))} Sätze")


def build_noises():
    """What the game lays around and under the messages, measured against a tense voice."""
    target = TARGET / "funk"
    scale = gain(-5)
    save(target / "taste.wav", receive(np.r_[click(0.55), np.zeros(2000)]) * scale)

    # After the key is let go the receiver hisses at full strength until it notices.
    rush = random.normal(size=int(0.085 * RATE)) * np.linspace(0.45, 0.34, int(0.085 * RATE)) * 0.6
    end = np.r_[rush, np.zeros(3000)]
    knock = click(0.5)
    end[len(rush):len(rush) + len(knock)] += knock
    save(target / "ende.wav", receive(end) * scale)

    # The loop starts where it ends: its last part is blended over the beginning.
    length, seam = 5 * RATE, RATE // 5
    hiss = receive(random.normal(size=length + 2 * seam))[seam:] * HISS
    blend = np.sqrt(np.linspace(0, 1, seam))
    hiss[:seam] = hiss[:seam] * blend + hiss[length:length + seam] * blend[::-1]
    save(target / "rauschen.wav", hiss[:length] * scale)

    # The same shots as outside, but what a microphone in the middle of it makes of them.
    for name, source, length, push, loudness in [
            ("schuss", "rifle_close", 0.42, 6, -15), ("mg", "mg_close", 0.3, 6, -15),
            ("knall", "crack", 0.2, 5, -15), ("einschlag", "hit_ground", 0.35, 4, -18), ("einschlag_stein", "hit_stone", 0.35, 4, -18)]:
        number = 1
        while (path := TARGET / f"{source}_{number}.wav").exists():
            sound, rate = soundfile.read(path, always_2d=True)
            sound = fade(mono(sound)[:int(length * rate)], 0.0005, length * 0.6)
            sound = receive(transmit(sound, push))
            save(target / f"{name}_{number}.wav", sound * gain(loudness) / level(sound))
            number += 1


if __name__ == "__main__":
    for folder in sorted(SOURCES.glob("*/*/")):
        build_messages(folder, sys.argv[2:])
    if not sys.argv[2:]:
        build_noises()
