namespace Mux.Server.Models
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One invalid field in a <c>400</c> <see cref="ErrorResponse"/>.
    /// </summary>
    public class FieldError
    {
        #region Public-Members

        /// <summary>
        /// The field path, for example <c>rest.port</c> or a query parameter name. Never null.
        /// </summary>
        [JsonPropertyName("field")]
        public string Field
        {
            get { return _Field; }
            set { _Field = value ?? String.Empty; }
        }

        /// <summary>
        /// Stable code, for example <c>OutOfRange</c>. Never null.
        /// </summary>
        [JsonPropertyName("code")]
        public string Code
        {
            get { return _Code; }
            set { _Code = value ?? String.Empty; }
        }

        /// <summary>
        /// English message. Never null.
        /// </summary>
        [JsonPropertyName("message")]
        public string Message
        {
            get { return _Message; }
            set { _Message = value ?? String.Empty; }
        }

        #endregion

        #region Private-Members

        private string _Field = String.Empty;
        private string _Code = String.Empty;
        private string _Message = String.Empty;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate an empty field error.
        /// </summary>
        public FieldError()
        {
        }

        /// <summary>
        /// Instantiate a field error.
        /// </summary>
        /// <param name="field">Field path.</param>
        /// <param name="code">Stable code.</param>
        /// <param name="message">English message.</param>
        public FieldError(string field, string code, string message)
        {
            Field = field;
            Code = code;
            Message = message;
        }

        #endregion
    }
}
