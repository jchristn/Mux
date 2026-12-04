namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// The way to change prompt profiles (<c>prompts.json</c>): add, replace, delete, and set the active profile by
    /// id, each one locked load-modify-save of the file as it is now (see
    /// <see cref="ConfigRecordMutations{TDocument, TRecord}"/>). Exactly one profile stays active: adding or replacing
    /// a profile flagged active demotes the others, and deleting the active one activates the first remaining.
    /// <para>Thread safety: safe to use concurrently from any number of threads and processes.</para>
    /// </summary>
    public sealed class PromptProfileMutations : ConfigRecordMutations<PromptsFile, PromptProfile>
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate over a store.
        /// </summary>
        /// <param name="store">The store to save through.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <exception cref="ArgumentNullException"><paramref name="store"/> is null.</exception>
        public PromptProfileMutations(PromptStore store, EndpointChangeOriginEnum origin) : base(store, origin)
        {
        }

        /// <summary>
        /// Instantiate over the prompt profiles in a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public PromptProfileMutations(string configDirectory, EndpointChangeOriginEnum origin) : base(new PromptStore(configDirectory), origin)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Make one profile the active one and deactivate the rest.
        /// </summary>
        /// <param name="id">The profile id.</param>
        /// <returns>The change set (empty when it already was active).</returns>
        /// <exception cref="ConfigRecordNotFoundException">No profile has <paramref name="id"/>.</exception>
        public ConfigChangeSet<List<PromptProfile>> SetActive(string id)
        {
            return Run(ConfigChangeKindEnum.SetActive, (document, list) =>
            {
                int index = IndexOf(list, id, null);
                for (int i = 0; i < list.Count; i++) list[i].IsActive = i == index;
            });
        }

        #endregion

        #region Protected-Methods

        /// <summary>
        /// When the record just stored is active, the others are deactivated.
        /// </summary>
        /// <param name="list">The records, changed in place.</param>
        /// <param name="index">The index of the record just stored.</param>
        protected override void OnRecordWritten(List<PromptProfile> list, int index)
        {
            if (list == null || index < 0 || index >= list.Count || !list[index].IsActive) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (i != index) list[i].IsActive = false;
            }
        }

        #endregion
    }
}
