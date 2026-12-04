namespace Mux.Server.Exceptions
{
    using System;
    using System.Collections.Generic;
    using Mux.Server.Models;

    /// <summary>
    /// The request is malformed or a value is invalid (maps to 400). Field problems are listed in <see cref="Errors"/>.
    /// </summary>
    public class InvalidInputException : MuxApiException
    {
        #region Public-Members

        /// <summary>
        /// Per-field problems, or null.
        /// </summary>
        public IReadOnlyList<FieldError>? Errors { get; init; } = null;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate with the code <see cref="ErrorCodes.BadRequest"/>.
        /// </summary>
        /// <param name="message">Message with context.</param>
        public InvalidInputException(string message) : base(ErrorCodes.BadRequest, message)
        {
        }

        /// <summary>
        /// Instantiate with a specific code.
        /// </summary>
        /// <param name="errorCode">Stable error code from <see cref="ErrorCodes"/>.</param>
        /// <param name="message">Message with context.</param>
        public InvalidInputException(string errorCode, string message) : base(errorCode, message)
        {
        }

        /// <summary>
        /// A problem with one field, also listed in <see cref="Errors"/>.
        /// </summary>
        /// <param name="field">The field, in its JSON or query-string spelling.</param>
        /// <param name="detailCode">Stable detail code, for example <c>Required</c> or <c>Invalid</c>.</param>
        /// <param name="message">Message with context.</param>
        /// <param name="args">Optional interpolation values.</param>
        /// <returns>The exception.</returns>
        public static InvalidInputException ForField(string field, string detailCode, string message, IReadOnlyDictionary<string, string>? args = null)
        {
            FieldError error = new FieldError { Field = field, Code = detailCode, Message = message, Args = args };
            return new InvalidInputException(message) { Field = field, DetailCode = detailCode, Args = args, Errors = new List<FieldError> { error } };
        }

        /// <summary>
        /// A required field is missing or blank.
        /// </summary>
        /// <param name="field">The field, in its JSON or query-string spelling.</param>
        /// <returns>The exception.</returns>
        public static InvalidInputException Required(string field)
        {
            return ForField(field, "Required", "'" + field + "' is required.");
        }

        #endregion
    }
}
