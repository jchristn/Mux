"""Exercise the Unix entry points in scripts/{linux,macos,wsl,wsl2} with fake platform and build tools.

Run with: python3 scripts/tests/test-framework.py

Covers framework selection and forwarding, the OS guards, the install/reinstall/remove tool flows,
kill-mux, publish-nuget, build-installers, the Linux start-at-login registration, and the tray agent
install/refresh/start that run-desktop, run-tui and run-agent do on Linux, WSL and WSL 2 (and the
static parity of the Windows .bat launchers). Nothing real is
built or installed: dotnet, uname, pgrep, pkill and mux are fakes that log their arguments, and the
scripts run against a temporary copy of the repository. The WSL scripts run with WSL_SKIP_CHECK=1;
the Windows interop parts (Startup-folder launcher) are covered by shellcheck and bash -n only.
"""
import json
import os
import shutil
import subprocess
import tempfile
import time
from pathlib import Path

root = Path(__file__).resolve().parents[2]
PLATFORMS = ['linux', 'macos', 'wsl', 'wsl2']

FAKE = '''#!/usr/bin/env python3
import json, os, pathlib, sys
name = pathlib.Path(sys.argv[0]).name
args = sys.argv[1:]
if name == 'uname':
    print(os.environ['MOCK_UNAME'] if args == ['-s'] else 'x86_64'); sys.exit(0)
if name == 'pgrep':
    # MOCK_RUNNING: every process check matches; MOCK_RUNNING_MATCH: only checks naming that text.
    match = os.environ.get('MOCK_RUNNING_MATCH')
    sys.exit(0 if os.environ.get('MOCK_RUNNING') or (match and any(match in a for a in args)) else 1)
if name in ('launchctl', 'systemctl'):
    # Never touch the real launchd/systemd: report "not loaded / no user manager", or with MOCK_SYSTEMD
    # a user manager whose graphical session is up and whose ai.latticetech.mux.agent unit is not running.
    with open(os.environ['CALL_LOG'], 'a') as f: f.write(json.dumps([name, *args]) + '\\n')
    if name == 'systemctl' and os.environ.get('MOCK_SYSTEMD'):
        sys.exit(1 if 'is-active' in args and args[-1] == 'ai.latticetech.mux.agent' else 0)
    sys.exit(1)
if name == 'cmd.exe':
    print('C:\\\\Users\\\\test\\\\AppData\\\\Roaming\\r'); sys.exit(0)
if name == 'wslpath':
    print(os.environ['MOCK_APPDATA'] if args[0] == '-u' else 'C:\\\\fake\\\\' + pathlib.Path(args[1]).name); sys.exit(0)
with open(os.environ['CALL_LOG'], 'a') as f: f.write(json.dumps([name, *args]) + '\\n')
if name == 'dotnet' and os.environ.get('PATH_LOG'):
    with open(os.environ['PATH_LOG'], 'a') as f: f.write(os.environ['PATH'] + '\\n')
if name == 'dotnet':
    if args == ['--list-sdks']:
        print(os.environ.get('MOCK_SDKS', '8.0.425 [mock]')); sys.exit(0)
    if args[:3] == ['tool', 'list', '-g']:
        print('Package Id      Version      Commands')
        print('-------------------------------------')
        if os.environ.get('MOCK_INSTALLED'): print('mux.cli         0.0.1        mux')
        sys.exit(0)
    if args[:1] == ['build'] and 'Mux.Agent.csproj' in args[1]:
        tfm = args[args.index('-f') + 1]
        out = pathlib.Path(args[1]).parent / 'bin' / 'Release' / tfm
        out.mkdir(parents=True, exist_ok=True)
        agent = out / 'Mux.Agent'
        agent.write_text('#!/bin/sh\\nexit 0\\n'); agent.chmod(0o755)
    if args[:1] == ['publish'] and '--output' in args:
        if os.environ.get('MOCK_PUBLISH_FAIL'): sys.exit(7)
        # A self-contained publish: the output folder holds the apphost named after the project. When run,
        # it records its path and MUX_AGENT_AUTOSTART in LAUNCH_LOG (when set).
        out = pathlib.Path(args[args.index('--output') + 1])
        out.mkdir(parents=True, exist_ok=True)
        exe = out / pathlib.Path(args[1]).stem
        exe.write_text('#!/bin/sh\\n[ -z "$LAUNCH_LOG" ] || echo "$0|${MUX_AGENT_AUTOSTART-unset}" >> "$LAUNCH_LOG"\\nexit 0\\n')
        exe.chmod(0o755)
'''


def make_repo(temp):
    repo = temp / 'repo'
    shutil.copytree(root / 'scripts', repo / 'scripts', ignore=shutil.ignore_patterns('__pycache__'))
    (repo / 'assets/icons').mkdir(parents=True)
    shutil.copy(root / 'assets/icons/icon-green.png', repo / 'assets/icons/icon-green.png')
    shutil.copy(root / 'assets/icons/icon-macos.icns', repo / 'assets/icons/icon-macos.icns')
    for project in ['Mux.Cli', 'Mux.Agent', 'Mux.Desktop', 'Mux.Publisher', 'Mux.Search', 'Mux.Core',
                    'Mux.Server', 'Mux.Desktop.Core']:
        csproj = repo / 'src' / project / f'{project}.csproj'
        csproj.parent.mkdir(parents=True)
        source = root / 'src' / project / f'{project}.csproj'
        csproj.write_text(source.read_text() if source.exists() else '<Project></Project>')
    shutil.copy(root / 'src/Directory.Build.props', repo / 'src/Directory.Build.props')
    return repo


with tempfile.TemporaryDirectory(prefix='mux scripts ') as temp:
    temp = Path(temp)
    repo = make_repo(temp)
    bin_dir = temp / 'bin'
    bin_dir.mkdir()
    (bin_dir / 'sudo').write_text('#!/bin/sh\n[ -n "$SUDO_LOG" ] && { echo "$*" >> "$SUDO_LOG"; exit 1; }\n'
                                  '[ "$1" = -v ] && exit 0\nexec "$@"\n')
    (bin_dir / 'apt-cache').write_text('#!/bin/sh\nprintf "libicu-dev\\nlibicu74\\nlibicu72\\n"\n')
    (bin_dir / 'apt-get').write_text(
        '#!/bin/sh\n'
        'printf "apt-get %s\\n" "$*" >> "$APT_LOG"\n'
        'case " $* " in *" install "*) : > "$APT_DONE" ;; esac\n')
    for name in ['sudo', 'apt-cache', 'apt-get']:
        (bin_dir / name).chmod(0o755)
    # open and codesign: the macOS run-tui installs and opens the agent app (test-macos-app.py checks that).
    for name in ['dotnet', 'uname', 'pgrep', 'pkill', 'mux', 'cmd.exe', 'wslpath', 'wscript.exe', 'launchctl', 'systemctl',
                 'open', 'codesign']:
        (bin_dir / name).write_text(FAKE)
        (bin_dir / name).chmod(0o755)
    (bin_dir / 'host/fxr').mkdir(parents=True)  # the fake dotnet looks like a real .NET install root
    log = temp / 'calls.jsonl'
    home = temp / 'home'
    home.mkdir()
    base_env = dict(os.environ, PATH=f'{bin_dir}:/usr/bin:/bin', CALL_LOG=str(log), HOME=str(home),
                    WSL_SKIP_CHECK='1', DISPLAY=':0', WSL_DISTRO_NAME='Test', MOCK_APPDATA=str(temp / 'appdata'),
                    APT_LOG=str(temp / 'apt.log'), APT_DONE=str(temp / 'apt.done'),
                    MUX_SYSTEM_INSTALL='0')  # never write to /opt or /usr/share from the tests
    for key in ['MUX_TFM', 'DOTNET_ROOT', 'WAYLAND_DISPLAY', 'XDG_DATA_HOME']:
        base_env.pop(key, None)

    def run(platform, script, *args, **env):
        log.unlink(missing_ok=True)
        e = dict(base_env, MOCK_UNAME='Darwin' if platform == 'macos' else 'Linux', **env)
        p = subprocess.run(['bash', str(repo / f'scripts/{platform}/{script}.sh'), *args], env=e,
                           stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        calls = [json.loads(x) for x in log.read_text().splitlines()] if log.exists() else []
        return p, [c for c in calls if c[0] == 'dotnet' and c[1:] != ['--list-sdks']]

    count = 0

    # Every platform has the same scripts.
    names = {p: sorted(f.stem for f in (root / 'scripts' / p).glob('*.sh') if not f.name.startswith('_') and f.name != 'app-bundle.sh')
             for p in PLATFORMS}
    for p in PLATFORMS:
        assert names[p] == names['linux'], (p, set(names[p]) ^ set(names['linux']))
    windows = sorted(f.stem for f in (root / 'scripts/windows').glob('*.bat') if f.stem != 'resolve-framework')
    assert windows == names['linux'], set(windows) ^ set(names['linux'])

    # framework.sh precedence and SDK fallback, including under pipefail.
    helper = repo / 'scripts/common/framework.sh'

    def resolve(args, updates):
        r = subprocess.run(['bash', '-c', 'set -euo pipefail; . "$1"; shift; resolve_framework "$@"; printf "%s" "$TFM"',
                            'test', str(helper), *args], env=dict(base_env, **updates), check=True,
                           capture_output=True, text=True)
        return r.stdout
    assert resolve([], {}) == 'net8.0'
    assert resolve([], {'MOCK_SDKS': '8.0.100 [mock]\n10.0.401 [mock]'}) == 'net10.0'
    assert resolve([], {'MUX_TFM': 'net8.0', 'MOCK_SDKS': '10.0.401 [mock]'}) == 'net8.0'
    assert resolve(['net10.0'], {'MUX_TFM': 'net8.0'}) == 'net10.0'

    # Framework forwarding for the build/run scripts (macOS GUI launchers are covered by test-macos-app.py).
    for platform in PLATFORMS:
        scripts = ['run-tui', 'run-mcp-server', 'worktrees', 'publish-desktop']
        if platform != 'macos':
            scripts += ['run-desktop']  # run-agent builds only when the agent is missing or stale: see below
        for script in scripts:
            for selection in [[], ['net8.0'], ['--framework', 'net8.0'], ['-f', 'net8'], ['net10.0']]:
                app = ['--http', '4321', '--host', 'two words'] if script == 'run-mcp-server' else ['list'] if script == 'worktrees' else []
                p, calls = run(platform, script, *selection, *app)
                assert p.returncode == 0, (platform, script, selection, p.stderr)
                expected = 'net10.0' if selection == ['net10.0'] else 'net8.0'
                assert '-p:TargetFrameworks=' + expected in calls[0], (platform, script, selection, calls)
                if script == 'run-mcp-server':
                    assert calls[1][-len(app):] == app, calls
                    assert p.stdout == '', ('run-mcp-server wrote to stdout before exec', platform, p.stdout)
                count += 1
            for bad in [['--framework'], ['net9.0']]:
                p, calls = run(platform, script, *bad)
                assert p.returncode != 0 and not calls, (platform, script, bad, calls)

    # OS guards: each platform's scripts refuse to run on the other OS.
    for platform, wrong in [('linux', 'Darwin'), ('macos', 'Linux')]:
        log.unlink(missing_ok=True)
        e = dict(base_env, MOCK_UNAME=wrong)
        p = subprocess.run(['bash', str(repo / f'scripts/{platform}/run-tui.sh')], env=e, capture_output=True, text=True)
        assert p.returncode != 0 and 'This script is for' in p.stderr, (platform, p.stderr)

    # GUI launchers need a display on Linux and WSL.
    for platform in ['linux', 'wsl', 'wsl2']:
        for script in ['run-agent', 'run-desktop']:
            e = {k: v for k, v in base_env.items() if k != 'DISPLAY'}
            log.unlink(missing_ok=True)
            p = subprocess.run(['bash', str(repo / f'scripts/{platform}/{script}.sh')], env=dict(e, MOCK_UNAME='Linux'),
                               capture_output=True, text=True)
            ran = [json.loads(x) for x in log.read_text().splitlines()] if log.exists() else []
            assert p.returncode != 0 and not [c for c in ran if c[1:] != ['--list-sdks']], (platform, script, p.stderr)

    # install-tool / reinstall-tool / remove-tool (macOS app bundles are covered by test-macos-app.py).
    for platform in ['linux', 'wsl', 'wsl2']:
        p, calls = run(platform, 'install-tool', 'net10.0')
        assert p.returncode == 0, p.stderr
        pack = next(c for c in calls if c[1] == 'pack')
        assert '-p:TargetFrameworks=net10.0' in pack and pack[pack.index('--output') + 1].endswith('tool-packages/net10.0'), pack
        assert any(c[1:3] == ['tool', 'install'] for c in calls), calls
        # The desktop app and tray agent: self-contained publishes, installed per-user with launchers and icon.
        share = home / '.local/share'
        for component, exe, launcher, name in [('desktop', 'Mux.Desktop', 'mux.desktop', 'Mux'),
                                               ('agent', 'Mux.Agent', 'mux-agent.desktop', 'Mux Agent')]:
            publish = next(c for c in calls if c[1] == 'publish' and c[2].endswith(f'{exe}.csproj'))
            assert '--self-contained' in publish and publish[publish.index('--runtime') + 1] == 'linux-x64', publish
            assert publish[publish.index('--output') + 1].endswith(f'artifacts/linux-app/linux-x64/net10.0/{component}'), publish
            assert (share / f'mux/apps/{component}/{exe}').exists(), component
            entry = (share / 'applications' / launcher).read_text()
            assert f'Name={name}\n' in entry and f'Exec="{share}/mux/apps/{component}/{exe}"\n' in entry and 'Icon=mux\n' in entry, entry
        assert (share / 'icons/hicolor/256x256/apps/mux.png').exists()
        assert 'system-wide' not in p.stderr, p.stderr  # MUX_SYSTEM_INSTALL=0 skips it quietly
        p, calls = run(platform, 'install-tool', MOCK_INSTALLED='1')
        assert p.returncode != 0 and 'reinstall-tool' in p.stderr and not any(c[1] == 'pack' for c in calls), p.stderr
        p, calls = run(platform, 'install-tool', MOCK_RUNNING='1')
        assert p.returncode != 0 and 'kill-mux' in p.stderr and not any(c[1] == 'pack' for c in calls), p.stderr
        p, calls = run(platform, 'reinstall-tool', MOCK_INSTALLED='1')
        assert p.returncode == 0, p.stderr
        order = [c[1:3] for c in calls if c[1] in ('tool', 'pack')]
        assert order.index(['tool', 'uninstall']) < order.index(['pack', str(repo / 'src/Mux.Cli/Mux.Cli.csproj')]) < order.index(['tool', 'install']), order
        p, calls = run(platform, 'reinstall-tool')
        assert p.returncode == 0 and 'not installed; continuing' in p.stdout and not any(c[1:3] == ['tool', 'uninstall'] for c in calls)
        p, calls = run(platform, 'remove-tool', MOCK_INSTALLED='1')
        assert p.returncode == 0 and any(c[1:3] == ['tool', 'uninstall'] for c in calls), p.stderr
        assert not (share / 'mux').exists() and not (share / 'applications/mux.desktop').exists(), p.stdout
        assert not (share / 'icons/hicolor/256x256/apps/mux.png').exists(), p.stdout
        p, calls = run(platform, 'remove-tool')
        assert p.returncode == 0 and 'nothing to remove' in p.stdout and not any(c[1:3] == ['tool', 'uninstall'] for c in calls)
        p, calls = run(platform, 'remove-tool', 'extra')
        assert p.returncode != 0 and not calls
        count += 8

    # kill-mux with nothing running.
    for platform in PLATFORMS:
        p, _ = run(platform, 'kill-mux')
        assert p.returncode == 0 and 'No mux processes are running' in p.stdout, (platform, p.stdout, p.stderr)

    # publish-nuget: usage errors, then packs every library in order for the chosen framework.
    for platform in PLATFORMS:
        p, calls = run(platform, 'publish-nuget')
        assert p.returncode != 0 and not calls
        p, calls = run(platform, 'publish-nuget', 'KEY', 'net10.0')
        packs = [c for c in calls if c[1] == 'pack']
        assert [Path(c[2]).stem for c in packs] == ['Mux.Search', 'Mux.Core', 'Mux.Server', 'Mux.Desktop.Core'], packs
        assert all('-p:TargetFrameworks=net10.0' in c for c in packs)
        p, calls = run(platform, 'publish-nuget', 'KEY')  # no framework: pack every target framework
        packs = [c for c in calls if c[1] == 'pack']
        assert len(packs) == 4 and not any(a.startswith('-p:TargetFrameworks') for c in packs for a in c), packs
        assert p.returncode != 0 and 'no .nupkg' in p.stderr  # the fake dotnet produces no packages

    # build-installers: builds the publisher, then asks for this OS's channels.
    for platform in PLATFORMS:
        p, calls = run(platform, 'build-installers', '1.2.3', '--dry-run', 'net8.0')
        assert p.returncode == 0, (platform, p.stderr)
        job = 'macos' if platform == 'macos' else 'linux'
        assert any(c[1:3] == ['build', str(repo / 'src/Mux.Publisher/Mux.Publisher.csproj')] for c in calls), calls
        assert any('--channels-for' in c and c[c.index('--channels-for') + 1] == job for c in calls), calls
        p, calls = run(platform, 'build-installers', '--bogus')
        assert p.returncode != 0

    # Linux run-at-startup: installs (or refreshes) the per-user agent only, with the shared helper, and
    # registers that copy; remove-from-startup unregisters it and leaves the installed app alone.
    sudo_log = temp / 'sudo.log'
    share = home / '.local/share'
    installed = share / 'mux/apps/agent/Mux.Agent'

    def check_user_agent_install(calls, tfm):
        publishes = [c for c in calls if c[1] == 'publish']
        assert len(publishes) == 1 and publishes[0][2].endswith('Mux.Agent.csproj'), calls
        assert publishes[0][publishes[0].index('--framework') + 1] == tfm and '--self-contained' in publishes[0], publishes
        assert not any(c[1] == 'build' for c in calls), calls  # no source build any more
        assert installed.is_file() and (share / 'applications/mux-agent.desktop').is_file()
        assert not (share / 'applications/mux.desktop').exists(), 'run-at-startup installs the agent only'
        assert not sudo_log.exists(), sudo_log.read_text()  # never system-wide, never sudo
    p, calls = run('linux', 'run-at-startup', 'net8.0', MUX_SYSTEM_INSTALL='1', SUDO_LOG=str(sudo_log))
    assert p.returncode == 0, p.stderr
    check_user_agent_install(calls, 'net8.0')
    desktop = (home / '.config/autostart/ai.latticetech.mux.agent.desktop').read_text()
    assert f'Exec=env MUX_AGENT_AUTOSTART=0 "{installed}"\n' in desktop, desktop
    assert 'DOTNET_ROOT' not in desktop, desktop
    assert (home / '.mux/startup-registered').exists()
    (home / '.mux/startup-registered').unlink()
    p, _ = run('linux', 'remove-from-startup')
    assert p.returncode == 0 and not (home / '.config/autostart/ai.latticetech.mux.agent.desktop').exists()
    assert installed.is_file(), 'remove-from-startup leaves the installed agent alone'
    assert (home / '.mux/startup-registered').exists()  # the agent must not re-register itself afterwards
    p, _ = run('linux', 'remove-from-startup')
    assert p.returncode == 0 and 'nothing to do' in p.stdout
    # With a systemd graphical session: a user service whose ExecStart is the installed agent. An install
    # folder with a space, % and $ checks the escaping of both registrations.
    odd = temp / 'data 50%$HOME'
    odd_bin = odd / 'mux/apps/agent/Mux.Agent'
    p, calls = run('linux', 'run-at-startup', 'net10.0', MOCK_SYSTEMD='1', XDG_DATA_HOME=str(odd))
    assert p.returncode == 0, p.stderr
    service = (home / '.config/systemd/user/ai.latticetech.mux.agent.service').read_text()
    systemd_path = str(odd_bin).replace('%', '%%').replace('$', '$$')
    assert f'ExecStart="{systemd_path}"\n' in service and 'Environment=MUX_AGENT_AUTOSTART=0\n' in service, service
    assert 'DOTNET_ROOT' not in service and odd_bin.is_file(), service
    ran = [json.loads(x) for x in log.read_text().splitlines()]
    assert ['systemctl', '--user', 'enable', 'ai.latticetech.mux.agent'] in ran and ['systemctl', '--user', 'restart', 'ai.latticetech.mux.agent'] in ran, ran
    p, _ = run('linux', 'run-at-startup', 'net10.0', XDG_DATA_HOME=str(odd))  # no systemd: autostart entry
    assert p.returncode == 0 and not (home / '.config/systemd/user/ai.latticetech.mux.agent.service').exists(), p.stderr
    desktop = (home / '.config/autostart/ai.latticetech.mux.agent.desktop').read_text()
    assert 'Exec=env MUX_AGENT_AUTOSTART=0 "%s"\n' % str(odd_bin).replace('$', '\\\\$').replace('%', '%%') in desktop, desktop
    p, _ = run('linux', 'remove-from-startup', MOCK_SYSTEMD='1')
    assert p.returncode == 0 and odd_bin.is_file() and not (home / '.config/autostart/ai.latticetech.mux.agent.desktop').exists()
    shutil.rmtree(odd)
    # A running agent is never replaced: nothing is built, installed or registered.
    for platform in ['linux', 'wsl', 'wsl2']:
        p, calls = run(platform, 'run-at-startup', MOCK_RUNNING='1')
        assert p.returncode != 0 and 'Another mux agent is running' in p.stderr and f'scripts/{platform}/kill-mux.sh' in p.stderr, p.stderr
        assert not [c for c in calls if c[1] in ('publish', 'build')], calls
        assert not (home / '.config/autostart/ai.latticetech.mux.agent.desktop').exists()
    shutil.rmtree(share / 'mux')
    for leftover in ['applications/mux-agent.desktop', 'icons/hicolor/256x256/apps/mux.png']:
        (share / leftover).unlink()

    # Every user surface (run-desktop, run-tui) makes sure the per-user agent is installed and current, then
    # starts it unless one is running, on Linux, WSL and WSL 2 alike. run-mcp-server is not a user surface
    # (mux mcp serve never starts the agent) and stays as it was.
    launch_log = temp / 'launch.log'
    agent_version = next(line.split('<Version>')[1].split('</Version>')[0]
                         for line in (repo / 'src/Directory.Build.props').read_text().splitlines() if '<Version>' in line)
    marker = share / 'mux/apps/agent/mux-version.txt'

    def launches(expect):
        # The agent starts detached, so give it a moment to record itself.
        for _ in range(50):
            if expect and launch_log.exists():
                break
            time.sleep(0.1 if expect else 0.01)
        lines = launch_log.read_text().splitlines() if launch_log.exists() else []
        launch_log.unlink(missing_ok=True)
        return lines

    def surface(platform, script, *args, **env):
        launch_log.unlink(missing_ok=True)
        p, calls = run(platform, script, *args, LAUNCH_LOG=str(launch_log), **env)
        publishes = [c for c in calls if c[1] == 'publish']
        assert all(c[2].endswith('Mux.Agent.csproj') for c in publishes), publishes
        ran = [c for c in calls if c[1] == 'run']
        return p, publishes, ran, calls
    for platform in ['linux', 'wsl', 'wsl2']:
        for script in ['run-desktop', 'run-tui']:
            shutil.rmtree(share / 'mux', ignore_errors=True)
            where = (platform, script)
            # Missing: installed per-user (agent only, never sudo), then started with MUX_AGENT_AUTOSTART=0,
            # then the surface runs from source.
            p, publishes, ran, calls = surface(platform, script, MUX_SYSTEM_INSTALL='1', SUDO_LOG=str(sudo_log))
            assert p.returncode == 0 and len(publishes) == 1 and len(ran) == 1, (where, p.stderr, calls)
            assert calls.index(publishes[0]) < calls.index(ran[0]), calls
            assert installed.is_file() and marker.read_text().strip() == agent_version, where
            assert not (share / 'mux/apps/desktop').exists() and not sudo_log.exists(), where
            assert launches(True) == [f'{installed}|0'], where
            # Current: no rebuild, started again (nothing is running).
            p, publishes, ran, _ = surface(platform, script)
            assert p.returncode == 0 and not publishes and len(ran) == 1, (where, p.stderr)
            assert launches(True) == [f'{installed}|0'], where
            # Stale (or from before the marker): refreshed.
            marker.write_text('0.0.0-old\n')
            p, publishes, _, _ = surface(platform, script)
            assert p.returncode == 0 and len(publishes) == 1 and marker.read_text().strip() == agent_version, (where, p.stderr)
            launches(True)
            marker.unlink()
            p, publishes, _, _ = surface(platform, script)
            assert p.returncode == 0 and len(publishes) == 1 and marker.exists(), (where, p.stderr)
            launches(True)
            # MUX_REFRESH_AGENT=1 forces a refresh of a current agent.
            p, publishes, _, _ = surface(platform, script, MUX_REFRESH_AGENT='1')
            assert p.returncode == 0 and len(publishes) == 1, (where, p.stderr)
            launches(True)
            # Running from the per-user folder and stale: one note, no replacement, no second agent.
            marker.write_text('0.0.0-old\n')
            p, publishes, ran, _ = surface(platform, script, MOCK_RUNNING_MATCH='Mux.Agent')
            assert p.returncode == 0 and not publishes and len(ran) == 1, (where, p.stderr)
            notes = [line for line in p.stderr.splitlines() if 'older version' in line]
            assert len(notes) == 1 and '0.0.0-old' in notes[0] and agent_version in notes[0], p.stderr
            assert f'scripts/{platform}/kill-mux.sh' in notes[0], notes
            assert marker.read_text() == '0.0.0-old\n' and launches(False) == [], where
            # Running and current: nothing to say or do, even with MUX_REFRESH_AGENT=1 (it only notes it cannot).
            marker.write_text(agent_version + '\n')
            p, publishes, _, _ = surface(platform, script, MOCK_RUNNING_MATCH='Mux.Agent')
            assert p.returncode == 0 and not publishes and 'older version' not in p.stderr, (where, p.stderr)
            assert launches(False) == [], where
            p, publishes, _, _ = surface(platform, script, MOCK_RUNNING_MATCH='Mux.Agent', MUX_REFRESH_AGENT='1')
            assert p.returncode == 0 and not publishes and 'cannot refresh' in p.stderr, (where, p.stderr)
            # MUX_AGENT_AUTOSTART=0 (or off): the script neither installs nor starts the agent; the surface still runs.
            shutil.rmtree(share / 'mux')
            for off in ['0', 'Off']:
                p, publishes, ran, _ = surface(platform, script, MUX_AGENT_AUTOSTART=off)
                assert p.returncode == 0 and not publishes and len(ran) == 1 and not installed.exists(), (where, off, p.stderr)
                assert launches(False) == [], where
            # A failed agent install stops before the surface runs.
            p, publishes, ran, _ = surface(platform, script, MOCK_PUBLISH_FAIL='1')
            assert p.returncode != 0 and 'Installing the tray agent failed' in p.stderr and not ran, (where, p.stderr)
            count += 10
    # run-agent: the same ensure-then-start of the installed per-user agent (no source run in the foreground),
    # as an explicit request, so MUX_AGENT_AUTOSTART does not stop it.
    for platform in ['linux', 'wsl', 'wsl2']:
        where = (platform, 'run-agent')
        started = f'Started the tray agent ({installed}).'
        # Nothing installed: installed per-user for the chosen framework (never sudo), then started detached.
        shutil.rmtree(share / 'mux', ignore_errors=True)
        p, publishes, ran, calls = surface(platform, 'run-agent', 'net10.0', MUX_SYSTEM_INSTALL='1', SUDO_LOG=str(sudo_log))
        assert p.returncode == 0 and len(publishes) == 1 and not ran, (where, p.stderr, calls)
        assert '-p:TargetFrameworks=net10.0' in publishes[0] and publishes[0][publishes[0].index('--framework') + 1] == 'net10.0', publishes
        assert installed.is_file() and marker.read_text().strip() == agent_version and not sudo_log.exists(), where
        assert not (share / 'mux/apps/desktop').exists(), where
        assert started in p.stdout and launches(True) == [f'{installed}|0'], (where, p.stdout)
        # Installed and current: started with no rebuild.
        p, publishes, ran, calls = surface(platform, 'run-agent')
        assert p.returncode == 0 and not calls and started in p.stdout, (where, p.stderr, calls)
        assert launches(True) == [f'{installed}|0'], where
        # Stale: refreshed and started.
        marker.write_text('0.0.0-old\n')
        p, publishes, _, _ = surface(platform, 'run-agent')
        assert p.returncode == 0 and len(publishes) == 1 and marker.read_text().strip() == agent_version, (where, p.stderr)
        assert started in p.stdout and launches(True) == [f'{installed}|0'], where
        # MUX_REFRESH_AGENT=1: rebuilt even when current.
        p, publishes, _, _ = surface(platform, 'run-agent', MUX_REFRESH_AGENT='1')
        assert p.returncode == 0 and len(publishes) == 1 and launches(True) == [f'{installed}|0'], (where, p.stderr)
        # MUX_AGENT_AUTOSTART=0 (or off): still installed and started, and the agent still gets MUX_AGENT_AUTOSTART=0.
        for off in ['0', 'Off']:
            shutil.rmtree(share / 'mux')
            p, publishes, _, _ = surface(platform, 'run-agent', MUX_AGENT_AUTOSTART=off)
            assert p.returncode == 0 and len(publishes) == 1 and started in p.stdout, (where, off, p.stderr)
            assert launches(True) == [f'{installed}|0'], (where, off)
        # Running and current: reported, exit 0, no rebuild, no second agent.
        p, publishes, _, calls = surface(platform, 'run-agent', MOCK_RUNNING_MATCH='Mux.Agent')
        assert p.returncode == 0 and not calls and 'The mux agent is already running.' in p.stdout, (where, p.stdout, p.stderr)
        assert started not in p.stdout and launches(False) == [], where
        # Running and stale: only the note, exit 0, nothing replaced or started.
        marker.write_text('0.0.0-old\n')
        p, publishes, _, calls = surface(platform, 'run-agent', MOCK_RUNNING_MATCH='Mux.Agent')
        notes = [line for line in p.stderr.splitlines() if 'older version' in line]
        assert p.returncode == 0 and not calls and len(notes) == 1 and f'scripts/{platform}/kill-mux.sh' in notes[0], (where, p.stderr)
        assert 'already running' not in p.stdout and marker.read_text() == '0.0.0-old\n' and launches(False) == [], (where, p.stdout)
        # A failed install fails and starts nothing.
        p, publishes, _, _ = surface(platform, 'run-agent', MOCK_PUBLISH_FAIL='1')
        assert p.returncode != 0 and 'Installing the tray agent failed' in p.stderr and launches(False) == [], (where, p.stderr)
        for bad in [['--framework'], ['net9.0']]:
            p, calls = run(platform, 'run-agent', *bad)
            assert p.returncode != 0 and not calls, (where, bad, calls)
        count += 9
    shutil.rmtree(share / 'mux', ignore_errors=True)
    for leftover in ['applications/mux-agent.desktop', 'icons/hicolor/256x256/apps/mux.png']:
        (share / leftover).unlink(missing_ok=True)
    # The script never passes MUX_AGENT_AUTOSTART=0 to the surface (that would stop it starting the agent).
    for path in [*root.glob('scripts/*/run-desktop.sh'), *root.glob('scripts/*/run-tui.sh')]:
        assert 'export MUX_AGENT_AUTOSTART' not in path.read_text(), path
    # Parity: every user-surface launcher on every OS makes sure of the agent before starting the surface.
    for platform in PLATFORMS:
        prefix = 'macos' if platform == 'macos' else 'linux'
        for script in ['run-desktop', 'run-tui']:
            text = (root / f'scripts/{platform}/{script}.sh').read_text()
            ensure, start = text.index(f'{prefix}_ensure_user_agent ||'), text.index(f'\n{prefix}_start_user_agent\n')
            launch = text.index('open -a "$HOME/Applications/Mux.app"' if (platform, script) == ('macos', 'run-desktop') else 'dotnet run')
            assert ensure < start < launch, (platform, script)
    # run-agent starts the installed agent the same way on every OS, and never runs it from source.
    for platform in PLATFORMS:
        prefix = 'macos' if platform == 'macos' else 'linux'
        text = (root / f'scripts/{platform}/run-agent.sh').read_text()
        ensure = text.index(f'\n{prefix}_ensure_user_agent --explicit ||')
        start = text.index(f'\n{prefix}_start_user_agent --explicit ||')
        assert ensure < start and 'dotnet run' not in text and 'MUX_REFRESH_AGENT=1' in text, platform
        if platform.startswith('wsl'):
            assert ensure < text.index('\nwsl_prepare_app_env\n') < start, platform
    raw = (root / 'scripts/windows/run-agent.bat').read_bytes()
    assert raw.count(b'\r\n') == raw.count(b'\n'), 'run-agent.bat must keep CRLF line endings'
    text = raw.decode()
    ensure = text.index('-Action EnsureUserAgent -Framework %TFM% -Explicit\r\n')
    stale = text.index('if "%AGENT_STATUS%"=="3" exit /b 0')
    running = text.index('echo The mux agent is already running.')
    start = text.index('start "" "%AGENT_EXE%"')
    assert ensure < stale < running < start and 'dotnet run' not in text and 'MUX_REFRESH_AGENT=1' in text, text
    assert text.index('set "MUX_AGENT_AUTOSTART=0"') < start and text.index('startup-registered') < ensure, text
    for script in ['run-desktop', 'run-tui']:
        raw = (root / f'scripts/windows/{script}.bat').read_bytes()
        assert raw.count(b'\r\n') == raw.count(b'\n'), f'{script}.bat must keep CRLF line endings'
        text = raw.decode()
        ensure = text.index('-Action EnsureUserAgent -Framework %TFM%')
        start = text.index('start "" "%LOCALAPPDATA%\\Programs\\Mux\\Agent\\Mux.Agent.exe"')
        assert ensure < text.index('if "%AGENT_STATUS%"=="2" goto start_surface') < start < text.index(':start_surface') < text.index('dotnet run'), script
        # MUX_AGENT_AUTOSTART=0 is set for the agent only, inside its own setlocal.
        assert 'setlocal\r\nset "MUX_AGENT_AUTOSTART=0"\r\nstart ""' in text and text.index('endlocal', start) < text.index('dotnet run'), script

    # Source runs write the first-run marker so the agent they may start never registers itself at login.
    for platform in ['linux', 'wsl', 'wsl2']:
        for script in ['run-tui', 'run-desktop', 'run-agent']:
            marker = home / '.mux/startup-registered'
            marker.unlink(missing_ok=True)
            p, _ = run(platform, script)
            assert p.returncode == 0 and marker.exists(), (platform, script, p.stderr)

    # WSL run-at-startup: an older per-machine launcher for this distro is replaced, another distro's kept.
    startup_dir = temp / 'appdata/Microsoft/Windows/Start Menu/Programs/Startup'
    startup_dir.mkdir(parents=True, exist_ok=True)

    # WSL run-at-startup: installs the per-user agent, writes a hidden Startup-folder launcher for this
    # distro that runs it, and starts it now. remove-from-startup removes the launcher only.
    startup = temp / 'appdata/Microsoft/Windows/Start Menu/Programs/Startup/mux-agent-wsl-Test.vbs'
    for platform in ['wsl', 'wsl2']:
        e = dict(base_env, MOCK_UNAME='Linux', DOTNET_ROOT=str(bin_dir), MUX_SYSTEM_INSTALL='1', SUDO_LOG=str(sudo_log))

        def wsl(script):
            log.unlink(missing_ok=True)
            r = subprocess.run(['bash', str(repo / f'scripts/{platform}/{script}.sh'), *(['net10.0'] if script == 'run-at-startup' else [])],
                               env=e, capture_output=True, text=True)
            return r, [json.loads(x) for x in log.read_text().splitlines()] if log.exists() else []
        legacy = startup_dir / 'mux-agent-wsl.vbs'
        legacy.write_bytes(b'CreateObject("WScript.Shell").Run "wsl.exe -d ""Test"" --exec x", 0, False\r\n')
        p, calls = wsl('run-at-startup')
        assert p.returncode == 0, (platform, p.stderr)
        check_user_agent_install([c for c in calls if c[0] == 'dotnet'], 'net10.0')
        assert not legacy.exists(), 'the older launcher for this distro must be removed'
        vbs = startup.read_bytes().decode()
        assert vbs.startswith('CreateObject("WScript.Shell").Run "wsl.exe -d ""Test"" --cd ~ --exec /bin/sh -lc ""exec'), vbs
        assert f"'{installed}'" in vbs and 'DOTNET_ROOT' not in vbs and vbs.endswith(', 0, False\r\n'), vbs
        assert ("'DISPLAY=:0'" in vbs) == (platform == 'wsl'), vbs
        assert "'MUX_AGENT_AUTOSTART=0'" in vbs, vbs
        assert ['wscript.exe', 'C:\\fake\\mux-agent-wsl-Test.vbs'] in calls, calls
        p, _ = wsl('remove-from-startup')
        assert p.returncode == 0 and not startup.exists() and installed.is_file(), p.stderr
        p, _ = wsl('run-at-startup')  # re-running refreshes the install and the launcher
        assert p.returncode == 0 and startup.exists(), p.stderr
        e['MUX_SYSTEM_INSTALL'] = '0'  # remove-tool would otherwise try /opt/mux
        p, _ = wsl('remove-tool')
        assert p.returncode == 0 and 'still registered to start at Windows login' in p.stdout, p.stdout
        p, _ = wsl('remove-from-startup')
        assert p.returncode == 0 and not startup.exists(), p.stderr
        p, _ = wsl('remove-from-startup')
        assert p.returncode == 0 and 'nothing to do' in p.stdout

    # Process checks only look at this user's processes, and an exported CDPATH does not break SCRIPT_DIR.
    for path in root.glob('scripts/*/*.sh'):
        text = path.read_text()
        for line in text.splitlines():
            if ('pgrep ' in line or 'pkill ' in line) and not line.lstrip().startswith('#') and 'pgrep -fl' not in line:
                assert '-u "$(id -u)"' in line, (path, line)
    p, _ = run('linux', 'run-tui', CDPATH='.')
    assert p.returncode == 0, p.stderr

    # Native libraries (WSLg/minimal distros): GUI launchers stop before building when the Avalonia
    # libraries are missing, the TUI and install only warn, and a missing ICU stops every dotnet script.
    ICU = '\tlibicuuc.so.74 (libc6,x86-64) => /lib/x86_64-linux-gnu/libicuuc.so.74'
    AVALONIA = ['libX11.so.6', 'libICE.so.6', 'libSM.so.6', 'libXext.so.6', 'libXrandr.so.2', 'libXi.so.6',
                'libXcursor.so.1', 'libXfixes.so.3', 'libfontconfig.so.1']

    every = [ICU] + ['\t%s (libc6,x86-64) => /lib/x86_64-linux-gnu/%s' % (n, n) for n in AVALONIA]

    def ldconfig(tag, lines):
        f = temp / ('fake-ldconfig-' + tag)
        f.write_text('#!/bin/sh\nif [ -f "$APT_DONE" ]; then cat <<"EOF"\n' + '\n'.join(every) + '\nEOF\nexit 0\nfi\n'
                     'cat <<"EOF"\n' + '\n'.join(lines) + '\nEOF\n')
        f.chmod(0o755)
        return str(f)

    def apt_reset():
        (temp / 'apt.log').unlink(missing_ok=True)
        (temp / 'apt.done').unlink(missing_ok=True)

    def apt_log():
        return (temp / 'apt.log').read_text() if (temp / 'apt.log').exists() else ''
    full = ldconfig('full', [ICU] + ['\t%s (libc6,x86-64) => /lib/x86_64-linux-gnu/%s' % (n, n) for n in AVALONIA])
    no_gui = ldconfig('nogui', [ICU, '\tlibICE.so.6 (libc6) => /lib/i386-linux-gnu/libICE.so.6'])  # wrong arch only
    no_icu = ldconfig('noicu', ['\t%s (libc6,x86-64) => /lib/x86_64-linux-gnu/%s' % (n, n) for n in AVALONIA])
    for platform in ['linux', 'wsl', 'wsl2']:
        # Launchers only check: they stop before building and never install anything.
        for fake, script, ok, text in [
                (full, 'run-agent', True, None), (no_gui, 'run-agent', False, 'cannot start without'),
                (no_gui, 'run-desktop', False, 'libICE.so.6'),
                (no_gui, 'run-tui', True, 'cannot start until'), (no_icu, 'run-tui', False, 'needs ICU')]:
            apt_reset()
            p, calls = run(platform, script, MUX_LDCONFIG=fake, WSL_LDCONFIG=fake)
            assert (p.returncode == 0) == ok, (platform, script, fake, p.stderr)
            if text:
                assert text in p.stderr, (platform, script, p.stderr)
            if not ok:
                assert not [c for c in calls if c[1] in ('run', 'build', 'pack', 'publish')], (platform, script, calls)
            assert 'install' not in apt_log(), (platform, script, apt_log())
            count += 1
        # Install-type scripts install what is missing, then carry on.
        for fake, script, want in [(no_gui, 'install-tool', ['libice6', 'libfontconfig1']),
                                   (no_icu, 'reinstall-tool', ['libicu74']),
                                   (no_gui, 'run-at-startup', ['libice6', 'libx11-6'])]:
            apt_reset()
            p, calls = run(platform, script, MUX_LDCONFIG=fake, WSL_LDCONFIG=fake)
            assert p.returncode == 0, (platform, script, p.stderr)
            log_text = apt_log()
            assert 'update' in log_text and 'DPkg::Lock::Timeout' in log_text, log_text
            for pkg in want:
                assert pkg in log_text, (platform, script, pkg, log_text)
            optional = 'xclip' in log_text, 'wslu' in log_text
            if script != 'run-at-startup':
                assert optional[0], log_text                      # clipboard for the TUI
                assert optional[1] == (platform != 'linux'), log_text  # wslu only under WSL
            count += 1
        # Nothing missing: no package manager call at all.
        apt_reset()
        (temp / 'apt.done').write_text('')
        p, _ = run(platform, 'run-at-startup', MUX_LDCONFIG=full, WSL_LDCONFIG=full)
        assert p.returncode == 0 and apt_log() == '', apt_log()
        # INSTALL_SYSTEM_PACKAGES=0: report and stop when required packages are missing.
        apt_reset()
        p, calls = run(platform, 'install-tool', MUX_LDCONFIG=no_gui, WSL_LDCONFIG=no_gui, INSTALL_SYSTEM_PACKAGES='0')
        assert p.returncode != 0 and 'sudo apt install' in p.stderr and apt_log() == '', p.stderr
        assert not [c for c in calls if c[1] == 'pack'], calls
        # -h/--help never installs anything.
        apt_reset()
        p, _ = run(platform, 'install-tool', '--help', MUX_LDCONFIG=no_gui, WSL_LDCONFIG=no_gui)
        assert p.returncode == 0 and apt_log() == '', apt_log()

    # WSL apps get the Windows PATH entries back (clip.exe, explorer.exe, wslview).
    path_log = temp / 'path.log'
    for platform in ['wsl', 'wsl2']:
        for script in ['run-tui', 'run-mcp-server']:
            path_log.unlink(missing_ok=True)
            p, _ = run(platform, script, PATH=base_env['PATH'] + ':/mnt/c/Windows/System32', PATH_LOG=str(path_log))
            assert p.returncode == 0, p.stderr
            assert '/mnt/c/Windows/System32' in path_log.read_text().splitlines()[-1], (platform, script)
            if script == 'run-mcp-server':
                assert p.stdout == '', 'run-mcp-server must not write to stdout'

    # Shell syntax for every script.
    for path in root.glob('scripts/**/*.sh'):
        subprocess.run(['bash', '-n', str(path)], check=True)
    print(f'{count} script invocations passed; OS guards, tool install/reinstall/remove, kill-mux, '
          'publish-nuget, build-installers, startup registration and shell syntax passed.')
