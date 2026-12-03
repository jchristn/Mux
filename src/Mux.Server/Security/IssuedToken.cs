namespace Mux.Server.Security
{
    using System;

    /// <summary>
    /// A token issued by a <see cref="OneTimeTokenStore"/>: its opaque value and when it expires.
    /// </summary>
    public sealed class IssuedToken
    {
        #region Public-Members

        /// <summary>
        /// The opaque token value (lowercase hexadecimal). Never null.
        /// </summary>
        public string Value { get; }

        /// <summary>
        /// When the token stops being accepted, UTC.
        /// </summary>
        public DateTime ExpiresUtc { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="value">The token value.</param>
        /// <param name="expiresUtc">Expiry, UTC.</param>
        /// <exception cref="ArgumentNullException">value is null.</exception>
        public IssuedToken(string value, DateTime expiresUtc)
        {
            Value = value ?? throw new ArgumentNullException(nameof(value));
            ExpiresUtc = expiresUtc;
        }

        #endregion
    }
}
