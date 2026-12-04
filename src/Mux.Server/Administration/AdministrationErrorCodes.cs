namespace Mux.Server.Administration
{
    /// <summary>
    /// Error codes of the administration routes that <see cref="Exceptions.ErrorCodes"/> does not have yet. PascalCase,
    /// matching Mux Cloud's codes of the same name. They belong in <see cref="Exceptions.ErrorCodes"/> once the
    /// request pipeline and the administration routes are merged.
    /// </summary>
    public static class AdministrationErrorCodes
    {
        /// <summary>No host can restart the server (<c>POST /v3.0/api/restart</c>, 409).</summary>
        public const string RestartUnavailable = "RestartUnavailable";

        /// <summary><c>settings.json</c> could not be written (409).</summary>
        public const string SettingsNotWritable = "SettingsNotWritable";
    }
}
