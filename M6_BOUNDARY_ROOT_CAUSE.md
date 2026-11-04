# M6-Grenzfehler: Clientwelt zu früh gebunden

> Neuer Nutzer-Livebefund für M7: Außenterrain wird dargestellt, künstliche Randstrahlung entfällt und Außenblockänderungen persistieren. Der weiterhin vorhandene Rejoinclip ist separat in [M7-Spielerpersistenz](M7_PLAYER_PERSISTENCE.md) aufgeklärt. Historische Offline-/Livegrenzen dieses Dokuments bleiben zeitlich eingeordnet.

Ziel: **7 Days to Die V3.4.0 b10**, Linux. Stand 2026-11-03.
Die Ursache der wirkungslosen Clientadapter ist anhand echter Logs und b10-IL aufgeklärt und im Code korrigiert. Ein erfolgreicher Survivalübergang mit dieser Korrektur ist **noch nicht nachgewiesen**. Keine neuen Weltfeatures.

## Tatsächlich untersuchter Livebetrieb

Unveränderte Belege unter `artifacts/integration/`:

- `iwe-m6-ready-client/logs/manual-client-20261103-021850.log`, SHA256 `dcb092497e8cf4bc7185a6b84f50cb5355b0327c64812b5ce179a6e64153f819`.
- `iwe-m6-ready-server/logs/manual-server-20261103-021837.log`, SHA256 `9d01b3c373048a5ffb0cdd05a30adc28de33498b3bc52a56e7b0e48ba7dec1f5`.

Beide Loader laden Standard- und Terrainmod aus ihren jeweiligen isolierten `runtime/Mods`-Verzeichnissen. Beide RuntimeGuards akzeptieren b10 und Quellbuild `ca727a65baca9f125daf7058`; beide melden `M6_ARMED`, nicht M5B. Server und Client verwenden Welt-ID `03db6179-d30c-43dc-8d9d-dde0cb7d50a5` und identische Profilmarker. Der IWE-Handshake gelingt. Das ist kein Nachweis eines erfolgreichen Playable-Kontrollaustauschs.

Aktuell vorhandene Dateien dieser unveränderten alten Roots:

| Datei | Server SHA256 | Client SHA256 |
|---|---|---|
| InfiniteWorld.Bridge.dll | 48ad401a0d07d1074535a18c5bfa988c87d6f4af6e4aad0bcdcd04b7b3d01cf2 | identisch |
| InfiniteWorld.Terrain.Experiment.dll | 69bcd9b240ffe3ca75227c2b14946dd102ad7df529a2207def366dcb918893f1 | c942f4df64bf615de871c2109aeebf0e0faae4ca7c34d40a8e9ba9a0a40306c1 |

Die alten Logs erfassen nicht den DLL-Hash zum Ladezeitpunkt oder Harmony-Patchowner. Die aktuellen Dateihashes dürfen daher nicht rückwirkend als Laufzeitmessung ausgegeben werden. Die neue Instrumentierung schließt diese Lücke.

## Nachgewiesene zeitliche Ursache

| Clientzeit | Vorgang |
|---|---|
| 02:19:34 / 43.477 s | `StartAsClient` |
| 43.496 s | `CLIENT_WORLD_START` durch `GameStartDone` |
| 43.497 s | M6 `Start(GameManager.Instance.World)`; `terrainProviders=0 biomeProviders=0` |
| 43.551 s | Generator-/Versionshandshake bestätigt |
| 02:20:03 / 71.732 s | **Erst jetzt** `createWorld: IWE_World_001` |
| 02:20:13 / 82.259 s | `createWorld() done` |

Der alte Adapter speichert beim frühen Ereignis `owner=world` einmalig. `Update` beendet sich anschließend bei `!Owned(owner)`. Es gibt keinen späteren Bindungspfad. Das gleiche `Owned` verwirft `Percent`, `BoundsUpdate`, `Radiation` und die Playable-Nachrichten. Die native Welt wird erst nach diesem Ereignis asynchron erzeugt: M6 bleibt an der frühen, fehlenden Referenz hängen. Die später mit `GameManager.Instance.World` arbeitende Standardbeobachtung kann trotzdem Chunks erfassen.

Passend dazu gibt es im gesamten Clientlog kein `M6_CLIENT` oder `M6_CLIENT_CONFIRMED`, obwohl native Snapshots Spieler zeigen. Serverinteressen erreichen 49 bereite Chunks; diese ersetzen keine clientseitige Bereitschaft. Die alten Nullzähler beweisen **nicht**, dass Harmony nie aufgerufen wurde: Sie lagen hinter der früh verlassenen Scopeprüfung.

b10-IL-Belege, reproduzierbar mit `bash tools/audit-boundary.sh`:

- `GameManager.StartAsClient(): void`, Token `0x0600911b`: setzt Startflags zurück, sendet `NetPackageRequestToEnterGame`; erzeugt die Welt hier nicht.
- `GameManager/<startGameCo>d__139.MoveNext(): bool`, `0x06009236`: ruft `StartAsClient` bei IL_037a, anschließend `ModEvents.GameStartDone.Invoke` bei IL_041a auf; kein Warten auf `createWorld`.
- `GameManager/<createWorld>d__216.MoveNext(): bool`, `0x06009218`: schreibt die neue `World` bei IL_017b nach `GameManager.m_World`.
- `GameManager.get_World(): World`, `0x06009145`: liest genau dieses Feld.

Diese Methoden werden analysiert, **nicht gepatcht**. Der Reparaturpfad nutzt den bestehenden UnityUpdate-Handler.

## Tatsächliche Gameplaypfade

| b10-Methode / Token | IL / Wirkung | Adapter oder Diagnose |
|---|---|---|
| `EntityPlayerLocal.LateUpdate(): void`, 0x0600274e | IL_012f ruft `WorldBoundsUpdate` | ursprünglicher Aufrufer |
| `EntityPlayerLocal.WorldBoundsUpdate(): void`, 0x06002750 | Grenzprozente; IL_0163 `vp_FPController.AddForce(float,float,float)`; IL_0169 `ttWorldEnd`; IL_017c `GameManager.ShowTooltip` | vorhandener M6-Prefix; jetzt ausführbarer Scope; Aufrufzähler |
| `World.InBoundsForPlayersPercent(Vector3): float`, 0x06005caf | endliche Abmessungen, Randabstand/Prozent | vorhandener M6-Postfix; Originalwert und Ersatzwert getrennt |
| `EntityPlayerLocal.canEntityMove(): bool`, 0x06002749 | native Kollisionsbereitschaft | zusätzliche M6-Lease-/Nachbarprüfung bleibt erhalten |
| `WorldBiomeProviderFromImage.GetRadiationAt(int,int): float`, 0x06005fe0 | endliches Strahlungsbild | vorhandener, profilgebundener M6-Postfix; Originalwert/Ersatzwert protokolliert |
| `EntityPlayerLocal.OnUpdateLive(): void`, 0x06002745 | liest Strahlung und setzt `_biomeradiation` | unverändert; native Buffs verarbeiten den Wert |
| `World.CanPlaceBlockAt(Vector3i,PersistentPlayerData,bool): bool`, 0x06005c8e | IL_001d Grenzprozent; IL_0022 Schwelle 0,5; IL_0029/2a Ablehnung; danach Landclaims | **separate** Platzierungssperre; profitiert vom korrigierten `Percent`, keine pauschale Erlaubnis |
| `Block.CanPlaceBlockAt(WorldBase,Vector3i,BlockValue,bool): bool`, 0x06000674 | Höhe, Trader, Unterwasser/Überlappung | beobachtet, unverändert |
| `BlockToolSelection.ExecuteUseAction(ItemInventoryData,bool,PlayerActionsLocal): bool`, 0x06000d46 | lokale Toolvalidierung | Diagnose des Ergebnisses |
| `BlockToolSelection.PlaceBlock(ItemInventoryData,BlockPlacement/Result,ItemInventoryData,Block,BlockValue): bool`, 0x06000d47 | Ausführung, native Platzierung/RPC | Diagnose; diese Methode allein ist **nicht** die gesamte Vorschauvalidierung |
| `ItemActionPlaceAsBlock.ExecuteAction(ItemActionData,bool): void`, 0x06002fe2 | normale Item-Platzierungsaktion | Aufrufdiagnose; nicht mit Debugtool gleichsetzen |
| `World.SetBlocksRPC(List<BlockChangeInfo>): void`, 0x06005c47 | native Änderungsanforderung | Position/Anzahl der Änderungen |
| `NetPackageSetBlock.ProcessPackage(World,GameManager): void`, 0x06003d91 | Senderprüfung/Dispatch | aufgerufener Transportpfad, keine neue Autorität |
| `GameManager.ChangeBlocks(PlatformUserIdentifierAbs,List<BlockChangeInfo>): void`, 0x0600914e | native Mutation | Rückkehr aus Originalkörper und betroffene Position; **kein** automatischer Persistenznachweis |
| `EntityPlayer.CheckPosition(): void`, 0x060026c8 | u.a. Fallen unter Welt / sichere Rückposition | Positionsdelta, keine geänderte Entscheidung |
| `NetPackageEntityPosAndRot.ProcessPackage(World,GameManager): void`, 0x06003b90 | Senderprüfung/native Positionsübernahme | Aufrufbeobachtung, keine unterstellte WorldBounds-Korrektur |

Lokalisierung: `Data/Config/Localization.csv`, Schlüssel `ttWorldEnd`, Englisch `End of the world.`, Deutsch `Das Ende der Welt.`. Der Fußspielerpfad erzeugt sowohl Kraft als auch Warnung; es handelt sich nicht um eine bloße UI-Meldung. `EntityVehicle.CheckForOutOfWorld(): void`, `0x0600290d`, benutzt denselben Schlüssel in einem separaten Fahrzeugpfad. Dieser Auftrag erweitert keine Fahrzeugvirtualisierung; die Erstabnahme erfolgt zu Fuß.

`buffs.xml` verwendet `_biomeradiation` für `buffRadiation03` einschließlich Gesundheitsschaden. Buffs und andere Schadensquellen werden nicht abgeschaltet. Auch `Entity.CheckPosition` (NaN/Infinity), Teleport-/Respawn- und Fahrzeugprüfungen bleiben erhalten. Nicht jede Positionskorrektur stammt vom künstlichen Kartenrand.

Die konkrete Ablehnung eines **echten Spielerplatzierungsversuchs** wurde in den alten Logs nicht erfasst. Die endliche Sperre im Engine-IL ist nachgewiesen; die neuen getrennten Beobachter müssen zeigen, ob darüber hinaus eine andere Validierung ablehnt. Offline-Block-RPC-Erfolge beweisen dies nicht.

## Korrektur und Sicherheitsumfang

Client-Start speichert keine frühe Worldreferenz mehr. UnityUpdate bindet die spätere World genau einmal, wenn native ChunkCache, weltgebundene Terrainquelle und validierter Handshake mit exakter Welt-ID vorhanden sind. Erst danach laufen `Owned`, Kontrollnachrichten und Grenzadapter. Ein anderer Weltzeiger wird nicht stillschweigend übernommen. World-Ende löscht Bindung, Lease und Kontrollinbox; Reconnect beginnt erneut geschlossen.

Dies ersetzt keine endliche Prüfung pauschal: Der vorhandene allgemeine M6-Adapter bleibt auf seine markierte IWE-Welt, b10-Hash/Token/IL, native Koordinatenabbildung, Clientlease, Chunknachbarn und Kollisionsbereitschaft beschränkt. Vanilla und deaktivierte Experimente bleiben unverändert. Keine festen Korridore, keine WorldBounds-Vergrößerung, keine Unterdrückung des Tooltiptexts als Reparatur.

## Diagnosemodus und reale Abnahme

```bash
# Neue Pakete bauen; danach frische Roots, alte Belege nicht überschreiben.
bash tools/build-mods.sh
bash tools/build-terrain-experiment.sh
bash tools/build-world-bootstrap.sh
bash tools/run-boundary-diagnostics.sh prepare iwe-boundary-fix-20261103
# Jeweils eigenes Terminal, außerhalb eingeschränkter Netzwerk-/Grafikumgebungen:
bash tools/run-boundary-diagnostics.sh server iwe-boundary-fix-20261103
bash tools/run-boundary-diagnostics.sh client iwe-boundary-fix-20261103
bash tools/run-boundary-diagnostics.sh dashboard iwe-boundary-fix-20261103
# Nach dem Test:
bash tools/run-boundary-diagnostics.sh validate iwe-boundary-fix-20261103
```

Der Wrapper setzt ausdrücklich `IWE_BOUNDARY_DIAGNOSTICS=1`, verwendet den Vulkan-Client und getrennte markierte M6-Roots; EAC bleibt deaktiviert. Die Serverinstallation und die b9-Referenz werden nicht beschrieben. Ein neuer Präfix ist zwingend, falls der angegebene bereits existiert. Beide erforderlichen Modpakete je Rolle werden installiert und gehasht geprüft.

Erwartete Kette: `PROFILE_ACCEPTED` → `BOUNDARY_BINARY` / `BOUNDARY_MODINFO` / `BOUNDARY_CONTEXT` → `BOUNDARY_PATCH guard=verified` → `M6_WORLD_START binding=deferred` → `HANDSHAKE_SERVER_VALIDATED` → `COHERENT_HEIGHT_BOUND` → `M6_WORLD_BOUND` → `M6_CLIENT_CONFIRMED`. Diagnose `update` trennt owner/current/same/cache/terrainBound/validated/worldMatch/offer sowie empfangene, verworfene, wartende und zugestellte Kontrollnachrichten.

Die Felder `validated`, `worldMatch` und `offer` der `update`-Zeile beschreiben die Clientseite; auf dem Server sind diese Clientfelder erwartungsgemäß falsch. Dort sind `owned`, Kontrollnachrichtenzähler und die separaten Peer-Handshakemeldungen maßgeblich.

Maximal 32 Zähler, Ausgabe je Schlüssel höchstens alle 2 Sekunden; Zähler steigen auch bei unterdrückten Ausgaben. Keine Tokens/Lease-Geheimnisse, Passwörter oder Plattform-IDs. Beobachter ändern keine Argumente, Ergebnisse oder Ablaufentscheidungen. Methodenbesitz wird aus Harmony.GetPatchInfo für Prefix/Postfix/Transpiler gelesen, die erwartete Installation geprüft. Die Client-/Serverrolle steht in jeder Zeile. `bounds-update originalRuns=False` beweist die ausgeführte Ersetzung; `percent native=… result=… owned=True` unterscheidet nativen Grenzwert von M6-Ergebnis. Fehlende Ausgabe ist kein Erfolgsbeweis.

Survival zu Fuß, **ohne Godmode**: X=2000, Grenze um +2048, X=2050 und X=2300 bei Z≈0, danach negative X- und Z-Seite. An jeder Stelle stehen, springen/landen, Standardbaublock platzieren und abbauen. Uhrzeit und Koordinaten notieren. Bei Ablehnung Client `world-placement`, `block-placement`, Item-/Toolaktion und `World.SetBlocksRPC` mit Server `NetPackageSetBlock.ProcessPackage` und `GameManager.ChangeBlocks` vergleichen. RPCs können auch Abbau/Updates enthalten; aus einem Zähler allein lässt sich keine konkrete Benutzeraktion beweisen.

Für Persistenz eine zusätzliche Markierung stehen lassen, normalen Shutdown, vollständigen Serverneustart und Reconnect durchführen; Markierung erneut prüfen. Rückweg und zweiten Spieler prüfen. Keine Teleport-/Godmodeprobe als Survivalnachweis zählen. Der Validator prüft nur Instrumentierungs-/Identitätsbelege und gibt ausdrücklich `survivalAcceptance: false` aus.

## Noch offene Ergebnisse

Die Reparatur beseitigt den nachgewiesenen Lifecyclefehler. Ob danach zusätzliche Ablehnungen im echten Multiplayer sichtbar werden, muss die neue Abnahme zeigen. Es wird weder ein erfolgreicher Survivalübergang noch eine unbegrenzte Welt behauptet. Die bisherigen nativen Offline-Persistenztests bleiben davon getrennt.

## Lokal ausgeführte Prüfungen dieser Reparatur

Quellbuild **`70fdbacad1a9131a54ae7506`**. Frisch installierte, startbereite Roots:
`artifacts/integration/iwe-boundary-fix-20261103-server` und `…-client`.
Die alten `iwe-m6-ready-*`-Verzeichnisse bleiben als Fehlerbeleg erhalten.

- Alle bisherigen Regressionen erfolgreich: Core 3291, M5B-Authority 50, M6-Modell 69, Hosting/Codec 33, NativeRegionLink 2547, Generation 383, Coherent-Daten 55596, Versions-/Handshakevertrag 19, Bootstrap 1538 Assertions; Admin-/Dashboard-/Auth-/CSRF-/HMAC- und übrige Pythonprüfungen ebenfalls erfolgreich.
- Neue verzögerte Bindung: 11 Assertions für frühes Nullereignis, spätere Bindung, Welt-/Profilvoraussetzungen, fehlende Daten, Fremdwelt und Reconnect. Simulierter Lifecycle, keine echte Netzwerkbestätigung.
- `bash tools/test-boundary.sh`: 13 Prüfungen des **kompilierten Client-IL** und sechs Parser-/Evidenztests. Derselbe IL-Test lehnt die tatsächlich im fehlerhaften Livebetrieb installierte alte Client-DLL ab; die neue DLL besteht. Dies erkennt insbesondere falsche Client-Compilerbedingungen und die Rückkehr vor dem Bindungsversuch.
- Reale native Prozesse: `bootstrap-first`, `m6-first`, `m6-restart`, jeweils Exit 0, keine IWE-Fehler. Native RPC-/Mutationsdiagnosen tatsächlich ausgeführt; Markierungen und Tile Entities bei Chunks `(0,0)`, `(128,0)`, `(384,192)`, `(-384,-192)` nach vollem Prozessneustart wiederhergestellt. SQLite Integrität `ok`, Laufzähler nach Neustart 3.
- Echter Linux-Client headless: beide Mods geladen; sämtliche clientseitigen Boundary-/Diagnosepatches einschließlich Tooltip/AddForce und Platzierung mit Owner/Token/Guard verifiziert; Exit 0. 289 LOD-Datensamples, keine Vanilla-Innenhöhen. **Kein Weltbeitritt, keine grafische LOD- oder Gameplayprüfung.**
- Alle vier Pakete und beide installierten Rollen mit Manifest-/SHA256-Prüfung bestätigt. b9-Assemblyhash unverändert `36d6f6e85b9a53bb0f84951106beed9201bee26e10fff6cb37da4707e32cfb43`.
- Sandbox erneut direkt geprüft: lokaler Socket bereits bei Erstellung/Bindung verweigert (`Operation not permitted`), `/dev/dri` fehlt. Multiplayer und Vulkan wurden hier nicht ausgeführt.

Die reale Clientausführung von `M6_WORLD_BOUND`, `M6_CLIENT_CONFIRMED`, Grenzersetzung und Spielerplatzierung bleibt somit offen. Startup-Patchinventar und native Offline-RPCs sind dafür kein Ersatz.

Native Dashboard-/Admin-Bridge-Regression ebenfalls bestanden: signierte IPC-Daten passen zum echten Prozess und Root, Rechtevergabe/-entzug an der Offline-Testidentität, Reconnect und Offlinezustand nach Shutdown bestätigt (`logs/boundary-dashboard-bridge.json`). Kein Test an einem verbundenen Spieler. Abschließender SQLite-Laufzähler 4, Integrität weiterhin `ok`.
