namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// One field problem inside <see cref="ErrorResponse.Errors"/>.
    /// </summary>
    public class FieldError
    {
        #region Public-Members

        /// <summary>
        /// The field, in its JSON or query-string spelling. Never null.
        /// </summary>
        public string Field
        {
            get { return _Field; }
            set { _Field = value ?? String.Empty; }
        }

        /// <summary>
        /// Stable detail code, for example <c>Required</c>, <c>Invalid</c>, or <c>Duplicate</c>. Never null.
        /// </summary>
        public string Code
        {
            get { return _Code; }
            set { _Code = value ?? String.Empty; }
        }

        /// <summary>
        /// English message. Never null.
        /// </summary>
        public string Message
        {
            get { return _Message; }
            set { _Message = value ?? String.Empty; }
        }

        /// <summary>
        /// Interpolation values for the localized text, or null.
        /// </summary>
        public IReadOnlyDictionary<string, string>? Args { get; set; } = null;

        #endregion

        #region Private-Members

        private string _Field = String.Empty;
        private string _Code = String.Empty;
        private string _Message = String.Empty;

        #endregion
    }
}
