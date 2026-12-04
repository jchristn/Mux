namespace Mux.Server.Http
{
    using System;
    using System.Collections.Generic;
    using Mux.Localization;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Localizes the <c>message</c> of an <see cref="ErrorResponse"/> for a client that asks for a language with
    /// <c>Accept-Language</c>. The stable fields (<c>code</c>, <c>detailCode</c>, <c>field</c>, <c>args</c>,
    /// <c>requestId</c>) never change. A request with no <c>Accept-Language</c>, or one that resolves to English,
    /// gets the server's English message unchanged. Thread safe.
    /// </summary>
    public static class ErrorLocalizer
    {
        #region Public-Members

        /// <summary>
        /// The request header that selects the language.
        /// </summary>
        public const string AcceptLanguageHeader = "Accept-Language";

        /// <summary>
        /// The response header naming the language of a localized message.
        /// </summary>
        public const string ContentLanguageHeader = "Content-Language";

        /// <summary>
        /// Catalog key prefix for top-level codes (<c>errors.NotFound</c>).
        /// </summary>
        public const string CodePrefix = "errors.";

        /// <summary>
        /// Catalog key prefix for detail and field codes (<c>errors.detail.InvalidJson</c>).
        /// </summary>
        public const string DetailPrefix = "errors.detail.";

        #endregion

        #region Public-Methods

        /// <summary>
        /// The translator for the request's <c>Accept-Language</c>, or null when the header is absent or resolves to
        /// English (no localization needed).
        /// </summary>
        /// <param name="ctx">The request; null yields null.</param>
        /// <returns>The translator, or null.</returns>
        public static Translator? ForRequest(HttpContextBase? ctx)
        {
            string? header = ctx?.Request?.Headers?[AcceptLanguageHeader];
            return ForHeader(header);
        }

        /// <summary>
        /// The translator for an <c>Accept-Language</c> value, or null when it is empty or resolves to English.
        /// </summary>
        /// <param name="acceptLanguage">The header value; may be null.</param>
        /// <returns>The translator, or null.</returns>
        public static Translator? ForHeader(string? acceptLanguage)
        {
            if (String.IsNullOrWhiteSpace(acceptLanguage)) return null;
            string? code = LocaleResolver.FromAcceptLanguage(acceptLanguage);
            if (code == null || String.Equals(code, LocaleRegistry.SourceLocaleCode, StringComparison.Ordinal)) return null;
            return new Translator(code);
        }

        /// <summary>
        /// Replace the messages of an error with the translator's text. The top-level message uses
        /// <c>errors.detail.&lt;detailCode&gt;</c> when the catalog has it, else <c>errors.&lt;code&gt;</c>; a field
        /// error uses <c>errors.detail.&lt;code&gt;</c>. A code with no catalog text keeps the English message.
        /// </summary>
        /// <param name="error">The error to change in place; null is ignored.</param>
        /// <param name="translator">The language; null leaves the error unchanged.</param>
        /// <returns>True when any message changed.</returns>
        public static bool Apply(ErrorResponse? error, Translator? translator)
        {
            if (error == null || translator == null) return false;
            bool changed = false;
            string? text = Lookup(translator, DetailPrefix, error.DetailCode) ?? Lookup(translator, CodePrefix, error.Code);
            if (text != null)
            {
                error.Message = text;
                changed = true;
            }

            List<FieldError>? fields = error.Errors;
            if (fields == null) return changed;
            foreach (FieldError field in fields)
            {
                string? fieldText = Lookup(translator, DetailPrefix, field.Code);
                if (fieldText == null) continue;
                field.Message = fieldText;
                changed = true;
            }

            return changed;
        }

        /// <summary>
        /// Localize an error for the request and, when its message changed, set <c>Content-Language</c>.
        /// </summary>
        /// <param name="ctx">The request; null leaves the error unchanged.</param>
        /// <param name="error">The error to change in place; null is ignored.</param>
        public static void Apply(HttpContextBase? ctx, ErrorResponse? error)
        {
            if (ctx == null || error == null) return;
            Translator? translator = ForRequest(ctx);
            if (!Apply(error, translator) || translator == null) return;
            if (!ctx.Response.ResponseStarted) ctx.Response.Headers[ContentLanguageHeader] = translator.Locale.Code;
        }

        #endregion

        #region Private-Methods

        private static string? Lookup(Translator translator, string prefix, string? code)
        {
            if (String.IsNullOrEmpty(code)) return null;
            string key = prefix + code;
            return translator.Has(key) ? translator.T(key) : null;
        }

        #endregion
    }
}
