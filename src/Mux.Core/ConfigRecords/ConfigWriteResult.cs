namespace Mux.Core.ConfigRecords
{
    /// <summary>
    /// What one locked load-modify-save of a configuration document produced: the document as saved and the hash of
    /// the document before and after, so a mutation service can report whether anything changed.
    /// </summary>
    /// <typeparam name="TDocument">The document type.</typeparam>
    internal sealed class ConfigWriteResult<TDocument> where TDocument : class
    {
        #region Public-Members

        /// <summary>The document as saved (or as stored, when the change left it as it was).</summary>
        public TDocument Document { get; }

        /// <summary>The hash of the document before the change.</summary>
        public string BeforeHash { get; }

        /// <summary>The hash of the document after the change.</summary>
        public string AfterHash { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="document">The document as saved.</param>
        /// <param name="beforeHash">The hash before.</param>
        /// <param name="afterHash">The hash after.</param>
        public ConfigWriteResult(TDocument document, string beforeHash, string afterHash)
        {
            Document = document;
            BeforeHash = beforeHash;
            AfterHash = afterHash;
        }

        #endregion
    }
}
