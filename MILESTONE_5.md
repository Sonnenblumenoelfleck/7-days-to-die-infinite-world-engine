# Meilenstein 5 – Stand

Zielversion: 7DTD V3.4.0 b10. **Nicht abgeschlossen.**

Implementiert: streng aktivierte endliche Samplinghülle, gemeinsame Außenhöhen/Biome/Dichte/Materialien, begrenzter Außen-LOD-Datencache, Moduslock und Generator-Handshakekennung, nativer Außenchunk-/Rebuild-/Neustartprobe, Dashboardzählung beobachteter Außenchunks und reproduzierbare Startskripte.

Abnahme:

- **M5A teilweise:** isolierte Außenchunks und Neustartpersistenz sind im echten Offline-Server nachgewiesen; eine komplette zusätzliche 512er-Region ist dadurch noch nicht abgenommen.
- **M5B offen:** keine neue spielbare Grenzüberschreitung, kein Strahlungs-/Bounds-Override, keine grafische Außen-LOD-Abnahme.
- **M5C offen:** kein neuer automatischer nativer Spielerscheduler oder Langzeit-/Mehrspielernachweis.

Details: [Grenzen](WORLD_BOUNDARY_ANALYSIS_B10.md), [Architektur](WORLD_EXPANSION_ARCHITECTURE.md), [Testprotokoll](WORLD_EXPANSION_VALIDATION.md).


## M5B – serverautorisierter Testkorridor (2026-11-03)

Die gezielte Grenz-/Strahlungsanbindung ist jetzt implementiert, aber im Survival-Multiplayer noch nicht abgenommen. Sie verlangt einen ausdrücklich aktivierten, separat gesperrten Korridormodus und echte native Bereitschaft plus individuelle Clientbestätigung. Ready ist keine Freigabe einer ganzen 512er-Region. Frühere Aussagen über unveränderte Grenzprüfungen gelten weiter für den normalen M5-Modus ohne `.iwe-playable`.

Details: [Ursachenanalyse](M5B_BOUNDARY_ANALYSIS.md), [Zulassungsarchitektur](M5B_PLAYABLE_AREAS.md), [Installation, Nachweise und Live-Abnahme](M5B_VALIDATION.md). Neue Dashboardwerte stammen aus signierten nativen Logs; `playableExpansionVerified` bleibt bis zur realen Abnahme false.
