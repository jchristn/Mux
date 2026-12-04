import { useEffect, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { NavLink, useLocation } from 'react-router';
import { useAuth } from '../context/AuthContext';
import { useEvents } from '../context/EventsContext';
import { useCurrentTitle } from '../context/PageTitleContext';
import { useServerInfo } from '../context/ServerInfoContext';
import { TopbarSlotProvider, useTopbarSlotHost } from '../context/TopbarSlotContext';
import { usePersistentState } from '../hooks/usePersistentState';
import { serverUrl } from '../lib/basePath';
import { NAV_GROUPS } from '../routes';
import { CopyButton } from './CopyButton';
import { Icon } from './Icon';
import { LanguageSelector } from './LanguageSelector';
import { Logo } from './Logo';
import { ThemeToggle } from './ThemeToggle';

const GITHUB_URL = 'https://github.com/jchristn/Mux';

function LiveStatus() {
  const { t } = useTranslation();
  const { state } = useEvents();
  const map = {
    open: { cls: 'pill-success', key: 'shell.live', tip: 'shell.liveTooltip' },
    connecting: { cls: 'pill-warning', key: 'shell.connecting', tip: 'shell.offlineTooltip' },
    closed: { cls: 'pill-danger', key: 'shell.offline', tip: 'shell.offlineTooltip' },
  }[state];
  return (
    <span className={'pill ' + map.cls} title={t(map.tip)} data-testid="live-status">
      <span className="dot" aria-hidden="true" />
      {t(map.key)}
    </span>
  );
}

function HealthChip() {
  const { t } = useTranslation();
  const { health, healthy } = useServerInfo();
  return (
    <span
      className={'pill ' + (healthy ? 'pill-success' : 'pill-danger')}
      title={healthy && health ? t('shell.healthTooltip', { time: health.timestampUtc }) : t('shell.unhealthyTooltip')}
      data-testid="health-status"
    >
      <Icon name={healthy ? 'check' : 'alert'} size={12} />
      {healthy ? t('shell.healthy') : t('shell.unhealthy')}
    </span>
  );
}

function ContextChips() {
  const { t } = useTranslation();
  const { relayed, context } = useAuth();
  const url = serverUrl();
  const scheme = context?.scheme ?? (relayed ? 'bearer' : 'session');
  const schemeKey =
    scheme === 'bearer' ? 'shell.schemeBearer' : scheme === 'ticket' ? 'shell.schemeTicket' : 'shell.schemeSession';
  return (
    <span className="context-chips">
      <span
        className={'pill ' + (relayed ? 'pill-info' : 'pill-neutral')}
        title={relayed ? t('shell.relayedTooltip') : t('shell.localTooltip')}
        data-testid="relay-chip"
      >
        <Icon name={relayed ? 'globe' : 'server'} size={12} />
        {relayed ? t('shell.relayed') : t('shell.local')}
      </span>
      <span className="env-chip desktop-only" title={url}>
        <span className="mono truncate">{url}</span>
        <CopyButton value={url} label={t('shell.serverUrl')} />
      </span>
      <span className="pill pill-neutral desktop-only" title={t('shell.principal', { scheme: t(schemeKey) })}>
        <Icon name="key" size={12} />
        {t(schemeKey)}
      </span>
    </span>
  );
}

/** Authenticated layout: grouped sidebar, topbar with server context and utilities, scrollable workspace. */
export function Shell({ children, onSetup, flush = false }: { children: ReactNode; onSetup: () => void; flush?: boolean }) {
  return (
    <TopbarSlotProvider>
      <ShellFrame onSetup={onSetup} flush={flush}>
        {children}
      </ShellFrame>
    </TopbarSlotProvider>
  );
}

function ShellFrame({ children, onSetup, flush }: { children: ReactNode; onSetup: () => void; flush: boolean }) {
  const { t } = useTranslation();
  const { setSlot, custom } = useTopbarSlotHost();
  const { logout, relayed } = useAuth();
  const { health } = useServerInfo();
  const title = useCurrentTitle();
  const location = useLocation();
  const [collapsed, setCollapsed] = usePersistentState('mux.dashboard.sidebar.collapsed', false);
  const [drawer, setDrawer] = useState(false);

  useEffect(() => setDrawer(false), [location.pathname]);

  return (
    <div className={'shell' + (collapsed ? ' collapsed' : '') + (drawer ? ' drawer-open' : '')}>
      <a className="skip-link" href="#main">
        {t('shell.skipToContent')}
      </a>
      <aside className="sidebar">
        <div className="sidebar-head">
          <NavLink to="/" className="sidebar-brand" aria-label={t('common.appName')}>
            <Logo className="brand-logo" onDark />
            <span className="brand-name">{t('common.appName')}</span>
          </NavLink>
          <button
            type="button"
            className="icon-btn drawer-close mobile-only"
            onClick={() => setDrawer(false)}
            aria-label={t('nav.closeMenu')}
            title={t('nav.closeMenu')}
          >
            <Icon name="x" />
          </button>
        </div>
        <nav className="sidebar-nav" aria-label={t('nav.mainNavigation')}>
          {NAV_GROUPS.map((group) => (
            <div className="nav-group" key={group.key}>
              <div className="nav-group-label">{t(group.key)}</div>
              {group.items.map((item) => (
                <NavLink
                  key={item.to}
                  to={item.to}
                  end={item.end}
                  className={({ isActive }) => 'nav-link' + (isActive ? ' active' : '')}
                  title={collapsed ? t(item.key) : undefined}
                >
                  <Icon name={item.icon} />
                  <span className="label">{t(item.key)}</span>
                </NavLink>
              ))}
            </div>
          ))}
        </nav>
        <div className="sidebar-footer">
          <a
            href="#setup"
            onClick={(e) => {
              e.preventDefault();
              onSetup();
            }}
          >
            <Icon name="wand" size={14} />
            <span className="label">{t('shell.setup')}</span>
          </a>
          <span className="mobile-only">
            <LanguageSelector variant="sidebar" />
          </span>
          {health ? (
            <span className="label">{t('shell.version', { version: '⁦' + health.version + '⁩' })}</span>
          ) : null}
        </div>
      </aside>
      {drawer ? <div className="drawer-backdrop" onClick={() => setDrawer(false)} /> : null}
      <div className="main">
        <header className={'topbar' + (custom ? ' topbar-compact' : '')}>
          <button
            type="button"
            className="icon-btn mobile-only"
            onClick={() => setDrawer(!drawer)}
            aria-label={drawer ? t('nav.closeMenu') : t('nav.openMenu')}
            title={t('nav.openMenu')}
          >
            <Icon name="menu" />
          </button>
          <button
            type="button"
            className="icon-btn desktop-only"
            onClick={() => setCollapsed(!collapsed)}
            aria-label={collapsed ? t('nav.expand') : t('nav.collapse')}
            title={collapsed ? t('nav.expand') : t('nav.collapse')}
          >
            <Icon name={collapsed ? 'chevronsRight' : 'chevronsLeft'} className="flip-rtl" />
          </button>
          {custom ? null : (
            <div className="topbar-title" title={title}>
              {title}
            </div>
          )}
          {custom ? null : <HealthChip />}
          {custom ? null : <LiveStatus />}
          <div className="topbar-slot" ref={setSlot} />
          {custom ? null : <span className="topbar-spacer" />}
          {custom ? null : <ContextChips />}
          <div className="topbar-actions">
            <span className="desktop-only">
              <LanguageSelector />
            </span>
            <ThemeToggle />
            <a
              className="icon-btn desktop-only topbar-github"
              href={GITHUB_URL}
              target="_blank"
              rel="noreferrer"
              aria-label={t('shell.github')}
              title={t('shell.github')}
            >
              <Icon name="github" />
            </a>
            {relayed ? null : (
              <button
                type="button"
                className="icon-btn"
                onClick={() => void logout()}
                aria-label={t('shell.logout')}
                title={t('shell.logout')}
                data-testid="logout"
              >
                <Icon name="logout" className="flip-rtl" />
              </button>
            )}
          </div>
        </header>
        <main id="main" className={'content' + (flush ? ' flush' : '')}>
          {children}
        </main>
      </div>
    </div>
  );
}
