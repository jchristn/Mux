/**
 * Builds the URL the About panel opens for the web dashboard. The dashboard no longer embeds the API key, so the
 * extension (which holds the key) mints a single-use bootstrap code and opens `/dashboard#code=...`; the page trades
 * the code for its session cookie. When minting fails, the plain dashboard URL opens on its sign-in screen.
 */

/**
 * Returns the signed-in dashboard URL, or the plain one when no code can be minted.
 *
 * @param baseUrl The server base URL.
 * @param mint Mints a bootstrap code (the API client's `createBootstrapCode`).
 * @param page An optional dashboard page path such as `/approval-rules`; the sign-in code still travels in the fragment.
 * @returns The URL to open.
 */
export async function signedInDashboardUrl(baseUrl: string, mint: () => Promise<{ dashboardPath: string }>, page?: string): Promise<string> {
    const base = baseUrl.replace(/\/+$/, '');
    const route = page && /^\/[A-Za-z0-9/_-]*$/.test(page) ? page : '';
    try {
        const code = await mint();
        if (code && typeof code.dashboardPath === 'string' && code.dashboardPath.startsWith('/dashboard#')) {
            return base + '/dashboard' + route + code.dashboardPath.slice('/dashboard'.length);
        }
    } catch {
        // Fall through to the sign-in screen.
    }

    return `${base}/dashboard${route}`;
}
