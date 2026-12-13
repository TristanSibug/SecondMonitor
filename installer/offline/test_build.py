import hashlib
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import zipfile

import build


class OfflineTests(unittest.TestCase):
    def test_bad_cache_is_rejected_without_using_network(self):
        with tempfile.TemporaryDirectory() as temp, patch.object(build.subprocess, "run") as run:
            folder = Path(temp)
            (folder / "SecondMonitor.apk").write_bytes(b"invalid")
            with self.assertRaisesRegex(ValueError, "checksum mismatch"):
                build.fetch(folder, True)
            run.assert_not_called()

    def test_missing_cache_is_not_downloaded_implicitly(self):
        with tempfile.TemporaryDirectory() as temp, patch.object(build.subprocess, "run") as run:
            with self.assertRaisesRegex(ValueError, "Missing"):
                build.fetch(Path(temp), False)
            run.assert_not_called()

    def test_missing_components_fail_even_with_consistent_manifest(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "partial.zip"
            with zipfile.ZipFile(path, "w") as archive:
                archive.writestr("SecondMonitor.exe", b"data")
                archive.writestr("SHA256SUMS.txt", hashlib.sha256(b"data").hexdigest() + "  SecondMonitor.exe\n")
            with self.assertRaisesRegex(ValueError, "Missing files"):
                build.verify(path)


if __name__ == "__main__":
    unittest.main()
