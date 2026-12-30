"""Cuts the shouts in game/audio/stimmen from the originals next to this script.

    pip install numpy scipy soundfile
    python tools/audio/build_voices.py tools/audio/stimmen

Every speaker has a folder: <language>/<number>/. An original holds several shouts with a pause
between them, in the order given in SHOUTS. More takes of the same shouts are numbered on.
The game itself adds what the distance does to a voice.
"""

from collections import Counter

from build_sounds import SOURCES, TARGET, RATE, bell, drive, fade, gain, high, level, mono, resample_poly, samples

import numpy as np
import soundfile

# None is a shout that is not used: it only leads the voice to the right stress on the next one, or
# what it says is now reported over the radio. AND is the second half of the shout before it, when
# the speakers pause within a shout as long as between two of them.
AND = "+"
SHOUTS = {
    "kontakt": [None, "kontakt", "kontakt", "kontakt_mg", "kontakt_mg"],
    "feindkontakt": [None, None, "kontakt", "kontakt_mg"],
    "sprung": [None, None, "sprung", "lade_nach"],
    "rauch": ["rauch", "sturm", None, "habe_das_mg"],
    "sturm": ["rauch", "sturm", None, "habe_das_mg", "sprung", "lade_nach"],
    "bergen": ["ich_hole_ihn", "uebernehme_das_mg", None, None],
    "zurueck": ["zurueck_sprungweise", "abbrechen_zurueck", None, None],
    "fuehrung": ["reisst_euch_zusammen", "ich_uebernehme_den_trupp", None, "zweiter_halbtrupp_umgeht"],
    "front": ["front_nach_rechts", "front_nach_links", "kehrt"],
    "handgranate": ["handgranate", "handgranate", "kein_wurf_moeglich", "keine_handgranaten_mehr"],
    "haus": ["wir_nehmen_das_haus", "rein", "rein", "raum_sauber", "haus_sauber"],
    "stellung": ["eingraben", "sandsaecke_stapeln", "stellung_fertig", "nichts_zu_bauen"],
    "feuer": ["schanzen_einstellen", "feuerschutz_steht", "feuer_einstellen"],
    "drohne": ["drohne_ist_unten", "drohne_deckung", "drohne_ueber_uns", "angriffsdrohne_im_anflug"],
    "schwere_waffen": ["keine_raketen_mehr", "keine_granaten_mehr", "eigene_leute"],
    "panzer": ["panzer", "panzer", "panzer"],
    "hindernisse": ["draht_ziehen", "sperren_aufstellen", "minen_legen", "hindernis_raeumen", "weg_ist_frei", "sperre_steht",
                    "mg_stellung_bauen", "netz_spannen", "artillerie", "unterstand_bauen", "in_den_unterstand", "raus_an_die_plaetze",
                    "gegner_kommt_raus"],
    "kameraden": ["weiterbauen", "feuerschutz_der_rest_baut_weiter", AND, "raus_aus_dem_haus", "bleib_bei_mir", None, "munition",
                  "magazin_kommt"],
}

# Speech has little above this half, so the files can be smaller than those of the shots.
VOICE_RATE = 32000
LOUDNESS = -12
PAUSE = 0.3
# After "Kehrt", "Handgranate", "Feuer" and "Gegner kommt" the speakers wait longer than that, although the shout goes on.
LONGER_PAUSES = {"front": 0.5, "handgranate": 0.5, "feuer": 0.5, "hindernisse": 0.42}
# The newer takes leave less time between two shouts.
SHORTER_PAUSES = {"kameraden": 0.2}


def spans(sound, pause=PAUSE):
    """Where the pieces between the pauses begin and end. Whatever is 32 dB below the loudest moment counts as silence."""
    width = samples(0.02)
    frames = sound[:len(sound) // width * width].reshape(-1, width)
    power = np.sqrt((frames ** 2).mean(axis=1))
    loud = np.flatnonzero(power > power.max() * gain(-32))
    ends = np.flatnonzero(np.diff(loud) * 0.02 > pause)
    firsts, lasts = loud[np.r_[0, ends + 1]], loud[np.r_[ends, len(loud) - 1]]
    return [(max(0, first * width - samples(0.02)), (last + 4) * width) for first, last in zip(firsts, lasts)]


def split(sound, pause=PAUSE):
    """The pieces between the pauses."""
    return [sound[first:last] for first, last in spans(sound, pause)]


def joined(pieces, names):
    """The pieces and names with every second half of a shout taken into the piece before it, pause and all."""
    whole, kept = [], []
    for piece, name in zip(pieces, names):
        if name == AND:
            whole[-1] = (whole[-1][0], piece[1])
        else:
            whole.append(piece)
            kept.append(name)
    return whole, kept


def shout(sound):
    """A studio voice becomes one in the open: no closeness in the bass, strained, and hard in the middle."""
    sound = bell(high(sound, 190), 2600, 3, 1.6)
    return fade(drive(sound, 5), 0.004, 0.05)


def build(speaker):
    target = TARGET / "stimmen" / speaker.relative_to(SOURCES)
    target.mkdir(parents=True, exist_ok=True)
    for old in target.glob("*.wav"):
        old.unlink()
    takes = Counter()
    for group, shouts in SHOUTS.items():
        for original in sorted(speaker.glob(f"{group}_*.mp3")):
            names = shouts
            sound, rate = soundfile.read(original, always_2d=True)
            step = np.gcd(rate, RATE)
            sound = resample_poly(mono(sound), RATE // step, rate // step)
            pieces = spans(sound, SHORTER_PAUSES.get(group, LONGER_PAUSES.get(group, PAUSE)))
            if len(pieces) != len(names):
                raise SystemExit(f"{original}: {len(pieces)} Rufe gefunden, {len(names)} erwartet")
            pieces, names = joined(pieces, names)
            for name, (first, last) in zip(names, pieces):
                if name is None:
                    continue
                piece = sound[first:last]
                takes[name] += 1
                piece = shout(piece)
                piece = resample_poly(piece, 2, 3) * min(gain(LOUDNESS) / level(piece, 0.2), 0.9 / np.abs(piece).max())
                soundfile.write(target / f"{name}_{takes[name]}.wav", piece, VOICE_RATE, subtype="PCM_16")
    print(f"{target}: {len(list(target.glob('*.wav')))} Rufe")


if __name__ == "__main__":
    for folder in sorted(SOURCES.glob("*/*/")):
        build(folder)
