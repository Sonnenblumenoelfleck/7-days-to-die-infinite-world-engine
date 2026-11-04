# M8 – Erweiterte Weltgenerierung / V3.4.0 b10

Implementierter erster Schritt: **M8A `advanced-materials-v1`**, ein versionierter Klima-/Material-/Geologiekern über der unveränderten coherent-v2-Höhenquelle. M8B–E sind nicht als fertig implementiert oder spielbar ausgewiesen. Nutzerbestätigungen aus M7 (Außenterrain, Rejoin, Zombies und prozedurale Fernsicht) sind der Ausgangsstand, keine neuen Sandbox-Grafiknachweise.

## Gemeinsame Daten und Reihenfolge

Aktuell: gesperrte Welt-ID/Seed → coherent-v2-Höhen/Klima → M8-Klimamischung → Hang-/Bodensäulen → geologische Erzintervalle → originale native Chunkpipeline → M8-Materialentscheidung im verifizierten Dichtefüllpfad → originale Dekoration/Mesh/Netzwerk/Persistenz. Hydrologie, Straßen und POI-Platzierungspläne sind explizit deaktiviert. Es gibt keine zufällige nachträgliche Fluss-/Straßenkorrektur.

`AdvancedWorldGenerator` ist reines C# im vorhandenen Generation-Projekt. Es verwendet globale Int64-Koordinaten, Floor-Division, getrennte Noise-/Hashkanäle und globale 128er-Geologiezellen. Es besitzt keinen Zustand pro Generierungsreihenfolge, keine Unity-Objekte, keine globale Höhenkarte und keine native Chunkerzeugung für Fernsicht. Der Adapter verwendet einen Thread-lokalen Säulencache innerhalb der vorhandenen nativen Generatorjobs; keine neuen unbeschränkten Hintergrundqueues.

## Version und Bestandschutz

M8 benötigt gleichzeitig `IWE_ADVANCED_WORLD=1`, den eigenständigen b10-M6-Modus und `.iwe-advanced-profile` im Root **und** im selbst erzeugten Weltverzeichnis. Ohne Marker/Flagübereinstimmung wird kontrolliert abgebrochen. Standardmäßig bleibt M8 aus.

Das kanonische Profil enthält Version, Seed, coherent-Basisfingerprint, Implementierungshash, Planformat und ausdrücklich deaktivierte Folgephasen. Sein SHA256 ist die M8-Generatoridentität im bestehenden Client-/Serverhandshake. Der Implementierungshash umfasst Materialkern, nativen Adapter, Coherent-Integrationspfad und Bootstrapwriter. Ein Saved-Lock bindet die vollständige Version an die Welt-UUID. Bei `.7rg`-/SQLite-Bestand ohne passenden M8-Lock wird keine Aktivierung nachträglich erlaubt. Es gibt keine Migration vorhandener M7-Spielstände.

Das bestehende Weltformat und die vorhandenen coherent-v2-Identitäten werden nicht umgedeutet: M8 ergänzt einen separat gesperrten zusammengesetzten Generator. Höhe/DTM bleiben aus coherent-v2; native Biome und Bootstrap-Biomraster stammen für M8 aus demselben neuen Klimakern. Index 3 bedeutet im neuen M8-Modus **Wasteland**, während der deaktivierte M7-Pfad unverändert Burnt Forest benutzt. Keine globalen Biome-/Blockdefinitionen werden geändert.

## Weitere Phasen

1. M8A native Schichten und Bestandschutz abnehmen.
2. M8B originale Dekorationswege, Nachbarn und Platzierungsfreigaben auswerten; erst dann eigene ergänzende Platzierungen.
3. M8C global eindeutige hydrologische Knoten/Portverträge, gerichtete Entwässerung und gemeinsame Talformung entwickeln; native Fluidgrenzen ersetzen, bevor Außenwasser spielbar genannt wird.
4. M8D Graphverbindungen auf derselben Hydrologie planen, danach Straßenprofil/Terrainformung und Brücken.
5. M8E persistente Siedlungs-/Parzellen-/Prefabpläne mit Original-Sleeper-/Loot-/Quest-/Traderregistrierung.

Diese Reihenfolge vermeidet, dass spätere Features bereits gespeicherte Chunks oder andere Planungsentscheidungen überbauen. Bisherige Featureflags des alten Testplaners sind **keine** fertigen Straßen, Flüsse oder Städte.
