import { Suspense, useCallback, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Navigate, Outlet, RouterProvider, createBrowserRouter, useLocation, useMatch } from 'react-router';
import { Shell } from './components/Shell';
import { Loading } from './components/Spinner';
import { AuthProvider, useAuth } from './context/AuthContext';
import { EventsProvider } from './context/EventsContext';
import { PageTitleProvider } from './context/PageTitleContext';
import { ServerInfoProvider } from './context/ServerInfoContext';
import { ThemeProvider } from './context/ThemeContext';
import { ToastProvider } from './context/ToastContext';
import { routerBase } from './lib/basePath';
import { LoginPage } from './pages/auth/LoginPage';
import { NotFoundPage } from './pages/NotFoundPage';
import { RouteErrorPage } from './pages/RouteErrorPage';
import { APP_ROUTES } from './pages';
import { SetupWizard, useSetupAutoStart } from './pages/system/SetupWizard';

function Lazy({ children }: { children: ReactNode }) {
  return <Suspense fallback={<Loading />}>{children}</Suspense>;
}

/** Signed-in area: waits for session restore, sends anonymous visitors to /login, renders the shell. */
function AppLayout() {
  const { status } = useAuth();
  const { t } = useTranslation();
  const location = useLocation();
  const chat = useMatch('/chat/*');
  const [setupOpen, setSetupOpen] = useState(false);
  const openSetup = useCallback(() => setSetupOpen(true), []);
  useSetupAutoStart(status === 'authenticated', openSetup);
  if (status === 'loading') return <Loading label={t('auth.restoring')} />;
  if (status === 'anonymous')
    return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />;
  return (
    <EventsProvider>
      <Shell onSetup={openSetup} flush={!!chat}>
        <Lazy>
          <Outlet />
        </Lazy>
      </Shell>
      {setupOpen ? <SetupWizard onClose={() => setSetupOpen(false)} /> : null}
    </EventsProvider>
  );
}

function PublicOnly() {
  const { status } = useAuth();
  const { t } = useTranslation();
  if (status === 'loading') return <Loading label={t('auth.restoring')} />;
  return <Outlet />;
}

function createRouter() {
  return createBrowserRouter(
    [
      {
        errorElement: <RouteErrorPage />,
        children: [
          { element: <PublicOnly />, children: [{ path: '/login', element: <LoginPage /> }] },
          { element: <AppLayout />, children: APP_ROUTES },
          { path: '*', element: <NotFoundPage /> },
        ],
      },
    ],
    { basename: routerBase() || undefined },
  );
}

let router: ReturnType<typeof createRouter> | null = null;

export function App() {
  router ??= createRouter();
  return (
    <ThemeProvider>
      <ServerInfoProvider>
        <AuthProvider>
          <ToastProvider>
            <PageTitleProvider>
              <RouterProvider router={router} />
            </PageTitleProvider>
          </ToastProvider>
        </AuthProvider>
      </ServerInfoProvider>
    </ThemeProvider>
  );
}
