# Roadmap – Ziel V3.4.0 b9

## Erreicht

1. **Core-Meilenstein:** unveränderte Koordinaten-/Regions-/Event-/SQLite-Implementierung; 11 Testgruppen, 3291 Assertions.
2. **Phase 2, lokaler Integrationskern:** echte Dedicated-Server-Assemblies analysiert und mit dem Client verglichen; installierbare getrennte Pakete; Hash-/Rollenprüfung; native Mod-Events; lesende Weltanbindung; World Manager und SQLite im echten Offline-Server; kontrollierter Shutdown und Wiederherstellung über echte Prozessneustarts. Client-Mod im echten Headless-Prozess geladen und heruntergefahren. Keine IWE-Harmony-Patches.

## Vor vollständigem Abschluss von Phase 2 offen

- Normaler Serverstart mit funktionierenden Sockets/Plattform-Backends und Vergleich zur Vanilla-Baseline außerhalb der Sandbox.
- Echter Clientbeitritt, Versionspakete in beiden Richtungen, falsche/fehlende Mods, Timeout, Disconnect und erneuter Beitritt.
- Native Chunks und Spieler in nichtleeren Beobachtungen; Ladung/Entladung und originale Spielmechaniken regressionsprüfen.
- Linux-Client mit GPU/Display und Vulkan; Rendering und Navigation. EAC und Windows separat untersuchen.
- Optionaler allgemeiner Manager-Drain für weitere Modul-Leases, laufende Flushes/Autosave und dokumentierte Backup-/Restore-Verfahren.

Die erfolgreichen Offline-Läufe und der Headless-Clienttest reichen für eine vollständige Multiplayer-/Rendering-Abnahme nicht aus. Meilenstein 2 bleibt deshalb insgesamt offen.

## Danach

3. **Generierung:** RWG-Eignung experimentell prüfen, keine Abschnittsunterstützung voraussetzen. Erst nachgewiesene Provider-/Dateipipeline, dann Terrain-/Biomkontinuität, Gewässer, Straßen und POIs.
4. **Multiplayer-Weltverwaltung:** zwei entfernte Spieler, gemeinsame Regionen, authoritative Änderungen, Wiederverbindung, Paketverlust und Crash/Restore. Ein frühes Versions-/Weltaktivierungs-Gate gesondert verifizieren.
5. **Skalierung:** 16K vor 32K; RAM, Tickzeit, Generierung, DB, Mesh-/Physiklast und Bandbreite messen. Int64 im Core ist weiterhin kein Beleg für unbegrenzte native Simulationskoordinaten.

Nach wesentlichen Änderungen kompilieren, relevante Tests ausführen und Ergebnisse mit ihren Grenzen dokumentieren. Keine Freigabe ausschließlich aufgrund vorhandener Interfaces oder kompilierbarer Patches.


## Meilenstein 3 – aktueller Arbeitsstand

Übernommen und gegengeprüft: reale Multiplayerlogs des bisherigen Builds. Neu umgesetzt: Chunk-/Spielerwerte -> IWE-Regionsinteressen mit geschützten Leases, abgetasteten Übergangsereignissen, begrenzter Hintergrundarbeit und Shutdown-Drain. Native Datentypen und mehrere voneinander unabhängige Grenzen wurden untersucht. Zwei persistent gespeicherte Höhen-Fixtures teilen eine deterministische Kante bei X=3072; sie sind kein natives Terrain.

Als Nächstes außerhalb der Sandbox: neue Pakete im Multiplayer regressionsprüfen, positive Regionswechsel innerhalb der bestehenden Karte, negative Versionsantwort, Wiederverbindung und konkrete native Blockpersistenz. Vulkan separat von OpenGL abnehmen. Danach eine vollständige, endliche Testwelt-Dateipipeline und Terrain-/Biome-/POI-/Map-/Physik-/Netzpfade für echte Außenchunks nachweisen. Keine pauschale Grenzaufhebung vor Bereitstellung gültiger Daten.

Der reale Übergang über eine ursprüngliche native Weltgrenze bleibt offen. Details und Tests in MILESTONE_3_VALIDATION.md; kein Abschluss allein wegen des isolierten Höhenfeldtests.

## Dedicated Server Management Dashboard – V3.4.0 b9

- Implementiert: separater lokaler Webprozess, authentifizierte API, native Snapshot-/Command-Bridge, Spieler-/Regions-/Chunkansichten, relative Int64-Karte, begrenzte Metrikhistorie, IWE-Logviewer, Diagnoseexport, native Rechteänderung und Kick-Anforderung.
- Automatisch geprüft: HMAC/Queue/Thread-Dispatch, API/Auth/CSRF/Host, Int64, Parallelität, Offline/Reconnect, Simulationstrennung. Native Offline-Rechtevergabe und -entfernung inklusive XML-Speicherung über echten Server nachgewiesen.
- Noch offen: Browserabnahme über echte HTTP-Sockets, verbundene Spieler im neuen Dashboard, effektiver Online-Rechteentzug/Crossplattform-/Gruppenfälle, echter Kick und fortlaufender Spielbetrieb während Dashboardausfall. Abnahmeplan in DASHBOARD.md.
- Ban/Unban/Teleport bleiben sichtbar deaktiviert. Keine zusätzlichen Weltgrenzen oder nativen Terrainchunks durch das Dashboard. Keine gemessene Performanceverbesserung behauptet.
- Der Dashboard-Meilenstein ist **teilweise umgesetzt, nicht vollständig abgenommen**.

## Meilenstein 3B/4 – RWG / natives Terrain

- Originale 6144er-RWG-Welt mit festem Seed generiert, gestartet, gespeichert und erneut gestartet: offline nachgewiesen.
- Deterministische Planungsinterfaces, überregionale Geisterkanten, reservierte Featurekorridore, priorisierte/budgetierte Schedulerfassade, separate Leases und SQLite-Reopen: 383 neue Assertions.
- Optionaler nativer Befüllungsadapter: echte Chunks, native Dichten/Blöcke/Höhen, native Dekoration und konkrete `.7rg`-Mutation über Prozessneustart nachgewiesen. Standardmäßig nicht installiert/aktiv.
- Offen: A = neuer RWG-Multiplayerlauf; B = Clientübertragung/Rendering/Kollision; C = echter Spielerübergang über X=512 und gemeinsame Persistenz. Kein Stufenabschluss aus Offline-Daten abgeleitet.
- Nächster technischer Schritt: Live-Abnahme, danach konsistente native Höhen-/Normal-/Reset-/Clientmap-Abhängigkeiten und Integration der Plan-Queue. Keine bloße Vergrößerung erlaubter Spielerpositionen, kein unbelegtes abschnittsweises RWG.
