#!/usr/bin/env python3
import importlib.util
import json
import pathlib
import tempfile
import unittest
spec = importlib.util.spec_from_file_location('prune', pathlib.Path(__file__).with_name('prune-old-builds.py'))
prune = importlib.util.module_from_spec(spec)
spec.loader.exec_module(prune)
class CleanupTests(unittest.TestCase):
    def test_worlds_registered_runtimes_latest_and_symlinks_are_preserved(self):
        with tempfile.TemporaryDirectory() as temp:
            repo = pathlib.Path(temp)
            def write(name, value):
                path = repo / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(value)
                return path
            write('artifacts/releases/client/latest.json', json.dumps({'source_build':'new'}))
            write('artifacts/dashboard/worlds/world-test.json', json.dumps({'root': str(repo / 'artifacts/integration/registered')}))
            for name in ('old', 'registered', 'new'):
                write(f'artifacts/integration/{name}/runtime/UnityPlayer.so', 'binary')
                write(f'artifacts/integration/{name}/runtime/Data/Worlds/world/map.dll', 'world')
                write(f'artifacts/integration/{name}/userdata/Saves/player.dll', 'save')
                write(f'artifacts/integration/{name}/runtime/Mods/InfiniteWorldEngine/IWE.Package.json', json.dumps({'modBuild': 'new' if name == 'new' else 'old'}))
            outside = write('outside.dll', 'protected')
            (repo / 'artifacts/integration/old/runtime/link.dll').symlink_to(outside)
            latest, paths = prune.plan(repo)
            self.assertEqual(latest, 'new')
            self.assertEqual(paths, [repo / 'artifacts/integration/old/runtime/UnityPlayer.so'])
if __name__ == '__main__':
    unittest.main()
