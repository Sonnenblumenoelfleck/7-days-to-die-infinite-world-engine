# M8D – Straßenplanung: nächste Phase

`roads=disabled`. Es sind keine M8-Straßen, Brücken oder befahrbaren Wege implementiert. Die vorhandenen alten Featureflags reservieren Rasterstreifen und sind kein Straßennetz.

Erforderliche Reihenfolge: versionierte Siedlungs-/Verbindungsknoten und hydrologische Querungskandidaten → deterministische Nachbarport-Verträge → hierarchische A*/Dijkstra-Routen mit Gefälle-, Wasser- und Baukosten → Fahrbahnprofil und tragfähiger Unterbau → native Materialien → überprüfte Brücken/Anschlüsse. Lokale Routen müssen dieselben kanonisch geordneten Endpunkte verwenden, damit Generierungsreihenfolge und Seiten einer Planungszelle dasselbe Ergebnis liefern.

Ein endloses Raster gerader Linien oder nachträgliches Überschütten von Flüssen wäre keine Erfüllung. Solange Hydrologie und native Wasserfreigabe offen sind, wird keine echte Brückenfunktion behauptet. Steigungsgrenzen, Erreichbarkeit, Native-Kollision, Fahrzeugbefahrbarkeit und Persistenz benötigen gesonderte Tests. Bestehende native Chunks erhalten keine nachträglichen Straßen.
