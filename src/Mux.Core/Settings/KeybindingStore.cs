namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;

    /// <summary>
    /// Reads and writes the user keybinding overrides (<c>keybindings.json</c>) under <c>keybindings.lock</c>. The file
    /// maps a command id (the entry's key and id) to a chord string (TUIKit syntax, for example <c>"ctrl+k"</c>); a null
    /// or empty value unbinds the command's default chord. Unknown ids are kept and ignored by the catalog when
    /// applied. A file that does not parse loads as empty but is never overwritten. Change overrides through
    /// <see cref="KeybindingMutations"/>.
    /// <para>Thread safety: see <see cref="ConfigMapStore{TDocument, TValue}"/>.</para>
    /// </summary>
    public sealed class KeybindingStore : ConfigMapStore<KeybindingsFile, string?>
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "keybindings.json";

        /// <inheritdoc/>
        public override string EntryKind => "keybinding";

        #endregion

        #region Protected-Members

        /// <inheritdoc/>
        protected override string DocumentFileName => FileName;

        /// <inheritdoc/>
        protected override string ChangeDescription => "the keybinding change";

        /// <inheritdoc/>
        protected override bool TolerateUnreadableFile => true;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public KeybindingStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the command-id-to-chord overrides.
        /// </summary>
        /// <returns>The overrides (ordinal keys, blank ids dropped); empty when the file is missing, unreadable, or not valid JSON.</returns>
        public Dictionary<string, string?> Load()
        {
            return LoadEntries();
        }

        /// <summary>
        /// Load the command-id-to-chord overrides.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The overrides (ordinal keys, blank ids dropped); empty when the file is missing, unreadable, or not valid JSON.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task<Dictionary<string, string?>> LoadAsync(CancellationToken token)
        {
            return LoadEntriesAsync(token);
        }

        /// <summary>
        /// Replace the command-id-to-chord overrides under the lock.
        /// </summary>
        /// <param name="bindings">The overrides to persist.</param>
        /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="System.IO.IOException">The file could not be written.</exception>
        public void Save(Dictionary<string, string?> bindings)
        {
            if (bindings == null) throw new ArgumentNullException(nameof(bindings));
            new KeybindingMutations(this, Enums.EndpointChangeOriginEnum.Local).ReplaceAll(bindings);
        }

        /// <summary>
        /// Replace the command-id-to-chord overrides under the lock.
        /// </summary>
        /// <param name="bindings">The overrides to persist.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="System.IO.IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task SaveAsync(Dictionary<string, string?> bindings, CancellationToken token)
        {
            if (bindings == null) throw new ArgumentNullException(nameof(bindings));
            return new KeybindingMutations(this, Enums.EndpointChangeOriginEnum.Local).ReplaceAllAsync(bindings, token);
        }

        #endregion

        #region Protected-Methods

        /// <inheritdoc/>
        protected override Dictionary<string, string?>? GetEntries(KeybindingsFile document)
        {
            return document.Bindings;
        }

        /// <inheritdoc/>
        protected override void SetEntries(KeybindingsFile document, Dictionary<string, string?> entries)
        {
            document.Bindings = entries;
        }

        /// <inheritdoc/>
        protected override string? CloneValue(string? value)
        {
            return value;
        }

        #endregion
    }
}
