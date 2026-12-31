# Bounding

Ein realistisches Taktik-RTS mit selbstständig handelnder Infanterie, gebaut mit Godot 4.8 und C#.
Stand: Etappe 4, Häuser und Stellungen. Die Soldaten sehen, hören, gehen in Deckung, schießen, werden
niedergehalten und verwundet. Leichte Wunden verbinden sie selbst, schwere behandelt ein Sanitäter, Bewusstlose das Sanitätszelt. Gegner erscheinen nur, wenn jemand sie sieht.

Jeder Trupp hat einen Führer, der mit dem auskommt, was sein Trupp weiß: Er lässt sprungweise
vorgehen, sucht einen gedeckten Weg um den Gegner herum, bittet Nachbartrupps um Feuerschutz, stürmt,
zieht sich mit Rauch zurück, wenn es nicht mehr geht, und sagt, wenn er nicht weiterkommt. Verwundete werden
geborgen, wenn nötig hinter einer Rauchwand. Fällt der Führer, übernimmt der Nächste; fällt der
MG-Schütze, nimmt ein anderer das MG. Mit der Eigenständigkeit „Gering“ tut der Trupp nur, was befohlen ist.

Gekämpft wird auch unterwegs: Wer geht, hält für einen gezielten Schuss kurz an; wer läuft, tut das
seltener, und im Sprung zur nächsten Deckung gar nicht. Auf kurze Entfernung wird aus der Bewegung
geschossen. Steht ein Gegner wenige Schritte entfernt, hat der Kampf mit ihm Vorrang vor allem
anderen: Man nimmt ihn auch im Rücken und im dichten Rauch wahr und schießt sofort. Ein Trupp, der
„Schnell“ vorgehen soll, läuft, bis er beschossen wird, und nimmt dann das Gefecht auf. Nur mit dem
Freiraum „Eng“ läuft er weiter.

Häuser lassen sich betreten: Ein Trupp, der in ein Haus geschickt wird, geht durch die Tür hinein,
besetzt die Fenster zur Feindseite und hält dort deutlich länger als auf freiem Feld. Sitzt der Gegner
im Haus, wirft der Trupp erst eine Handgranate durch Tür oder Fenster und säubert dann Raum für Raum.
Häuser mit zwei Stockwerken haben eine Treppe. Der Trupp verteilt sich auf beide Stockwerke, das Maschinengewehr geht nach
oben und schießt von dort über Mauern und Hecken hinweg. Die Decke dazwischen hält Blicke und Kugeln auf. Beim Stürmen kommt
erst das Erdgeschoss dran, dann fliegt eine Handgranate die Treppe hinauf. Verwundete werden über die Treppe geborgen.
Dächer sind nicht begehbar, und von außen wirft niemand eine Handgranate in ein oberes Fenster.
Handgranaten fliegen auch auf Befehl; wer eine neben sich landen sieht, springt weg oder wirft sich hin.

Der Panzerabwehrtrupp trägt ein Rohr mit vier Raketen. Von selbst schießt er auf Gegner in Häusern, hinter Deckung und an
Maschinengewehren und auf gegnerische Lastwagen, zwischen 20 und 220 Metern und nie in die Nähe eigener Leute. Eine Rakete
geht durch die Außenwand und im Raum dahinter hoch. Sie reißt Löcher in Wände, aber vier Stück bringen kein Haus zum
Einsturz. Fällt der Schütze, nimmt ein anderer das Rohr (`src/Sim/Rockets.cs`).

Der Mörsertrupp hat 24 Granaten und schießt 60 bis 450 Meter weit über Hügel und Häuser hinweg. Von selbst nimmt er
Maschinengewehre und Gruppen unter Feuer, die andere Trupps über Funk melden, aber nichts im Umkreis von 32 Metern um eigene
Leute. Die ersten Granaten streuen. Sieht jemand das Ziel, liegt jede weitere näher. Gegen Männer in Häusern hilft er wenig,
und unter einem Dach lässt sich der Mörser nicht aufbauen (`src/Sim/Mortars.cs`).

Scharfschützen kommen zu zweit, ein Schütze und ein Beobachter. Solange sie sich nicht bewegen, erkennen sie Gegner bis auf
400 Meter statt 250 und melden sie. Der Schütze schießt nur auf Gegner, die er sieht, selten, aber genau.

Der Transportpanzer hat drei Mann Besatzung und ein Maschinengewehr auf dem Dach. Er ist schnell, sieht weit und fällt auf:
Man hört ihn auf 120 Meter. Gewehre und Maschinengewehre richten nichts gegen ihn aus, deshalb schießt auch niemand damit auf
ihn. Raketen, schwere Granaten und Angriffsdrohnen beschädigen ihn, vorn weniger als an der Seite und hinten. Ab der Hälfte
fährt er langsamer und weicht zurück, bei 100 Prozent brennt er aus. Etwa jeder zweite Mann kommt dann heraus und kämpft zu Fuß
weiter, das Wrack bleibt liegen. Ein Trupp zu Fuß kann hinten einsteigen (Rechtsklick auf den Panzer) und mitfahren, der Panzer
wartet so lange. Hinaus kommt er mit „Absitzen“ auf der Trupptafel (Taste I) oder mit jedem Befehl, der ihm allein gilt. Nach einem
schweren Treffer weicht der Panzer aus und lässt ihn von selbst heraus. Von drinnen lässt sich kein Ort einnehmen. Am Stützpunkt und in verbundenen Orten wird er gegen Nachschub repariert und bekommt neue
Munition (`src/Sim/Vehicles.cs`, Anzeige in `game/scripts/vehicles`).

Der Kampfpanzer hat vier Mann Besatzung, eine Kanone mit 30 Granaten und ein Maschinengewehr. Von selbst schießt die Kanone auf
Panzer, Maschinengewehre, Gegner in Häusern und Gruppen, auf Befehl mit „Beschießen“ auch auf eine Stelle, aber nie neben eigene
Leute. Seine Panzerung ist vorn am dicksten, deshalb dreht er sich im Stand zu dem, was ihm gefährlich ist. Raketen brauchen von
vorn etwa vier Treffer, von hinten einen oder zwei. Der Computergegner fordert beide Panzer an, sobald er genug Trupps zu Fuß hat,
und holt sich gegen deine eine Panzerabwehr.

Panzer brauchen Platz: Durch Häuser, Wasser, Panzersperren und andere Fahrzeuge kommen sie nicht, auch nicht mit einer Ecke. In
einer Gasse, in der sie nicht wenden können, fahren sie rückwärts hinaus. Niedrige Mauern, Hecken, Sandsäcke und Bäume drücken sie
nieder. Das bremst, und die Deckung ist danach weg; wo es einen Weg daran vorbei gibt, nehmen sie ihn (`src/Sim/Hulls.cs`). Auch
Soldaten brauchen Platz: Wer in einem anderen steht oder liegt, rückt zur Seite (`src/Sim/Bodies.cs`).

Bewusstlosen weichen Panzer und Lastwagen aus. Geht das nicht, fahren sie im Schritt, und der Mann wird vorher zur Seite gezogen.
Lastwagen fahren rechts, weichen vor Hindernissen aus und warten, wo kein Platz ist. Ein eigener Panzer, der auf der Straße steht,
fährt für sie ein Stück beiseite, ein ausgebrannter wird weggeschoben (`src/Sim/Lorries.cs`).
Kommt ein Lastwagen näher, verlässt ein stehendes Fahrzeug die Nachschubstraße von selbst und bleibt daneben stehen, außer es hat
gerade einen Gegner in Sicht.
Ein Transportpanzer wartet nur auf Männer, die gehen können und näher kommen. Ein zweiter Fahrbefehl beendet das Warten sofort.
Wer dabei zurückbleibt, geht dem Trupp zu Fuß nach und steigt ein, wenn das Fahrzeug irgendwo steht. Der Trupp selbst bleibt, wo er
abgesessen ist, und die Meldung am Trupp steht so lange, bis alle wieder da sind.
Bei „Angreifen“ schießt ein Fahrzeug von dort, wo es steht, wenn es den Gegner von da treffen kann. Sonst sucht es sich eine Stellung,
die nicht weiter weg vom Gegner liegt.
Auch Panzer fahren um stehende herum. Wer dafür Platz machen musste oder weggeschoben wurde, fährt danach an seine Stelle zurück.

Wer durch eine Explosion fällt, wird davon weggeschleudert, höchstens bis zur nächsten Wand: bei Handgranate und Drohne gut einen Meter,
bei Mörser und Panzergranate zwei, bei Artillerie vier (`throw` in balance.json).
Wer nah dran steht und davonkommt, fliegt weniger weit und liegt dann anderthalb bis drei Sekunden da, ohne etwas zu tun, bevor er
sich aufrappelt. Die Anzeige erfährt es über `ThrownEvent` und `SoldierState.KnockedDown`.

Trupps graben sich ein: Auf Befehl heben sie Deckungslöcher oder einen Graben aus oder stapeln
Sandsäcke, etwa auf einer Straße, wo sich nicht graben lässt. Pioniere sind dabei doppelt so schnell.
Wer länger an einem Platz ohne Deckung liegt, gräbt sich von selbst ein Loch. Unter Beschuss gräbt
niemand weiter. Nebeneinander gegrabene Stücke wachsen zu einem Graben zusammen. Der Gegner kennt
eine Stellung erst, wenn einer seiner Männer sie gesehen hat. Auf der Lagekarte ist ein Loch ein
kleiner Ring, ein Graben eine Doppellinie und eine Reihe Sandsäcke eine Perlenkette, blass solange daran gebaut wird.

Verlauf, Länge und Blickrichtung zieht der Spieler selbst, im Gelände oder auf der Lagekarte, bis zu 60 Meter auf einmal und auch mit
Ecken. Die Vorschau zeigt jedes Stück, das gebaut wird, dazu Länge, Dauer und in einer Operation die Kosten; wo nichts geht, ist sie rot.
Sind mehrere Trupps ausgewählt, teilen sie sich die Linie.

Pioniere bauen außerdem Hindernisse. Stacheldraht hält Soldaten auf, lässt aber Schüsse durch;
Fahrzeuge walzen ihn nieder. An Panzersperren kommt kein Fahrzeug vorbei, auch kein eigenes. Minen gehen unter Soldaten hoch,
Panzerminen nur unter Fahrzeugen: Ein Transportpanzer ist danach ein Wrack oder schwer beschädigt, ein Kampfpanzer hält eine aus. Eigene Leute kennen ihre
Minen und gehen darum herum. Der Gegner kennt sie erst, wenn eine hochgeht oder seine Pioniere auf 8 Meter heran sind. Räumen können
nur Pioniere; starke Explosionen sprengen Minen in der Nähe mit. In einer Operation kostet jedes Stück Nachschub.

Pioniere sprengen auch Brücken und reparieren sie. Beides steht auf der Befehlskarte, wenn du sie auf einer Brücke öffnest; zum Reparieren
reicht ein Rechtsklick auf die Trümmer. Vom Ufer aus bringen sie Ladungen an (vier Mann 40 Sekunden, 40 Nachschub) und gehen in Deckung.
Gesprengt wird, sobald alle eigenen Leute 26 Meter weg sind; wer dann noch auf der Brücke ist, ist verloren. Trupps und Lastwagen suchen
sich danach einen anderen Weg. Die Behelfsbrücke (90 Sekunden, 80 Nachschub) trägt wieder alles. Den Knall hören beide Seiten, die
reparierte Brücke muss der Gegner erst sehen. Der Computergegner repariert Brücken, die er braucht. Ab „Normal“ sprengt er auch welche, solange er nicht mehr Orte hält als du. In der
Verteidigung bleibt die letzte Brücke stehen, in der Kampagne entscheidet nur die Geschichte. Der Code steht in `src/Sim/Crossings.cs`,
die Werte unter `bridges` in `balance.json`.

Auch Stellungen bauen Pioniere aus. Eine MG-Stellung ist eine Grube mit Sandsäcken und einem Dach aus Baumstämmen für einen Trupp von
drei Mann: Sie hält viele Kugeln und Splitter ab, und das Maschinengewehr schießt daraus genauer. Schwere Granaten zerstören das Dach,
die Grube bleibt. Ein Drohnennetz fängt etwa vier von fünf Angriffsdrohnen ab und erschwert Aufklärungsdrohnen die Sicht. Jeder zweite
Einschlag zerreißt es.

Ein Unterstand ist ein Stück Graben unter einem Dach aus Baumstämmen und Erde. Pioniere bauen ihn neu oder legen das Dach über einen
Graben, den es schon gibt. Wer darunter sitzt, wird von Drohnen nicht gesehen und von Splittern und Kugeln von außen nicht getroffen,
sieht und schießt aber selbst nur ein paar Meter weit. Nur eine schwere Granate genau auf das Dach bricht es auf, dann bleibt der
Graben. Eine Handgranate, die im offenen Graben davor liegt, wirkt hinein. Schlägt in der Nähe eine Granate, eine Mörsergranate oder
eine Drohne ein, läuft ein Trupp, der seinen Platz hält, von selbst unter ein freies Dach in bis zu 30 Metern. Ein Mann bleibt als Posten
im Graben daneben. Ist es 20 Sekunden ruhig oder kommt der Gegner auf 60 Meter heran, geht der Trupp zurück an seine Plätze. Trupps auf
dem Marsch, im Gefecht oder bei der Arbeit gehen nicht in Deckung. Unter jedes Stück Dach passt ein Mann.

Wer in einen Graben oder zwischen Deckungslöcher geschickt wird, verteilt sich darin, mit zwei Schritten Abstand, wo der Platz reicht.
Gräben, die sich berühren, bilden ein Grabensystem: Die Leute verteilen sich auch in die Abzweige.

Gräben sind auch gedeckte Wege. Ein Trupp, der in der letzten halben Minute beschossen wurde, einen Gegner gesehen hat oder in dessen
Nähe Granaten eingeschlagen sind, läuft durch einen Graben statt über das offene Feld daneben, solange der Weg dadurch höchstens etwa
um die Hälfte länger wird. Ohne Gefahr gehen die Leute geradeaus.

Mit „Grabenstellung“ heben Pioniere eine ganze Stellung auf einen Befehl aus: einen Graben von 15 Metern zum Kämpfen und hinter seiner
Mitte ein überdachtes Stück von 8 Metern, in das die Leute bei Beschuss laufen. Der Graben kostet nichts, das Dach so viel wie ein
Unterstand, und vier Pioniere brauchen dafür etwa vier Minuten. Klickst du dafür auf einen eigenen Vorposten oder bis 20 Meter daneben,
entsteht die Stellung vor dem Vorposten, und das überdachte Stück führt bis kurz vor ihn. Sie liegt auf der Seite, auf die du klickst,
bei einem Klick auf den Vorposten auf der Seite, die vom Hauptstützpunkt wegzeigt. Ist dort eine Straße oder ein Haus im Weg, nehmen
die Pioniere die Seite mit dem meisten Platz. Vor einem Vorposten blickt die Stellung immer genau nach Norden, Osten, Süden oder Westen,
selbst gezogen in jede Richtung.

Häuser, Mauern, Hecken und Bäume lassen sich zerstören. Ein Haus steht zu Beginn heil da. Treffer kosten es Scheiben
und Dachziegel und reißen Löcher in die Wände, durch die man gehen und schießen kann. Wird es zu viel, stürzt es ein und
trifft, wer darin ist. Die Ruine bietet nur noch niedrige Deckung. Auch die Gebäude eines Stützpunkts
nehmen Schaden: Sie brennen aus und verschwinden, bis auf den Hauptstützpunkt. Jeder sieht den Zustand, den die eigenen Leute zuletzt gesehen haben.

## Starten

1. [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) installieren.
2. [Godot 4.8](https://godotengine.org/download) in der **.NET-Ausgabe** herunterladen. Die normale Ausgabe kann kein C#.
3. In Godot auf „Importieren“ klicken und `game/project.godot` auswählen.
4. Oben rechts auf „Projekt ausführen“ klicken oder F5 drücken.

Beim Start läuft ein kurzes Intro. Jede Taste und jeder Mausklick überspringt es, unter „Einstellungen“, „Spiel“ lässt es sich abschalten.

## Tutorial

„Lernen“ im Hauptmenü beginnt mit einem kurzen Einstieg: „Erste Schritte“ (zehn Schritte bis zum ersten Angriff), das Übungsgefecht,
der Abschnitt „Operation“ und die erste richtige Operation gegen einen leichten Gegner (`FirstOperation.cs`). Darunter stehen dreizehn
ausführliche Abschnitte zum Nachholen. Jeder lässt sich einzeln starten, einzelne Schritte kann man überspringen. Wer neu ist, findet
„Erste Schritte“ als großen Knopf auf der Startseite, bis er eine Operation gespielt hat oder einen Spielstand zum Weiterspielen hat.

Neue Funktionen gehören in die ausführlichen Abschnitte, nicht in den Einstieg: Er soll kurz bleiben. „Erste Schritte“ nimmt seine
Schritte aus den ausführlichen Abschnitten (`FirstSteps.cs`), damit es jeden Text und jede Aufnahme nur einmal gibt.

Ein neuer Abschnitt braucht eine Datei in `src/Sim/Script/Tutorial` und eine Zeile in `Tutorial.cs` unter `Details`. Er besteht aus Schritten
mit Text, Zielen und Markierungen (`Scenario.cs`), abgefragt wird das Gefecht über `Stage.cs`. Dabei gilt:

- Die Kennungen von Abschnitten und Schritten bleiben für immer gleich, Spielstände und Sprachaufnahmen hängen daran.
- Tasten stehen nie fest im Text, sondern als `{key:pause}` mit der Kennung aus `Controls.cs`.
- `TutorialTests.cs` spielt jeden Abschnitt durch. Neue Schritte brauchen dort eine Zeile, die tut, was der Text verlangt.
- Liegt eine Aufnahme unter `game/audio/guide/de/<Abschnitt>/<Schritt>.ogg`, wird sie zum Text abgespielt, am Ende
  `won.ogg` oder `lost.ogg`. Fehlt sie, steht der Text nur da. Was gesprochen wird, steht in `tools/audio/tutorial/texte.json`;
  `tools/audio/build_tutorial.py` schneidet die Aufnahmen und meldet Texte, die seitdem geändert wurden.

Taucht in einer Partie eine Truppenart zum ersten Mal auf, nennt eine kleine Tafel unter der Uhr die passende Übung (`LessonHint.cs`), und
„Lernen“ zeigt diese als „Empfohlen“. Beim Gegner gilt das nur für Fahrzeuge und Drohnen. Neue Truppenarten brauchen dafür eine Zeile in
`Encounters.cs`. Was schon gezeigt wurde, steht in `progress.cfg` im Benutzerordner.

Zum Ausprobieren startet `--lesson=tutorial_contact --step=smoke` nach `--` direkt an einer Stelle.

## Nachschlagewerk

„Nachschlagewerk“ im Hauptmenü und im Menü (Esc) erklärt Trupps, Fahrzeuge, Waffen, Gebäude, Stellungen, Hindernisse, Befehle, Regeln und
Zeichen, mit Suche und Verweisen zwischen den Seiten. Der Code liegt in `game/scripts/manual`:

- Zahlen kommen nur aus `balance.json` (`ManualFacts.cs`), Tasten und Befehle aus `Controls.cs`. Nie eine Zahl fest in den Text schreiben.
- Neue Truppen, Waffen, Gebäude und Stellungen bekommen ihre Seite von selbst, sobald sie einen Namen haben. `ManualTests` meldet, was fehlt.
  Was sonst dazu zu sagen ist, und die Seiten über Regeln, stehen in `Manual.cs`.

## Steuerung

| Eingabe | Wirkung |
| --- | --- |
| Linksklick, Rahmen ziehen | Trupps auswählen (Umschalt: dazunehmen) |
| Rechtsklick ins Gelände | Gehen, so wie es für den Trupp eingestellt ist |
| Rechtsklick auf etwas | Was dazu passt: Gegner angreifen, Flagge einnehmen, Haus besetzen, Verwundeten bergen, behandeln oder zum Sanitätszelt bringen, hinter einer Mauer in Deckung gehen, Graben oder Sandsäcke besetzen, an einer geplanten Stellung mitbauen, Baustelle weiterbauen, Stützpunkt einnehmen, in einen Transportpanzer einsteigen. Es steht schon vor dem Klick neben der Maus und gilt auch für die Zeichen und auf der Lagekarte. Nur hingehen: „Vorrücken“ auf der Befehlskarte |
| Rechte Maustaste halten | Befehlskarte: alles, was an dieser Stelle geht |
| Tab oder Knopf „Verhalten“ auf der Trupptafel | Vorgehen, Eigenständigkeit, Schießen und Formation der ausgewählten Trupps einstellen. Das gilt sofort und für alle weiteren Befehle |
| 1 bis 3 auf der Befehlskarte | Niederhalten, Rauch, Stürmen |
| N, Y und I | Bergen, Zurückziehen, Absitzen. Diese Befehle brauchen kein Ziel und stehen deshalb auf der Trupptafel. Auf einer deutschen Tastatur ist Y die Taste Z |
| 6 auf der Befehlskarte | Handgranate an diese Stelle werfen |
| 0 auf der Befehlskarte | Beschießen: mit der schweren Waffe des Trupps auf diese Stelle, etwa einer Rakete oder dem Mörser. Steht nur da, wenn einer der Trupps so eine Waffe hat |
| 7 bis 9 auf der Befehlskarte | Stellung bauen: Eingraben (ein Loch je Mann), Graben, Sandsäcke. Danach ziehst du mit der linken Maustaste die Linie, an der gebaut wird. Ein Klick baut die übliche Länge |
| G, U und B auf der Befehlskarte | Nur mit Pionieren: eine MG-Stellung oder einen Unterstand bauen oder Drohnennetze spannen |
| I auf der Befehlskarte | Nur mit Pionieren: eine Grabenstellung ausheben, einen Graben mit einem Unterstand dahinter. Neben einem Vorposten entsteht sie vor ihm |
| Z, P, M und N auf der Befehlskarte | Nur mit Pionieren: Stacheldraht ziehen, Panzersperren aufstellen, Minen oder Panzerminen legen |
| Beim Ziehen einer Stellung | Umschalt beim Loslassen setzt eine Ecke, die Rücktaste nimmt sie zurück, Eingabe beendet die Linie, R dreht die Vorderseite um, Rechtsklick oder Esc bricht ab. Bei der MG-Stellung legt das Ziehen fest, wohin sie schaut |
| Rechte Maustaste auf einer geplanten Stellung halten | Mitbauen oder den Plan aufgeben. Was noch fehlt, ist im Gelände mit Absperrband markiert und auf der Lagekarte gestrichelt |
| Klick auf „Weiterbauen“ am Schild „Unfertig“ | Die ausgewählten Trupps bauen dort weiter, sonst der nächste freie. Das Schild steht an jeder Stellung und jedem angefangenen Gebäude, woran niemand mehr arbeitet, das Absperrband ist dort rot-weiß |
| X auf der Befehlskarte | Nur mit Pionieren: bekannte Hindernisse im Umkreis räumen. Bei feindlichen reicht ein Rechtsklick darauf |
| R und T auf der Befehlskarte | Nur mit Drohnentrupps: eine Stelle aufklären oder dort mit einer Angriffsdrohne angreifen. Rechtsklick auf einen Gegner schickt ebenfalls eine Angriffsdrohne |
| Rechts-Doppelklick | Schnell vorrücken |
| Alt+Rechtsklick | Geduckt schleichen |
| Rechts klicken und ziehen | Blickrichtung am Ziel festlegen |
| Umschalt halten und Befehle geben | Die Befehle werden der Reihe nach ausgeführt, statt den letzten zu ersetzen. Gilt für Rechtsklick, Befehlskarte und Bauen. Ein Befehl ohne Umschalt streicht die Reihe |
| F | Formation wechseln: Keil, Linie, Reihe |
| X | Anhalten |
| 1 bis 9 | Trupp oder gespeicherte Gruppe auswählen |
| Strg+1 bis 9 | Auswahl als Gruppe speichern |
| WASD oder Pfeiltasten, Mausrad drücken und ziehen | Kamera verschieben |
| Q und E | Kamera um 90 Grad drehen |
| Umschalt+Q und Umschalt+E | Kamera frei drehen |
| Mausrad | Zoomen |
| M oder Knopf „Karte“ über der kleinen Karte | Zwischen 3D-Ansicht und Lagekarte wechseln. Auf der Karte gelten dieselben Befehle; Mausrad zoomt, gedrücktes Mausrad verschiebt |
| L, B, G oder die Knöpfe unten rechts | Auftrag auf das Gelände zeichnen: Linie halten, Bereich sichern, Ziel angreifen. Die freien Trupps in der Nähe übernehmen ihn von selbst. Geht auch in der Pause und auf der Lagekarte |
| Linksklick auf die Raute eines Auftrags | Auftrag verschieben, neu zeichnen, Front wenden oder löschen (Entf) |
| Rechtsklick auf die Raute eines Auftrags | Die ausgewählten Trupps dem Auftrag zuteilen |
| Leertaste | Gefecht anhalten und Befehle planen. Sie gelten, sobald es weitergeht. Nicht im Mehrspieler |
| J gedrückt halten | Schussfeld der ausgewählten Trupps zeigen: Schussweite, was sie von dort treffen und was der Stelle unter der Maus im Weg steht. Mit Umschalt für die Stelle unter der Maus. Geht auch mit dem Knopf auf der Trupptafel |
| V gedrückt halten | Pläne aller eigenen Trupps zeigen, geht auch mit dem Knopf über der kleinen Karte |
| U in der Verteidigung | Nächste Welle sofort kommen lassen |
| T und C in einer Operation | Liste der Trupps zum Anfordern und der Gebäude auf- und zuklappen |
| H in einer Operation | Artillerie anfordern: Sprenggranaten oder Rauch wählen, dann auf das Ziel klicken. Rechtsklick bricht ab |
| K, Komma und Punkt im eigenen Gefecht und in Wiederholungen | Beide Seiten zeigen oder nur, was deine Trupps sehen; langsamer; schneller |
| O, Eingabetaste und P im Mehrspieler | Ausgewählte Trupps an den Mitspieler übergeben; eine Nachricht schreiben; dem Mitspieler die Stelle unter der Maus zeigen |
| R, Entf und Rücktaste beim Aufstellen | Angeklickten Trupp drehen oder wegnehmen; letzte Änderung zurücknehmen |
| R beim Bauen | Gebäude drehen, für das du in einer Operation gerade einen Platz suchst |
| Funk unten links | Meldungen mitlesen. Wie laut der Funk ist und ob er stumm bleibt, stellst du in den Einstellungen unter „Ton“ ein. Ein Klick auf eine Meldung wählt den Trupp aus. „An Alfa:“ heißt, dass ein Trupp einem anderen antwortet, „Alfa +2“, dass zwei weitere Trupps dasselbe melden |
| Esc | Menü: Speichern, Laden, Einstellungen, Neustart und Hauptmenü |

Jeder Trupp behält seine Einstellungen, auch wenn du ihn mit anderen zusammen losschickst. Womit neue Trupps anfangen, steht
unter „Einstellungen, Befehle“.

Ein Ziel, das du einem Trupp gibst, bleibt sein Ziel. Wird er unterwegs zurückgeworfen, sammelt er sich und geht von selbst
wieder los, sobald es ruhig ist und die Männer sich gefangen haben. Ist der Gegner, der ihn zurückgeworfen hat, zu stark für ihn,
wartet er auf Unterstützung, statt noch einmal hineinzulaufen. Das steht dann unter seinem Rufnamen. Das Ziel nimmt ihm nur ein
neuer Befehl von dir, auch „Zurückziehen“. Ein Sturm, den du befiehlst, ist dagegen eine einzelne Tat: Scheitert er, bleibt der
Trupp zurück, bis du neu entscheidest.

Solange ein Trupp ein Ziel hat, bleibt er bei seinem Auftrag. Von sich aus umgeht oder stürmt er nur Gegner, die an seinem Weg
stehen. Ein Gegner hinter dem Ziel oder jenseits eines Flusses wird beschossen, aber der Trupp läuft ihm nicht nach. Maßgeblich
ist die Laufstrecke, nicht die Luftlinie. Muss er zurückweichen, geht er nur ein Stück zurück und nicht bis dorthin, wo er den
Befehl bekam.

Ist der direkte Weg versperrt, sucht der Truppführer einen anderen Weg zum Ziel, den der Gegner nicht einsieht. Das tut er nur in
Ruhe: bevor geschossen wird oder nachdem sich der Trupp nach einem Rückschlag gesammelt hat. Den Umweg siehst du in der Plananzeige.
Wird der Trupp darauf beschossen, kämpft er wie sonst auch. Mit der Eigenständigkeit „Gering“ bleibt er auf dem befohlenen Weg.

Alle Tasten lassen sich unter „Einstellungen“, „Steuerung“ ansehen und ändern. Wer mit der Maus auf einem Knopf stehen
bleibt, bekommt ihn erklärt.

Für neue Tasten und Knöpfe im Code: Tasten stehen nur in `game/scripts/Controls.cs`, dann erscheinen sie von selbst in den
Einstellungen. Knöpfe und Regler bekommen ihre Erklärung mit `.Explain(…)` aus `game/scripts/menu/Hints.cs`.

### Texte und Sprachen

Alle Texte stehen auf Deutsch im Code, und der deutsche Text ist zugleich der Schlüssel zur Übersetzung in `game/text/en.json`.
Wer einen Text schreibt oder ändert, fasst diese Datei nicht an. Was dort fehlt, erscheint auf Deutsch.

- Fester Text für Beschriftung, Knopf, `.Explain(…)`, `Setting` oder `Shortcut`: einfach hinschreiben, er wird beim Anzeigen übersetzt.
- Text mit Lücken: `Words.Of($"{men} von {all} einsatzfähig")`. Ganze Sätze bilden, nicht mit `+` stückeln. Einzahl und Mehrzahl
  sind zwei Texte. Deutsche Wörter in den Lücken werden mit übersetzt.
- Ein einzelnes kleingeschriebenes Wort sieht für die Prüfung aus wie eine Kennung: `Words.Of("wartet")`.
- Selbst Gezeichnetes (`DrawString`): den Text vorher durch `Words.Of(text)` schicken, auch vor dem Messen der Breite.
- Einmal zusammengesetzt und aufgehoben, etwa in einem `static readonly`: `Words.Later($"…")`.
- `src/Sim` und `src/Net` bleiben deutsch und wissen nichts davon. Übersetzt wird erst die Anzeige, deshalb darf jeder Spieler
  im Netz seine eigene Sprache haben und ein Spielstand in jeder Sprache laden.
- Was der Spieler selbst eintippt (Namen von Spielständen): `AutoTranslateMode = AutoTranslateModeEnum.Disabled`.

`TextTests.cs` schlägt fehl, wenn ein Text so geschrieben ist, dass er deutsch bliebe, und nennt Stelle und Abhilfe. `dotnet run --project tools/texts`
zählt, was übersetzt ist. Mit `-- offen` kommt die Liste der fehlenden Texte zum Ausfüllen, mit `-- pruefsprache x.json` eine Sprache,
in der jeder Text in eckigen Klammern steht: Das Spiel mit `-- --texts=x.json` starten, dann fällt auf, was noch keine hat.
Was im Bild keine Übersetzung findet, steht außerdem mit `[text]` in der Ausgabe.

### Aufträge

Ein Auftrag gilt nicht einem einzelnen Trupp, sondern allen freien Trupps in der Nähe. Sie teilen sich selbst ein und melden
unter dem Namen des Auftrags, wie es läuft.

- **Linie halten:** Linie mit gedrückter Maustaste ziehen, oder Punkt für Punkt anklicken und mit Doppelklick, Rechtsklick oder
  Eingabetaste beenden. Die Trupps verteilen sich entlang der Linie, MG-Trupps dorthin, wo sie am weitesten sehen, Sanitäter
  dahinter. Die kurzen Striche zeigen, wohin die Front schaut. Fällt ein Trupp aus, rückt ein anderer nach.
- **Bereich sichern:** auf die Mitte klicken, mit gedrückter Maustaste den Kreis aufziehen. Die Trupps sichern nach allen Seiten.
  Sitzt ein Gegner im Bereich, wird er zuerst hinausgeworfen.
- **Ziel angreifen:** auf das Ziel klicken. MG-Trupps geben Feuerschutz, die anderen gehen vor, wenn möglich gedeckt von der
  Seite. Gestürmt wird erst mit klarer Übermacht. Danach sichern die Trupps das Ziel.

Ein direkter Befehl (Gehen, Anhalten, Stürmen, Zurückziehen) nimmt einen Trupp aus seinem Auftrag heraus. Er kommt erst
wieder dazu, wenn du ihn mit einem Rechtsklick auf die Raute zuteilst. Esc bricht das Zeichnen ab.

Auf der Lagekarte stehen die Aufträge als Zeichen nach APP-6: die Front als Bogenlinie, deren Bögen zum Gegner zeigen, der
gesicherte Bereich als Kreis mit S, das Angriffsziel als Kreis mit OBJ und einem Pfeil vom stürmenden Trupp. Wie es läuft, steht
da, sobald die Maus auf der Raute liegt.

## Spielstände

Im Einzelspiel speichert und lädt das Menü (Esc), im Hauptmenü steht alles unter „Spielstände“, auch die Wiederholungen. F5 speichert ohne Menü, F9 lädt diesen Stand
wieder. Operationen und Einsätze sichert das Spiel außerdem von selbst, alle fünf Minuten und beim Verlassen; die letzten drei Stände
bleiben erhalten. Wie oft, steht unter „Einstellungen, Spiel“. Ein geladenes Spiel beginnt
angehalten, samt Befehlen, die in der Pause geplant waren. Die Dateien liegen im Benutzerordner von Godot, unter Windows
`%APPDATA%\Godot\app_userdata\Bounding\saves`.

### Ältere Spielstände laden

Ein Spielstand enthält alle Felder, aus denen eine Partie besteht, und eine Beschreibung ihrer Typen. Spätere Versionen lesen
ihn danach und übernehmen alles, was sie dem Namen nach noch kennen. Wer etwas in `src/Sim` ändert, muss dafür meistens nichts tun:

- Neues Feld: wird von selbst gespeichert. Gibt der Konstruktor oder ein Anfangswert ihm einen Wert, braucht es
  `[IfMissing(Wert)]` für ältere Spielstände, oder `[IfMissing(From = nameof(Methode))]`, wenn er sich erst errechnen lässt.
- Feld, Typ oder Wert einer Aufzählung umbenannt: `[FormerName("AlterName")]` an den neuen Namen.
- Typ oder Wert einer Aufzählung gelöscht: in `StateSchema.Removed` eintragen.
- Bei Eigenschaften steht `field:` davor, etwa `[field: IfMissing(100)]`.
- Reine Zwischenspeicher bekommen `[NotSaved]`. Delegaten lassen sich nicht speichern.

`OldSaveTests` lädt die Spielstände früherer Versionen aus `tests/Sim.Tests/Saves` und nennt jede Stelle, an der etwas davon fehlt.
Diese Dateien nie neu schreiben, um einen Test grün zu bekommen. Für jede Version, die Spieler bekommen, kommen neue dazu:
`BOUNDING_WRITE_SAVES=2027-01-15 dotnet test tests/Sim.Tests -c Release --filter Write_saves --logger "console;verbosity=detailed"`
Das schreibt Spielstände aller Spielarten und Missionen, einen Fortschritt der Kampagne und eine Wiederholung (rund 12 MB). Was darin
vorkommt, steht in `SaveSamples.cs`. Kommt Neues ins Spiel, gehört es dort hinein. Am Ende nennt der Lauf alle Klassen, von denen kein
Spielstand etwas enthält.

## Fehler melden

„Fehler melden“ im Hauptmenü und im Menü (Esc) schreibt eine Zip-Datei: die Beschreibung des Spielers, Angaben zu Spiel und Rechner, die
Fehler seit dem Start, die Protokolle der letzten beiden Starts und auf Wunsch den Spielstand. Das Spiel verschickt nichts. Benutzername und
Netzwerkadressen werden entfernt (`src/Net/Discretion.cs`). Endete das Spiel beim letzten Mal unerwartet, weist das Hauptmenü darauf hin;
beim Start aus dem Editor nur mit `-- --watch-ending`. Den beiliegenden Spielstand öffnet `-- --load=Spielstand.bounding`.

## Wiederholungen

Das Spiel zeichnet jede Partie von selbst auf, außer Tutorial und Kampagne, und behält die letzten 20. „Wiederholungen“ im Hauptmenü oder
„Wiederholung ansehen“ am Spielende zeigt sie noch einmal: mit Zeitleiste, Sprüngen, Tempo (Komma und Punkt), Pause und wahlweise beiden
Seiten (K). Befehle lassen sich dabei nicht geben. Im Mehrspieler zeichnet nur der Gastgeber auf, denn nur bei ihm läuft die Simulation.

Eine Aufzeichnung (`src/Sim/MatchRecording.cs`) besteht aus dem Anfangsstand, im selben Format wie ein Spielstand, und allen Befehlen
seitdem. Der Rest wird beim Ansehen neu gerechnet. `ReplayReel` rechnet im Hintergrund voraus und merkt sich alle 30 Sekunden den Stand,
damit Sprünge schnell gehen. Ein Sprung baut die Anzeige neu auf wie nach dem Laden.

Nach einem Update stimmt das nur, solange sich die Regeln der Simulation nicht geändert haben. Deshalb stehen alle 5 Sekunden Prüfwerte
in der Datei. Weicht das Gefecht davon ab, endet die Wiederholung an der letzten Stelle, die noch stimmt, und sagt warum. Sie zeigt also
nie ein Gefecht, das es so nicht gab. Zum Ausprobieren: `-- --replay=Datei`, die Dateien liegen in `user://replays`.

## Karten

„Operation“ im Hauptmenü öffnet die Auswahl der Karte: eine von mehreren fertigen, von Hand gestalteten Karten oder eine erzeugte mit
wählbarer Größe (200 bis 800 m) und Zahl der Städte, Dörfer, Höfe, Flüsse, Bäche und Wälder, dazu Gelände,
Größe der Wälder, Felder und Hecken. Wie viel höchstens geht, hängt von der Größe ab (`MapLimits`). Rechts steht sie als
Zeichnung. Gleiche Auswahl und gleiche Kartennummer ergeben überall genau dieselbe Karte. Mit dem
Startparameter `--map=gen7-400-hilly-1.0.4-1.2-8.medium-medium-medium-7` spielt auch ein Spiel im Netz auf einer
erzeugten Karte; nur der Host gibt ihn an. Der Reihe nach: Größe, Gelände, Städte.Dörfer.Höfe, Flüsse.Bäche,
Wälder.Größe der Wälder, Felder, Hecken, Kartennummer.

Durch einen Bach kann man waten, über einen Fluss kommt man nur auf Brücken. Jeder Fluss hat mehrere davon
(200 m: 2, 400 m: 3, 600 m: 4, 800 m: 5, mit Stadt eine mehr; Nebenflüsse 2 bis 3).

Auf einer Karte von 200 m hebt der Generator den Boden zwischen den beiden Stützpunkten sanft an, wo sie sich sonst
sehen könnten. Es fällt also kein Schuss von einem Stützpunkt zum anderen, bevor sich jemand bewegt.

## Tageszeit und Wetter

`Conditions` an der Karte (`src/Sim/Conditions.cs`) sagt, ob es Tag, Dämmerung oder Nacht ist und ob es regnet, schneit, neblig ist oder ein Sandsturm weht. Die Tageszeit bleibt eine Partie lang gleich, das Wetter auch, außer mit `IsChanging` („Wechselhaft“). Was gerade gilt, steht deshalb immer in `GameMap.Weather`, nie in `Conditions.Weather`. Die Werte stehen in `balance.json` unter `conditions`:

- **Sicht:** die Entfernung, ab der ein Mann nicht mehr zu erkennen ist. Dunkelheit und Wetter wirken zusammen. Wärmebildgeräte (Fahrzeuge, Drohnen und Scharfschützen, die stillhalten) sehen durch die Dunkelheit, aber nicht durch Nebel. Mündungsfeuer verrät den Schützen auch nachts auf volle Entfernung. Im Licht eines Leuchtgeschosses (`src/Sim/Flares.cs`) zählt die Dunkelheit nur noch zu einem Viertel, und zwar für beide Seiten und nur an der Stelle, auf die jemand schaut.
- **Gehör:** Nachts tragen Schritte, Motoren und Drohnen weiter, Regen und Schnee schlucken sie. Bei Regen und Schnee ist auch schwerer zu hören, woher ein Schuss kam.
- **Wechselhaftes Wetter:** `WeatherCourse` würfelt aus der Startzahl der Partie, wann das Wetter umschlägt, also in jeder Wiederholung gleich. Es ist eine Minute vorher angekündigt und braucht dann 50 Sekunden, in denen Sicht und Gehör gleichmäßig von einem zum anderen übergehen. Im Sommer kommen Regen und Nebel, bei Schnee am Boden Schneefall und Nebel, in der Wüste Sandstürme. Die Zeiten stehen unter `course`.
- **Sandsturm:** nur in der Wüste. Sicht 70 Meter, auch mit Wärmebild, und Drohnen kehren um und bleiben am Boden.
- **Schnee am Boden:** Auf Winterkarten und bei Schneefall gehen Soldaten auf Wiesen und Feldern ein Viertel langsamer (`snowSpeed`), auf Straßen, Eis und in Gräben nicht. `GameMap.SpeedAt` sagt, wie schnell es an einer Stelle geht, und die Wegsuche rechnet damit. Fahrzeuge betrifft es nicht.

In der Anzeige richtet sich `WorldLight` danach, Regen und Schnee fallen in `Precipitation`. Damit auf etwas Neuem im Freien Schnee liegen bleibt, bekommt sein Material `openToSky`. Was ohne Licht gezeichnet wird, etwa Staub, nimmt `WorldMaterials.Brightness`, sonst leuchtet es nachts. `Ambience` spielt bei Regen das Prasseln und ab der Dämmerung Grillen statt Vögel.

Wer in `src/Sim` fragt, ob jemand etwas sieht, nimmt `World.Visibility` und sagt mit `Light`, womit er schaut. `Trace.Visibility` kennt nur Gelände und Hindernisse. Zum Ausprobieren: `--time=night --weather=snow` oder `--weather=changing`, für ein Bild mitten im Wechsel `--sky=Clear,Rain,0.5`. Vergleichsgefechte: `BOUNDING_LAB=1 dotnet test tests/Sim.Tests -c Release --filter Measure_conditions --logger "console;verbosity=detailed"`.

## Operation

„Operation“ unter „Neues Spiel“ beginnt mit einem Hauptstützpunkt, einem Trupp Schützen und einem Trupp Pioniere. Rechts
oben stehen Nachschub und Soldaten, oben in der Mitte die Uhr, Orte und Rückhalt. „Trupps“ (T), „Gebäude“ (C) und „Artillerie“ (H) klappen die Listen auf.
Jede Tafel im Gefecht lässt sich mit dem kleinen Pfeil einklappen, das Spiel merkt es sich.

- Bauen: Gebäude anklicken, Platz in der Nähe des Stützpunkts wählen (R dreht, Rechtsklick bricht ab). Pioniere gehen
  hin und bauen, solange sie dort stehen und nicht beschossen werden. Wer sie weggeschickt hat, schickt sie mit einem
  Rechtsklick auf die Baustelle wieder an die Arbeit. Mehrere Gebäude baut ein Trupp in der Reihenfolge, in der sie gesetzt
  wurden: Ein neues holt niemanden von einer angefangenen Baustelle oder Stellung weg und zeigt „wartet auf Pioniere“, bis
  jemand Zeit hat. Ein Rechtsklick auf eine Baustelle zieht sie vor, jeder andere Befehl beendet das Weiterbauen.
- Anfordern: Schützen und Scharfschützen kommen aus der Baracke, MG-Trupps, Panzerabwehr, Mörser, Drohnentrupps, Störtrupps, Transportpanzer und Kampfpanzer aus der Waffenkammer, Sanitäter aus dem Sanitätszelt,
  Pioniere aus dem Hauptstützpunkt.
- Verwundete: Leichte Wunden verbinden die Männer sich selbst oder gegenseitig, danach hindern sie nicht mehr. Schwer
  Verwundeten stillen Kameraden nur die Blutung, ein Sanitäter behandelt sie an Ort und Stelle. Bewusstlose kommen nur
  im Sanitätszelt wieder auf die Beine und gehen dann von selbst zu ihrem Trupp zurück. Das Zelt hat zwei Betten und
  zwei Tragen, verlorene Tragen ersetzt es nach einer Weile. Zwei Mann tragen einen Verwundeten viel schneller, als
  einer allein ihn zieht. Sanitäter nehmen eine Trage mit und holen Bewusstlose in der Nähe von selbst, sobald es dort
  ruhig ist. Andere Trupps tun es nach einem Rechtsklick auf den Mann. Die Zahlen stehen in `balance.json` unter `medical`.
- Drohnen: Ein Drohnentrupp klärt von selbst auf und meldet per Funk, was er sieht. Angriffsdrohnen schickt er auf sicher
  erkannte Gegner. Beide sehen niemanden unter Bäumen und Dächern. Verlorene Drohnen ersetzt er gegen Nachschub am eigenen
  Stützpunkt und in verbundenen Orten.
- Gegen Drohnen: Soldaten hören sie kommen, laufen in Deckung und schießen darauf. Ein Störtrupp schaltet seinen Sender ein,
  sobald eine Drohne gemeldet ist, und nimmt allen Drohnen im Umkreis den Funk, auch den eigenen. Wer sendet, wird angepeilt.
- Orte: Höfe, Dörfer und Städte nimmt ein, wer allein dort steht. Wer schwer verwundet dort liegt, hält den Ort nicht, und er
  sperrt auch keine Straße und hält keinen Lastwagen auf. Jeder Ort bringt Nachschub je Minute und hebt die
  Mannstärke, aber nur, solange die Straße zum Stützpunkt frei ist. Steht der Gegner an der Straße, ist sie gesperrt.
- Lastwagen: Der Nachschub kommt nicht von selbst an. Alle 30 Sekunden fährt ein Lastwagen vom Kartenrand und von
  jedem verbundenen Ort zum Hauptstützpunkt, und erst dort zählt seine Ladung. Ab vier Orten fährt je Ort seltener einer und
  hat dafür mehr geladen (`truckSites` in `balance.json`), sonst stauen sie sich vor dem Stützpunkt. Vor einer gesperrten Straße wartet er.
  Steht der Gegner am Lastwagen, bleibt er stehen. Ist dann 5 Sekunden lang kein eigener Soldat in der Nähe, gehört
  die Ladung dem Gegner. Das gilt auch umgekehrt: Lastwagen des Gegners lassen sich abfangen. Am Stützpunkt steht
  der Lastwagen 4 Sekunden zum Abladen, dann fährt er leer zurück zum Kartenrand und verlässt dort die Karte. Kein
  Lastwagen verschwindet mitten auf der Karte. Trifft ihn eine Rakete, brennt er aus, die Ladung ist verloren und das
  Wrack bleibt neben der Straße liegen.
- Vorposten: Ein Lager weiter vorn. Pioniere bauen es an einer Straße (höchstens 18 Meter daneben), mindestens
  60 Meter vom Hauptstützpunkt und vom nächsten Vorposten entfernt, höchstens drei. Ein Lastwagen, der am Stützpunkt
  abgeladen hat, nimmt bis zu 40 Nachschub mit, fährt zum Vorposten mit dem kleinsten Vorrat, lädt dort ab und fährt
  erst dann leer zum Kartenrand. Der Stützpunkt behält dabei immer 60 zurück. Ein Vorposten fasst 120. Im Umkreis
  von 30 Metern bekommen Trupps daraus Raketen, Mörsergranaten und Drohnen, Fahrzeuge Munition und Reparatur, und
  neben einem fertigen Vorposten darf ein Sanitätszelt stehen. Ist die Straße dorthin gesperrt, kommt nichts mehr
  an, der Vorrat reicht aber weiter. Steht der Gegner 20 Sekunden allein davor, nimmt er den Vorposten samt Vorrat
  ein. Explosionen beschädigen und zerstören ihn wie die anderen Gebäude.
- Läufer: Hat ein Trupp weniger als 60 % seiner Munition, schickt er in einer Feuerpause von selbst einen Mann zum nächsten
  Platz, an dem es welche gibt (bis 150 m, auch außerhalb der Operation zu Kisten, die ein Skript mit
  `Stage.PutDownAmmunition` abstellt). Er trägt bis 25 kg zurück und verteilt sie. Bei Eigenständigkeit „Gering“ geht keiner.
  Halb leere Magazine wirft niemand weg: Der Rest wird in ruhigen Momenten umgefüllt (`Ammunition.cs`, `Weapon.Loose`). Wohin
  die Munition geht, misst `BOUNDING_LAB=1 dotnet test tests/Sim.Tests -c Release --filter Lab.AmmoLab --logger "console;verbosity=detailed"`.
- Munition: Jeder Soldat trägt nur eine Handvoll Magazine. Am Hauptstützpunkt, in verbundenen Orten und an einem
  Vorposten bekommt er alle 4 Sekunden eines dazu, für einen halben Nachschub. Bezahlt wird über
  `Operation.Draw(Spieler, Ort, Kosten)`: am Stützpunkt und in den Orten aus dem Nachschub der Seite, am Vorposten
  aus dessen Vorrat. Die Zahlen stehen in `balance.json` unter `operation.outpost`.
- Artillerie: „Artillerie“ (H) ruft Geschütze, die weit außerhalb der Karte stehen. Sie sind nach drei Minuten zum ersten
  Mal bereit und brauchen nach jedem Einsatz zweieinhalb Minuten. Sprenggranaten kosten 120 Nachschub, Rauch 50, Leuchtgeschosse 30. Nach
  gut 20 Sekunden schlägt die erste Granate ein, meist daneben. Sieht ein eigener Trupp (bis 300 Meter) oder eine
  Aufklärungsdrohne das Ziel, wird das Feuer korrigiert, dann folgen acht Granaten in einem Umkreis von 20 Metern. Sieht
  niemand das Ziel, bleibt der Fehler. Den Blitz der Einschläge sieht man auch nachts, durch dichten Nebel nicht. Eigene Leute müssen 65 Meter weg sein: Vorher wird nicht geschossen, und laufen sie
  später ins Ziel, warten die Geschütze und brechen nach 20 Sekunden ab. Was nicht verschossen ist, kommt als Nachschub zurück.
  Leuchtgeschosse gibt es nur bei Nacht und Dämmerung. Drei davon sinken am Fallschirm herab, erhellen gut eine Minute lang
  einen Umkreis von 100 Metern, werden nicht eingeschossen und dürfen auch über eigenen Leuten aufgehen. Danach sind die Geschütze
  schon nach 25 Sekunden wieder bereit. Die Anzeige dazu ist `FlareLights`.
  Granaten pfeifen kurz vor dem Einschlag, wer es rechtzeitig hört, wirft sich hin. Von acht Schützen fallen im Freien im
  Schnitt fünf aus, in Deckungslöchern drei, im Graben einer. Die Regeln stehen in `src/Sim/Artillery.cs`, die Zahlen in
  `balance.json` unter `artillery`.
- Ersatzleute: Ein Trupp zu Fuß, der Leute verloren hat, bekommt am Hauptstützpunkt (25 Meter) oder an einem
  Vorposten (30 Meter) neue. Sie kommen mit dem Lastwagen vom Kartenrand, höchstens vier je Lastwagen (bei größerer
  Mannstärke mehr). Ein Schütze kostet 12 Nachschub, Leute für Trupps mit schweren Waffen mehr (`replacement` je Truppenart): am Stützpunkt aus dem Nachschub der Seite, am Vorposten aus dessen Vorrat. Der schwächste
  Trupp kommt zuerst dran. Wartet ein Trupp an einem Vorposten, fährt der Lastwagen nach dem Abladen am Stützpunkt
  auch ohne Ladung dorthin weiter. Mehr Leute, als die Mannstärke erlaubt, kommen nicht, und Besatzungen von
  Fahrzeugen werden nicht aufgefüllt. Die Neuen sind unerfahren (`Experience.New`), gehen vom Lastwagen zu ihrem
  Trupp, und wer den Schützen mit dem Maschinengewehr oder dem Werfer ersetzt, bekommt dessen Waffe
  (`Simulation.Join`). Am Gebäude steht, für wie viele Leute Ersatz kommt oder warum keiner kommt. Die Zahlen
  stehen in `balance.json` unter `operation.replacements`.
- Schaden: Explosionen setzen den Gebäuden des Stützpunkts zu. Ein beschädigtes Gebäude fordert nichts mehr an, bis
  Pioniere es repariert haben (Rechtsklick darauf, wie beim Bauen). Ist nichts mehr übrig, ist es weg, und was dort
  bestellt war, kommt zurück. Der Hauptstützpunkt lässt sich nicht wegsprengen: Ein Viertel bleibt immer stehen,
  Pioniere lassen sich weiter anfordern, aber jeder Treffer verbrennt Vorräte. Neue Waffen melden Treffer über
  `Operation.Hit(x, z, Wucht)`, die Festigkeit steht in `balance.json` unter `operation.structures`.
- Sieg (`src/Sim/Victory.cs`): Wodurch eine Operation endet, wählen die Spieler vorher. „Stützpunkt“ (Vorgabe): Wer drei
  Minuten allein am Hauptstützpunkt des Gegners steht, gewinnt. „Rückhalt“: Außerdem verliert, wer zu lange weniger Orte
  hält; wer mehr hält, gewinnt Rückhalt zurück. „Letzter Mann“: Der gefallene Stützpunkt bekommt nur keinen Nachschub
  mehr, verloren ist erst, wenn höchstens vier Mann noch kämpfen können. „Ohne Ende“: Nichts entscheidet. Dazu kommt auf
  Wunsch ein Zeitlimit, nach dem die Zahl der Orte zählt. Startparameter: `--victory=base`, `baseOrSupport`, `lastMan`
  oder `endless`, dazu `--limit=30` in Minuten. Nach dem Ende geht es mit „Weiterspielen“ weiter, im Mehrspieler, sobald alle Spieler das gewählt haben.

Wie gut der Computergegner spielt, stellst du vor der Operation ein: „Leicht“, „Normal“ oder „Schwer“ (Startparameter
`--level=easy`, `normal`, `hard`; Zahlen in `balance.json` unter `opponents`). Mehr Sicht als ein Spieler hat er nie.
Seinen Nachschub stellst du daneben in Prozent ein, von 50 bis 200 (Vorgabe 100, Startparameter `--enemy-supply=150`). Das gilt für den
Anfang, die Lastwagen und alle Orte, allein und zu zweit gegen den Computer.
Auf „Leicht“ hat er wenige Trupps, erst wenn ihm alle Orte gehören, fordert er mehr an, damit die Operation zu Ende geht.

Der Computergegner (`src/Sim/OperationBot.cs`) spielt nach denselben Regeln: Er baut Baracke, Waffenkammer und
Sanitätszelt, fordert Trupps an, nimmt die Orte vom nächsten aus, räumt gesperrte Straßen und greift den
Hauptstützpunkt an, sobald er Trupps übrig hat. Mit drei kämpfenden Trupps stellt er einen Vorposten an die Straße
vor dem nächsten fremden Ort, und Trupps ohne Munition schickt er zum nächsten Platz, an dem es welche gibt. Was von einem zerschossenen Trupp
übrig ist, bleibt am Stützpunkt, bis die Lastwagen ihn wieder aufgefüllt haben. Artillerie ruft er auf Gruppen ab vier Mann, die im Freien stehen und die er sieht oder
gemeldet bekommt, wenn keiner seiner Leute in der Nähe ist (`OperationBot.Artillery.cs`), auf der leichten Stufe nie. Nachts schießt er Leuchtgeschosse über Gegner, die er nur hört oder vermutet. Er sieht nur, was ein Spieler sieht. Die Regeln stehen in
`src/Sim/Operation.cs`, die Zahlen in `balance.json` unter `operation`, die Anzeige in `game/scripts/operation`.

Auf „Schwer“ sammelt er seine Trupps, bevor er einen Ort angreift, an dem er Verteidiger kennt (`OperationBot.Attack.cs`): außer
Sicht und möglichst seitlich vom direkten Weg. Trupps, die schon nah am Ort sind, gehen von dort aus los. Mit genug Leuten lässt er erst die
Artillerie auf den Ort schießen, wenn sie innerhalb einer Minute bereit und bezahlbar ist. So lange bleiben seine Trupps am Sammelplatz und auf
Abstand, und wer dem Ziel zu nahe ist, setzt sich ab, denn sonst schweigen die Geschütze. Noch während die letzten Granaten fallen, rennen alle
mit „Überrennen“ los. Ohne Feuerschlag gehen sie Sprung für Sprung vor, denn Überrennen allein kostete in der Messung doppelt so viele Leute. Dazu
schießen die Mörser. Frische Trupps
schickt er in den laufenden Angriff nach, und verliert er unterwegs einen eigenen Ort, bricht er den Angriff auf den Stützpunkt ab. Reichen die
Leute nicht zum Sammeln, behandelt er den Ort wie jeden anderen. Auf Karten unter 300 Metern lässt er das Sammeln, dort kostet das Warten mehr, als es bringt. Ab „Normal“ holen seine Transportpanzer Trupps mit weitem Weg ab
und setzen sie kurz vor dem Ziel ab, oder früher, wenn Gegner nahe sind (`OperationBot.Ride.cs`).

Ab „Normal“ nutzt er das Gelände (`OperationBot.Ground.cs`, Schalter `usesGround` in `balance.json`). Trupps, die einen freien Ort nehmen oder
einen eigenen halten, ziehen in ein Haus bis 20 Meter vom Ortskern, dessen Fenster oder Dach zum Gegner schauen. Weiter weg geht er in keins, denn von
dort hält ein Trupp den Ort nicht. Auch wer am Stützpunkt bleibt, zieht dort in ein Haus, wenn eins nahe genug steht. Hat er Fahrzeuge gesehen, legt sich die Panzerabwehr am vordersten Ort neben die Straße, auf der sie kommen
müssen: hinter Deckung, mit Schuss in die Seite und möglichst ungesehen. Vor seinen Vorposten graben die Pioniere eine Grabenstellung mit
gedecktem Weg, und hat er Trupps übrig, besetzt einer davon sie.

Um seine Pioniere kümmert sich `src/Sim/EngineerBot.cs`, solange kein Gebäude im Bau ist. Auf jeder Stufe räumen sie
feindliche Hindernisse an seinen Orten, am nächsten Ziel und auf seinen Straßen, soweit er sie kennt. Ab „Normal“ befestigen sie die beiden vordersten
Orte und den Stützpunkt: eine Stellung für das MG, davor Draht, daneben Minen. Dazu kommt ein Graben, in den der
nächste Schützentrupp einzieht, am vordersten Ort und am Stützpunkt auch ein Unterstand. Panzerminen auf der Straße mit Panzersperren daneben und Netze baut er erst,
wenn er Fahrzeuge oder Drohnen gesehen hat. Dafür gibt er nur aus, was nach dem Bau aller Gebäude übrig ist. Reicht es noch nicht, graben die Pioniere
so lange Gräben, denn die kosten nichts. Hält er nicht mehr Orte als der Gegner, sprengen sie Brücken, zuerst die auf dessen Weg zum vordersten
eigenen Ort, aber nie eine auf den eigenen Straßen und nie den letzten Übergang. Wo Gegner nahe sind, brechen die Pioniere ab. Werden sie nur
beschossen, warten sie eine Dreiviertelminute, ob es weitergehen kann.

## Verteidigung

„Verteidigung“ im Hauptmenü ist die zweite Spielart gegen den Computer: eine Stellung halten, während er in Wellen angreift.
Karte, Zahl der Wellen (5, 8, 12 oder ohne Ende) und Stärke der Angreifer (leicht, normal, schwer) stehen zur Wahl. Sonst gelten die Regeln der Operation.

- Stellung: Hauptstützpunkt und Baracke stehen in einem Ort mit Abstand zum Kartenrand, dazu zwei Trupps Schützen und je ein Trupp MG,
  Pioniere und Sanitäter. Der Nachschub kommt über eine Straße. Orte in der Nähe einzunehmen lohnt sich weiterhin.
- Wellen: Die erste kommt nach drei Minuten, die nächsten jeweils 90 Sekunden nach der letzten. Rechts oben läuft die Zeit.
  „Welle rufen“ (U) lässt sie sofort kommen. Ein Pfeil auf der Karte und im Gelände zeigt, von wo sie erwartet wird. Ab der vierten
  Welle greift ein Teil auch von einer zweiten Seite an, und die verrät niemand.
- Jede Welle ist stärker als die vorige. Später kommen Mörser, Drohnen, Transportpanzer und Kampfpanzer dazu.
- Stehen um die Stellung mindestens zehn Hindernisse, bringt die nächste Welle Pioniere mit. Versperren die Hindernisse den ganzen Weg,
  legen die Schützen dort Nebel, und die Pioniere räumen dahinter eine Lücke. Die anderen warten so lange und geben Feuerschutz.
- Abgewehrt ist eine Welle, wenn höchstens 30 % der Angreifer noch kämpfen können. Der Rest zieht sich zum Kartenrand zurück und kommt
  mit der nächsten wieder. Hält eine Welle zu lange durch, rückt die nächste nach. Für jede abgewehrte fährt ein Lastwagen mit
  Nachschub los.
- Gewonnen ist mit der letzten abgewehrten Welle, verloren, wenn der Gegner den Hauptstützpunkt eine Minute lang hält.

Die Regeln stehen in `Defence.cs`, die Führung der Angreifer in `WaveBot.cs`, die Zahlen in `balance.json` unter `defence`. Wie weit ein
einfacher Verteidiger kommt, misst `BOUNDING_LAB=1 dotnet test tests/Sim.Tests -c Release --filter Lab.DefenceLab --logger "console;verbosity=detailed"`.
Direkt starten lässt sie sich mit `-- --mode=defence --waves=5 --level=easy`.

## Eigenes Gefecht

„Eigenes Gefecht“ unter „Neues Spiel“ ist zum Ausprobieren: beide Seiten selbst aufstellen und zusehen, wie das Gefecht ausgeht. Nach der Wahl der
Karte steht alles still, bis du „Übung beginnen“ drückst.

- Aufstellen: Rechts oben die Seite und einen Trupp wählen, dann auf das Gelände klicken. Ziehen beim Klicken legt die Blickrichtung fest.
  Rechtsklick hört auf. Das geht auch auf der Lagekarte. „Zug dazustellen“ stellt einen ganzen Zug an den Rand dieser Seite.
- Stellungen und Hindernisse: Unter „Stellungen“ stehen Gräben, Sandsäcke, Grabenstellung, MG-Stellung, Unterstand, Drohnennetz, Draht,
  Panzersperren und Minen. Die Linie ziehst du wie im Gefecht, sie steht sofort fertig da. Ein Trupp, den du auf einen Graben, in eine
  MG-Stellung oder direkt hinter Sandsäcke stellst, ist von Anfang an dort in Stellung.
- Ändern: Einen Trupp oder eine Stellung anklicken und ziehen verschiebt sie, R dreht sie, Entf nimmt sie weg, die Rücktaste nimmt die letzte
  Änderung zurück.
- Aufgabe: Jede Seite greift an oder hält. Wer angreift, sucht den Gegner auf der ganzen Karte. Trupps, denen du selbst einen Befehl gibst,
  folgen dir.
- Zusehen: Oben stehen die Stärke beider Seiten und das Tempo, von halb bis viermal so schnell. K wechselt zwischen allen Soldaten
  und dem, was deine Trupps sehen. Die Soldaten selbst wissen immer nur, was sie sehen und hören.
- Eine Seite gilt als geschlagen, wenn höchstens ein Fünftel ihrer Soldaten noch kämpfen kann. Das Gefecht läuft trotzdem weiter.
- „Noch einmal“ beginnt mit derselben Aufstellung von vorn, „Aufstellung ändern“ geht zurück zum Aufstellen. Das Spiel merkt sich
  die letzte Aufstellung.

Höchstens 150 Soldaten und 60 Stellungen oder Hindernisse passen auf eine Seite. Aufstellung und Auswertung stehen in `Sandbox.cs`, das Aufstellen in `SandboxSetup.cs`, die
Führung der Angreifer in `SandboxBot.cs`, die Anzeige in `game/scripts/sandbox`. Direkt starten lässt er sich mit `-- --mode=sandbox`.

## Mehrspieler

Zwei spielen gegeneinander oder zusammen gegen den Computer, bis zu vier spielen zwei gegen zwei. Einer
eröffnet das Spiel (der Host, sein Rechner rechnet die Partie), die anderen treten bei. Jeder bekommt nur übertragen, was seine eigenen Leute sehen.

### Zusammen gegen den Computer

Wer eröffnet, wählt bei „Gegner“ statt „Mitspieler“ den Eintrag „Computer (gemeinsam)“ und darunter die
Spielart: Operation oder Verteidigung. Wer beitritt, muss nichts wählen.

- Ihr führt zusammen eine Seite und seht dasselbe. Die Trupps sind zwischen euch aufgeteilt: Jeder führt
  seine eigenen, und nur ihnen kann er Befehle geben. Die Trupps deines Mitspielers erkennst du am
  Zeichen: dunkel mit hellem Rand statt hell mit dunklem Rand, im Gelände, auf der Lagekarte, auf der kleinen
  Karte und in der Truppliste. Dort stehen sie außerdem blasser, und ihre Soldaten haben im Gelände einen
  blasseren, bläulichen Ring statt eines weißen. Hell und dunkel unterscheiden sich auch dann, wenn die Farben
  der Seiten später wählbar sind oder jemand Farben schlecht unterscheidet.
- Beim Start teilt das Spiel die Trupps so auf, dass beide etwa gleich viele Soldaten führen. Unter der Uhr
  steht, welche du führst.
- „Übergeben“ (Taste O) gibt die ausgewählten Trupps an deinen Mitspieler ab. So könnt ihr die Aufteilung
  jederzeit ändern, etwa wenn einer angreift und der andere die Stellung hält.
- Bauen, Trupps anfordern, Artillerie rufen und in der Verteidigung die nächste Welle rufen können beide.
  Nachschub und Höchstzahl der Soldaten gehören euch gemeinsam. Ein neuer Trupp gehört dem, der ihn angefordert hat.
- Spielt der Host allein, führt er alle Trupps. Kommt der Mitspieler zurück, bekommt er seine Trupps wieder.
- Der Computer führt die andere Seite auf dem Rechner des Hosts, so stark wie bei „Können“ gewählt.
  Er ist derselbe wie allein, also nicht stärker, weil ihr zu zweit seid.
- Der Host muss nicht warten: „Allein beginnen“ startet die Partie sofort, und der Mitspieler kommt mit der
  Einladung später mitten in die Partie. Geht er oder bricht seine Verbindung ab, hält die Partie an, und
  „Allein weiterspielen“ lässt sie weiterlaufen. Wer allein spielt, sieht oben neben der Uhr „Mitspieler
  einladen“. Das hält die Partie an und zeigt die Einladung wieder.
- Schließt der Host sein Spiel, ist die Partie auch für den Mitspieler zu Ende.

### Zwei gegen zwei

Wer eröffnet, wählt bei „Gegner“ den Eintrag „2 gegen 2“. Gespielt wird eine Operation. Jede Seite hat zwei
Plätze, bis zu drei Mitspieler treten mit derselben Einladung bei.

- Wer beitritt, kommt auf die Seite mit weniger Spielern, bei Gleichstand zum Host. Der Erste ist also Gegner
  des Hosts, der Zweite sein Partner, der Dritte wieder Gegner.
- Solange die Partie nicht begonnen hat, zeigt das Spiel jedem Mitspieler „Seite wechseln“. Das geht, wenn auf
  der anderen Seite ein Platz frei ist. So stellt ihr die Paare zusammen, bevor es losgeht.
- Die Partie beginnt erst, wenn der Host „Jetzt beginnen“ wählt. Es müssen nicht alle Plätze besetzt sein:
  Wer allein auf seiner Seite ist, führt sie allein. Eine Seite ohne Spieler führt der Computer, so stark wie
  bei „Können“ gewählt. Wer später beitritt, bekommt einen freien Platz und findet die Partie, wie sie
  gerade steht.
- Zwei auf einer Seite teilen sich die Trupps wie beim Spiel zusammen gegen den Computer: Jeder führt seine
  eigenen, „Übergeben“ (Taste O) gibt Trupps an den Partner ab.
- Geht jemand oder bricht seine Verbindung ab, hält die Partie für alle an. Kommt er von allein zurück, läuft
  sie weiter. Sonst lässt der Host sie mit „Weiterspielen“ ohne ihn weiterlaufen.
- Neben der Uhr steht, wie viele auf welcher Seite spielen, etwa „2 gegen 1“.

### Namen, Nachrichten und Stellen zeigen

- **Name:** Unter „Mehrspieler“ steht oben das Feld „Dein Name“. Was du dort einträgst, sehen deine Mitspieler:
  in der Liste vor Beginn, vor deinen Nachrichten und an den Stellen, die du zeigst. Das Spiel nimmt den Namen
  nirgends anders her, auch nicht aus dem Windows-Konto. Ohne Eintrag heißt du „Host“ oder „Spieler 2“. Der Name
  hat höchstens 16 Zeichen.
- **Nachrichten:** Die Eingabetaste öffnet unten rechts eine Zeile. Schreiben, Eingabetaste schickt ab, Esc
  bricht ab. Die Partie läuft dabei weiter, die Tasten des Spiels ruhen solange. Zwei gegen zwei geht die
  Nachricht zuerst nur an die eigene Seite, sobald dort jemand mitspielt; Tab wechselt zu „An alle“. In allen
  anderen Partien lesen alle mit. Neue Nachrichten stehen einige Sekunden über den Knöpfen unten rechts: eigene
  weiß, die der eigenen Seite hellblau, die der Gegner rötlich, mit „(Seite)“ hinter dem Namen, wenn nur die
  eigene Seite mitliest. Beim Schreiben erscheinen die letzten Nachrichten wieder. Dort steht auch, wer
  dazugekommen oder gegangen ist. Eine Nachricht hat höchstens 160 Zeichen.
- **Stelle zeigen:** Maus auf eine Stelle im Gelände oder auf der Lagekarte halten, Taste P. Bei dem Mitspieler
  auf deiner Seite leuchtet die Stelle acht Sekunden lang auf, mit deinem Namen, auch auf der kleinen Karte.
  Liegt sie außerhalb seines Bildes, zeigt ein Pfeil am Bildrand dorthin. Die Gegner sehen nichts davon. Das
  geht, wenn ihr eine Seite zu zweit führt.
- Beides ändert nichts an der Partie und steht nicht in der Wiederholung. Wer sehr schnell hintereinander
  schreibt oder zeigt, wird kurz nicht weitergegeben (sechs auf einmal, danach eine je Sekunde).

### Online spielen

1. Beide brauchen dieselbe Fassung des Spiels.
2. Wer eröffnet: Hauptmenü, „Mehrspieler“, „Spiel eröffnen“, Karte aussuchen, „Spiel eröffnen“. Das Spiel
   wartet und zeigt „Einladung kopieren“. Die Einladung ist ein kurzer Text wie `52M1-GH3H-CGM2`.
   Schick sie deinem Mitspieler, etwa in einer Chatnachricht.
3. Wer beitritt: Hauptmenü, „Mehrspieler“, Einladung einfügen, „Beitreten“.
4. Kommt er nicht von allein herein, zeigt ihm sein Spiel nach ein paar Sekunden „Antwort kopieren“. Die Antwort
   schickt er zurück, und wer eröffnet hat, klickt bei sich auf „Antwort einfügen“. Dann melden sich beide Spiele
   gleichzeitig beieinander, und die Router lassen sie durch.
5. Fragt Windows beim ersten Mal, ob das Spiel ins Netzwerk darf: erlauben.

Am Router muss dafür meistens nichts eingestellt werden. So kommen die beiden Spiele zusammen:

| Weg | Wann er klappt |
| --- | --- |
| Der Router öffnet die Tür auf Bitte des Spiels (UPnP). | Wenn der Router das erlaubt. Dann braucht es keine Antwort. Bei einer Fritz!Box unter „Internet“, „Freigaben“, „Portfreigaben“ für den Rechner „Selbstständige Portfreigaben“ erlauben. |
| Beide Spiele melden sich gleichzeitig beieinander (Einladung und Antwort). | Bei den meisten Heimroutern, auch ohne jede Einstellung. Nicht, wenn ein Router für jedes Ziel einen anderen Port nach außen nimmt, wie manche Mobilfunk- und Firmennetze. Das Spiel erkennt das und sagt es. |
| Dasselbe über IPv6. | Wenn beide IPv6 haben. Das hilft vor allem an Anschlüssen ohne eigene IPv4-Adresse (DS-Lite, oft bei Kabel und Glasfaser). Nur an solchen Anschlüssen nennt die Einladung auch die IPv6-Adresse und wird dadurch lang. |
| Im selben Netzwerk direkt. | Immer, die Einladung enthält auch die Adresse im Heimnetz. |
| Portfreigabe von Hand: UDP-Port 24680 an den Rechner, der eröffnet. | Immer, wenn der Anschluss eine eigene IPv4-Adresse hat. Wer beitritt, kann statt der Einladung auch die Adresse eintragen, etwa `84.12.34.56`. |

Klappt es in einer Richtung nicht, lohnt der Versuch andersherum: Der andere eröffnet.

In der Einladung steckt nichts als die Adresse, unter der dein Spiel zu erreichen ist: die deines
Internetanschlusses und die deines Rechners im Heimnetz. Sie wird nicht ausgelost, denn es gibt keinen Server,
der Codes vergeben könnte. Darum bleibt sie gleich, solange dein Anschluss dieselbe Adresse hat, oft bis zur
nächsten Neuverbindung des Routers. Gib sie nur Leuten, mit denen du spielen willst. An einem üblichen
Heimanschluss hat sie zwölf Zeichen, die Antwort ebenso, und das Spiel zeigt sie beim Warten auch an, zum
Ansagen am Telefon. Länger wird sie, wenn der Anschluss von außen schwerer zu erreichen ist, etwa weil der
Router dem Spiel nach außen eine andere Portnummer gibt: dann hat sie 16 Zeichen, und rund 40, wenn der Rechner
IPv6 hat, weil das Spiel dann zur Sicherheit auch diese Adresse nennt. Groß- und Kleinschreibung, Leerzeichen
und Bindestriche sind egal, und ein vertipptes Zeichen bemerkt das Spiel.

Damit das Spiel weiß, unter welcher Adresse es von außen zu sehen ist, fragt es beim Eröffnen und beim
Beitreten mit Einladung zwei öffentliche Dienste (STUN von Cloudflare und Google). Die sehen dabei nur
die Adresse des Anschlusses, wie jede Internetseite. Einen eigenen Server hat das Spiel nicht: Die
Einladung reicht ihr selbst weiter. Der Router wird nur gefragt, solange das Spiel eröffnet ist, und
beim Verlassen nimmt das Spiel die Freigabe zurück.

Im Netzgefecht hält weder die Leertaste noch das Menü die Partie an. Wer mit Esc das Menü öffnet, sieht das
Gefecht dahinter weiterlaufen, und im Menü steht „Die Partie läuft weiter.“ Seine Tasten gelten erst wieder,
wenn er es schließt. Oben in der Mitte bei der Uhr steht die Laufzeit zum anderen Rechner, mit `--netlog` auch die
Datenmenge.

Bricht die Verbindung ab, hält die Partie an, und beide Spiele versuchen zwei Minuten lang von allein, wieder
zusammenzukommen: Wer beigetreten ist, ruft den Host über denselben Port wieder an, und der Host klopft bei
ihm an, damit sein Router den Anruf durchlässt. Das Bild bleibt solange stehen. Klappt es nicht, oder hat der
Mitspieler das Spiel verlassen, wartet der Host weiter, und dieselbe Einladung gilt noch. Schließt der Host
sein Spiel, ist die Partie zu Ende.

Am Ende einer Operation gibt es den Knopf „Revanche“. Wollen beide, beginnt über dieselbe Verbindung eine neue
Partie auf derselben Karte, ohne neue Einladung.

Daneben steht „Weiterspielen“. Haben es alle Spieler gewählt, läuft dieselbe Partie ohne Ende weiter, gegeneinander
wie zusammen gegen den Computer. Danach entscheidet nichts mehr, sie läuft, bis ihr sie verlasst. Wer allein
weiterspielt, weil der Mitspieler gegangen ist, braucht niemanden zu fragen. Eine Verteidigung geht nicht weiter.

### Zum Testen auf einem Rechner

Zwei Programme auf demselben Rechner gehen auch ohne Menü, über Startparameter:

| Startparameter | Wirkung |
| --- | --- |
| `--host` | Als Host starten und auf den Mitspieler warten. Die Partie beginnt, sobald er da ist. |
| `--host --pairs` | Als Host zwei gegen zwei spielen, mit zwei Plätzen je Seite. Dazu `--mode=operation`. |
| `--host --together` | Als Host zusammen mit dem Mitspieler gegen den Computer spielen. Dazu `--mode=defence` für die Verteidigung, `--level=hard` für einen stärkeren Computer. |
| `--name=Ada` | So heißt dieses Programm bei den anderen, statt des Namens aus dem Menü. Praktisch, wenn mehrere Programme auf einem Rechner dieselben Einstellungen teilen. |
| `--join=127.0.0.1` | Dem Host auf demselben Rechner beitreten. Sonst steht hier seine Adresse, etwa `--join=192.168.1.20`. |
| `--host=24681`, `--join=127.0.0.1:24681` | Einen anderen Port als 24680 (UDP) benutzen. |
| `--lag=75` | Leitung verschlechtern: 75 ms Verzögerung je Richtung und 2 % Verlust. Bei beiden Programmen angeben. |
| `--demo` | Schickt alle eigenen Trupps sofort ins Dorf, zum Testen ohne Klicks. |
| `--netlog` | Schreibt jede Sekunde eine Zeile über die Verbindung in die Ausgabe. |
| `--playon` | Wählt nach dem Ende einer Operation von allein „Weiterspielen“. Die Partie geht weiter, sobald alle Spieler es gewählt haben. |
| `--rematch=20` | Wünscht sich nach 20 Sekunden jeder Partie eine Revanche. Bei beiden Programmen angegeben, beginnt alle 20 Sekunden eine neue Partie über dieselbe Verbindung. |
| `--stun=203.0.113.1:3478` | Fragt diese Adresse statt der öffentlichen Dienste, wo das Spiel von außen zu sehen ist. Mehrere mit Komma. Für das Router-Labor unten. |

Im Godot-Editor: Menü „Debuggen“, „Ausführungsinstanzen anpassen …“ (englisch „Customize Run
Instances“), „Mehrere Instanzen aktivieren“ ankreuzen, Anzahl 2, und als Startargumente der ersten
Instanz `--host`, der zweiten `--join=127.0.0.1` eintragen. F5 startet dann beide Fenster. Für das
Einzelspiel das Kreuz wieder entfernen.

### Router-Labor

`tools/natlab` stellt auf einem Linux-Rechner zwei Heimnetze mit je einem Router nach und prüft, ob zwei
Spiele dahinter zusammenfinden: mit und ohne Antwort, im selben Heimnetz, mit Portfreigabe, mit Routern,
die den Port wechseln, über IPv6, und nach zwölf Sekunden toter Leitung, auch wenn beide Router dabei alles vergessen. Es braucht Root-Rechte, `iproute2` und `iptables`, und nichts
verlässt den Rechner.

```
dotnet build tools/natlab -c Release -o /tmp/natlab
tools/natlab/lab.sh
```

`tools/natlab/lab.sh world cone cone` baut nur die beiden Heimnetze und lässt sie stehen, um darin das
echte Spiel zu starten. Wie, steht oben in der Datei.

## Fassung bauen

Die Versionsnummer steht an genau einer Stelle: `config/version` in `game/project.godot`. Von dort nehmen sie das Programm (Einstellungen,
Seite „Über“, und jeder Fehlerbericht, jeweils mit den ersten Zeichen des Standes, aus dem gebaut wurde) und die Windows-Datei
(Rechtsklick, „Eigenschaften“, „Details“). Für eine neue Fassung also nur diese eine Zeile ändern. Sie hat nichts mit der Fassung des
Mehrspielers zu tun (`Protocol.Version`), die sagt, wer mit wem spielen kann.

Das Programmsymbol zeichnet `python3 tools/icon/make.py` aus der Schrift des Spiels nach `game/icon.png` und `game/icon.ico`.
`python3 tools/icon/make.py drafts Ordner` legt alle Entwürfe nebeneinander. Name, Version und Symbol der Windows-Datei setzt der Export
selbst (`game/export_presets.cfg`, Abschnitt „Windows“); Firma und Urheberzeile sind dort noch leer.

Von Hand, auch unter Linux, mit Godot 4.8 .NET und dessen Exportvorlagen:

```
cd game
godot --headless --import
godot --headless --export-release "Windows" ../build/Bounding-Windows/Bounding.exe
cd ..
python3 tools/release/smoke.py build/Bounding-Windows/Bounding.exe    # nur unter Windows: startet die Fassung dreimal ohne Fenster
python3 tools/release/pack.py --note "mit Flugabwehr"
```

`pack.py` legt nach `build/` einen Ordner und eine Zip-Datei wie `Bounding-0.9.0-4dd58e8-Windows.zip`: das Spiel, „LIES MICH.txt“ und
die Startdateien zum Ausprobieren auf einem Rechner (`tools/release/windows`). `smoke.py` geht auch mit dem Editor statt der fertigen
Fassung: `python3 tools/release/smoke.py godot --path game`.

Eine fertige Fassung nimmt auf der Befehlszeile keine Szene an. Dafür versteht der Start (`game/scripts/Boot.gd`) `-- --check` für die
Bildprüfung und geht mit `--mode=`, `--load=` oder `--replay=` wie mit `--host` und `--join` ohne Intro ins Gefecht.

Auf GitHub baut `.github/workflows/windows.yml` dieselbe Fassung auf einem Windows-Rechner, prüft Name, Version und Symbol der Datei,
startet sie dort dreimal ohne Fenster (Bildprüfung, Weg ins Hauptmenü, Beginn einer Operation) und packt sie. Der Lauf startet von Hand
(„Actions“, „Windows-Fassung“, „Run workflow“), für eine Markierung wie `v0.9.0` und für Pull Requests, die am Bau etwas ändern. Er
veröffentlicht nichts. Die gepackte Fassung hebt er 14 Tage zum Herunterladen für Mitarbeiter auf, aber nur, wenn das Repository privat
ist: In einem öffentlichen könnte sie jeder mit GitHub-Konto holen.

## Anzeige

| Zeichen | Bedeutung |
| --- | --- |
| Blaues Rechteck | Eigener Trupp. Es steht dort, wo die meisten kampffähigen Männer beieinander sind. Gekreuzte Linien: Schützen, Pfeil mit Querstrichen: MG-Trupp, liegendes E: Pioniere, Kreuz: Sanitäter, Winkel nach oben: Panzerabwehr, Pfeil mit Kreis: Mörser, T mit Lücken: Scharfschützen, gekreuzte Linien mit Oval: Transportpanzer, Oval allein: Kampfpanzer |
| Punkt oder durchgestrichener Kreis darüber | Größe: Gruppe oder kleiner Trupp |
| Balken darunter | Der Trupp hat Ausfälle: grün über drei Viertel einsatzfähig, gelb über 40 Prozent, rot darunter |
| Rote Raute | Gruppe von Gegnern, mindestens einer ist in Sicht. Gegner nah beieinander haben ein gemeinsames Zeichen |
| Gestrichelte rote Raute mit roter Fläche | Hier werden nur Gegner vermutet. Leer heißt: Art unbekannt |
| Blaues Sechseck | Einzelner Mann eines ausgewählten Trupps, nur in der 3D-Ansicht |
| Weißer Ring, roter Ring | Eigener Mann, Gegner in Sicht |
| `!` | Liegt unter Feuer fest |
| `!!` | In Panik, flieht |
| `+` | Schwer verwundet oder bewusstlos. Rot: Er blutet. Gelb: Die Blutung ist gestillt, er braucht noch einen Sanitäter oder das Sanitätszelt |
| Zeile unter dem Rufnamen | Was der Trupp gerade als Ganzes tut: Rückt sprungweise vor, Gibt Feuerschutz, Umgeht den Gegner, Stürmt, Zieht sich zurück, Sammelt sich |
| Gestrichelte Linie mit Ring | Der Weg des ausgewählten Trupps und sein Ziel, die Spitze am Ring zeigt die Blickrichtung. Mit gedrückter Taste V erscheinen alle eigenen Trupps |
| Gelbe Linie | Durchgezogen: Hier will der Trupp stürmen. Gepunktet: Hierhin schießt er |
| Weiße Punkte | Wohin der Trupp nach einer Umgehung weitergeht; bei Befehlen in der Pause die Plätze der einzelnen Männer |
| Text in Anführungszeichen | Was ein Mann gerade ruft, etwa „Kontakt, MG!“ oder „Sprung!“ |
| Haus ohne Dach | Im Haus ist jemand, den du siehst. Dach und obere Wände sind ausgeblendet, damit du hineinschauen kannst. Sind auf beiden Stockwerken Leute, ist die Decke dazwischen durchsichtig |
| Dunkle Mulde mit Erdwall, Sandsackreihe | Deckungsloch, Graben oder Sandsäcke. Halb fertige Stücke sind flacher |
| Erdhaufen auf Baumstämmen über einem Graben | Unterstand. Auf der Lagekarte ist das überdeckte Stück des Grabens schwarz gefüllt |
| Fähnchen im Boden | Eine Mine, die du kennst: helles Fähnchen eigene, rotes feindliche |
| Helle Wolke | Rauch. Er nimmt beiden Seiten die Sicht und verzieht sich nach etwa einer Minute. Auf den Karten ist er nicht zu sehen |

Die Zeichen folgen der NATO-Norm APP-6. Minikarte und Lagekarte zeigen ein Zeichen je Trupp, keine einzelnen Männer.

Ist genau ein Trupp ausgewählt, zeigen die Figuren unten jeden Mann in seiner Haltung, der Balken ist
seine Ausdauer. Die Zeile darunter beschreibt den Mann unter der Maus, sonst den, der am dringendsten
Hilfe braucht.

## Aufbau

- `src/Sim`: die Simulation, ohne jede Abhängigkeit von Godot. Sie läuft mit 20 festen Schritten pro Sekunde.
- `src/Sim/SimulationLoop.cs`: treibt die Schritte an. Im Spiel rechnet der nächste Schritt schon im Hintergrund, während der letzte
  angezeigt wird, damit ein langer Schritt kein Bild aufhält. Die Anzeige darf deshalb nur Momentaufnahmen und `IGameSession.Map` lesen, eine
  Kopie der Karte (`MapMirror.cs`), nie die laufende Simulation. Tests, Tutorial und Missionen rechnen alles auf einem Faden.
- `src/Sim/StateSchema.cs`: legt fest, was zu einem Spielstand gehört, nämlich jedes Feld der laufenden Partie. Neue Felder sind
  von selbst dabei. Nur Zwischenspeicher, die sich neu berechnen lassen, bekommen `[NotSaved]`. Funktionen (`Func`, `Action`) lassen
  sich nicht speichern und gehören in eigene Klassen. `SaveTests.cs` prüft beides und ob ein geladenes Gefecht genauso weiterläuft.
- `src/Sim/Data/balance.json`: alle Zahlenwerte zum Einstellen.
- `src/Sim/Tactics.cs`: der Kopf des Truppführers. `Casualties.cs` kümmert sich um Verwundete, `Medical.cs` und `Stretchers.cs` um Sanitätszelt und Tragen, `Detours.cs` sucht Umgehungswege,
  `Exposure.cs` weiß, welcher Boden vom Gegner eingesehen ist.
- `game/scripts/radio`: welche Funkmeldungen wichtig sind (`RadioWeights`) und was im Protokoll stehen bleibt (`RadioDigest`). Neue
  wichtige oder nebensächliche Funksätze dort eintragen, alle anderen gelten als normal.
- `src/Sim/Net.cs`: was Trupps untereinander über Funk absprechen. Ein Trupp bittet (`Net.Ask`), die anderen wägen ab
  (`Tactics.Consider` in `Tactics.Net.cs`), der am besten gestellte sagt zu und hilft (`Tactics.Help`), sonst nennt der nächste
  den Grund. Bisher: Feuerschutz (beim Umgehen, wenn ein Trupp festliegt, nicht weiterkommt oder ausweicht), Sanitäter, Rauch, Verstärkung und Munition.
  Eine neue Art von Hilfe braucht einen Eintrag in `Need`, eine Antwort in `Consider` und das Handeln in `Help`. Ein Befehl
  des Spielers beendet jede Hilfe sofort. Neue Funksätze brauchen einen Eintrag in `game/scripts/sound/RadioVoices.cs` und
  Aufnahmen. Messen: `RadioNetLab` in `tests/Sim.Tests/Lab`.
- `src/Sim/Destruction.cs`: was Explosionen an Häusern und Hindernissen anrichten und welche Seite davon weiß. Neue Waffen rufen `Grenades.Burst`
  auf und bekommen ihre Wucht in `balance.json` unter `destruction`. `game/scripts/Wreckage.cs` zeigt den Zustand an.
- `src/Sim/Maps`: die fertigen Karten. `MapCatalog.cs` nennt alle, `LandPlan.cs` ist das Werkzeug zum Zeichnen (Flüsse, Brücken, Straßen,
  Häuser, Wälder). Was mit `Twice` gezeichnet wird, erscheint um 180 Grad gedreht auch auf der anderen Hälfte, damit beide Seiten gleich
  gut stehen. Zum Schluss macht `Mirror` auch Häuser und Bewuchs gleich. Neue Karte: Klasse mit `Create` anlegen, im Katalog eintragen, Prüfsumme in `MapCatalogTests` ergänzen; die Tests prüfen
  dann Wege, Straßen, Häuser und Fairness. Eine veröffentlichte Karte nicht mehr ändern, sondern unter neuem Kürzel eintragen. Ansehen
  ohne Menü: `--map=river-town-3`.
  Wie eine Karte aussieht, sagen `GameMap.Scenery` (gemäßigt, Winter, Wüste), `Building.Look` (Fachwerk, Kirche, Lehmhaus und so weiter)
  und `GameMap.Covers` (Pflaster, Eis). Auf das Gefecht haben sie keinen Einfluss. Gezeichnet wird das in `HouseStyle.cs`,
  `HouseModel.Looks.cs`, `Evergreens.cs` und `ground.gdshader`. `Sceneries.Fit` sorgt dafür, dass es in der Wüste nicht schneit.
  Häuserzeilen Wand an Wand baut `LandPlan.Terrace`, sie brauchen völlig ebenen Boden (`Flatten`). `Tidy` räumt Zäune und Bäume aus Feldern.
- `src/Sim/MapGen`: der Kartengenerator. `MapGenerator.cs` nennt die Schritte: Hügel, Wasser, Orte, Straßen, Häuser, Bewuchs. Er rechnet
  nur mit Grundrechenarten, damit alle Rechner dieselbe Karte bekommen. Wer ihn ändert, erhöht die Version in `MapSettings.cs`.
  Das Land zwischen Straßen, Gewässern und Häusern wird in Parzellen geteilt (`Countryside.cs`); jede ist als Ganzes Wald, Feld, Wiese,
  Obstwiese oder Brache. `MapFaults` in den Tests findet auf jeder Karte, was ineinander steht.
- `src/Sim/Drones.cs`: Drohnen in der Luft und Störsender. `DroneTeam.cs` ist der Kopf eines Drohnentrupps mit Vorrat, Aufklären und
  Angreifen, `Mind.Drones.cs` lässt den einzelnen Mann ausweichen oder schießen. Die Zahlen stehen in `balance.json` unter `drones`,
  die Anzeige in `game/scripts/DroneView.cs`.
- `src/Sim/Script`: geskriptete Gefechte. `ScenarioRun.cs` führt durch die Schritte eines `Scenario`, `ScenarioCatalog` kennt alle.
  Im Spielstand stehen nur Kennungen und Zustand, der Ablauf selbst steht im Code.
- `src/Sim/RoadNetwork.cs`: liest aus jeder Karte das Straßennetz mit Kreuzungen, Strecken und Anschluss an den Kartenrand.
- `src/Sim/TargetOrders.cs`: was ein Rechtsklick auf etwas bedeutet und welche Befehle daraus werden. `Pursuit.cs` lässt einen Trupp
  dem angegriffenen Gegner folgen. Was unter der Maus liegt, findet `game/scripts/TargetPicker.cs`, den Text daneben zeigt `TargetHint.cs`.
- `src/Sim/Missions.cs`: Aufträge auf der Karte, eine Ebene über dem Trupp. `LineMission.cs` hält eine Linie, `AreaMission.cs` sichert einen
  Bereich oder nimmt ein Ziel, `AttackPlan.cs` führt den Angriff in Schritten. Ein Auftrag führt Trupps nur mit Befehlen, die auch der
  Spieler geben kann, und weiß nur, was ihre Führer wissen. Er kommt über `SetMissionCommand` mit einer Nummer, die der Absender wählt.
- `game`: das Godot-Projekt. Es zeigt nur an und schickt Befehle über `IGameSession`.
- `game/scripts/map`: taktische Zeichen und Lagekarte. `TacticalSign.cs` zeichnet jedes Zeichen, `Situation.cs` entscheidet, was gezeigt wird,
  `BattleViews.cs` wechselt zwischen 3D und Karte. Wer wissen will, wohin die Maus zeigt, fragt `BattleViews` statt der Kamera.
- `game/scripts/SquadPlans.cs`: macht aus Momentaufnahme, Auswahl und wartenden Befehlen fertige Linien, Ziele und Texte. `PlanPen.cs` zeichnet sie im Gelände (`PlanOverlay.cs`) und auf der Lagekarte (`MapMarks.cs`).
- `game/scripts/MissionTool.cs`: zeichnet die Aufträge in 3D und nimmt für beide Ansichten die Maus entgegen. `map/MissionSigns.cs` zeichnet ihre Zeichen auf der Karte. `MissionPlans.cs` fügt
  Momentaufnahme und wartende Befehle zusammen, damit ein in der Pause gezeichneter Auftrag sofort zu sehen ist.
- `game/scripts/guide`: zeigt, was ein geskriptetes Gefecht sagt und will: Text rechts, Ringe im Gelände, Rahmen um Teile der Anzeige.
- `game/scripts/hud`: Bausteine der Anzeige im Gefecht und die Befehlskarte. Jede Tafel ist eine `HudPlate`, jeder Knopf mit Taste ein `KeyButton`.
  Regel: Was ein Ziel braucht, steht nur auf der Befehlskarte (`OrderCard.cs`), was keins braucht, nur auf der Trupptafel (`SquadPlate.cs`). Jede Tafel klappt mit einem `FoldButton` ein.
- `game/scripts/operation`: Anzeige der Operation. `OperationPanel.cs` ist die Leiste rechts, `BuildPlacement.cs` wählt den Bauplatz, `OperationMarks.cs` zeichnet Orte, Gebäude, Nachschubwege und Lastwagen im Gelände und auf der Lagekarte, `TruckView.cs` zeigt die Lastwagen. Ob ein Platz taugt, sagt `src/Sim/BuildRules.cs` der Anzeige und der Simulation gleich.
- `game/scripts/sound`: Ton. `Sounds.cs` nennt alle Klänge mit Lautstärke und Reichweite, die Aufnahmen und ihre Quellen liegen in `game/audio`. `Shouts.cs` ordnet den Zurufen der Soldaten ihre Aufnahmen zu; ein neuer Zuruf in der Simulation braucht dort einen Eintrag.
- `game/scripts/menu`: Titelbildschirm, Einstellungen und Pausenmenü. Farben, Schriften und Striche stehen in `MenuStyle.cs`. Eine neue
  Seite erbt von `MenuPage` (mit `IsTab` ist sie ein Reiter des Hauptmenüs), Einstellungen stehen als `Stepper` in einer `RowList`. Im Hintergrund des Hauptmenüs zeichnet `MapBackdrop.cs`
  eine Geländekarte, auf der zufällige kleine Gefechte laufen (`src/Sim/Skirmish.cs`).
- `game/scripts/intro`: der kurze Film beim Start. Er ist kein Video, sondern läuft im Spiel und ist von Hand gestellt: `IntroFilm.cs`
  enthält jede Einstellung mit Kamera, Wegen, Schüssen und Gesten, `IntroMan.cs` spielt einen Mann nach dieser Vorgabe. Nur der
  Beschuss des Dorfs ist gerechnet (`src/Sim/OpeningBattle.cs`, geprüft von `OpeningBattleTests`). Der Ton ist eine einzige Aufnahme
  (`game/audio/intro.ogg`, gemischt von `tools/audio/build_intro.py`), das Bild folgt ihm. Wer eine Zeit im Film ändert, ändert sie auch dort.
  `IntroTitle.cs` macht aus den Schatten der Kolonne die Striche des Namens und bringt ihn an seinen Platz im Hauptmenü.
- `src/Net`: der Mehrspieler, ebenfalls ohne Godot. `HostSession` rechnet die Partie und schickt jedem Mitspieler den Zustand aus
  Sicht seiner Leute, `ClientSession` zeigt ihn leicht verzögert und gleichmäßig an. Übertragen wird nur, was sich geändert hat
  (`SnapshotCodec.cs`). Die Leitung ist austauschbar (`ITransport`): UDP über LiteNetLib, im Test der Arbeitsspeicher. `Addresses.cs` liest, was ein Spieler als Adresse
  eintippt, `RouterPort.cs` bittet den Router über UPnP oder NAT-PMP um die Freigabe (Mono.Nat). `Invite.cs` ist die Einladung als
  kurzer Text, `Stun.cs` fragt, wo das Spiel von außen zu sehen ist, und `UdpTransport.Knock` klopft beim Mitspieler an, damit der eigene
  Router dessen Antwort durchlässt. `Rejoin` ruft den Host nach einem Abbruch wieder an. `IRematch`
  (`Rematch.cs`) ist die Revanche: Wunsch setzen, Wunsch des anderen lesen, `Restarted` meldet die neue Partie. `IPlayOn`
  (`PlayOn.cs`) ist das Weiterspielen nach dem Ende: Haben alle den Wunsch gesetzt, schickt der Host den `PlayOnCommand` in die Simulation.
- `game/scripts/world`: Boden, Licht, Häuser, Pflanzen und Körperhaltungen. Die Herkunft der Modelle steht in `game/models/QUELLEN.md`.
- `game/licenses`: Lizenztexte, die das Spiel in den Einstellungen unter „Über“ zeigt (`LicenceScreen.cs`). Eine neue Bibliothek braucht
  hier `<Paketname>.txt` und einen Platz in `ShowLibraries`, eine neue Tonaufnahme eine Zeile in `game/audio/QUELLEN.md`.
  `LicenceTests` meldet, was fehlt. Neue Schriften und Modelle dort bitte von Hand ergänzen.
- `game/scripts/Inspection.cs`: Bilder und Messung der Bildrate von der Kommandozeile aus, die Angaben stehen am Anfang der Datei.
- `game/scripts/checks/PictureCheck.cs`: prüft ohne Fenster, dass ein Fehler bei einem Soldaten oder Fahrzeug das Bild der anderen nicht anhält. Ausführen mit
  `godot --headless --path game res://scenes/PictureCheck.tscn`, läuft auch auf GitHub. Wer viele Dinge nacheinander zeichnet, fängt Fehler je Ding ab und meldet sie mit `Faults.Note`.
  Wer sich ein Modell merkt, das eine andere Ansicht entfernt (`QueueFree`), prüft vor jedem Zugriff `GodotObject.IsInstanceValid`.
- `tests/Sim.Tests`: Tests der Simulation. Ausführen mit `dotnet test tests/Sim.Tests -c Release`.
- `tests/Net.Tests`: Tests des Mehrspielers, auch über eine schlechte Leitung. Ausführen mit `dotnet test tests/Net.Tests -c Release`.
  Bekommt der Snapshot in `src/Sim/Snapshot.cs` ein neues Feld, schlägt hier ein Test fehl und nennt die Stellen, die es noch brauchen.

Alles, was eine Partie verändert, ist ein `Command`. Dadurch lassen sich Partien wiederholen, und
der Mehrspieler ist nur eine weitere `IGameSession`: Befehle gehen als dasselbe JSON zum Host, das auch im Replay steht.
Neben `MoveCommand` und `StopCommand` gibt es `ActCommand` für direkte Befehle: Niederhalten, Rauch, Stürmen, Bergen, Zurückziehen.
Seit Etappe 4 gehört die Handgranate dazu, und `FortifyCommand` lässt Trupps entlang einer Linie bauen, auch mit
Ecken (`Bends`) und mit einer Vorderseite (`Facing`). Welche Zellen das ergibt, rechnet `src/Sim/WorkLayout.cs`; die Simulation und die
Vorschau beim Ziehen (`game/scripts/WorkPlacement.cs`) nehmen dieselbe Rechnung. Was befohlen und noch nicht fertig ist, steht als
`WorkPlan` in `Works` und gehört keinem Trupp: Mit `FortifyCommand.Joins` bauen weitere mit, `DropWorkCommand` gibt den Plan auf.
Was ein Ziel braucht, steht auf der Befehlskarte (`OrderCard.cs`), der Rest auf der Trupptafel (`SquadPlate.cs`).

Häuser sind in der Simulation Zellen: außen ein Ring aus Wand mit Türen und Fenstern, innen Räume (`Building`, `Houses.Plan`
in `src/Sim`). Zum Obergeschoss führt eine Treppe über drei Zellen (`Stairs.cs`, Wege in
`Navigation.Floors.cs`); wer oben ist, hat `Soldier.Storey` 1. Das Modell des Hauses in `game/scripts/world/HouseModel.cs` liest Öffnungen und Innenwände von dort, hat aber
keinen Einfluss auf das Gefecht. Gegrabenes ist eine Tiefe je Zelle (`GameMap.DugAt`), sodass sich Stellungen später
verbinden und ausbauen lassen; die Anzeige bekommt bekannte Stellungen über `Snapshot.Works`.
