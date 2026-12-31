# RWMP-Client

Externer Client für den Mod-Fork [RWMP-Desyncless](https://github.com/Patrick1916/RWMP-Desyncless) (Branch `separate-colonies`, RimWorld 1.7).

Jeder Spieler berechnet in seinem Spiel nur seine eigene Kolonie. Der Client läuft außerhalb des Spiels und

- verteilt, was die anderen wissen müssen: Siedlungen, Camps, Karawanen, Bedrohungen und verschickte Waren,
- überträgt die Karte eines Spielers live an andere, die gerade zuschauen,
- bringt Karawanen und Shuttles auf die Karte des anderen und leitet dort ihre Befehle weiter,
- speichert die Kolonie jedes Spielers, auch wenn sonst niemand online ist,
- legt vor jedem Start eine Sicherung an und behält die letzten fünf.

**Stand:** Der Client und der Server-Teil sind mit simulierten Spielern getestet, aber noch nicht zusammen mit dem Spiel.

## Herunterladen

Fertige Testversionen von Client und passender Mod liegen unter [Releases](https://github.com/Patrick1916/RWMP-Client/releases).

## Benutzen

1. Im Spiel eine Welt mit **Multifaction** und **Getrennte Kolonien** hosten und speichern.
2. `RWMP-Client.exe` starten. Die Bedienung öffnet sich im Browser und ist nur von diesem PC aus erreichbar.
3. Unter „Neue Welt aus einem Spielstand“ den Spielstand wählen und den Spielernamen angeben, dem die Kolonie darin gehört.
4. Die Welt starten. Alle verbinden sich im Spiel über **Direkt** mit der angezeigten Adresse.

Nur eine Person startet den Client. Über das Internet muss bei ihr der Port (Standard: 30502, UDP) im Router freigegeben sein.

Die Welten liegen unter `%LocalAppData%\RWMP-Client\worlds`, die Sicherungen dort jeweils im Ordner `Backups`. Eine Sicherung stellt man wieder her, indem man bei beendeter Welt den Inhalt von `Saved` durch den Inhalt der Zip-Datei ersetzt.

### Nur gemeinsam spielen

Solange ein Spieler mit eigener Kolonie nicht verbunden ist, noch lädt oder seine Kolonie erst gründet, steht die Zeit bei allen anderen still. Bauen und Befehle geben geht trotzdem. Das lässt sich beim Starten einer Welt abschalten, zum Beispiel wenn jemand nicht mehr mitspielt.

### Spieler verwalten

Solange eine Welt läuft, zeigt der Client alle Fraktionen mit ihren Spielernamen. Dort lässt sich eine Fraktion einem anderen Spielernamen zuordnen. Hat dieser schon eine, werden die beiden getauscht. „Entfernen“ nimmt einen Spieler samt Kolonie aus der Welt. Die Datei der Kolonie bleibt im Ordner der Welt unter `Saved/removed_colonies` liegen.

### Debugmenü

Beim Starten einer Welt lässt sich das Debugmenü für alle Spieler erlauben. Zusätzlich muss im Spiel der Entwicklermodus an sein. Die Einstellung gilt ab dem nächsten Start der Welt.

### Startoptionen

| Option | Bedeutung |
| --- | --- |
| `--start <Welt>` | Startet die Welt sofort |
| `--no-browser` | Öffnet keinen Browser |
| `--ui-port <Port>` | Port der Bedienung (Standard: 30580) |
| `--data <Ordner>` | Ordner für die Welten |
| `--saves <Ordner>` | Ordner mit den Multiplayer-Spielständen |

## Bauen

Benötigt das .NET SDK 10.0.302 oder neuer.

```
git clone --recurse-submodules https://github.com/Patrick1916/RWMP-Client
dotnet test Tests -c Release
dotnet publish Client -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

`mod` ist ein Submodule. Client und Mod müssen dieselbe Protokollversion haben, also nach Änderungen am Netzwerkteil der Mod auch hier aktualisieren.
