"""Exercise scripts/install/install.sh and install.ps1 against a fake GitHub release served on 127.0.0.1.

Run with: python3 scripts/tests/test-install-scripts.py [-v]

Nothing real is downloaded or installed. The fake release holds small archives whose mux binary is a shell
script that prints its version, and a SHA256SUMS over them. Every install goes into a temporary HOME. The
platform tools the shell installer asks about (uname, id, sysctl, ldd) are fakes on PATH, so every OS and CPU
branch runs on any machine. install.sh cases need a POSIX sh (they skip on Windows); install.ps1 cases need pwsh
(or Windows PowerShell on Windows) and skip without it. Cases that change the real user PATH run only on Windows
CI (CI set and the OS is Windows).
"""
import hashlib
import http.server
import io
import json
import os
import re
import shutil
import socketserver
import subprocess
import sys
import tarfile
import tempfile
import threading
import unittest
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
INSTALL_SH = ROOT / 'scripts' / 'install' / 'install.sh'
INSTALL_PS1 = ROOT / 'scripts' / 'install' / 'install.ps1'
IS_WINDOWS = os.name == 'nt'
RIDS_UNIX = ['osx-arm64', 'osx-x64', 'linux-x64', 'linux-arm64']
RIDS_WINDOWS = ['win-x64', 'win-arm64']
VERSIONS = ['3.0.0', '3.1.0', '3.2.0']


def find_powershell():
    # MUX_TEST_POWERSHELL picks one host, for example powershell to run the cases under Windows PowerShell 5.1.
    chosen = os.environ.get('MUX_TEST_POWERSHELL')
    if chosen:
        return shutil.which(chosen)
    for name in ('pwsh', 'powershell'):
        found = shutil.which(name)
        if found:
            return found
    return None


POWERSHELL = find_powershell()
SH = None if IS_WINDOWS else shutil.which('sh')


def fake_unix_archive(version, rid, include_binary=True):
    buf = io.BytesIO()
    with tarfile.open(fileobj=buf, mode='w:gz') as tar:
        files = {'Mux.Core.xml': b'<doc/>\n'}
        if include_binary:
            files['mux'] = ('#!/bin/sh\necho "mux %s (%s)"\n' % (version, rid)).encode()
        for name, data in files.items():
            info = tarfile.TarInfo(name)
            info.size = len(data)
            info.mode = 0o755 if name == 'mux' else 0o644
            tar.addfile(info, io.BytesIO(data))
    return buf.getvalue()


def fake_windows_archive(version, rid, include_binary=True):
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, 'w') as z:
        z.writestr('Mux.Core.xml', '<doc/>\n')
        if include_binary:
            z.writestr('mux.exe', '#!/bin/sh\necho "mux %s (%s)"\n' % (version, rid))
    return buf.getvalue()


class FakeRelease:
    """A directory tree laid out like github.com/<owner>/<repo>/releases plus the handler state for it."""

    def __init__(self, root):
        self.root = Path(root)
        self.latest_tag = 'v3.1.0'
        self.requests = []
        for version in VERSIONS:
            self.publish(version)

    def asset_dir(self, version):
        return self.root / 'download' / ('v' + version)

    def publish(self, version, tamper=None, drop_entry=None, uppercase=False, star=False, no_binary=False):
        d = self.asset_dir(version)
        d.mkdir(parents=True, exist_ok=True)
        lines = []
        for rid in RIDS_UNIX + RIDS_WINDOWS:
            if rid.startswith('win'):
                name = 'mux-%s-%s.zip' % (version, rid)
                data = fake_windows_archive(version, rid, include_binary=not no_binary)
            else:
                name = 'mux-%s-%s.tar.gz' % (version, rid)
                data = fake_unix_archive(version, rid, include_binary=not no_binary)
            digest = hashlib.sha256(data).hexdigest()
            if uppercase:
                digest = digest.upper()
            if tamper == name:
                data = data + b'tampered'
            (d / name).write_bytes(data)
            if drop_entry != name:
                lines.append('%s  %s%s' % (digest, '*' if star else '', name))
        (d / 'SHA256SUMS').write_text('\n'.join(lines) + '\n')


def make_handler(release):
    class Handler(http.server.BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def do_HEAD(self):
            self.handle_request(send_body=False)

        def do_GET(self):
            self.handle_request(send_body=True)

        def handle_request(self, send_body):
            release.requests.append(self.path)
            parts = [p for p in self.path.split('?')[0].split('/') if p]
            # /releases/latest -> 302 /releases/tag/<latest>
            if parts == ['releases', 'latest']:
                self.send_response(302)
                self.send_header('Location', '/releases/tag/' + release.latest_tag)
                self.send_header('Content-Length', '0')
                self.end_headers()
                return
            if len(parts) == 3 and parts[:2] == ['releases', 'tag']:
                body = ('<html>release %s</html>' % parts[2]).encode()
                self.send_response(200)
                self.send_header('Content-Type', 'text/html')
                self.send_header('Content-Length', str(len(body)))
                self.end_headers()
                if send_body:
                    self.wfile.write(body)
                return
            if len(parts) == 4 and parts[:2] == ['releases', 'download']:
                path = release.root / 'download' / parts[2] / parts[3]
                if path.is_file():
                    data = path.read_bytes()
                    self.send_response(200)
                    self.send_header('Content-Type', 'application/octet-stream')
                    self.send_header('Content-Length', str(len(data)))
                    self.end_headers()
                    if send_body:
                        self.wfile.write(data)
                    return
            if parts == ['install.ps1']:
                data = INSTALL_PS1.read_bytes()
                self.send_response(200)
                self.send_header('Content-Type', 'text/plain')
                self.send_header('Content-Length', str(len(data)))
                self.end_headers()
                if send_body:
                    self.wfile.write(data)
                return
            body = b'not found'
            self.send_response(404)
            self.send_header('Content-Length', str(len(body)))
            self.end_headers()
            if send_body:
                self.wfile.write(body)

    return Handler


class ThreadingServer(socketserver.ThreadingMixIn, http.server.HTTPServer):
    daemon_threads = True
    allow_reuse_address = True


class ServerFixture(unittest.TestCase):
    """Starts one fake release server per test so each test can shape the release it sees."""

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix='mux-install-test-'))
        self.release = FakeRelease(self.tmp / 'release')
        self.server = ThreadingServer(('127.0.0.1', 0), make_handler(self.release))
        self.port = self.server.server_address[1]
        self.thread = threading.Thread(target=self.server.serve_forever, daemon=True)
        self.thread.start()
        self.base_url = 'http://127.0.0.1:%d/releases' % self.port
        self.home = self.tmp / 'home'
        self.home.mkdir()

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        shutil.rmtree(self.tmp, ignore_errors=True)


@unittest.skipIf(SH is None, 'install.sh needs a POSIX sh (not run on Windows)')
class InstallShTests(ServerFixture):

    def setUp(self):
        super().setUp()
        self.fakes = self.tmp / 'fakes'
        self.fakes.mkdir()
        self.set_platform('Darwin', 'arm64')
        self.set_uid('501')
        self.write_fake('sysctl', 'echo "${MOCK_TRANSLATED:-0}"')
        self.write_fake('ldd', 'echo "${MOCK_LDD:-ldd (GNU libc) 2.39}"')

    def write_fake(self, name, body):
        path = self.fakes / name
        path.write_text('#!/bin/sh\n' + body + '\n')
        path.chmod(0o755)

    def set_platform(self, system, machine):
        self.write_fake('uname', 'case "$1" in -s) echo "%s" ;; -m) echo "%s" ;; *) echo "%s" ;; esac' % (system, machine, system))

    def set_uid(self, uid):
        self.write_fake('id', 'if [ "$1" = "-u" ]; then echo %s; else /usr/bin/id "$@"; fi' % uid)

    def env(self, extra=None, path_dirs=None):
        env = {
            'HOME': str(self.home),
            'PATH': os.pathsep.join([str(self.fakes)] + (path_dirs or []) + ['/usr/bin', '/bin', '/usr/sbin', '/sbin']),
            'MUX_INSTALL_BASE_URL': self.base_url,
            'SHELL': '/bin/zsh',
        }
        if extra:
            env.update(extra)
        return env

    def run_sh(self, *args, extra=None, path_dirs=None, shell=None, stdin_script=False):
        cmd = [shell or SH]
        if stdin_script:
            cmd += ['-s', '--'] + list(args)
            data = INSTALL_SH.read_bytes()
        else:
            cmd += [str(INSTALL_SH)] + list(args)
            data = None
        return subprocess.run(cmd, input=data, capture_output=True, env=self.env(extra, path_dirs), timeout=120)

    def out(self, result):
        return result.stdout.decode() + result.stderr.decode()

    @property
    def link(self):
        return self.home / '.local' / 'bin' / 'mux'

    @property
    def cli_root(self):
        return self.home / '.mux' / 'cli'

    def assert_ok(self, result):
        self.assertEqual(result.returncode, 0, self.out(result))

    def assert_failed(self, result, text):
        self.assertNotEqual(result.returncode, 0, self.out(result))
        self.assertIn(text, self.out(result))

    def assert_nothing_installed(self):
        self.assertFalse(os.path.lexists(self.link), 'mux link should not exist')
        versions = [p for p in self.cli_root.glob('*') if p.is_dir()] if self.cli_root.exists() else []
        self.assertEqual(versions, [], 'no version directory should exist')

    # Normal installs

    def test_latest_install_verifies_links_and_records(self):
        r = self.run_sh()
        self.assert_ok(r)
        out = self.out(r)
        self.assertIn('installing mux 3.1.0 for osx-arm64', out)
        self.assertIn('checksum verified', out)
        self.assertTrue(self.link.is_symlink())
        self.assertEqual(os.readlink(self.link), str(self.cli_root / '3.1.0' / 'mux'))
        version = subprocess.run([str(self.link)], capture_output=True).stdout.decode().strip()
        self.assertEqual(version, 'mux 3.1.0 (osx-arm64)')
        self.assertIn('--version: mux 3.1.0 (osx-arm64)', out)
        self.assertTrue((self.cli_root / '3.1.0' / 'Mux.Core.xml').is_file())
        record = json.loads((self.cli_root / 'install.json').read_text(encoding='utf-8'))
        self.assertEqual(record['method'], 'install-script')
        self.assertEqual(record['version'], '3.1.0')
        self.assertEqual(record['rid'], 'osx-arm64')
        self.assertEqual(record['baseUrl'], self.base_url)
        self.assertEqual(record['binDir'], str(self.home / '.local' / 'bin'))
        self.assertIn("next: run 'mux'", out)
        self.assertIn('/releases/latest', self.release.requests)
        self.assertFalse(list(self.cli_root.glob('.staging-*')), 'staging directories are cleaned up')
        self.assertFalse(list((self.home / '.local' / 'bin').glob('.mux-link-*')), 'temporary links are cleaned up')

    def test_piped_into_sh_like_curl(self):
        r = self.run_sh('--version', '3.0.0', stdin_script=True)
        self.assert_ok(r)
        self.assertEqual(os.readlink(self.link), str(self.cli_root / '3.0.0' / 'mux'))

    def test_piped_help_works_without_a_script_file(self):
        r = self.run_sh('--help', stdin_script=True)
        self.assert_ok(r)
        self.assertIn('Usage: install.sh', self.out(r))

    def test_runs_under_dash_when_available(self):
        dash = shutil.which('dash')
        if not dash:
            self.skipTest('dash is not installed')
        r = self.run_sh(shell=dash)
        self.assert_ok(r)
        self.assertTrue(self.link.is_symlink())

    def test_runs_under_bash_posix_mode_when_available(self):
        bash = shutil.which('bash')
        if not bash:
            self.skipTest('bash is not installed')
        r = subprocess.run([bash, '--posix', str(INSTALL_SH)], capture_output=True, env=self.env(), timeout=120)
        self.assert_ok(r)

    # Versions

    def test_pinned_version_flag(self):
        r = self.run_sh('--version', '3.0.0')
        self.assert_ok(r)
        self.assertEqual(os.readlink(self.link), str(self.cli_root / '3.0.0' / 'mux'))
        self.assertNotIn('/releases/latest', self.release.requests)

    def test_pinned_version_equals_form_and_v_prefix(self):
        r = self.run_sh('--version=v3.0.0')
        self.assert_ok(r)
        self.assertEqual(os.readlink(self.link), str(self.cli_root / '3.0.0' / 'mux'))

    def test_pinned_version_environment(self):
        r = self.run_sh(extra={'MUX_VERSION': '3.2.0'})
        self.assert_ok(r)
        self.assertEqual(os.readlink(self.link), str(self.cli_root / '3.2.0' / 'mux'))

    def test_flag_beats_environment(self):
        r = self.run_sh('--version', '3.0.0', extra={'MUX_VERSION': '3.2.0'})
        self.assert_ok(r)
        self.assertEqual(os.readlink(self.link), str(self.cli_root / '3.0.0' / 'mux'))

    def test_unpublished_version_fails_cleanly(self):
        r = self.run_sh('--version', '9.9.9')
        self.assert_failed(r, 'could not download')
        self.assert_nothing_installed()

    def test_invalid_version_text_is_refused(self):
        r = self.run_sh('--version', '3.1;rm')
        self.assert_failed(r, 'is not a valid version')
        self.assert_nothing_installed()

    def test_version_flag_without_value(self):
        r = self.run_sh('--version')
        self.assert_failed(r, '--version needs a value')

    def test_latest_that_is_not_a_mux_tag(self):
        self.release.latest_tag = 'vscode-v2.0.0'
        r = self.run_sh()
        self.assert_failed(r, 'is not a mux release')
        self.assert_nothing_installed()

    def test_latest_missing(self):
        r = self.run_sh(extra={'MUX_INSTALL_BASE_URL': 'http://127.0.0.1:%d/nowhere' % self.port})
        self.assert_failed(r, 'could not find the latest release')

    def test_upgrade_keeps_previous_and_prunes_older(self):
        self.assert_ok(self.run_sh('--version', '3.0.0'))
        self.assert_ok(self.run_sh('--version', '3.1.0'))
        self.assertTrue((self.cli_root / '3.0.0').is_dir(), 'the replaced version is kept for rollback')
        self.assert_ok(self.run_sh('--version', '3.2.0'))
        self.assertEqual(os.readlink(self.link), str(self.cli_root / '3.2.0' / 'mux'))
        self.assertTrue((self.cli_root / '3.1.0').is_dir())
        self.assertFalse((self.cli_root / '3.0.0').exists(), 'versions older than the previous one are removed')
        self.assertEqual(json.loads((self.cli_root / 'install.json').read_text(encoding='utf-8'))['version'], '3.2.0')

    def test_reinstall_same_version_is_idempotent(self):
        self.assert_ok(self.run_sh('--version', '3.1.0'))
        self.assert_ok(self.run_sh('--version', '3.1.0'))
        self.assertEqual(os.readlink(self.link), str(self.cli_root / '3.1.0' / 'mux'))
        self.assertEqual(sorted(p.name for p in self.cli_root.iterdir() if p.is_dir()), ['3.1.0'])

    def test_downgrade(self):
        self.assert_ok(self.run_sh('--version', '3.2.0'))
        self.assert_ok(self.run_sh('--version', '3.0.0'))
        self.assertEqual(os.readlink(self.link), str(self.cli_root / '3.0.0' / 'mux'))

    # Integrity

    def test_checksum_mismatch_is_refused(self):
        self.release.publish('3.1.0', tamper='mux-3.1.0-osx-arm64.tar.gz')
        r = self.run_sh()
        self.assert_failed(r, 'checksum mismatch')
        self.assertIn('nothing was installed', self.out(r))
        self.assert_nothing_installed()

    def test_checksum_mismatch_leaves_existing_install_alone(self):
        self.assert_ok(self.run_sh('--version', '3.0.0'))
        self.release.publish('3.1.0', tamper='mux-3.1.0-osx-arm64.tar.gz')
        r = self.run_sh('--version', '3.1.0')
        self.assert_failed(r, 'checksum mismatch')
        self.assertEqual(os.readlink(self.link), str(self.cli_root / '3.0.0' / 'mux'))
        self.assertFalse((self.cli_root / '3.1.0').exists())

    def test_missing_checksum_entry_is_refused(self):
        self.release.publish('3.1.0', drop_entry='mux-3.1.0-osx-arm64.tar.gz')
        r = self.run_sh()
        self.assert_failed(r, 'has no entry for mux-3.1.0-osx-arm64.tar.gz')
        self.assert_nothing_installed()

    def test_missing_sums_file_is_refused(self):
        (self.release.asset_dir('3.1.0') / 'SHA256SUMS').unlink()
        r = self.run_sh()
        self.assert_failed(r, 'SHA256SUMS')
        self.assert_nothing_installed()

    def test_uppercase_and_binary_mode_sums_are_accepted(self):
        self.release.publish('3.1.0', uppercase=True, star=True)
        r = self.run_sh()
        self.assert_ok(r)

    def test_archive_without_binary_is_refused(self):
        self.release.publish('3.1.0', no_binary=True)
        r = self.run_sh()
        self.assert_failed(r, 'has no mux binary')
        self.assert_nothing_installed()
        self.assertFalse(list(self.cli_root.glob('.staging-*')))

    def test_temp_download_directory_is_removed(self):
        tmpdir = self.tmp / 'tmpdir'
        tmpdir.mkdir()
        self.assert_ok(self.run_sh(extra={'TMPDIR': str(tmpdir)}))
        self.assertEqual(list(tmpdir.iterdir()), [])

    def test_temp_download_directory_is_removed_on_failure(self):
        tmpdir = self.tmp / 'tmpdir'
        tmpdir.mkdir()
        self.release.publish('3.1.0', tamper='mux-3.1.0-osx-arm64.tar.gz')
        self.run_sh(extra={'TMPDIR': str(tmpdir)})
        self.assertEqual(list(tmpdir.iterdir()), [])

    # Dry run

    def test_dry_run_changes_nothing(self):
        r = self.run_sh('--dry-run')
        self.assert_ok(r)
        out = self.out(r)
        self.assertIn('dry run: nothing was downloaded or changed', out)
        self.assertIn(self.base_url + '/download/v3.1.0/mux-3.1.0-osx-arm64.tar.gz', out)
        self.assertFalse((self.home / '.mux').exists())
        self.assertFalse((self.home / '.local').exists())
        self.assertFalse(any('/download/' in p for p in self.release.requests), 'a dry run downloads nothing')

    def test_dry_run_environment(self):
        r = self.run_sh(extra={'MUX_INSTALL_DRY_RUN': '1'})
        self.assert_ok(r)
        self.assertIn('dry run', self.out(r))
        self.assertFalse((self.home / '.mux').exists())

    # Root

    def test_root_is_refused(self):
        self.set_uid('0')
        r = self.run_sh()
        self.assert_failed(r, 'refusing to run as root')
        self.assert_nothing_installed()

    def test_root_allowed_with_flag(self):
        self.set_uid('0')
        r = self.run_sh('--allow-root')
        self.assert_ok(r)
        self.assertTrue(self.link.is_symlink())

    # Target directory

    def test_custom_dir_flag(self):
        target = self.tmp / 'custom bin'
        r = self.run_sh('--dir', str(target))
        self.assert_ok(r)
        self.assertTrue((target / 'mux').is_symlink())
        self.assertFalse(self.link.exists())
        self.assertEqual(json.loads((self.cli_root / 'install.json').read_text(encoding='utf-8'))['binDir'], str(target))

    def test_custom_dir_environment_and_root(self):
        target = self.tmp / 'envbin'
        vroot = self.tmp / 'versions'
        r = self.run_sh(extra={'MUX_INSTALL_DIR': str(target), 'MUX_INSTALL_ROOT': str(vroot)})
        self.assert_ok(r)
        self.assertEqual(os.readlink(target / 'mux'), str(vroot / '3.1.0' / 'mux'))

    def test_foreign_binary_is_not_replaced(self):
        self.link.parent.mkdir(parents=True)
        self.link.write_text('#!/bin/sh\necho someone else\n')
        r = self.run_sh()
        self.assert_failed(r, 'was not installed by this script')
        self.assertEqual(self.link.read_text(encoding='utf-8'), '#!/bin/sh\necho someone else\n')

    def test_foreign_binary_replaced_with_force(self):
        self.link.parent.mkdir(parents=True)
        self.link.write_text('#!/bin/sh\necho someone else\n')
        r = self.run_sh('--force')
        self.assert_ok(r)
        self.assertTrue(self.link.is_symlink())

    def test_foreign_binary_reported_in_dry_run(self):
        self.link.parent.mkdir(parents=True)
        self.link.write_text('x')
        r = self.run_sh('--dry-run')
        self.assert_failed(r, 'was not installed by this script')

    # PATH guidance

    def test_path_guidance_zsh(self):
        r = self.run_sh(extra={'SHELL': '/bin/zsh'})
        self.assert_ok(r)
        self.assertIn('is not on your PATH', self.out(r))
        self.assertIn('>> ~/.zshrc', self.out(r))

    def test_path_guidance_bash(self):
        r = self.run_sh(extra={'SHELL': '/usr/bin/bash'})
        self.assertIn('>> ~/.bashrc', self.out(r))

    def test_path_guidance_fish(self):
        r = self.run_sh(extra={'SHELL': '/opt/homebrew/bin/fish'})
        self.assertIn('fish_add_path ' + str(self.home / '.local' / 'bin'), self.out(r))

    def test_path_guidance_other_shell(self):
        r = self.run_sh(extra={'SHELL': '/bin/ksh'})
        self.assertIn("add this line to your shell's startup file", self.out(r))

    def test_path_guidance_in_dry_run(self):
        r = self.run_sh('--dry-run')
        self.assertIn('is not on your PATH', self.out(r))

    def test_no_path_guidance_when_on_path(self):
        r = self.run_sh(path_dirs=[str(self.home / '.local' / 'bin')])
        self.assert_ok(r)
        self.assertNotIn('is not on your PATH', self.out(r))
        self.assertNotIn('another mux comes first', self.out(r))

    def test_shadowing_mux_is_reported(self):
        other = self.tmp / 'other'
        other.mkdir()
        (other / 'mux').write_text('#!/bin/sh\necho old\n')
        (other / 'mux').chmod(0o755)
        r = self.run_sh(path_dirs=[str(other), str(self.home / '.local' / 'bin')])
        self.assert_ok(r)
        self.assertIn('another mux comes first on your PATH: ' + str(other / 'mux'), self.out(r))

    def test_shell_profiles_are_never_edited(self):
        for name in ('.zshrc', '.bashrc', '.profile'):
            (self.home / name).write_text('# mine\n')
        self.assert_ok(self.run_sh())
        for name in ('.zshrc', '.bashrc', '.profile'):
            self.assertEqual((self.home / name).read_text(encoding='utf-8'), '# mine\n')

    # Platform detection

    def dry_run_rid(self):
        r = self.run_sh('--dry-run')
        return r, self.out(r)

    def test_rid_linux_x64(self):
        self.set_platform('Linux', 'x86_64')
        r, out = self.dry_run_rid()
        self.assert_ok(r)
        self.assertIn('mux-3.1.0-linux-x64.tar.gz', out)

    def test_rid_linux_amd64_spelling(self):
        self.set_platform('Linux', 'amd64')
        self.assertIn('linux-x64', self.dry_run_rid()[1])

    def test_rid_linux_arm64(self):
        self.set_platform('Linux', 'aarch64')
        self.assertIn('mux-3.1.0-linux-arm64.tar.gz', self.dry_run_rid()[1])

    def test_rid_osx_arm64(self):
        self.set_platform('Darwin', 'arm64')
        self.assertIn('mux-3.1.0-osx-arm64.tar.gz', self.dry_run_rid()[1])

    def test_rid_osx_x64(self):
        self.set_platform('Darwin', 'x86_64')
        self.assertIn('mux-3.1.0-osx-x64.tar.gz', self.dry_run_rid()[1])

    def test_rid_rosetta_prefers_native(self):
        self.set_platform('Darwin', 'x86_64')
        r = self.run_sh('--dry-run', extra={'MOCK_TRANSLATED': '1'})
        self.assertIn('mux-3.1.0-osx-arm64.tar.gz', self.out(r))

    def test_musl_is_refused(self):
        self.set_platform('Linux', 'x86_64')
        r = self.run_sh(extra={'MOCK_LDD': 'musl libc (x86_64) Version 1.2.4'})
        self.assert_failed(r, 'musl')
        self.assert_nothing_installed()

    def test_unsupported_architecture(self):
        self.set_platform('Linux', 'i686')
        self.assert_failed(self.run_sh(), "unsupported CPU architecture 'i686'")

    def test_unsupported_os(self):
        self.set_platform('FreeBSD', 'amd64')
        self.assert_failed(self.run_sh(), "unsupported operating system 'FreeBSD'")

    def test_windows_shell_points_at_powershell(self):
        self.set_platform('MINGW64_NT-10.0-22631', 'x86_64')
        self.assert_failed(self.run_sh(), 'install.ps1')

    def test_linux_install_end_to_end(self):
        self.set_platform('Linux', 'aarch64')
        r = self.run_sh()
        self.assert_ok(r)
        self.assertIn('linux-arm64', subprocess.run([str(self.link)], capture_output=True).stdout.decode())

    # Arguments

    def test_unknown_option(self):
        self.assert_failed(self.run_sh('--bogus'), "unknown option '--bogus'")

    def test_help(self):
        r = self.run_sh('-h')
        self.assert_ok(r)
        self.assertIn('--dry-run', self.out(r))
        self.assertFalse((self.home / '.mux').exists())

    def test_dir_flag_without_value(self):
        self.assert_failed(self.run_sh('--dir'), '--dir needs a path')


@unittest.skipIf(POWERSHELL is None, 'install.ps1 needs pwsh or Windows PowerShell')
class InstallPs1Tests(ServerFixture):

    def env(self, extra=None):
        env = dict(os.environ)
        for key in list(env):
            if key.startswith('MUX_'):
                del env[key]
        env['MUX_INSTALL_BASE_URL'] = self.base_url
        env['LOCALAPPDATA'] = str(self.home / 'AppData' / 'Local')
        if not IS_WINDOWS:
            env['MUX_INSTALL_ALLOW_NON_WINDOWS'] = '1'
            env['HOME'] = str(self.home)
        if extra:
            env.update(extra)
        return env

    def run_ps(self, *args, extra=None):
        cmd = [POWERSHELL, '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', str(INSTALL_PS1)] + list(args)
        if not IS_WINDOWS:
            cmd = [c for c in cmd if c not in ('-ExecutionPolicy', 'Bypass')]
        return subprocess.run(cmd, capture_output=True, env=self.env(extra), timeout=180)

    def out(self, result):
        return result.stdout.decode(errors='replace') + result.stderr.decode(errors='replace')

    @property
    def install_dir(self):
        return self.home / 'AppData' / 'Local' / 'Programs' / 'mux-cli'

    def expected_rid(self):
        import platform
        machine = platform.machine().lower()
        return 'win-arm64' if machine in ('arm64', 'aarch64') else 'win-x64'

    def assert_ok(self, result):
        self.assertEqual(result.returncode, 0, self.out(result))

    def assert_failed(self, result, text):
        self.assertNotEqual(result.returncode, 0, self.out(result))
        self.assertIn(text, self.out(result))

    def test_latest_install(self):
        r = self.run_ps('-NoPath')
        self.assert_ok(r)
        out = self.out(r)
        rid = self.expected_rid()
        self.assertIn('installing mux 3.1.0 for ' + rid, out)
        self.assertIn('checksum verified', out)
        self.assertTrue((self.install_dir / 'mux.exe').is_file())
        self.assertIn('mux 3.1.0 (' + rid + ')', (self.install_dir / 'mux.exe').read_text(encoding='utf-8'))
        record = json.loads((self.install_dir / 'install.json').read_text(encoding='utf-8'))
        self.assertEqual(record['method'], 'install-script')
        self.assertEqual(record['version'], '3.1.0')
        self.assertEqual(record['rid'], rid)
        self.assertFalse((self.install_dir / 'install.json').read_bytes().startswith(b'\xef\xbb\xbf'), 'no BOM')

    def test_pinned_version_parameter_and_environment(self):
        self.assert_ok(self.run_ps('-Version', 'v3.0.0', '-NoPath'))
        self.assertIn('mux 3.0.0', (self.install_dir / 'mux.exe').read_text(encoding='utf-8'))
        self.assert_ok(self.run_ps(extra={'MUX_VERSION': '3.2.0', 'MUX_INSTALL_NO_PATH': '1'}))
        self.assertIn('mux 3.2.0', (self.install_dir / 'mux.exe').read_text(encoding='utf-8'))

    def test_reinstall_replaces_files_and_leaves_nothing_behind(self):
        self.assert_ok(self.run_ps('-Version', '3.0.0', '-NoPath'))
        (self.install_dir / 'stale.txt').write_text('old')
        self.assert_ok(self.run_ps('-Version', '3.1.0', '-NoPath'))
        names = sorted(p.name for p in self.install_dir.iterdir())
        self.assertEqual(names, ['Mux.Core.xml', 'install.json', 'mux.exe'])

    def test_checksum_mismatch_is_refused(self):
        rid = self.expected_rid()
        self.release.publish('3.1.0', tamper='mux-3.1.0-%s.zip' % rid)
        r = self.run_ps('-NoPath')
        self.assert_failed(r, 'checksum mismatch')
        self.assertFalse(self.install_dir.exists())

    def test_checksum_mismatch_leaves_existing_install(self):
        self.assert_ok(self.run_ps('-Version', '3.0.0', '-NoPath'))
        self.release.publish('3.1.0', tamper='mux-3.1.0-%s.zip' % self.expected_rid())
        self.assert_failed(self.run_ps('-Version', '3.1.0', '-NoPath'), 'checksum mismatch')
        self.assertIn('mux 3.0.0', (self.install_dir / 'mux.exe').read_text(encoding='utf-8'))

    def test_missing_entry_is_refused(self):
        self.release.publish('3.1.0', drop_entry='mux-3.1.0-%s.zip' % self.expected_rid())
        self.assert_failed(self.run_ps('-NoPath'), 'has no entry for')
        self.assertFalse(self.install_dir.exists())

    def test_archive_without_binary_is_refused(self):
        self.release.publish('3.1.0', no_binary=True)
        self.assert_failed(self.run_ps('-NoPath'), 'has no mux.exe')
        self.assertFalse(self.install_dir.exists())

    def test_unpublished_version(self):
        self.assert_failed(self.run_ps('-Version', '9.9.9', '-NoPath'), 'could not download')

    def test_invalid_version(self):
        self.assert_failed(self.run_ps('-Version', '3.1;x', '-NoPath'), 'is not a valid version')

    def test_latest_not_a_mux_tag(self):
        self.release.latest_tag = 'vscode-v2.0.0'
        self.assert_failed(self.run_ps('-NoPath'), 'could not find the latest release')

    def test_dry_run(self):
        r = self.run_ps('-DryRun')
        self.assert_ok(r)
        self.assertIn('dry run', self.out(r))
        self.assertIn('/download/v3.1.0/mux-3.1.0-' + self.expected_rid() + '.zip', self.out(r))
        self.assertFalse(self.install_dir.exists())
        self.assertFalse(any('/download/' in p for p in self.release.requests))

    def test_custom_dir(self):
        target = self.tmp / 'custom dir'
        self.assert_ok(self.run_ps('-Dir', str(target), '-NoPath'))
        self.assertTrue((target / 'mux.exe').is_file())

    def test_non_windows_is_refused_without_override(self):
        if IS_WINDOWS:
            self.skipTest('only meaningful off Windows')
        env_extra = {'MUX_INSTALL_ALLOW_NON_WINDOWS': ''}
        r = self.run_ps('-NoPath', extra=env_extra)
        self.assert_failed(r, 'curl -fsSL https://usemux.ai/install.sh | sh')

    def test_irm_iex_one_liner(self):
        # The documented form: the script text is fetched and run through Invoke-Expression, with no -File.
        cmd = [POWERSHELL, '-NoProfile', '-NonInteractive', '-Command',
               'irm http://127.0.0.1:%d/install.ps1 | iex' % self.port]
        r = subprocess.run(cmd, capture_output=True, env=self.env({'MUX_INSTALL_NO_PATH': '1'}), timeout=180)
        self.assert_ok(r)
        self.assertTrue((self.install_dir / 'mux.exe').is_file())

    def test_iex_error_does_not_exit_the_host(self):
        # A failure must throw (so the caller sees it) rather than call exit and close the terminal.
        self.release.latest_tag = 'vscode-v2.0.0'
        script = ('try { irm http://127.0.0.1:%d/install.ps1 | iex } catch { Write-Output "caught: $($_.Exception.Message)" }; '
                  'Write-Output "host still running"') % self.port
        r = subprocess.run([POWERSHELL, '-NoProfile', '-NonInteractive', '-Command', script], capture_output=True,
                           env=self.env({'MUX_INSTALL_NO_PATH': '1'}), timeout=180)
        out = self.out(r)
        self.assertIn('caught:', out)
        self.assertIn('host still running', out)

    @unittest.skipUnless(IS_WINDOWS and os.environ.get('CI'), 'changes the real user PATH: Windows CI only')
    def test_user_path_added_once(self):
        import winreg

        def user_path():
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, 'Environment') as key:
                try:
                    return winreg.QueryValueEx(key, 'Path')[0]
                except FileNotFoundError:
                    return ''

        before = user_path()
        try:
            self.assert_ok(self.run_ps())
            self.assert_ok(self.run_ps())
            entries = [e for e in user_path().split(';') if e.rstrip('\\').lower() == str(self.install_dir).lower()]
            self.assertEqual(len(entries), 1, user_path())
        finally:
            subprocess.run([POWERSHELL, '-NoProfile', '-Command',
                            "[Environment]::SetEnvironmentVariable('Path', $env:MUX_TEST_OLD_PATH, 'User')"],
                           env=dict(os.environ, MUX_TEST_OLD_PATH=before), check=True)


class StaticChecks(unittest.TestCase):

    def test_scripts_are_lf_and_have_no_em_dashes(self):
        for path in (INSTALL_SH, INSTALL_PS1):
            data = path.read_bytes()
            self.assertNotIn(b'\r\n', data, path.name + ' must use LF line endings')
            self.assertNotIn('\u2014'.encode(), data, path.name + ' must not contain em-dashes')
            self.assertNotIn(('local' + 'host').encode(), data, path.name + ' must name the loopback address 127.0.0.1')

    def test_install_ps1_needs_no_script_module_functions(self):
        # Get-FileHash and Expand-Archive are script-module functions in Windows PowerShell 5.1 that fail to load when
        # it starts from PowerShell 7 (PSModulePath points at 7's modules); the installer uses .NET for both.
        text = INSTALL_PS1.read_text(encoding='utf-8')
        code = '\n'.join(line for line in text.splitlines() if not line.lstrip().startswith('#'))
        for name in ('Get-FileHash', 'Expand-Archive'):
            self.assertNotIn(name, code, 'install.ps1 must not call ' + name)
        self.assertIn('SHA256]::Create()', code)
        self.assertIn('ZipFile]::ExtractToDirectory', code)

    def test_install_sh_is_executable_posix(self):
        self.assertTrue(INSTALL_SH.read_text(encoding='utf-8').startswith('#!/bin/sh\n'))
        self.assertNotIn('[[', INSTALL_SH.read_text(encoding='utf-8'), 'no bash-only tests in a POSIX script')
        if not IS_WINDOWS:
            self.assertTrue(os.access(INSTALL_SH, os.X_OK), 'install.sh is committed executable')

    def test_shellcheck_when_available(self):
        tool = shutil.which('shellcheck')
        if not tool:
            self.skipTest('shellcheck is not installed')
        r = subprocess.run([tool, '-s', 'sh', str(INSTALL_SH)], capture_output=True)
        self.assertEqual(r.returncode, 0, r.stdout.decode() + r.stderr.decode())

    def test_powershell_parses_when_available(self):
        if POWERSHELL is None:
            self.skipTest('no PowerShell')
        script = ('$t=$null;$e=$null;[System.Management.Automation.Language.Parser]::ParseFile("%s",[ref]$t,[ref]$e)|Out-Null;'
                  '$e.Count') % str(INSTALL_PS1).replace('\\', '\\\\')
        r = subprocess.run([POWERSHELL, '-NoProfile', '-Command', script], capture_output=True)
        self.assertEqual(r.stdout.decode().strip(), '0', r.stdout.decode() + r.stderr.decode())

    def test_release_workflow_attaches_and_verifies_the_scripts(self):
        text = (ROOT / '.github' / 'workflows' / 'release.yml').read_text(encoding='utf-8')
        self.assertIn('cp scripts/install/install.sh scripts/install/install.ps1 release-assets/', text)
        checksums = text.index('(cd release-assets && sha256sum')
        self.assertLess(text.index('cp scripts/install/install.sh'), checksums, 'the scripts are copied before SHA256SUMS is made')
        self.assertIn('One-line installer against this build', text)
        self.assertIn('/releases/download/v$V/install.sh', text)
        self.assertIn('install.ps1" | iex', text)

    def test_release_workflow_signs_sha256sums_for_mux_update(self):
        # mux update (src/Mux.Core/Setup/UpdateService.cs) refuses a release without SHA256SUMS.minisig signed by
        # the key in UpdateTrust.cs. The release signs after SHA256SUMS is final, checks the signature with that
        # same public key, attaches it with the other assets, and skips with a warning when the secret is absent.
        text = (ROOT / '.github' / 'workflows' / 'release.yml').read_text(encoding='utf-8')
        checksums = text.index('(cd release-assets && sha256sum')
        sign = text.index('minisign -S -s')
        self.assertLess(checksums, sign, 'signs after SHA256SUMS is made')
        self.assertLess(sign, text.index('softprops/action-gh-release'), 'signs before the release is created')
        self.assertIn('MINISIGN_SECRET_KEY: ${{ secrets.MINISIGN_SECRET_KEY }}', text)
        self.assertIn('-x release-assets/SHA256SUMS.minisig', text)
        self.assertIn('::warning::MINISIGN_SECRET_KEY is not set', text)
        self.assertIn("rm -f \"$key\"", text)
        self.assertIn('src/Mux.Core/Setup/UpdateTrust.cs', text)
        self.assertIn('minisign -V -P "$trusted"', text)
        trust = (ROOT / 'src' / 'Mux.Core' / 'Setup' / 'UpdateTrust.cs').read_text(encoding='utf-8')
        key = re.search(r'RWQ[A-Za-z0-9+/=]+', trust).group(0)
        self.assertIn(key, (ROOT / 'SECURITY.md').read_text(encoding='utf-8'), 'SECURITY.md publishes the key mux trusts')
        self.assertIn('files: release-assets/*', text)

    def test_ci_runs_this_suite_on_every_os(self):
        text = (ROOT / '.github' / 'workflows' / 'ci.yml').read_text(encoding='utf-8')
        self.assertIn('scripts/tests/test-install-scripts.py', text)
        for os_name in ('ubuntu-latest', 'macos-latest', 'windows-latest'):
            self.assertIn(os_name, text)

    def test_every_script_rid_has_a_portable_archive_channel(self):
        # The scripts pick from six RIDs; each must come out of some enabled channel as a cli archive, or the
        # one-liner 404s on that platform.
        manifest = json.loads((ROOT / 'publisher.json').read_text(encoding='utf-8'))
        produced = set()
        for name, channel in manifest['channels'].items():
            if channel.get('enabled') and channel.get('artifact') == 'cli' and name != 'nuget':
                produced.update(channel.get('runtimes', []))
        for rid in RIDS_UNIX + RIDS_WINDOWS:
            self.assertIn(rid, produced, rid + ' has no enabled cli archive channel in publisher.json')

    def test_docs_show_the_one_liners(self):
        for doc in ('README.md', 'INSTALL.md', 'docs/GETTING_STARTED.md'):
            text = (ROOT / doc).read_text(encoding='utf-8')
            self.assertIn('curl -fsSL https://usemux.ai/install.sh | sh', text, doc)
            self.assertIn('irm https://usemux.ai/install.ps1 | iex', text, doc)


@unittest.skipIf(SH is None, 'needs a POSIX sh')
class SiteCopyCheckTests(unittest.TestCase):

    def setUp(self):
        self.site = Path(tempfile.mkdtemp(prefix='mux-site-'))
        self.script = ROOT / 'scripts' / 'check-install-scripts.sh'

    def tearDown(self):
        shutil.rmtree(self.site, ignore_errors=True)

    def run_check(self, *args):
        return subprocess.run([SH, str(self.script)] + list(args), capture_output=True, timeout=60)

    def test_missing_copies_fail(self):
        r = self.run_check(str(self.site))
        self.assertEqual(r.returncode, 1)
        self.assertIn('is missing', r.stderr.decode())

    def test_identical_copies_pass(self):
        shutil.copy(INSTALL_SH, self.site / 'install.sh')
        shutil.copy(INSTALL_PS1, self.site / 'install.ps1')
        r = self.run_check(str(self.site))
        self.assertEqual(r.returncode, 0, r.stderr.decode())

    def test_a_changed_copy_fails(self):
        shutil.copy(INSTALL_SH, self.site / 'install.sh')
        (self.site / 'install.ps1').write_bytes(INSTALL_PS1.read_bytes() + b'# edited by hand\n')
        r = self.run_check(str(self.site))
        self.assertEqual(r.returncode, 1)
        self.assertIn('install.ps1 differs', r.stderr.decode())

    def test_fix_copies_and_then_passes(self):
        (self.site / 'install.sh').write_text('old')
        r = self.run_check(str(self.site), '--fix')
        self.assertEqual(r.returncode, 0, r.stderr.decode())
        self.assertEqual((self.site / 'install.sh').read_bytes(), INSTALL_SH.read_bytes())
        self.assertEqual((self.site / 'install.ps1').read_bytes(), INSTALL_PS1.read_bytes())
        self.assertEqual(self.run_check(str(self.site)).returncode, 0)

    def test_bad_usage(self):
        self.assertEqual(self.run_check().returncode, 2)
        self.assertEqual(self.run_check(str(self.site), '--bogus').returncode, 2)
        self.assertEqual(self.run_check(str(self.site / 'nope')).returncode, 2)


if __name__ == '__main__':
    unittest.main()
