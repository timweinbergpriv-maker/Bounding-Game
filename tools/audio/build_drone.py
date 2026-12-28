"""Berechnet das Surren der Drohnen (drone_rotors.ogg): vier leicht verstimmte Rotoren und Luftrauschen, als nahtlose Schleife."""
import subprocess
from pathlib import Path

import numpy as np

RATE = 44100
SECONDS = 6
TARGET = Path(__file__).parents[2] / "game/audio/drone_rotors.ogg"

count = RATE * SECONDS
time = np.arange(count) / RATE
random = np.random.default_rng(4)
sound = np.zeros(count)
# Ganze Schwingungen je Schleife, damit Anfang und Ende zusammenpassen.
for pitch in (186, 191, 197, 203):
    wobble = sum(random.uniform(0.1, 0.5) * np.sin(2 * np.pi * random.integers(2, 40) * time / SECONDS + random.uniform(0, 6)) for _ in range(6))
    phase = 2 * np.pi * pitch * time + wobble
    for overtone in range(1, 26):
        loudness = overtone ** -0.9 * (1.5 if 4 <= overtone <= 9 else 1)
        beat = 1 + 0.25 * np.sin(2 * np.pi * random.integers(3, 20) * time / SECONDS)
        sound += np.sin(overtone * phase + random.uniform(0, 6)) * loudness * beat
sound /= sound.std()

pitches = np.fft.rfftfreq(count, 1 / RATE)
air = np.fft.rfft(random.normal(size=count)) * np.exp(-(((np.log(pitches + 1) - np.log(3200)) / 0.7) ** 2))
air = np.fft.irfft(air, count)
sound += 0.22 * air / air.std() * (1 + 0.4 * np.sin(2 * np.pi * 190 * time))

sound = np.tanh(sound / 2.6)
sound *= 0.6 / np.abs(sound).max()
subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "f32le", "-ar", str(RATE), "-ac", "1", "-i", "-", "-c:a", "libvorbis", "-q:a", "4", str(TARGET)],
               input=sound.astype("<f4").tobytes(), check=True)
