namespace Mux.Localization
{
    /// <summary>
    /// A CLDR plural category. A catalog key with a count carries one suffixed entry per category its language uses
    /// (<c>key_one</c>, <c>key_other</c>, and so on); <see cref="Other"/> is present in every language.
    /// </summary>
    public enum PluralCategory
    {
        /// <summary>
        /// <c>zero</c> (Arabic 0).
        /// </summary>
        Zero,

        /// <summary>
        /// <c>one</c>.
        /// </summary>
        One,

        /// <summary>
        /// <c>two</c> (Arabic 2).
        /// </summary>
        Two,

        /// <summary>
        /// <c>few</c> (Arabic, Russian).
        /// </summary>
        Few,

        /// <summary>
        /// <c>many</c> (Arabic, Russian, and the Romance languages for large round numbers).
        /// </summary>
        Many,

        /// <summary>
        /// <c>other</c>, present in every language.
        /// </summary>
        Other
    }
}
