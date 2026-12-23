"""Offline install.sh contracts. Run on Linux with Python's unittest."""

import fcntl
import os
from pathlib import Path
import pty
import select
import subprocess
import tarfile
import tempfile
import termios
import unittest
import zipfile


INSTALLER = Path(__file__).resolve().parents[2] / "cli/install.sh"


class InstallTests(unittest.TestCase):
    def setUp(self):
        sandbox = tempfile.TemporaryDirectory()
        self.addCleanup(sandbox.cleanup)
        self.home = Path(sandbox.name)
        self.tools = self.home / "tools"
        self.temp = self.home / "tmp"
        self.tools.mkdir()
        self.temp.mkdir()
        self.binary = self.home / ".local/bin/lip"
        self.desktop = self.home / ".local/share/applications/lip.desktop"
        self.env = dict(HOME=str(self.home), TMPDIR=str(self.temp), SHELL="/bin/bash",
                        PATH=f"{self.tools}:/usr/bin:/bin", LIP_VERSION="v1.2.3",
                        LIP_NO_MODIFY_PATH="1")
        self.tool("uname", 'case "$1" in -s) echo Linux;; -m) echo x86_64;; esac')
        self.tool("xdg-mime", "exit 0")
        self.tool("update-desktop-database", "exit 0")
        self.tool("curl", """
            while [ "$1" != -o ]; do shift; done
            output=$2
            for url do :; done
            cp "$HOME/${url##*/}" "$output"
        """)
        self.release = self.home / "lip"
        self.release.write_text('#!/bin/sh\n[ "$1" = -v ] || exit 1\necho verified-1.2.3\n')
        with tarfile.open(self.home / "lip-1.2.3-linux-x64.tar.xz", "w:xz") as archive:
            archive.add(self.release, "lip")

    def tool(self, name, body):
        path = self.tools / name
        path.write_text("#!/bin/sh\nset -eu\n" + body + "\n")
        path.chmod(0o755)

    def install(self, status=0):
        result = subprocess.run(["sh", INSTALLER], cwd=self.home, env=self.env,
                                capture_output=True, text=True, start_new_session=True, timeout=10)
        self.assertEqual(result.returncode, status, result.stderr)
        self.assertEqual(list(self.temp.iterdir()), [])
        return result

    # REQ-INST-001, REQ-INST-002, INV-INST-001
    def test_linux_replaces_executable_without_overwriting_old_inode(self):
        self.binary.parent.mkdir(parents=True)
        self.binary.write_text("old")
        old = self.home / "old"
        old.hardlink_to(self.binary)
        result = self.install()
        self.assertIn("verified-1.2.3", result.stdout)
        self.assertEqual(old.read_text(), "old")
        self.assertEqual(self.binary.read_bytes(), self.release.read_bytes())
        self.assertTrue(os.access(self.binary, os.X_OK))
        self.assertFalse(self.binary.with_suffix(".tmp").exists())

    # REQ-INST-001, INV-INST-001
    def test_failed_rename_keeps_previous_executable(self):
        self.binary.parent.mkdir(parents=True)
        self.binary.write_text("old")
        self.tool("mv", 'cp "$HOME/.local/bin/lip.tmp" "$HOME/staged"; exit 1')
        self.install(status=1)
        self.assertEqual(self.binary.read_text(), "old")
        self.assertEqual((self.home / "staged").read_bytes(), self.release.read_bytes())

    # REQ-INST-001
    def test_macos_archive_selection(self):
        self.tool("sysctl", "echo 0")
        for arch, target in (("x86_64", "osx-x64"), ("arm64", "osx-arm64")):
            with self.subTest(arch=arch):
                self.tool("uname", f'case "$1" in -s) echo Darwin;; -m) echo {arch};; esac')
                asset = self.home / f"lip-1.2.3-{target}.zip"
                with zipfile.ZipFile(asset, "w") as archive:
                    archive.write(self.release, "lip")
                self.assertIn("verified-1.2.3", self.install().stdout)
                asset.unlink()

    # REQ-INST-001
    def test_unsupported_platform(self):
        self.tool("uname", "echo FreeBSD")
        self.assertIn("FreeBSD", self.install(status=1).stderr)
        self.assertFalse(self.binary.exists())

    # REQ-INST-002
    def test_failed_download_cleans_up(self):
        self.tool("curl", 'echo "download attempted" >&2; exit 22')
        self.assertIn("download attempted", self.install(status=1).stderr)
        self.assertFalse(self.binary.exists())

    # REQ-INST-003
    def test_path_consent_with_a_terminal(self):
        # Answer yes on a controlling terminal: a non-interactive invocation
        # alone cannot distinguish an opt-out from the absence of /dev/tty.
        def acquire_terminal():
            os.setsid()
            fcntl.ioctl(0, termios.TIOCSCTTY, 0)

        rc = self.home / ".bashrc"
        for value in (None, "", "1", "0", "yes"):
            with self.subTest(value=value):
                rc.write_text("# original\n")
                self.desktop.unlink(missing_ok=True)
                self.env.pop("LIP_NO_MODIFY_PATH", None)
                if value is not None:
                    self.env["LIP_NO_MODIFY_PATH"] = value
                master, slave = pty.openpty()
                try:
                    attrs = termios.tcgetattr(slave)
                    attrs[3] &= ~termios.ECHO
                    termios.tcsetattr(slave, termios.TCSANOW, attrs)
                    os.write(master, b"y\n")
                    result = subprocess.run(["sh", INSTALLER], cwd=self.home, env=self.env,
                                            stdin=slave, capture_output=True, timeout=10,
                                            preexec_fn=acquire_terminal)
                    self.assertEqual(result.returncode, 0, result.stderr)
                    prompted = bool(select.select([master], [], [], 0)[0])
                finally:
                    os.close(slave)
                    os.close(master)
                self.assertEqual(prompted, not value)
                self.assertEqual(self.desktop.exists(), value != "1")
                if value:
                    self.assertEqual(rc.read_text(), "# original\n")
                else:
                    self.assertIn('export PATH="$HOME/.local/bin:$PATH"', rc.read_text())


if __name__ == "__main__":
    unittest.main()
