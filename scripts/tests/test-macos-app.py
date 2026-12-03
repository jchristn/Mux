"""Exercise macOS entry points with isolated apps and fake platform/build tools.

Run with: python3 scripts/tests/test-macos-app.py

Covers install/reinstall/run-desktop bundles, the system-folder sudo fallback, run-at-startup, the tray agent
install/refresh/start that run-desktop and run-tui do before a surface starts, and run-agent's ensure-then-start.
"""
import json
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
import tempfile

root = Path(__file__).resolve().parents[2]
with tempfile.TemporaryDirectory(prefix='mux macos ') as temp:
    temp = Path(temp)
    repo = temp / 'repo'
    shutil.copytree(root / 'scripts', repo / 'scripts')
    for component in ['Desktop', 'Agent']:
        project = repo / f'src/Mux.{component}/Mux.{component}.csproj'
        project.parent.mkdir(parents=True)
        shutil.copy(root / project.relative_to(repo), project)
    shutil.copy(root / 'src/Directory.Build.props', repo / 'src/Directory.Build.props')
    icon = repo / 'assets/icons/icon-macos.icns'
    icon.parent.mkdir(parents=True)
    shutil.copy(root / 'assets/icons/icon-macos.icns', icon)
    bin_dir = temp / 'bin'
    bin_dir.mkdir()
    log = temp / 'calls.jsonl'
    tool = '''#!/usr/bin/env python3
import json, os, pathlib, sys
name = pathlib.Path(sys.argv[0]).name
args = sys.argv[1:]
with open(os.environ['CALL_LOG'], 'a') as f: f.write(json.dumps([name, *args]) + '\\n')
if name == 'uname': print('Darwin' if args == ['-s'] else os.environ.get('TEST_ARCH', 'arm64'))
if name == 'pgrep':
    # MOCK_RUNNING: every process check matches; MOCK_RUNNING_MATCH: only checks naming one of its |-separated texts.
    match = [m for m in os.environ.get('MOCK_RUNNING_MATCH', '').split('|') if m]
    sys.exit(0 if os.environ.get('MOCK_RUNNING') or any(m in a for m in match for a in args) else 1)
if name == 'launchctl' and args[:1] == ['print']: sys.exit(1)
if name == 'codesign' and os.environ.get('FAIL_SIGN'): sys.exit(8)
if name == 'sudo':
    # A fake sudo: run the command when SUDO_OK is set (like an admin who entered a password), else refuse.
    if not os.environ.get('SUDO_OK'): sys.exit(1)
    import subprocess as sp
    sys.exit(sp.call(args))
if name == 'dotnet' and args == ['--list-sdks']: print('10.0.401 [mock]')
if name == 'dotnet' and args[0] == 'publish':
    if os.environ.get('FAIL_PUBLISH') or (os.environ.get('FAIL_AGENT_PUBLISH') and 'Mux.Agent' in args[1]): sys.exit(7)
    out = pathlib.Path(args[args.index('--output') + 1])
    out.mkdir(parents=True, exist_ok=True)
    (out / pathlib.Path(args[1]).stem).write_text('fake executable')
    (out / '.playwright').mkdir()
    (out / '.playwright/driver').write_text('driver')
'''
    for name in ['dotnet', 'uname', 'codesign', 'open', 'mux', 'launchctl', 'pgrep', 'sudo']:
        path = bin_dir / name
        path.write_text(tool)
        path.chmod(0o755)
    system = temp / 'system-apps'
    system.mkdir()
    env = dict(os.environ, PATH=f'{bin_dir}:{os.environ["PATH"]}',
               HOME=str(temp / 'home'), CALL_LOG=str(log), MUX_SYSTEM_APPLICATIONS_DIR=str(system))
    env.pop('MUX_SYSTEM_INSTALL', None)
    env.pop('MUX_TFM', None)

    def run(script, tfm='net10.0', **updates):
        log.unlink(missing_ok=True)
        result = subprocess.run(['bash', str(repo / f'scripts/macos/{script}.sh'), *([tfm] if tfm else [])],
                                env=dict(env, **updates), capture_output=True, text=True)
        calls = [json.loads(line) for line in log.read_text().splitlines()] if log.exists() else []
        return result, calls

    for script, components in [('install-tool', ['desktop', 'agent']),
                                ('reinstall-tool', ['desktop', 'agent']),
                                ('run-desktop', ['desktop'])]:
        for tfm, arch in [('net10.0', 'arm64'), ('net8.0', 'x86_64')]:
            for leftover in system.iterdir():
                shutil.rmtree(leftover)
            result, calls = run(script, tfm, TEST_ARCH=arch)
            assert result.returncode == 0, result.stderr
            publishes = [c for c in calls if c[:2] == ['dotnet', 'publish']]
            assert len(publishes) == len(components), calls
            for component, publish in zip(components, publishes):
                name = 'Mux' if component == 'desktop' else 'Mux Agent'
                executable = 'Mux.Desktop' if component == 'desktop' else 'Mux.Agent'
                app = temp / f'home/Applications/{name}.app'
                with (app / 'Contents/Info.plist').open('rb') as f:
                    plist = plistlib.load(f)
                assert plist['CFBundleExecutable'] == executable
                assert plist['CFBundlePackageType'] == 'APPL'
                assert plist.get('LSUIElement', False) == (component == 'agent')
                assert (app / f'Contents/MacOS/{executable}').is_file()
                assert (app / 'Contents/Resources/mux.icns').is_file()
                assert (app / 'Contents/MacOS/.playwright').is_symlink()
                assert (app / 'Contents/MacOS/.playwright/driver').read_text() == 'driver'
                assert publish[publish.index('--framework') + 1] == tfm
                assert publish[publish.index('--runtime') + 1] == ('osx-arm64' if arch == 'arm64' else 'osx-x64')
                assert publish[publish.index('--self-contained') + 1] == 'true'
            # install and reinstall also put a copy in the system folder; the run scripts never do.
            for component in components:
                name = 'Mux' if component == 'desktop' else 'Mux Agent'
                executable = 'Mux.Desktop' if component == 'desktop' else 'Mux.Agent'
                installed = (system / f'{name}.app/Contents/MacOS/{executable}').is_file()
                assert installed == script.endswith('-tool'), (script, name, installed)
            opens = [c for c in calls if c[0] == 'open']
            agent_app = str(temp / 'home/Applications/Mux Agent.app')
            if script == 'run-desktop':
                # The agent installed by install-tool is current, so it is started, not rebuilt.
                assert opens == [['open', '-g', '--env', 'MUX_AGENT_AUTOSTART=0', '-a', agent_app],
                                 ['open', '-a', str(app)]], opens
            else:
                assert not opens, opens
    # A system folder the user cannot write: sudo is used; when it fails the per-user install still succeeds
    # with a warning, and MUX_SYSTEM_INSTALL=0 skips the system folder without one.
    for leftover in system.iterdir():
        shutil.rmtree(leftover)
    system.chmod(0o555)
    try:
        result, calls = run('reinstall-tool', SUDO_OK='1')
        assert result.returncode == 0, result.stderr
        assert any(c[0] == 'sudo' for c in calls), calls
        result, calls = run('reinstall-tool')
        assert result.returncode == 0, result.stderr
        assert 'skipped the system-wide install' in result.stderr, result.stderr
        assert (temp / 'home/Applications/Mux.app/Contents/MacOS/Mux.Desktop').is_file()
        result, calls = run('reinstall-tool', MUX_SYSTEM_INSTALL='0')
        assert result.returncode == 0, result.stderr
        assert 'skipped' not in result.stderr and not any(c[0] == 'sudo' for c in calls), calls
    finally:
        system.chmod(0o755)
    # run-at-startup installs or refreshes only the per-user agent (never /Applications, never sudo) and
    # registers that copy; remove-from-startup unregisters it and leaves the app alone.
    for leftover in system.iterdir():
        shutil.rmtree(leftover)
    plist_path = temp / 'home/Library/LaunchAgents/ai.latticetech.mux.agent.plist'
    agent_bin = temp / 'home/Applications/Mux Agent.app/Contents/MacOS/Mux.Agent'
    result, calls = run('run-at-startup', 'net8.0', SUDO_OK='1')
    assert result.returncode == 0, result.stderr
    publishes = [c for c in calls if c[:2] == ['dotnet', 'publish']]
    assert len(publishes) == 1 and publishes[0][2].endswith('Mux.Agent.csproj'), publishes
    assert publishes[0][publishes[0].index('--framework') + 1] == 'net8.0', publishes
    assert not any(c[0] == 'sudo' for c in calls) and not any(system.iterdir()), calls
    with plist_path.open('rb') as f:
        plist = plistlib.load(f)
        assert plist['ProgramArguments'] == [str(agent_bin)]
        assert plist['EnvironmentVariables'] == {'MUX_AGENT_AUTOSTART': '0'}
    assert any(c[:2] == ['launchctl', 'bootstrap'] for c in calls), calls
    assert (temp / 'home/.mux/startup-registered').exists()
    result, calls = run('run-at-startup', MOCK_RUNNING='1')
    assert result.returncode != 0 and 'Another mux agent is running' in result.stderr, result.stderr
    assert not any(c[:2] == ['dotnet', 'publish'] for c in calls) and agent_bin.is_file()
    result, calls = run('remove-from-startup', tfm=None)
    assert result.returncode == 0 and not plist_path.exists() and agent_bin.is_file(), result.stderr
    assert any(c[:2] == ['launchctl', 'bootout'] for c in calls), calls
    result, calls = run('remove-from-startup', tfm=None)
    assert result.returncode == 0 and 'nothing to do' in result.stdout, result.stdout
    result, calls = run('run-at-startup')  # registered again for the remove-tool check below
    assert result.returncode == 0 and plist_path.exists(), result.stderr
    # A running app is never replaced: the publish is skipped and the installed copy kept.
    result, calls = run('run-desktop', MOCK_RUNNING='1')
    assert result.returncode != 0 and 'is running' in result.stderr
    assert not any(c[:2] == ['dotnet', 'publish'] for c in calls)
    # A failed publish must preserve the previous installation and never launch it.
    marker = temp / 'home/Applications/Mux.app/keep-me'
    marker.write_text('installed version')
    for failure in ['FAIL_PUBLISH', 'FAIL_SIGN']:
        result, calls = run('run-desktop', **{failure: '1'})
        assert result.returncode != 0 and marker.exists()
        assert not any(c[0] == 'open' for c in calls)
    # remove-tool removes both apps (the fake dotnet reports the tool as not installed).
    result, calls = run('remove-tool', tfm=None)
    assert result.returncode == 0, result.stderr
    assert not (temp / 'home/Applications/Mux.app').exists()
    assert not (temp / 'home/Applications/Mux Agent.app').exists()
    assert not (system / 'Mux.app').exists() and not (system / 'Mux Agent.app').exists()
    assert 'nothing to remove' in result.stdout and 'still registered to start at login' in result.stdout
    # Every user surface (run-desktop, run-tui) makes sure ~/Applications/Mux Agent.app is installed and current,
    # then opens it in the background unless an agent is running. run-mcp-server is not a user surface.
    agent_app = temp / 'home/Applications/Mux Agent.app'
    agent_plist = agent_app / 'Contents/Info.plist'
    agent_open = ['open', '-g', '--env', 'MUX_AGENT_AUTOSTART=0', '-a', str(agent_app)]
    with (repo / 'src/Directory.Build.props').open() as f:
        agent_version = next(l.split('<Version>')[1].split('</Version>')[0] for l in f if '<Version>' in l)

    def plist_version():
        with agent_plist.open('rb') as f:
            return plistlib.load(f)['CFBundleShortVersionString']

    def set_plist_version(version):
        with agent_plist.open('rb') as f:
            plist = plistlib.load(f)
        plist['CFBundleShortVersionString'] = version
        with agent_plist.open('wb') as f:
            plistlib.dump(plist, f)  # a different layout (key and value on their own lines) than the scripts write

    def surface(script, **updates):
        result, calls = run(script, **updates)
        publishes = [Path(c[2]).stem for c in calls if c[:2] == ['dotnet', 'publish']]
        opens = [c for c in calls if c[0] == 'open']
        ran = [c for c in calls if c[:2] == ['dotnet', 'run']]
        return result, publishes, opens, ran, calls
    # Missing (remove-tool above removed it): installed per-user only, then opened after the desktop app's install.
    result, publishes, opens, ran, calls = surface('run-desktop')
    assert result.returncode == 0 and publishes == ['Mux.Agent', 'Mux.Desktop'], (result.stderr, publishes)
    assert opens == [agent_open, ['open', '-a', str(temp / 'home/Applications/Mux.app')]], opens
    assert calls.index(opens[0]) > max(i for i, c in enumerate(calls) if c[:2] == ['dotnet', 'publish']), calls
    assert plist_version() == agent_version and not any(system.iterdir())
    for script in ['run-desktop', 'run-tui']:
        # Current: no rebuild of the agent, still started.
        result, publishes, opens, ran, _ = surface(script)
        assert result.returncode == 0 and 'Mux.Agent' not in publishes and opens[0] == agent_open, (script, result.stderr, opens)
        assert (len(ran) == 1) == (script == 'run-tui'), ran
        # Stale (the plist is read in either layout): refreshed.
        set_plist_version('0.0.1')
        result, publishes, opens, _, _ = surface(script)
        assert result.returncode == 0 and publishes[:1] == ['Mux.Agent'] and plist_version() == agent_version, (script, result.stderr)
        # MUX_REFRESH_AGENT=1 forces it.
        result, publishes, _, _, _ = surface(script, MUX_REFRESH_AGENT='1')
        assert result.returncode == 0 and publishes[:1] == ['Mux.Agent'], (script, result.stderr)
        # Running from ~/Applications and stale: one note, no replacement, no second agent.
        set_plist_version('0.0.1')
        running = 'Mux Agent.app/Contents/MacOS/|Mux.Agent'
        result, publishes, opens, ran, _ = surface(script, MOCK_RUNNING_MATCH=running)
        notes = [l for l in result.stderr.splitlines() if 'older version' in l]
        assert result.returncode == 0 and 'Mux.Agent' not in publishes and agent_open not in opens, (script, result.stderr)
        assert len(notes) == 1 and '0.0.1' in notes[0] and agent_version in notes[0] and 'kill-mux.sh' in notes[0], result.stderr
        assert plist_version() == '0.0.1'
        assert (len(ran) == 1) == (script == 'run-tui') and (len(opens) == 1) == (script == 'run-desktop'), (ran, opens)
        # Running and current: nothing to say.
        set_plist_version(agent_version)
        result, publishes, opens, _, _ = surface(script, MOCK_RUNNING_MATCH=running)
        assert result.returncode == 0 and 'Mux.Agent' not in publishes and agent_open not in opens, (script, result.stderr)
        assert 'older version' not in result.stderr, result.stderr
        # MUX_AGENT_AUTOSTART=0: neither installed nor started; the surface still starts.
        shutil.rmtree(agent_app)
        result, publishes, opens, ran, _ = surface(script, MUX_AGENT_AUTOSTART='0')
        assert result.returncode == 0 and 'Mux.Agent' not in publishes and agent_open not in opens, (script, result.stderr)
        assert not agent_app.exists() and (len(ran) == 1 or opens == [['open', '-a', str(temp / 'home/Applications/Mux.app')]]), (ran, opens)
        # A failed agent install stops before the surface starts.
        result, publishes, opens, ran, _ = surface(script, FAIL_AGENT_PUBLISH='1')
        assert result.returncode != 0 and 'Installing Mux Agent failed' in result.stderr and not opens and not ran, (script, result.stderr)
        result, _, _, _, _ = surface(script)  # reinstalled for the next round
        assert result.returncode == 0 and plist_version() == agent_version, result.stderr
    # run-agent: the same ensure-then-start, as an explicit request (MUX_AGENT_AUTOSTART does not stop it).
    started = f'Started the mux agent ({agent_app}).'
    # Nothing installed: installed per-user (for the chosen framework) and started.
    shutil.rmtree(agent_app)
    result, publishes, opens, ran, calls = surface('run-agent', tfm='net8.0')
    assert result.returncode == 0 and publishes == ['Mux.Agent'] and opens == [agent_open] and not ran, (result.stderr, calls)
    publish = next(c for c in calls if c[:2] == ['dotnet', 'publish'])
    assert publish[publish.index('--framework') + 1] == 'net8.0', publish
    assert calls.index(opens[0]) > calls.index(publish) and started in result.stdout, result.stdout
    assert plist_version() == agent_version and (temp / 'home/.mux/startup-registered').exists()
    # Installed and current: started with no rebuild.
    result, publishes, opens, _, _ = surface('run-agent')
    assert result.returncode == 0 and not publishes and opens == [agent_open] and started in result.stdout, (result.stdout, result.stderr)
    # Stale: refreshed, then started.
    set_plist_version('0.0.1')
    result, publishes, opens, _, _ = surface('run-agent')
    assert result.returncode == 0 and publishes == ['Mux.Agent'] and opens == [agent_open] and plist_version() == agent_version, result.stderr
    # MUX_REFRESH_AGENT=1: rebuilt even when current.
    result, publishes, opens, _, _ = surface('run-agent', MUX_REFRESH_AGENT='1')
    assert result.returncode == 0 and publishes == ['Mux.Agent'] and opens == [agent_open], result.stderr
    # MUX_AGENT_AUTOSTART=0 (or off): still installed and started, and the agent still gets MUX_AGENT_AUTOSTART=0.
    for off in ['0', 'Off']:
        shutil.rmtree(agent_app)
        result, publishes, opens, _, _ = surface('run-agent', MUX_AGENT_AUTOSTART=off)
        assert result.returncode == 0 and publishes == ['Mux.Agent'] and opens == [agent_open] and started in result.stdout, (off, result.stderr)
    # Running and current: reported, opened in the background (brings up the tray app), exit 0, no rebuild.
    result, publishes, opens, _, _ = surface('run-agent', MOCK_RUNNING_MATCH=running)
    # A running app only comes forward: open rejects --env for it, so none is passed.
    assert result.returncode == 0 and not publishes and opens == [['open', '-g', '-a', str(agent_app)]], (result.stderr, opens)
    assert 'The mux agent is already running.' in result.stdout and started not in result.stdout, result.stdout
    # Running and current from somewhere else (no ~/Applications copy running): the same.
    result, publishes, opens, _, _ = surface('run-agent', MOCK_RUNNING_MATCH='Mux.Agent')
    assert result.returncode == 0 and not publishes and 'already running' in result.stdout, result.stdout
    # Running and stale: one note, nothing replaced or opened, exit 0.
    set_plist_version('0.0.1')
    result, publishes, opens, _, _ = surface('run-agent', MOCK_RUNNING_MATCH=running)
    notes = [l for l in result.stderr.splitlines() if 'older version' in l]
    assert result.returncode == 0 and not publishes and not opens and plist_version() == '0.0.1', (result.stderr, opens)
    assert len(notes) == 1 and 'kill-mux.sh' in notes[0] and 'already running' not in result.stdout, (result.stdout, result.stderr)
    # A failed install fails and starts nothing.
    result, publishes, opens, _, _ = surface('run-agent', FAIL_AGENT_PUBLISH='1')
    assert result.returncode != 0 and 'Installing Mux Agent failed' in result.stderr and not opens, result.stderr
    result, _ = run('run-agent', 'net9.0')
    assert result.returncode != 0
    assert not any(system.iterdir()), 'the run scripts never install system-wide'
    print('macOS install/reinstall/run: both architectures and frameworks passed; per-user and system installs; sudo fallback and opt-out; run-at-startup per-user agent; failed publish preserves installed app; run-desktop, run-tui and run-agent install, refresh and start the tray agent.')
