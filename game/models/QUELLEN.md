# Herkunft der Modelle

## soldier.glb

- Mit KI erzeugt am 28.12.2026 über Tims Konto bei Higgsfield (bezahlter Tarif).
- Vorlagenbild: Seedream, Auftrag `6229b15b-8798-4919-9a89-90cb70558a30`.
- 3D-Modell mit Skelett: Meshy, Auftrag `30b3136a-43ee-4a63-a8e7-a116e41221b9`.
- Die Dateien `soldier_Image_*` hat Godot beim Import aus dem Modell herausgelöst.

Nutzung laut [Nutzungsbedingungen von Higgsfield](https://higgsfield.ai/terms-of-use-agreement),
Stand 16.12.2026, gelesen am 28.12.2026:

- Abschnitt 4.4: Higgsfield beansprucht kein Eigentum an den Ergebnissen und schränkt ihre
  kommerzielle Nutzung nicht ein. Die Rechte dürfen weitergegeben werden.
- Abschnitt 5: Die Ergebnisse dürfen nicht zum Trainieren von KI-Modellen dienen und nicht als
  von Menschen gemacht ausgegeben werden. Wo ein Gesetz es verlangt, ist die KI-Herkunft anzugeben.

Geprüft am 29.12.2026:

- Das Vorlagenbild entstand nur aus einer Beschreibung, ohne fremdes Bild. Verlangt waren ausdrücklich keine Abzeichen,
  Flaggen oder Schriften, und in der Textur ist auch nichts davon zu erkennen.
- [Meshy](https://help.meshy.ai/en/articles/9992001-can-i-use-my-generated-assets-for-commercial-projects) gibt zahlenden
  Kunden und Kunden der Schnittstelle die Rechte an ihren Modellen, auch für verkaufte Spiele und ohne Nennung. Nur Modelle
  aus dem kostenlosen Tarif stehen unter CC BY 4.0. Was für Modelle gilt, die über einen Anbieter wie Higgsfield entstehen,
  sagt Meshy nicht. Wir verlassen uns dafür auf Abschnitt 4.4 von Higgsfield. Meshys Acceptable Use Policy, die nach
  Abschnitt 8 mitgilt, ließ sich nicht abrufen und ist noch zu lesen.
- An rein maschinell erzeugten Werken entsteht oft kein Urheberrecht. Andere könnten ein ähnliches Modell verwenden, ohne
  dass sich das verbieten lässt.
- Dass das Modell mit KI erzeugt ist, steht im Spiel unter „Lizenzen“.

Welche Angaben zu KI-Inhalten ein Shop verlangt, ist vor dem Einstellen dort zu prüfen.

## moves.json

- Sechzehn Bewegungen (Stürze, Sturmlauf, Wegschleudern, Treffer, Aufstehen, geducktes Gehen, Marsch, Rutschen, Ducken) aus der Bewegungssammlung von Meshy, am 29.12.2026 über
  Tims Konto bei Higgsfield (bezahlter Tarif) auf das Skelett von soldier.glb gelegt. Auftrag
  `602910d6-6b5a-4f76-9cfb-9385c787108e`, `127dd580-0eaf-412d-875e-3f31ed9ff557` und
  `2634c7b2-d68e-4656-97fd-5e5e0116a874`, Modell „Meshy Multi Animation“.
- Der Handgranatenwurf in scenes.json stammt ebenso aus der Sammlung (Nr. 239), Auftrag `bae1bbac-e58d-4f8b-88fe-1e9257e9391f`
  vom 30.12.2026.
- `tools/moves/extract.gd` hat daraus die Haltungen gelesen. Die Modelldateien selbst sind nicht im Projekt.
- Es gelten dieselben Bedingungen wie für soldier.glb. Ob Meshy für Bewegungen aus der Sammlung etwas anderes
  verlangt, ist vor einer Veröffentlichung noch zu prüfen.

## Alles andere

Häuser, Mauern, Zäune, Pflanzen, Boden, Waffen und Bewegungen entstehen im Code unter
`game/scripts/world` und `game/world`. Dafür wurden keine fremden Dateien verwendet.
