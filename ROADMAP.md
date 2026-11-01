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
