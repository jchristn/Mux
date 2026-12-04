import { useTheme } from '../context/ThemeContext';

/**
 * The mux logo. `onDark` forces the light version (for the dark sidebar); `green` is the brand color, the same in
 * both themes (sign-in). Paths are relative so the page works under the relay prefix.
 */
export function Logo({ className, onDark = false, green = false }: { className?: string; onDark?: boolean; green?: boolean }) {
  const { theme } = useTheme();
  const color = green ? 'green' : onDark || theme === 'dark' ? 'white' : 'black';
  return <img className={className} src={'logo-' + color + '-wordmark.png'} alt="mux" />;
}
