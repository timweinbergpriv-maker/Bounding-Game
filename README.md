# Bounding

Ein realistisches Taktik-RTS mit selbstständig handelnder Infanterie, gebaut mit Godot 4.8 und C#.
Stand: Etappe 2, Feuerkampf. Die Soldaten sehen, hören, gehen in Deckung, schießen, werden
niedergehalten, verwundet und verbinden sich selbst. Gegner erscheinen nur, wenn jemand sie sieht.

## Starten

1. [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) installieren.
2. [Godot 4.8](https://godotengine.org/download) in der **.NET-Ausgabe** herunterladen. Die normale Ausgabe kann kein C#.
3. In Godot auf „Importieren“ klicken und `game/project.godot` auswählen.
4. Oben rechts auf „Projekt ausführen“ klicken oder F5 drücken.

## Steuerung

| Eingabe | Wirkung |
| --- | --- |
| Linksklick, Rahmen ziehen | Trupps auswählen (Umschalt: dazunehmen) |
| Rechtsklick | Gehen |
| Rechts-Doppelklick | Laufen |
| Alt+Rechtsklick | Geduckt schleichen |
| Rechts klicken und ziehen | Blickrichtung am Ziel festlegen |
| F | Formation wechseln: Keil, Linie, Reihe |
| X | Halt |
| Strg+1 bis 9, dann 1 bis 9 | Gruppe speichern und abrufen |
| WASD oder Pfeiltasten | Kamera bewegen |
| Q und E, mittlere Maustaste | Kamera drehen |
| Mausrad | Zoomen |
| P | Anhalten, Befehle bleiben möglich |
| Esc | Menü mit Einstellungen, Neustart und Titelbildschirm |

## Anzeige

| Zeichen | Bedeutung |
| --- | --- |
| Blauer Ring, roter Ring | Eigener Mann, Gegner in Sicht |
| `?` mit roter Fläche | Hier wird ein Gegner vermutet |
| `!` | Niedergehalten oder gelähmt |
| `!!` | Gebrochen, weicht aus |
| `+` | Schwer verwundet oder bewusstlos |

Ist genau ein Trupp ausgewählt, zeigt die Liste unten links jeden Mann mit Zustand, Munition und
dem Grund für das, was er gerade tut.

## Aufbau

- `src/Sim`: die Simulation, ohne jede Abhängigkeit von Godot. Sie läuft mit 20 festen Schritten pro Sekunde.
- `src/Sim/Data/balance.json`: alle Zahlenwerte zum Einstellen.
- `game`: das Godot-Projekt. Es zeigt nur an und schickt Befehle über `IGameSession`.
- `game/scripts/menu`: Titelbildschirm, Einstellungen und Pausenmenü. Farben, Schriften und Striche stehen in `MenuStyle.cs`.
- `tests/Sim.Tests`: Tests der Simulation. Ausführen mit `dotnet test tests/Sim.Tests -c Release`.

Alles, was eine Partie verändert, ist ein `Command`. Dadurch lassen sich Partien wiederholen, und
der Mehrspieler braucht später nur eine weitere `IGameSession`.
