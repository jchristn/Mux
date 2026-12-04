namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using Mux.Server.Exceptions;
    using Mux.Server.Models;

    /// <summary>
    /// Thrown by request parsing when a query parameter or body field is invalid. The administration routes answer it
    /// with <c>400</c> and an <see cref="ErrorResponse"/> carrying <see cref="Errors"/>.
    /// </summary>
    public sealed class ApiValidationException : Exception
    {
        #region Public-Members

        /// <summary>
        /// The error code: <see cref="ErrorCodes.BadRequest"/> for one field, <see cref="ErrorCodes.ValidationFailed"/>
        /// for several.
        /// </summary>
        public string Code { get; }

        /// <summary>
        /// The invalid fields. Never null.
        /// </summary>
        public List<FieldError> Errors { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// One invalid field.
        /// </summary>
        /// <param name="field">The field or parameter name.</param>
        /// <param name="code">The field error code, for example <c>Invalid</c>.</param>
        /// <param name="message">The English message.</param>
        public ApiValidationException(string field, string code, string message) : base(message)
        {
            Code = ErrorCodes.BadRequest;
            Errors = new List<FieldError> { new FieldError { Field = field, Code = code, Message = message } };
        }

        /// <summary>
        /// Several invalid fields.
        /// </summary>
        /// <param name="message">The English summary.</param>
        /// <param name="errors">The fields; null is empty.</param>
        public ApiValidationException(string message, List<FieldError>? errors) : base(message)
        {
            Errors = errors ?? new List<FieldError>();
            Code = Errors.Count > 1 ? ErrorCodes.ValidationFailed : ErrorCodes.BadRequest;
        }

        #endregion
    }
}
