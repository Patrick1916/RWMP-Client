**Testversion für RimWorld 1.7.** Automatische Tests laufen durch, die neuen Funktionen sind im Spiel aber noch kaum getestet. Bitte nur mit einer neuen Welt ausprobieren, nicht mit eurem echten Spielstand.

## Mod: `RWMP-Desyncless-1.7.zip` (beide Spieler)

1. Den Ordner `RWMP-Desyncless` in den `Mods`-Ordner von RimWorld entpacken.
2. Die Multiplayer-Mod aus dem Workshop deaktivieren.
3. Harmony (Version 3) und „Multiplayer [Desyncless]“ aktivieren.

## Client: `RWMP-Client-win-x64.zip` (nur ein Spieler)

Entpacken und `RWMP-Client.exe` starten, die Bedienung öffnet sich im Browser. Die Exe ist nicht signiert, deshalb kann Windows beim Start warnen. Wie es weitergeht, steht in der [Anleitung](https://github.com/Patrick1916/RWMP-Client#benutzen).

## Neu in dieser Version

**Mod (beide Spieler) und Client müssen zusammen aktualisiert werden.**

- Pawns gehen auf dem Rückflug vom anderen Spieler nicht mehr verloren.
- Die Karte des anderen lässt sich nicht mehr nur auf der eigenen Seite verändern. Das Entfernen von Verletzungen im Gesundheitsfenster (Debugmodus) führt jetzt der Besitzer der Karte aus, andere solche Eingriffe werden abgelehnt.
- Pawns bewegen sich beim Zuschauen flüssig.
- Waffen in der Hand, Zielen und Nahkampfschläge sind beim Zuschauen zu sehen.
- Beim Flug zum anderen lässt sich der Landeplatz auf dessen Karte wählen. Mit Q und E wird gedreht.

## Neu in v0.2.9

**Mod und Client sind neu.** Mit der Mod und dem Client aus v0.2.8 passt beides weiterhin zusammen.

- Die Version steht jetzt im Hauptmenü unten links, im Spiel rechts oben unter dem Chat-Knopf und im Client neben dem Titel.
- Passen Mod und Server nicht zusammen, nennt die Meldung die Versionen von beiden und was zu tun ist.
- Läuft beim Start noch ein alter Client, warnt der neue und kann den alten beenden. Vorher öffnete sich einfach die Seite des alten.

## Neu in v0.2.8

**Bitte die Mod bei beiden Spielern aktualisieren.** Der Client ist unverändert.

- Pawns funktionieren nach der Ankunft beim anderen Spieler wieder. Vorher fehlte ihnen die Auftragsliste, was ständig Fehler auslöste. Schon angekommene Pawns werden beim Laden repariert.
- Shuttles nehmen alle ihre Daten mit zum anderen Spieler und zurück.
- Wer aus einem Shuttle aussteigt, erscheint beim Zuschauer nicht mehr doppelt.
- Harmlose gelbe Warnungen beim Übertragen von Pawns und Karten sind weg.

## Neu in v0.2.7

**Nur der Client ist neu. Wer die Mod aus v0.2.6-test8 hat, muss sie nicht aktualisieren.**

- Der Client zeigt alle Fraktionen mit ihren Spielernamen und auf wen gerade gewartet wird.
- Fraktionen lassen sich einem anderen Spielernamen zuordnen.
- Spielernamen lassen sich entfernen. Die Kolonie verschwindet dann aus der Welt, ihre Datei bleibt aufgehoben.

## Neu in v0.2.6

- Giftspeier, Wettermanipulatoren und ähnliche Orte treffen auch die Kolonie des anderen, wenn sie im Umkreis liegt. Er sieht den Ort auf seiner Weltkarte und bekommt eine Nachricht. Wird der Ort zerstört, endet der Effekt bei beiden. Die Mission hat weiterhin nur ein Spieler.

## Neu in v0.2.5

Übernommene Korrekturen für Fehler der ursprünglichen Multiplayer-Mod:

- Raids wachsen nicht mehr zu schnell an, und angenommene Quests laufen bei asynchroner Zeit nicht mehr doppelt so schnell.
- Rituale: Rollen lassen sich in normalen und psychischen Ritualen richtig zuweisen. Die eigene Ideologie bekommt ihre Feste.
- Befehle für Dinge aus Landekapseln (zum Beispiel die Startwaffen) kommen an.
- Sehr große Flächen und Auswahlen funktionieren.
- Abklingzeiten passen nach dem Wechsel zwischen Karte und Weltkarte.
- Beziehungen zu NPC-Fraktionen erholen sich wieder mit der Zeit.
- Gravships starten und landen mit der Zeit ihrer Karte. Danach wird die Kolonie automatisch gespeichert.
- Der Hungeralarm für Tiere stimmt auch bei asynchroner Zeit.

## Neu in v0.2.4

- Nur gemeinsam spielen: Fehlt ein Spieler mit eigener Kolonie, steht die Zeit auch beim anderen still, bis beide da sind. Das gilt auch, während jemand lädt oder seine Kolonie gründet. Oben im Bild steht, auf wen gewartet wird. Bauen und Befehle geben geht trotzdem.
- Der Schalter dafür ist beim Starten der Welt im Client und beim Hosten im Spiel, standardmäßig an.

## Neu in v0.2.3

- Neue Kolonien beginnen mit einem frischen Stand der DLCs: eigener Monolith und eigenes Anomaly-Level, eigene Mechanoiden-Bosse und Chip-Analysen, eigene Abklingzeiten.
- Jede neue Kolonie folgt ihrem eigenen Szenario, samt dessen Quests und Ereignissen.
- Gravships: Bei asynchroner Zeit springt die Uhr nach dem Landen nicht mehr. Besucher, die beim Abflug nicht an Bord sind, kehren als Karawane zurück. Wer dem anderen beim Landen zusieht, wird nicht mehr selbst nach dem Landeplatz gefragt.

Die Änderungen für neue Kolonien greifen nur, wenn der zweite Spieler seine Kolonie mit dieser Version gründet.

## Neu in v0.2.2

- „Karte ansehen“ sollte nicht mehr abbrechen.
- Leichen und Shuttles werden mit allen Daten übertragen.
- Siedlungen ohne Namen heißen beim anderen wie die Fraktion.

## Neu seit v0.2.0

- Karte des anderen live ansehen: Siedlung oder Camp auf der Weltkarte anklicken, dann „Karte ansehen“
- Karawanen und Shuttles zum anderen schicken und dort selbst steuern
- Camps sind für den anderen sichtbar, pro Weltfeld gibt es nur noch eine gemeinsame Karte
- „Feindlich“ gilt für beide Seiten: Angriffe sind möglich, Türen des anderen bleiben zu
- Schalter für das Debugmenü beim Starten der Welt

Beide Spieler und der Client brauchen diese Version. Bestehende Testwelten lassen sich weiter starten.

## Noch nicht möglich

- Eigene Ideologie frei zusammenstellen: Der zweite Spieler wählt aus den Vorlagen, dazu Struktur und Stile
- Handelsfenster zwischen Spielern, Waren lassen sich aber verschicken
- Besuche, während der andere offline ist
- Spielstände aufteilen, in denen schon beide Kolonien liegen
