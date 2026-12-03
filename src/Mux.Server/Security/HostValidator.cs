namespace Mux.Server.Security
{
    using System;
    using System.Collections.Generic;
    using System.Net;

    /// <summary>
    /// Validates the <c>Host</c> header of every request, which blocks DNS rebinding: a hostile page whose own domain
    /// is pointed at 127.0.0.1 still sends its domain in <c>Host</c>, so it is refused. Allowed are <c>127.0.0.1</c>
    /// and <c>[::1]</c> on the server's port, and the configured bind hostname on that port. When the server binds
    /// every interface (<c>0.0.0.0</c>, <c>::</c>, <c>*</c>, <c>+</c>), any IP literal on the port is allowed too, since
    /// a rebinding attack always arrives with a DNS name.
    /// <para>Thread safety: immutable after construction; safe to call concurrently.</para>
    /// </summary>
    public sealed class HostValidator
    {
        #region Private-Members

        private readonly HashSet<string> _Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly int _Port;
        private readonly int _DefaultPort;
        private readonly bool _AnyIpLiteral;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="bindHostname">The hostname the server binds. Null or blank means <c>127.0.0.1</c>.</param>
        /// <param name="port">The server port.</param>
        /// <param name="ssl">Whether the server uses TLS (decides the implied port of a <c>Host</c> without one).</param>
        public HostValidator(string? bindHostname, int port, bool ssl)
        {
            _Port = port;
            _DefaultPort = ssl ? 443 : 80;
            _Names.Add("127.0.0.1");
            _Names.Add("::1");
            string bind = Normalize(String.IsNullOrWhiteSpace(bindHostname) ? "127.0.0.1" : bindHostname.Trim());
            if (bind == "0.0.0.0" || bind == "::" || bind == "*" || bind == "+")
            {
                _AnyIpLiteral = true;
            }
            else
            {
                _Names.Add(bind);
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Whether a <c>Host</c> header value is allowed.
        /// </summary>
        /// <param name="host">The header value, for example <c>127.0.0.1:8710</c>. Null or blank is refused.</param>
        /// <returns>True when the host names this server.</returns>
        public bool IsAllowed(string? host)
        {
            if (String.IsNullOrWhiteSpace(host)) return false;
            string value = host.Trim();
            string name;
            int port = _DefaultPort;
            if (value.StartsWith("[", StringComparison.Ordinal))
            {
                int close = value.IndexOf(']');
                if (close < 0) return false;
                name = value.Substring(1, close - 1);
                string rest = value.Substring(close + 1);
                if (rest.Length > 0 && (!rest.StartsWith(":", StringComparison.Ordinal) || !Int32.TryParse(rest.Substring(1), out port))) return false;
            }
            else
            {
                int colon = value.LastIndexOf(':');
                if (colon >= 0 && value.IndexOf(':') != colon) return false;
                name = colon < 0 ? value : value.Substring(0, colon);
                if (colon >= 0 && !Int32.TryParse(value.Substring(colon + 1), out port)) return false;
            }

            if (port != _Port) return false;
            name = Normalize(name);
            if (_Names.Contains(name)) return true;
            return _AnyIpLiteral && IPAddress.TryParse(name, out IPAddress? _);
        }

        #endregion

        #region Private-Methods

        private static string Normalize(string name)
        {
            string trimmed = name.Trim().TrimEnd('.');
            if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal)) trimmed = trimmed.Substring(1, trimmed.Length - 2);
            return trimmed.ToLowerInvariant();
        }

        #endregion
    }
}
