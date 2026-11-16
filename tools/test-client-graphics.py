#!/usr/bin/env python3
import importlib.util
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

spec = importlib.util.spec_from_file_location('graphics', Path(__file__).with_name('client_graphics.py'))
graphics = importlib.util.module_from_spec(spec)
spec.loader.exec_module(graphics)

class GraphicsTests(unittest.TestCase):
    def test_default_preserves_vulkan_preferences(self):
        self.assertEqual(graphics.renderer_arguments('vulkan', {}), ['-force-vulkan', '-skipintro'])
    def test_opengl_unchanged(self):
        self.assertEqual(graphics.renderer_arguments('opengl', {'IWE_VULKAN_DEVICE_INDEX': 'bad', 'VK_ICD_FILENAMES': '/missing'}), ['-force-glcore'])
    def test_explicit_presentation(self):
        self.assertNotIn('-screen-fullscreen', graphics.renderer_arguments('vulkan', {'IWE_VULKAN_PRESENTATION': 'native'}))
        self.assertEqual(graphics.renderer_arguments('vulkan', {'IWE_VULKAN_PRESENTATION': 'fullscreen'})[-2:], ['-window-mode','borderless'])
        self.assertEqual(graphics.renderer_arguments('opengl', {'IWE_CLIENT_PRESENTATION': 'fullscreen'})[-2:], ['-window-mode', 'borderless'])
    def test_device_is_explicit(self):
        self.assertEqual(graphics.renderer_arguments('vulkan', {'IWE_VULKAN_DEVICE_INDEX': '1'})[-2:], ['-force-device-index', '1'])
    def test_bad_options_fail(self):
        for renderer, env in [('invalid', {}), ('', {}), ('vulkan', {'IWE_VULKAN_PRESENTATION': 'invalid'}), ('vulkan', {'IWE_VULKAN_DEVICE_INDEX': '-1'}), ('vulkan', {'IWE_VULKAN_DEVICE_INDEX': '64'}), ('vulkan', {'IWE_VULKAN_DEVICE_INDEX': '1;anything'})]:
            with self.assertRaises(ValueError): graphics.renderer_arguments(renderer, env)
    def test_missing_icd_is_not_silent(self):
        with self.assertRaises(ValueError): graphics.renderer_arguments('vulkan', {'VK_ICD_FILENAMES': '/missing/driver.json'})
        with tempfile.NamedTemporaryFile() as f:
            self.assertIn('-force-vulkan', graphics.renderer_arguments('vulkan', {'VK_DRIVER_FILES': f.name}))
    def test_saved_display_intent_and_recovery(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            folder = root/'userdata/IWE'
            folder.mkdir(parents=True)
            self.assertEqual(graphics.resolve_presentation(root, 'vulkan', {}), 'native')
            (folder/'DisplaySettings.json').write_text(json.dumps({'version': 1, 'mode': 'fullscreen'}))
            self.assertEqual(graphics.resolve_presentation(root, 'vulkan', {}), 'native')
            (folder/'DisplayTransition.pending').write_text('interrupted transition')
            self.assertEqual(graphics.resolve_presentation(root, 'vulkan', {}), 'native')
            self.assertEqual(graphics.resolve_presentation(root, 'vulkan', {'IWE_CLIENT_PRESENTATION':'borderless'}), 'borderless')
            (folder/'DisplayTransition.pending').rename(folder/'recovered.pending')
            (folder/'DisplaySettings.json').write_text('{broken')
            self.assertEqual(graphics.resolve_presentation(root, 'vulkan', {}), 'native')
    def test_resolution_overrides_are_opt_in(self):
        with self.assertRaises(ValueError):
            graphics.renderer_arguments('vulkan', {'IWE_BENCHMARK_RESOLUTION':'1280x720'})
        args = graphics.renderer_arguments('vulkan', {'IWE_EXPLICIT_BENCHMARK':'1','IWE_BENCHMARK_RESOLUTION':'1280x720'})
        self.assertEqual(args[-4:], ['-screen-width','1280','-screen-height','720'])
        for renderer in ('vulkan','opengl'):
            args = graphics.renderer_arguments(renderer,{})
            self.assertNotIn('-screen-width', args)
            self.assertNotIn('-screen-height', args)
            self.assertNotIn('-screen-fullscreen', args)
    def test_monitor_selection(self):
        self.assertEqual(graphics.renderer_arguments('vulkan', {'IWE_DISPLAY_MONITOR':'2'})[-2:], ['-monitor','2'])
        for value in ['0','-1','two','100']:
            with self.assertRaises(ValueError):graphics.renderer_arguments('vulkan', {'IWE_DISPLAY_MONITOR':value})
    def test_actual_api_requires_log(self):
        self.assertIsNone(graphics.observed_api('requested vulkan'))
        self.assertEqual(graphics.observed_api('Vulkan API version 1.1.0'), 'vulkan')
        self.assertEqual(graphics.observed_api('Renderer: AMD\n Vendor: AMD\n Version: 4.6'), 'opengl')
    def test_direct_advanced_launch_rejected_before_process_creation(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root/'.iwe-test-environment').touch()
            (root/'.iwe-advanced-profile').touch()
            from unittest.mock import patch
            with patch.dict(graphics.os.environ, {}, clear=True):
                with self.assertRaisesRegex(ValueError, 'complete world-profile environment'):
                    graphics.launch(root, 'opengl')
    def test_failed_child_exit_and_report(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root/'runtime').mkdir(); (root/'logs').mkdir()
            # Synthetic child process tests reporting only, never runtime compatibility.
            (root/'.iwe-test-environment').write_text('synthetic subprocess fixture\n')
            exe = root/'runtime/7DaysToDie.x86_64'
            exe.write_text('#!/bin/sh\nexit 7\n');exe.chmod(0o700)
            p = subprocess.run([sys.executable, str(Path(graphics.__file__)), 'launch', str(root), 'opengl'], capture_output=True, text=True)
            self.assertEqual(p.returncode, 7)
            report = json.loads(next((root/'logs').glob('*.launch.json')).read_text())
            self.assertEqual(report['exitCode'], 7)
            self.assertIsNone(report['actual'])
            self.assertFalse(report['visualValidation'])

if __name__ == '__main__': unittest.main()
