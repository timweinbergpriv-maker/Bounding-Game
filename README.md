# Bounding

Ein realistisches Taktik-RTS mit selbstständig handelnder Infanterie, gebaut mit Godot 4.8 und C#.
Stand: Etappe 3, selbstständige Trupps. Die Soldaten sehen, hören, gehen in Deckung, schießen, werden
niedergehalten, verwundet und verbinden sich selbst. Gegner erscheinen nur, wenn jemand sie sieht.

Jeder Trupp hat einen Führer, der mit dem auskommt, was sein Trupp weiß: Er lässt sprungweise
vorgehen, sucht einen gedeckten Weg um den Gegner herum, bittet Nachbartrupps um Feuerschutz, stürmt,
löst sich mit Rauch, wenn es nicht mehr geht, und sagt, wenn er nicht weiterkommt. Verwundete werden
geborgen, wenn nötig hinter einer Rauchwand. Fällt der Führer, übernimmt der Nächste; fällt der
MG-Schütze, nimmt ein anderer das MG. Mit dem Freiraum „Eng“ tut der Trupp nur, was befohlen ist.

## Starten

1. [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) installieren.
2. [Godot 4.8](https://godotengine.org/download) in der **.NET-Ausgabe** herunterladen. Die normale Ausgabe kann kein C#.
3. In Godot auf „Importieren“ klicken und `game/project.godot` auswählen.
4. Oben rechts auf „Projekt ausführen“ klicken oder F5 drücken.

## Steuerung

| Eingabe | Wirkung |
| --- | --- |
| Linksklick, Rahmen ziehen | Trupps auswählen (Umschalt: dazunehmen) |
| Rechtsklick | Gehen, mit den Voreinstellungen aus „Einstellungen, Befehle“ |
| Rechte Maustaste halten | Karte am Ziel: einen direkten Befehl geben oder das Vorrücken genau einstellen |
| 1 bis 5 auf der Karte am Ziel | Niederhalten, Rauch, Sturm, Bergen, Lösen |
| Rechts-Doppelklick | Laufen |
| Alt+Rechtsklick | Geduckt schleichen |
| Rechts klicken und ziehen | Blickrichtung am Ziel festlegen |
| F | Formation wechseln: Keil, Linie, Reihe |
| X | Halt |
| 1 bis 9 | Trupp oder gespeicherte Gruppe auswählen |
| Strg+1 bis 9 | Auswahl als Gruppe speichern |
| WASD oder Pfeiltasten, Mausrad drücken und ziehen | Kamera verschieben |
| Q und E | Kamera um 90 Grad drehen |
| Umschalt+Q und Umschalt+E | Kamera frei drehen |
| Mausrad | Zoomen |
| P | Anhalten, Befehle bleiben möglich |
| Esc | Menü mit Einstellungen, Neustart und Titelbildschirm |

## Anzeige

| Zeichen | Bedeutung |
| --- | --- |
| Weißer Ring, roter Ring | Eigener Mann, Gegner in Sicht |
| `?` mit roter Fläche | Hier wird ein Gegner vermutet |
| `!` | Niedergehalten oder gelähmt |
| `!!` | Gebrochen, weicht aus |
| `+` | Schwer verwundet oder bewusstlos |
| Wort hinter dem Truppnamen | Was der Trupp gerade als Ganzes tut: Sprungweise, Feuerschutz, Umgeht, Sturm, Löst sich, Sammelt |
| Gestrichelte Linie | Der Weg, auf dem ein Trupp den Gegner umgeht |
| Text in Anführungszeichen | Was ein Mann gerade ruft, etwa „Kontakt, MG!“ oder „Sprung!“ |
| Helle Wolke | Rauch. Er nimmt beiden Seiten die Sicht und verzieht sich nach etwa einer Minute |

Ist genau ein Trupp ausgewählt, zeigen die Figuren unten jeden Mann in seiner Haltung, der Balken ist
seine Ausdauer. Die Zeile darunter beschreibt den Mann unter der Maus, sonst den, der am dringendsten
Hilfe braucht.

## Aufbau

- `src/Sim`: die Simulation, ohne jede Abhängigkeit von Godot. Sie läuft mit 20 festen Schritten pro Sekunde.
- `src/Sim/Data/balance.json`: alle Zahlenwerte zum Einstellen.
- `src/Sim/Tactics.cs`: der Kopf des Truppführers. `Casualties.cs` birgt Verwundete, `Detours.cs` sucht Umgehungswege,
  `Exposure.cs` weiß, welcher Boden vom Gegner eingesehen ist.
- `game`: das Godot-Projekt. Es zeigt nur an und schickt Befehle über `IGameSession`.
- `game/scripts/hud`: Bausteine der Anzeige im Gefecht und die Karte am Ziel.
- `game/scripts/sound`: Ton. `Sounds.cs` nennt alle Klänge mit Lautstärke und Reichweite, die Aufnahmen und ihre Quellen liegen in `game/audio`.
- `game/scripts/menu`: Titelbildschirm, Einstellungen und Pausenmenü. Farben, Schriften und Striche stehen in `MenuStyle.cs`. Im Hintergrund
  des Hauptmenüs spielt die Simulation zufällige kleine Gefechte (`src/Sim/Skirmish.cs`).
- `game/scripts/world`: Boden, Licht, Häuser, Pflanzen und Körperhaltungen. Die Herkunft der Modelle steht in `game/models/QUELLEN.md`.
- `game/scripts/Inspection.cs`: Bilder und Messung der Bildrate von der Kommandozeile aus, die Angaben stehen am Anfang der Datei.
- `tests/Sim.Tests`: Tests der Simulation. Ausführen mit `dotnet test tests/Sim.Tests -c Release`.

Alles, was eine Partie verändert, ist ein `Command`. Dadurch lassen sich Partien wiederholen, und
der Mehrspieler braucht später nur eine weitere `IGameSession`. Neben `MoveCommand` und `StopCommand`
gibt es `ActCommand` für direkte Befehle: Niederhalten, Rauch, Sturm, Bergen, Lösen. Sie stehen
oben auf der Karte am Ziel (`OrderCard.cs`).
