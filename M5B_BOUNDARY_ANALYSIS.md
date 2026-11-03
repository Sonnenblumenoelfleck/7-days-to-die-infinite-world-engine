# M5B – Strahlung, Pushback und Positionskorrekturen

Ziel ausschließlich V3.4.0 b10; Untersuchung 2026-11-03 anhand beider installierter Assemblies. Server SHA256 `00a962dbbb5ef1bb454368322221f9eb4148dc2d548ed2b77244f9bda5ecc167`, Client `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2`. Reproduktion: `bash tools/analyze-playable.sh`, IL unter `artifacts/analysis/m5b/`. Die vorherigen M5-Befunde bleiben in WORLD_BOUNDARY_ANALYSIS_B10.md.

## Getrennte Mechanismen

| Methode | b10-Token | Tatsächlicher Pfad / Behandlung |
|---|---|---|
| `EntityPlayerLocal.WorldBoundsUpdate(): void` | `0x06002750` | In `LateUpdate` aufgerufen. Holt für Spielerposition und Blickpunkt `World.InBoundsForPlayersPercent`; bei Grenzverletzung folgt `vp_FPController.AddForce` Richtung Weltinneres sowie Tooltip `ttWorldEnd`. **Clientseitige Rückstellkraft**, keine Serverteleportation. Diese Methode wird nicht übersprungen. |
| `World.InBoundsForPlayersPercent(Vector3): float` | `0x06005caf` | Abstände zu GetWorldExtent mit 50/80-Blöcke-Regel, Achsenminimum. Bei 4096: Abnahme ab ±1918, null bei ±1998. Ein gezielter Postfix liefert nur in bestätigten IWE-Korridorpositionen 1. Andere Verbraucher sind Block-/Landclaim-Platzierung, Angriffe und Explosionen. |
| `World.IsPositionInBounds(Vector3): bool` | `0x06005cae` | Reguläre Welt: 90 Randabzug, Navezgane-Sonderfall. Nur bestätigte Korridorpositionen werden zusätzlich gültig. Sonstige Welt-, Spawn- und Questgrenzen werden nicht pauschal ersetzt. |
| `EntityPlayerLocal.OnUpdateLive(): void` | `0x06002745` | Etwa alle fünf Sekunden `IBiomeProvider.GetRadiationAt((int)x,(int)z)` → `Buffs.SetCustomVar("_biomeradiation",...)`. Getrennt von Rückstellkraft. |
| `WorldBiomeProviderFromImage.GetRadiationAt(int,int): float` | `0x06005fe0` | Liest endliche Strahlungskarte mit abgeflachtem Index; außerhalb ist Zeilenalias möglich. Gezielter Postfix ersetzt ausschließlich den nachweislich synthetischen IWE-Randwert für freigegebene Positionen. Kein Buff- oder allgemeiner Schadenspatch. |
| `World.IsChunkAreaCollidersLoaded(int,int): bool` | `0x06005c36` | Parameter sind **Blockkoordinaten**; prüft Chunks an X/Z±8 auf `Chunk.IsCollisionMeshGenerated`. Wird als zusätzliche native Clientprüfung benutzt. |
| `ChunkManager.doCopyChunksToUnity(): bool` | `0x06005635` | Erst nach EndCopyMeshLayer und passendem Cacheobjekt wird `IsCollisionMeshGenerated=true` gesetzt (IL 0x00d4). Auch `EntityPlayerLocal.canEntityMove` benutzt dieses Flag. Nachladen/Remesh bleibt der Originalengine überlassen. |
| `Entity.CheckPosition(): void` | `0x06001ebb` | Korrigiert NaN/Infinity anhand letzter gültiger Werte. Bleibt unverändert. |
| `EntityPlayer.CheckPosition(): void` | `0x060026c8` | Serverpfad, nicht Flymode, gespawnter Spieler und Y<0: Fallthrough-Rettung mit `GetFallingSavePosition`, ggf. `NetPackageTeleportPlayer`. Keine X/Z-Weltgrenzenprüfung in dieser Methode. **Bleibt unverändert.** |
| `NetPackageEntityPosAndRot.ProcessPackage(World,GameManager): void` | `0x06003b90` | ValidEntityIdForSender, Setzen serverPos, SetPosAndRotFromNetwork/SetPosAndQRotFromNetwork. Keine direkte WorldBounds-Prüfung in diesem Paketpfad. Senderprüfung und Positionsserialisierung bleiben unverändert. |
| `Entity.SetPosAndRotFromNetwork(Vector3,Vector3,int)` / QRot | `0x06001ec8/1ec9` | Bestehende Positionsinterpolation; keine neue globale Koordinatenübersetzung. Unverändert. |
| `EntityVehicle.CheckForOutOfWorld/CheckPosition` | `0x0600290d/2910` | Eigene Kollisions-/Rettungspfade; nicht geändert. Erste Abnahme ausdrücklich zu Fuß. |

Dies ist keine vollständige Prüfung sämtlicher Anti-Cheat-, Quest-, Teleport- und Fahrzeugpfade. Es wird keine pauschale Behauptung aufgestellt, dass andere Positionskorrekturen unmöglich seien. Diese müssen im Live-Log getrennt von der lokalen Randkraft bewertet werden.

## Strahlungs-Konfiguration

Server und Client `Data/Config/buffs.xml`: SHA256 `5fa4b264fa55d86a23c1228880feb79dc39fa39dc564489745b6d953b51e1929`. Bei `_biomeradiation > 2.5` und ohne `god` wird `buffRadiation03` hinzugefügt. Dieser Buff verursacht steigenden HealthChangeOT und Bild-/Soundeffekte; bei `_biomeradiation < 2.5` entfernt er sich im normalen Buffupdate. `buffRadiationPool` und andere Strahlungs-/Schadensquellen bleiben unangetastet. Es wird keine Konfigurationsdatei verändert.

Die Freigabe verlangt die exakte Bootstrap-`radiation.png` mit SHA256 `b044152915ed6e34cd342174a7d462451ea9089d252ea369c566dfa50ba27ffe`: ein synthetischer Rand, keine Gameplaykarte. Abweichende Datei deaktiviert das Experiment durch Initialisierungsfehler. Laufzeitmanipulationen derselben Karte durch andere Mods sind nicht unterstützt. Bereits aktive Randbuffs verschwinden über den nativen CVar-/Buffzyklus; das kann etwa sechs Sekunden dauern. Keine pauschale Buffentfernung.

## Drei zusätzliche geprüfte Patchziele

Die beiden b10-Manifeste enthalten jetzt getrennte Token-/Signatur-/IL-Hashes für `InBoundsForPlayersPercent`, `IsPositionInBounds`, `GetRadiationAt`. Server und Client besitzen bei den ersten beiden unterschiedliche IL-Hashes; sie werden nicht gleichgesetzt. RuntimeGuard bleibt vor jedem Patch aktiv. b9 erhält keine Freigabe für diese Ziele. Alle Patches sind an `.iwe-playable`, explizite Aktivierung, eigenständige Weltidentität und individuelle Bereitschaft gebunden.
