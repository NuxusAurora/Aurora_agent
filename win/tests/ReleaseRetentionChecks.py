"""Run on Linux: python3 win/tests/ReleaseRetentionChecks.py."""
import importlib.util
from pathlib import Path
import tempfile
import unittest

module_path = Path(__file__).resolve().parents[1] / 'scripts/server/prune-releases.py'
spec = importlib.util.spec_from_file_location('retention', module_path)
retention = importlib.util.module_from_spec(spec)
spec.loader.exec_module(retention)


class RetentionChecks(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.base = Path(self.temp.name).resolve()
        self.root = self.base / 'versions'
        self.root.mkdir()
        self.proc = self.base / 'proc'
        self.proc.mkdir()
        for version in ('1.0.2', '1.0.3', '1.0.4'):
            (self.root / version).mkdir()
            (self.root / version / 'binary').write_text(version)
        (self.root / 'latest.json').write_text('untouched')

    def run_prune(self, previous='1.0.3'):
        retention.prune(str(self.root), str(self.root / '1.0.4'),
                        str(self.root / previous) if previous else '',
                        str(self.base / 'receipt.json'), r'\d+\.\d+\.\d+',
                        process_root=self.proc)

    def test_retains_current_and_previous(self):
        self.run_prune()
        self.assertEqual({p.name for p in self.root.iterdir()},
                         {'1.0.3', '1.0.4', 'latest.json'})
        self.assertEqual((self.root / '1.0.3/binary').read_text(), '1.0.3')
        self.run_prune()  # Repeated cleanup is harmless.

    def test_first_publication(self):
        self.run_prune('')
        self.assertEqual({p.name for p in self.root.iterdir()}, {'1.0.4', 'latest.json'})

    def test_missing_rollback_refuses_before_deletion(self):
        with self.assertRaises(ValueError):
            self.run_prune('1.0.1')
        self.assertTrue((self.root / '1.0.2').exists())

    def test_symlink_candidate_refuses_before_deletion(self):
        (self.root / '1.0.1').symlink_to(self.base, target_is_directory=True)
        with self.assertRaises(ValueError):
            self.run_prune()
        self.assertTrue((self.root / '1.0.2').exists())

    def test_open_download_refuses_before_deletion(self):
        proc = self.proc / '123'
        (proc / 'fd').mkdir(parents=True)
        (proc / 'maps').write_text('')
        (proc / 'fd/4').symlink_to(self.root / '1.0.2/binary')
        with self.assertRaises(ValueError):
            self.run_prune()
        self.assertTrue((self.root / '1.0.2').exists())

    def test_mapped_library_refuses_before_deletion(self):
        proc = self.proc / '123'
        (proc / 'fd').mkdir(parents=True)
        (proc / 'maps').write_text('0000-1000 r-xp 0 00:00 0 ' +
                                 str(self.root / '1.0.2/binary'))
        with self.assertRaises(ValueError):
            self.run_prune()


if __name__ == '__main__':
    unittest.main()
