/**
 * Configuration change frames from the mux WebSocket bridge (`endpoints_changed` and `config_changed`, sent to
 * sockets subscribed with `all: true`) and the reloads they trigger. The server sends them for any change to the
 * configuration files, whoever made it (another surface, another process, a hand edit). Kept free of `vscode` and
 * `ws` so it is unit-testable in plain Node.
 */

/** A parsed configuration change frame. Carries ids, names, and change kinds only, never values or secrets. */
export type ConfigChangeEvent =
    | { kind: 'endpoints'; change: string; endpointIds: string[] }
    | { kind: 'config'; change: string; section: string; file: string };

/** What a configuration change can reload. Each callback must be cheap and must not throw. */
export interface ConfigReloadTargets {
    /** Reloads the endpoint picker (its label and the endpoint it points at). */
    endpointPicker: () => void;

    /** Reloads the Manage tree (endpoints, MCP servers, prompts, subagents, and the rest). */
    manageTree: () => void;

    /** Reloads the color palette from settings. Optional. */
    palette?: () => void;
}

/**
 * Parses a WebSocket frame into a {@link ConfigChangeEvent}, or null when it is not a configuration change frame.
 * Never throws.
 *
 * @param frame A parsed frame object.
 * @returns The event, or null.
 */
export function configChangeFromFrame(frame: unknown): ConfigChangeEvent | null {
    if (!frame || typeof frame !== 'object') {
        return null;
    }

    const obj = frame as Record<string, unknown>;
    const change = typeof obj.change === 'string' ? obj.change : 'changed';
    if (obj.eventType === 'endpoints_changed') {
        const ids = Array.isArray(obj.endpointIds) ? obj.endpointIds.filter((id): id is string => typeof id === 'string') : [];
        return { kind: 'endpoints', change, endpointIds: ids };
    }

    if (obj.eventType === 'config_changed') {
        return {
            kind: 'config',
            change,
            section: typeof obj.section === 'string' ? obj.section : '',
            file: typeof obj.file === 'string' ? obj.file : '',
        };
    }

    return null;
}

/** A reload a configuration change can call for. */
export type ConfigReloadTarget = 'endpointPicker' | 'manageTree' | 'palette';

/**
 * The reloads a configuration change calls for: an endpoint change reloads the endpoint picker and the Manage tree;
 * any other configuration change reloads the Manage tree, and the palette when `settings.json` changed. An `invalid`
 * endpoint file (a hand edit in progress) reloads nothing, since the server keeps serving the last good list.
 *
 * @param event The change.
 * @returns The targets to reload, in order.
 */
export function reloadsFor(event: ConfigChangeEvent): ConfigReloadTarget[] {
    if (event.kind === 'endpoints') {
        return event.change === 'invalid' ? [] : ['endpointPicker', 'manageTree'];
    }

    return event.section === 'settings' ? ['manageTree', 'palette'] : ['manageTree'];
}

/**
 * Collects configuration changes and runs each reload they call for once per burst: a change schedules a flush
 * after a short delay, and changes arriving before it join the same flush. One server-side write that touches
 * several files (a first-run seed, for example) so reloads the Manage tree once, not once per file.
 */
export class ConfigReloader {
    private readonly pending = new Set<ConfigReloadTarget>();
    private timer: ReturnType<typeof setTimeout> | undefined;
    private disposed = false;

    /**
     * Creates a reloader.
     *
     * @param targets The reload callbacks.
     * @param delayMs How long to collect changes before reloading, in milliseconds. Default 250; 0 reloads on the
     * next timer tick.
     */
    public constructor(private readonly targets: ConfigReloadTargets, private readonly delayMs: number = 250) {}

    /**
     * Records a change and schedules the reloads it calls for.
     *
     * @param event The change.
     */
    public handle(event: ConfigChangeEvent): void {
        if (this.disposed) {
            return;
        }

        const reloads = reloadsFor(event);
        if (reloads.length === 0) {
            return;
        }

        reloads.forEach((target) => this.pending.add(target));
        if (!this.timer) {
            this.timer = setTimeout(() => this.flush(), Math.max(0, this.delayMs));
        }
    }

    /**
     * Runs the pending reloads now, each once, in a fixed order. A target that throws does not stop the others.
     *
     * @returns The targets reloaded, in order.
     */
    public flush(): ConfigReloadTarget[] {
        if (this.timer) {
            clearTimeout(this.timer);
            this.timer = undefined;
        }

        const order: ConfigReloadTarget[] = ['endpointPicker', 'manageTree', 'palette'];
        const ran: ConfigReloadTarget[] = [];
        for (const target of order) {
            if (!this.pending.has(target)) {
                continue;
            }

            const reload = this.targets[target];
            if (!reload) {
                continue;
            }

            try {
                reload();
                ran.push(target);
            } catch {
                // A reload must never break the others.
            }
        }

        this.pending.clear();
        return ran;
    }

    /** Cancels any pending reload and ignores later changes. Idempotent. */
    public dispose(): void {
        this.disposed = true;
        if (this.timer) {
            clearTimeout(this.timer);
            this.timer = undefined;
        }

        this.pending.clear();
    }
}
