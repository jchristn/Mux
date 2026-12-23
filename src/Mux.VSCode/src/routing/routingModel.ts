import type { RoutingSettingsDto } from '@mux/sdk/rest';

/** What the routing status item shows, worked out from the routing settings. Pure, so it is unit tested. */
export interface RoutingStatusView {
    /** The active profile, or undefined when routing is off. */
    profile: string | undefined;
    /** Today's spend in US dollars, formatted. */
    today: string;
    /** The per-run cap, formatted, or undefined when off. */
    runCap: string | undefined;
    /** The daily cap, formatted, or undefined when off. */
    dayCap: string | undefined;
    /** True when today's spend has reached the daily cap, so new runs stop at their first model call. */
    capReached: boolean;
    /** True when there is nothing to show: no profiles and no caps. */
    hidden: boolean;
}

/** US dollars with cents; fractions of a cent keep four places (the form every mux surface uses). */
export function formatUsd(usd: number): string {
    const value = Number.isFinite(usd) ? usd : 0;
    return '$' + (value !== 0 && Math.abs(value) < 0.01 ? value.toFixed(4) : value.toFixed(2));
}

/** The status view for routing settings. */
export function routingStatusView(dto: RoutingSettingsDto): RoutingStatusView {
    const limits = dto.limits ?? {};
    const today = typeof dto.spendTodayUsd === 'number' ? dto.spendTodayUsd : 0;
    const maxDay = typeof limits.maxDailyUsd === 'number' ? limits.maxDailyUsd : undefined;
    const maxRun = typeof limits.maxRunUsd === 'number' ? limits.maxRunUsd : undefined;
    return {
        profile: dto.activeProfile ?? undefined,
        today: formatUsd(today),
        runCap: maxRun === undefined ? undefined : formatUsd(maxRun),
        dayCap: maxDay === undefined ? undefined : formatUsd(maxDay),
        capReached: maxDay !== undefined && today >= maxDay,
        hidden: (dto.profiles ?? []).length === 0 && maxRun === undefined && maxDay === undefined,
    };
}

/** The quick-pick choices: Off first (value null), then each profile, with the active one marked. */
export function routingChoices(dto: RoutingSettingsDto): Array<{ value: string | null; label: string; active: boolean; detail: string }> {
    const active = (dto.activeProfile ?? '').toLowerCase();
    const choices: Array<{ value: string | null; label: string; active: boolean; detail: string }> = [{ value: null, label: '', active: !dto.activeProfile, detail: '' }];
    for (const profile of dto.profiles ?? []) {
        choices.push({ value: profile.name, label: profile.name, active: profile.name.toLowerCase() === active, detail: profile.description ?? '' });
    }
    return choices;
}
