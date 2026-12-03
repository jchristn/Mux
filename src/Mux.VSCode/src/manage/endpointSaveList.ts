import type { EndpointDetail } from '../api/types';

/**
 * Builds the endpoint list the add/edit form sends with `PUT /v3.0/api/endpoints`. The edited endpoint replaces the
 * one it was opened from (matched by id when the server supplied one, otherwise by name) and keeps that endpoint's
 * id, so the server treats a rename as a rename and keeps the stored API key and header values. When the edited
 * endpoint becomes the default, the others are demoted; their API keys are sent blank, which keeps the stored keys.
 *
 * @param all The endpoints as last read from `GET /v3.0/api/endpoints/detail`.
 * @param existing The endpoint the form was opened from, or undefined when adding.
 * @param edited The values from the form.
 * @returns The list to send.
 */
export function buildEndpointSaveList(all: EndpointDetail[], existing: EndpointDetail | undefined, edited: EndpointDetail): EndpointDetail[] {
    const target: EndpointDetail = existing?.Id ? { ...edited, Id: existing.Id } : edited;
    const replaced = (e: EndpointDetail): boolean => (existing?.Id && e.Id ? e.Id === existing.Id : e.Name === (existing?.Name ?? edited.Name));
    let next = all.filter((e) => !replaced(e));
    if (target.IsDefault) {
        next = next.map((e) => ({ ...e, IsDefault: false, ApiKey: '' }));
    }
    next.push(target);
    return next;
}
