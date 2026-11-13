#!/usr/bin/env python3
"""Check proposed decoration palettes against actual installed XML; no placement."""
import os
from pathlib import Path
import re
import xml.etree.ElementTree as ET

client = Path(os.environ["CLIENT_DIR"])
config = client / "Data/Config"
blocks = {node.get("name") for node in ET.parse(config/"blocks.xml").findall(".//block")}
biomes = {node.get("name"):{item.get("blockname") for item in node.iter() if item.get("blockname")}
          for node in ET.parse(config/"biomes.xml").findall(".//biome")}
text = (Path(__file__).resolve().parent.parent/"InfiniteWorld.Generation/DecorationPlanning.cs").read_text()
palettes = [p for p in re.findall(r'new\[\]\{([^}]+)\}', text) if '"' in p]
assert len(palettes) == 8, "expected four canopy and four ground palettes"
count = 0
for index, palette in enumerate(palettes):
    biome = ("pine_forest", "desert", "snow", "wasteland")[index % 4]
    for block in re.findall(r'"([^"]+)"', palette):
        assert block in blocks, "missing native block: " + block
        assert block in biomes[biome], "block absent from original biome: " + biome + "/" + block
        count += 1
print("PASS installed decoration definitions:", count, "palette entries; nativePlacementTested=false")

# Resolve actual b10 inheritance before converting distant assets to native models.
source={node.get("name"):node for node in ET.parse(config/"blocks.xml").findall(".//block")}
def properties(name):
    node=source[name];own={p.get("name"):p.get("value") for p in node.findall("property")}
    parent=properties(own["Extends"]) if own.get("Extends") in source else {}
    parent.update(own);return parent
clones=ET.parse(Path(__file__).resolve().parent.parent/"Packaging/TerrainShared/Config/blocks.xml").findall(".//block")
assert len(clones)>=8
import json
catalog=json.loads((Path(__file__).resolve().parent.parent/"Compatibility/PP10_VEGETATION_CATALOG.json").read_text())
expected={"IWE_"+r["block"] for r in catalog["entries"] if r["category"]=="Tree"}
assert {v.get("name") for v in clones}==expected, "Catalog/native aliases differ"
for node in clones:
    own={p.get("name"):p.get("value") for p in node.findall("property")}
    original=properties(own["Extends"])
    assert original.get("Model"), "Native model clone has no actual model: "+node.get("name")
    assert original.get("IsDistantDecoration")=="true"
    assert own["Shape"]=="ModelEntity" and own["IsDistantDecoration"]=="false"
    dims=list(map(int,original.get("MultiBlockDim","1,1,1").split(",")))
    assert dims[0]==dims[2]==1 and 1<=dims[1]<=32, "unsupported native footprint"
print("PASS catalog native vegetation model/vertical-footprint definitions; graphicsTested=false")

for row in catalog["entries"]:
 assert row["block"] in blocks and row["block"] in biomes[row["biome"]], "Catalog block must be an actual biome decoration"
print("PASS full catalog native biome membership:",len(catalog["entries"]),"entries")
