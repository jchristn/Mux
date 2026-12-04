namespace Mux.Server.Administration
{
    /// <summary>
    /// The format a text setting (or each entry of a list setting) must have.
    /// </summary>
    public enum SettingsTextFormatEnum
    {
        /// <summary>Any text, empty included.</summary>
        Any = 0,

        /// <summary>Any text that is not blank.</summary>
        NotBlank = 1,

        /// <summary>An absolute http or https URL.</summary>
        Url = 2,

        /// <summary>A host name or IP address.</summary>
        Hostname = 3,

        /// <summary>A secret at least 16 characters long.</summary>
        Key = 4
    }
}
