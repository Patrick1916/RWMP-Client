# RWMP-Client

Externer Client für den Mod-Fork [RWMP-Desyncless](https://github.com/Patrick1916/RWMP-Desyncless) (Branch `separate-colonies`, RimWorld 1.7).

Jeder Spieler berechnet in seinem Spiel nur seine eigene Kolonie. Der Client läuft außerhalb des Spiels und

- verteilt, was die anderen wissen müssen: Siedlungen, Karawanen, Bedrohungen und verschickte Waren,
- speichert die Kolonie jedes Spielers, auch wenn sonst niemand online ist,
- legt vor jedem Start eine Sicherung an und behält die letzten fünf.

**Stand:** Der Client und der Server-Teil sind mit simulierten Spielern getestet, aber noch nicht zusammen mit dem Spiel.

## Herunterladen

Jeder Stand wird auf GitHub gebaut. Unter [Actions](https://github.com/Patrick1916/RWMP-Client/actions/workflows/build.yml?query=branch%3Amain+is%3Asuccess) den obersten Lauf öffnen und unten bei „Artifacts“ beides laden (dafür muss man bei GitHub angemeldet sein):

- `RWMP-Client-win-x64`: der Client. Entpacken und `RWMP-Client.exe` starten.
- `RWMP-Desyncless-1.7`: die passende Mod. Den Ordner `RWMP-Desyncless` in den `Mods`-Ordner von RimWorld entpacken.

## Benutzen

1. Im Spiel eine Welt mit **Multifaction** und **Getrennte Kolonien** hosten und speichern.
2. `RWMP-Client.exe` starten. Die Bedienung öffnet sich im Browser und ist nur von diesem PC aus erreichbar.
3. Unter „Neue Welt aus einem Spielstand“ den Spielstand wählen und den Spielernamen angeben, dem die Kolonie darin gehört.
4. Die Welt starten. Alle verbinden sich im Spiel über **Direkt** mit der angezeigten Adresse.

Nur eine Person startet den Client. Über das Internet muss bei ihr der Port (Standard: 30502, UDP) im Router freigegeben sein.

Die Welten liegen unter `%LocalAppData%\RWMP-Client\worlds`, die Sicherungen dort jeweils im Ordner `Backups`. Eine Sicherung stellt man wieder her, indem man bei beendeter Welt den Inhalt von `Saved` durch den Inhalt der Zip-Datei ersetzt.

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
