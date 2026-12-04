namespace Mux.Server.Http
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Endpoints;
    using Mux.Core.Settings;
    using Mux.Server.Exceptions;
    using Mux.Server.Models;

    /// <summary>
    /// Maps route failures to HTTP status codes and <see cref="ErrorResponse"/> bodies: the <see cref="MuxApiException"/>
    /// subclasses and the configuration store exceptions from <c>Mux.Core</c> (not found, name conflict, revision
    /// mismatch, unreadable file). HTTP status codes live here, not in the handlers.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class ErrorMapper
    {
        #region Public-Methods

        /// <summary>
        /// Convert an exception a handler threw into an API exception, or null when it is not a known failure (the caller
        /// answers 500).
        /// </summary>
        /// <param name="exception">The exception.</param>
        /// <returns>The API exception, or null.</returns>
        /// <exception cref="ArgumentNullException">exception is null.</exception>
        public static MuxApiException? Translate(Exception exception)
        {
            if (exception == null) throw new ArgumentNullException(nameof(exception));
            switch (exception)
            {
                case MuxApiException api:
                    return api;
                case EndpointNotFoundException:
                case ConfigRecordNotFoundException:
                    return new ResourceNotFoundException(ErrorCodes.NotFound, exception.Message, exception);
                case EndpointConflictException:
                case ConfigRecordConflictException:
                    return new ConflictException(ErrorCodes.Conflict, exception.Message, exception) { DetailCode = "Duplicate" };
                case EndpointPreconditionFailedException:
                case ConfigRecordPreconditionFailedException:
                    return new PreconditionFailedException(ErrorCodes.PreconditionFailed, exception.Message, exception);
                case ConfigFileJsonException:
                    return new ConflictException(ErrorCodes.Conflict, exception.Message, exception) { DetailCode = "ConfigFileInvalid" };
                case ArgumentException argument when !(argument is ArgumentNullException) && !(argument is ArgumentOutOfRangeException):
                    // The stores and mutations validate input (a blank name, a bad value) with ArgumentException.
                    return new InvalidInputException(ErrorCodes.ValidationFailed, argument.Message) { Field = argument.ParamName };
                default:
                    return null;
            }
        }

        /// <summary>
        /// The HTTP status for an API exception.
        /// </summary>
        /// <param name="exception">The exception.</param>
        /// <returns>A status between 400 and 599.</returns>
        /// <exception cref="ArgumentNullException">exception is null.</exception>
        public static int StatusCode(MuxApiException exception)
        {
            if (exception == null) throw new ArgumentNullException(nameof(exception));
            switch (exception)
            {
                case InvalidInputException:
                    return 400;
                case AuthenticationRequiredException:
                    return 401;
                case AccessDeniedException:
                    return 403;
                case ResourceNotFoundException:
                    return 404;
                case ConflictException:
                    return 409;
                case PreconditionFailedException:
                    return 412;
                case PayloadTooLargeException:
                    return 413;
                case RateLimitedException:
                    return 429;
                case UpstreamException:
                    return 502;
                case ServiceUnavailableException:
                    return 503;
                default:
                    return 500;
            }
        }

        /// <summary>
        /// The error body for an API exception.
        /// </summary>
        /// <param name="exception">The exception.</param>
        /// <param name="requestId">The request id, or null.</param>
        /// <returns>The body.</returns>
        /// <exception cref="ArgumentNullException">exception is null.</exception>
        public static ErrorResponse ToResponse(MuxApiException exception, string? requestId)
        {
            if (exception == null) throw new ArgumentNullException(nameof(exception));
            ErrorResponse response = new ErrorResponse
            {
                Code = exception.ErrorCode,
                Message = exception.Message,
                RequestId = requestId,
                Field = exception.Field,
                DetailCode = exception.DetailCode,
                Args = exception.Args,
                RetryAfterSeconds = exception.RetryAfterSeconds
            };

            if (exception is InvalidInputException invalid && invalid.Errors != null && invalid.Errors.Count > 0)
            {
                response.Errors = new List<FieldError>(invalid.Errors);
            }

            if (exception is AccessDeniedException denied)
            {
                response.Reason = denied.Reason;
                response.RequiredPermission = denied.RequiredPermission;
                response.RequestType = denied.RequestType;
                response.ResourceId = denied.ResourceId;
            }

            return response;
        }

        #endregion
    }
}
