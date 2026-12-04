import * as childProcess from 'child_process';
import * as vscode from 'vscode';
import { ApiClient } from '../api/ApiClient';
import { DEFAULT_PORT, readSettings, readSharedRest } from '../config/settings';
import { log, logError } from '../util/logger';
import { checkContract } from './contract';

const SECRET_KEY = 'mux.apiKey';

/**
 * Thrown when the mux CLI cannot be spawned because the binary was not found (a spawn `ENOENT`). This is the
 * "mux is not installed / not on PATH" case, distinct from a server that started but did not become ready.
 */
export class MuxCliNotFoundError extends Error {
    /** The mux path that could not be spawned. */
    public readonly muxPath: string;

    /**
     * Creates the error.
     *
     * @param muxPath The configured mux path (default `mux`) that could not be found.
     */
    public constructor(muxPath: string) {
        super(`The mux CLI ("${muxPath}") was not found. Install mux, or set mux.server.path to its full path.`);
        this.name = 'MuxCliNotFoundError';
        this.muxPath = muxPath;
    }
}

/** The current connection state, surfaced to the status bar and management tree. */
export interface ConnectionState {
    /** Whether a compatible server is currently connected. */
    connected: boolean;

    /** The base URL of the connected (or last-attempted) server. */
    baseUrl: string;

    /** The server's product version, when connected. */
    productVersion: string;

    /** The negotiated API contract version, when connected. */
    contractVersion: string;

    /** Whether the extension started this server (vs. reusing an already-running one). */
    ownedByExtension: boolean;

    /** A human-readable reason when not connected. */
    detail: string;
}

/**
 * Owns the connection to a local `mux serve`. On demand it reuses a reachable, contract-compatible server the
 * extension can authenticate against, or starts one bound to loopback with a key it generates and keeps in
 * VS Code secret storage. A server the extension started is stopped when the extension deactivates; one it
 * merely discovered is left running. The key never touches settings, logs, or the workspace.
 */
export class MuxServerLifecycle implements vscode.Disposable {
    private readonly context: vscode.ExtensionContext;
    private client: ApiClient | undefined;
    private ownedProcess: childProcess.ChildProcess | undefined;
    private connecting: Promise<ApiClient> | undefined;
    private readonly stateChanged = new vscode.EventEmitter<ConnectionState>();
    private currentState: ConnectionState = {
        connected: false,
        baseUrl: '',
        productVersion: '',
        contractVersion: '',
        ownedByExtension: false,
        detail: 'Not connected',
    };

    /** Fires whenever the connection state changes (connected, disconnected, reconnecting). */
    public readonly onDidChangeState = this.stateChanged.event;

    /**
     * Creates the lifecycle.
     *
     * @param context The extension context, used for secret storage.
     */
    public constructor(context: vscode.ExtensionContext) {
        this.context = context;
    }

    /** The current connection state. */
    public get state(): ConnectionState {
        return this.currentState;
    }

    private setState(next: Partial<ConnectionState>): void {
        this.currentState = { ...this.currentState, ...next };
        this.stateChanged.fire(this.currentState);
    }

    /**
     * Drops the cached client and reconnects, firing state changes. Used by the "reconnect" command and after
     * a config change that may have moved the server.
     *
     * @param token A cancellation token.
     */
    public async reconnect(token: vscode.CancellationToken): Promise<void> {
        this.client = undefined;
        this.setState({ connected: false, detail: 'Reconnecting…' });
        try {
            await this.getClient(token);
        } catch (error) {
            this.setState({ connected: false, detail: error instanceof Error ? error.message : String(error) });
        }
    }

    /**
     * Returns a connected client, connecting on first use and reusing the connection after. Concurrent
     * callers share one in-flight connect rather than racing to start two servers.
     *
     * @param token A cancellation token.
     * @returns The connected client.
     * @throws {Error} When no compatible server can be reached or started.
     */
    public async getClient(token: vscode.CancellationToken): Promise<ApiClient> {
        if (this.client) {
            return this.client;
        }

        if (!this.connecting) {
            this.connecting = this.connect(token).finally(() => {
                this.connecting = undefined;
            });
        }

        return this.connecting;
    }

    private async connect(token: vscode.CancellationToken): Promise<ApiClient> {
        const settings = readSettings();
        // Join the SAME hub as every other surface: prefer mux's shared settings.json (port + apiKey), so
        // the extension reuses the tray agent and speaks with the shared key rather than its own.
        const shared = readSharedRest();
        const port = settings.port > 0 ? settings.port : shared.port && shared.port > 0 ? shared.port : DEFAULT_PORT;
        const baseUrl = `http://127.0.0.1:${port}`;

        this.setState({ baseUrl, detail: 'Connecting…' });

        // The shared key is authoritative; fall back to a previously-stored one only when settings.json has none.
        const sharedKey = shared.apiKey ?? null;

        // Every user surface brings up the tray agent (the terminal UI and desktop app do it at startup), so
        // the tray, dashboard, and usage telemetry are there whichever surface opened first. Best-effort.
        const agent = settings.autoStart ? await this.startAgent(settings.muxPath) : 'skipped';

        const storedKey = sharedKey ?? (await this.context.secrets.get(SECRET_KEY)) ?? null;
        const reusable = await this.tryReuse(baseUrl, storedKey, token);
        if (reusable) {
            this.client = reusable;
            return reusable;
        }

        // The agent hosts the server on the shared port; when the extension uses that port, wait for it rather
        // than starting a second server. Fall back to `mux serve` if it does not answer.
        if ((agent === 'started' || agent === 'running') && !(settings.port > 0)) {
            try {
                const agentKey = readSharedRest().apiKey ?? sharedKey ?? (await this.waitForSharedKey(token));
                const agentClient = new ApiClient({ baseUrl, apiKey: agentKey });
                const health = await this.waitForHealth(agentClient, token);
                if (agentKey) {
                    await this.context.secrets.store(SECRET_KEY, agentKey);
                }
                this.client = agentClient;
                this.setState({
                    connected: true,
                    baseUrl,
                    productVersion: health.version,
                    contractVersion: String(health.apiVersion ?? ''),
                    ownedByExtension: false,
                    detail: 'Connected to the mux agent',
                });
                return agentClient;
            } catch (error) {
                logError('The mux agent did not answer; starting mux serve instead.', error);
            }
        }

        if (!settings.autoStart) {
            const message = `No mux server is reachable at ${baseUrl} and auto-start is disabled. Start one with "mux serve --allow-tools" or enable mux.server.autoStart.`;
            this.setState({ connected: false, detail: message });
            throw new Error(message);
        }

        // Spawn without imposing a key when settings.json has none — `mux serve` generates and persists one
        // there, which we then read back so the whole system shares it. When a shared key exists, use it.
        await this.spawnServer(settings.muxPath, port, sharedKey);
        const key = sharedKey ?? (await this.waitForSharedKey(token));
        const client = new ApiClient({ baseUrl, apiKey: key });
        const health = await this.waitForHealth(client, token);
        if (key) {
            await this.context.secrets.store(SECRET_KEY, key);
        }
        this.client = client;
        this.setState({
            connected: true,
            baseUrl,
            productVersion: health.version,
            contractVersion: String(health.apiVersion ?? ''),
            ownedByExtension: true,
            detail: 'Started by the extension',
        });
        return client;
    }

    // Polls mux's shared settings.json for the API key a freshly-spawned `mux serve` persists there, so the
    // extension uses the same key every other surface does. Returns null if none appears.
    private async waitForSharedKey(token: vscode.CancellationToken): Promise<string | null> {
        const deadline = Date.now() + 8000;
        for (;;) {
            if (token.isCancellationRequested) {
                return null;
            }

            const key = readSharedRest().apiKey ?? null;
            if (key) {
                return key;
            }

            if (Date.now() > deadline) {
                return null;
            }

            await delay(250);
        }
    }

    private async tryReuse(baseUrl: string, key: string | null, token: vscode.CancellationToken): Promise<ApiClient | undefined> {
        const client = new ApiClient({ baseUrl, apiKey: key });
        try {
            const health = await client.getHealth(this.abortAfter(token, 2000));
            const contract = checkContract(String(health.apiVersion ?? ''));
            if (!contract.compatible) {
                throw new Error(contract.reason);
            }

            // Confirm the stored key actually authenticates against this server before reusing it.
            await client.getEndpoints(this.abortAfter(token, 2000));
            log(`Reusing mux server at ${baseUrl} (contract ${String(health.apiVersion ?? '')}).`);
            this.setState({
                connected: true,
                baseUrl,
                productVersion: health.version,
                contractVersion: String(health.apiVersion ?? ''),
                ownedByExtension: false,
                detail: 'Reusing a running server',
            });
            return client;
        } catch (error) {
            logError(`Could not reuse a server at ${baseUrl}; will start one.`, error);
            return undefined;
        }
    }

    /**
     * Runs `mux agent start`, which starts the tray agent unless one from this build is already running.
     *
     * @param muxPath The mux CLI path.
     * @returns 'started' or 'running' when the agent is up, 'unavailable' when it is not installed, the CLI is
     * missing, or the command failed or timed out.
     */
    private startAgent(muxPath: string): Promise<AgentStartOutcome> {
        return new Promise((resolve) => {
            try {
                childProcess.execFile(muxPath, ['agent', 'start'], { timeout: 15000, windowsHide: true }, (error, stdout) => {
                    const outcome = agentStartOutcome(error ? (typeof error.code === 'number' ? error.code : -1) : 0, String(stdout ?? ''));
                    if (outcome === 'unavailable') {
                        logError('Could not start the mux agent.', error ?? new Error('mux agent start failed'));
                    } else {
                        log(outcome === 'started' ? 'Started the mux agent.' : 'The mux agent is already running.');
                    }
                    resolve(outcome);
                });
            } catch (error) {
                logError('Could not start the mux agent.', error);
                resolve('unavailable');
            }
        });
    }

    private spawnServer(muxPath: string, port: number, key: string | null): Promise<void> {
        return new Promise((resolve, reject) => {
            log(`Starting mux serve on 127.0.0.1:${port}.`);
            const args = ['serve', '--allow-tools', '--host', '127.0.0.1', '--port', String(port)];
            // Impose the shared key through the environment, never the command line (process lists show arguments).
            // With none, `mux serve` generates and persists one to settings.json.
            const env = key ? { ...process.env, MUX_REST_APIKEY: key } : process.env;
            const child = childProcess.spawn(muxPath, args, { stdio: 'ignore', windowsHide: true, env });

            // Wait for the actual spawn outcome rather than resolving optimistically: a missing binary emits
            // 'error' (ENOENT) only after this callback returns, so resolving early would swallow it and leave
            // the caller to time out ~15s later with a vague "did not become ready" message. Settle on the
            // first of 'spawn' (started) or 'error' (failed to start).
            let settled = false;
            child.on('error', (error: NodeJS.ErrnoException) => {
                if (settled) return;
                settled = true;
                logError('Failed to start mux serve.', error);
                if (error.code === 'ENOENT') {
                    reject(new MuxCliNotFoundError(muxPath));
                } else {
                    reject(new Error(`Could not start "${muxPath} serve": ${error.message}`));
                }
            });
            child.on('spawn', () => {
                if (settled) return;
                settled = true;
                this.ownedProcess = child;
                // The process stays up; readiness is confirmed by polling health, not by the spawn event.
                resolve();
            });
        });
    }

    /**
     * Probes whether the mux CLI can be launched at all (the configured {@link readSettings} path resolves to
     * a runnable binary), without starting a server. Used to warn up front when mux is not installed.
     *
     * @returns True when `mux` (or the configured path) can be spawned; false on a spawn `ENOENT`.
     */
    public isMuxCliAvailable(): Promise<boolean> {
        return new Promise((resolve) => {
            const muxPath = readSettings().muxPath;
            let settled = false;
            const finish = (available: boolean): void => {
                if (settled) return;
                settled = true;
                resolve(available);
            };

            try {
                const child = childProcess.spawn(muxPath, ['--version'], { stdio: 'ignore', windowsHide: true });
                child.on('error', () => finish(false));
                // A successful spawn proves the binary exists; the short-lived `--version` process then exits
                // on its own. If neither event fires promptly, assume present rather than nag with a false alarm.
                child.on('spawn', () => finish(true));
                setTimeout(() => finish(true), 4000);
            } catch {
                finish(false);
            }
        });
    }

    private async waitForHealth(client: ApiClient, token: vscode.CancellationToken): Promise<import('../api/types').HealthResponse> {
        const deadline = Date.now() + 15000;
        for (;;) {
            if (token.isCancellationRequested) {
                throw new Error('Connecting to the mux server was cancelled.');
            }

            try {
                const health = await client.getHealth(this.abortAfter(token, 1500));
                const contract = checkContract(String(health.apiVersion ?? ''));
                if (!contract.compatible) {
                    throw new Error(contract.reason);
                }

                log(`mux server ready (contract ${String(health.apiVersion ?? '')}).`);
                return health;
            } catch (error) {
                if (Date.now() > deadline) {
                    throw new Error(`The mux server did not become ready in time. ${error instanceof Error ? error.message : ''}`.trim());
                }

                await delay(300);
            }
        }
    }

    private abortAfter(token: vscode.CancellationToken, milliseconds: number): AbortSignal {
        const controller = new AbortController();
        const timer = setTimeout(() => controller.abort(), milliseconds);
        token.onCancellationRequested(() => controller.abort());
        controller.signal.addEventListener('abort', () => clearTimeout(timer));
        return controller.signal;
    }

    /** Stops a server the extension started, and drops the cached client. */
    public dispose(): void {
        if (this.ownedProcess) {
            log('Stopping the mux server the extension started.');
            try {
                this.ownedProcess.kill();
            } catch (error) {
                logError('Failed to stop the mux server.', error);
            }

            this.ownedProcess = undefined;
        }

        this.client = undefined;
        this.setState({ connected: false, detail: 'Extension deactivated' });
        this.stateChanged.dispose();
    }
}

function delay(milliseconds: number): Promise<void> {
    return new Promise((resolve) => setTimeout(resolve, milliseconds));
}

/** The outcome of `mux agent start`. */
export type AgentStartOutcome = 'started' | 'running' | 'unavailable' | 'skipped';

/**
 * Interprets `mux agent start`: exit 0 means the agent is up ('running' when the CLI said it already was), any other
 * exit (3 when the agent is not installed) means it is unavailable.
 *
 * @param exitCode The process exit code (non-zero or negative on failure).
 * @param stdout The command's standard output.
 * @returns The outcome.
 */
export function agentStartOutcome(exitCode: number, stdout: string): AgentStartOutcome {
    if (exitCode !== 0) {
        return 'unavailable';
    }
    return /already running/i.test(stdout) ? 'running' : 'started';
}
