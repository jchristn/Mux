namespace Mux.Server.Administration
{
    /// <summary>
    /// The value type of an administrable setting.
    /// </summary>
    public enum SettingsFieldTypeEnum
    {
        /// <summary>Text.</summary>
        String = 0,

        /// <summary>A whole number.</summary>
        Integer = 1,

        /// <summary>A number with a fraction.</summary>
        Number = 2,

        /// <summary>true or false.</summary>
        Boolean = 3,

        /// <summary>One of a fixed list of strings.</summary>
        Enum = 4,

        /// <summary>An array of strings.</summary>
        StringList = 5
    }
}
